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
        return Sweep("simulator", $"Server=localhost,{listener.Port};User ID=sa;Password=any;TrustServerCertificate=True;Encrypt=False", Path.GetFileNameWithoutExtension(bacpac));
    }
    case ["real", var database, ..]:
        return Environment.GetEnvironmentVariable("SLT_SERVER") is { } server ? Sweep("real", server, database) : Fail("Set SLT_SERVER to the reference server's connection string.");
    case ["diff"]:
        if (Array.Find(["simulator.json", "real.json"], static report => !File.Exists(Sweeper.ReportPath(report))) is { } missing)
            return Fail($"No {missing}: sweep that side first.");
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

static int Fail(string why)
{
    Console.Error.WriteLine(why);
    return 2;
}

int Sweep(string side, string connectionString, string database)
{
    var at = Array.IndexOf(args, "--workers");
    var workers = Math.Min(Environment.ProcessorCount, 8);
    if (at > 0 && (at + 1 == args.Length || !int.TryParse(args[at + 1], out workers) || workers < 1))
        return Fail("--workers <n>, from 1 on.");
    try
    {
        using var connection = new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = database }.ConnectionString);
        connection.Open();
    }
    catch (SqlException refused)
    {
        return Fail($"Can't open {database}: {refused.Message}");
    }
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
        Sweeper.LeftOut($"stopped early: {stopped.GetType().Name}: {stopped.Message}");
    }
    // One that left something out isn't the side's report, for diff not to take
    // what is missing for a difference.
    var path = Sweeper.ReportPath(side + (Sweeper.Omissions == 0 ? ".json" : ".partial.json"));
    // Nor is an earlier sweep's.
    File.Delete(Sweeper.ReportPath(side + ".json"));
    // Named alike on both sides, so that its own rows join.
    Report.Write(path, [.. sweeper.Outcomes.Select(outcome => outcome with { ObjectName = outcome.ObjectName.Replace(database, "(database)") })]);
    Console.WriteLine($"{side}: {sweeper.Outcomes.Count} read in {clock.Elapsed.TotalSeconds:F0} s by {workers}, {path}");
    foreach (var kind in sweeper.Outcomes.GroupBy(static outcome => outcome.OutcomeKind).OrderBy(static kind => kind.Key, StringComparer.Ordinal))
        Console.WriteLine($"  {kind.Key,-14} {kind.Count()}");
    if (Sweeper.Omissions != 0)
        Console.Error.WriteLine($"{Sweeper.Omissions} parts were left out, named above.");
    return Sweeper.Omissions == 0 ? 0 : 1;

    Server Connect()
    {
        var connection = new ServerConnection(new SqlConnection(new SqlConnectionStringBuilder(connectionString) { InitialCatalog = database }.ConnectionString));
        if (Environment.GetEnvironmentVariable("SMO_SWEEP_SQLLOG") == "1")
            connection.StatementExecuted += static (_, e) => Sweeper.LogSql(e.SqlStatement);
        return new Server(connection);
    }
}
