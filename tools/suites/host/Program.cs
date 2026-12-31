using System.Globalization;
using SqlServerSimulator;

// A simulator listening on a loopback port, for another project's test suite to
// run against: SuiteHost [port] [--login]. Any login is taken, or with --login
// only suite / suite, a member of sysadmin, for a driver that wants one to exist.
var port = args.Length > 0 && int.TryParse(args[0], CultureInfo.InvariantCulture, out var given) ? given : 14330;
var simulation = new Simulation { EnableClr = true };
if (args.Contains("--login"))
{
    using var connection = simulation.CreateDbConnection();
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = "create login suite with password = 'suite', check_policy = off; alter server role sysadmin add member suite";
    _ = command.ExecuteNonQuery();
}
await using var listener = await simulation.ListenLocalAsync(port);
Console.WriteLine($"Listening on 127.0.0.1,{listener.Port}.");
await Task.Delay(Timeout.Infinite);
