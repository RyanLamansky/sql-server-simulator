using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Common;
using Microsoft.SqlServer.Management.Smo;
using SmoSweep;
using SqlServerSimulator;

// See README.md for the three modes.
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
switch (args)
{
    case ["simulator", var bacpac, ..]:
    {
        var simulation = new Simulation();
        simulation.ImportBacpac(bacpac, out _);
        await using var listener = await simulation.ListenLocalAsync(0);
        Sweep("simulator", $"Server=localhost,{listener.Port};User ID=sa;Password=any;TrustServerCertificate=True;Encrypt=False", Path.GetFileNameWithoutExtension(bacpac));
        return 0;
    }
    case ["real", var database, ..]:
        Sweep("real", Environment.GetEnvironmentVariable("SLT_SERVER") ?? throw new InvalidOperationException("Set SLT_SERVER to the reference server's connection string."), database);
        return 0;
    case ["diff"]:
        Differ.Run(Sweeper.ReportPath("simulator.json"), Sweeper.ReportPath("real.json"), Sweeper.Reports);
        return 0;
    default:
        Console.Error.WriteLine("""
            usage: simulator <bacpac> [--workers <n>]
                   real <database> [--workers <n>]
                   diff
            """);
        return 2;
}

void Sweep(string side, string connectionString, string database)
{
    var at = Array.IndexOf(args, "--workers");
    var workers = at > 0 && at + 1 < args.Length ? int.Parse(args[at + 1]) : Math.Min(Environment.ProcessorCount, 8);
    var clock = Stopwatch.StartNew();
    var sweeper = new Sweeper(database);
    try
    {
        // Each worker walks with a server object, and so a connection, of its own.
        if (workers == 1)
            sweeper.Run(Connect());
        else
            sweeper.RunParallel(Connect, workers, overallCapMs: 600_000);
    }
    catch (Exception stopped)
    {
        Console.Error.WriteLine($"Stopped early, what was read is reported: {stopped.GetType().Name}: {stopped.Message}");
    }
    var path = Sweeper.ReportPath(side + ".json");
    // Named alike on both sides, so that its own rows join.
    Report.Write(path, [.. sweeper.Outcomes.Select(outcome => outcome with { ObjectName = outcome.ObjectName.Replace(database, "(database)") })]);
    Console.WriteLine($"{side}: {sweeper.Outcomes.Count} read in {clock.Elapsed.TotalSeconds:F0} s by {workers}, {path}");
    foreach (var kind in sweeper.Outcomes.GroupBy(static outcome => outcome.OutcomeKind).OrderBy(static kind => kind.Key, StringComparer.Ordinal))
        Console.WriteLine($"  {kind.Key,-14} {kind.Count()}");

    Server Connect()
    {
        var connection = new ServerConnection(new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = database }.ConnectionString));
        if (Environment.GetEnvironmentVariable("SMO_SWEEP_SQLLOG") == "1")
            connection.StatementExecuted += static (_, e) => Sweeper.LogSql(e.SqlStatement);
        return new Server(connection);
    }
}
