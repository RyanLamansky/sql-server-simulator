#:project shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
#:property WarningLevel=0
// access-paths.cs [all] [time]: the everyday query shapes of access-paths.sql, on real and here: the pages each reads, how long it takes and a digest of its rows.
// It shows those that read or take several times what real does, which is a scan where real seeks or a table read once per row of another; `all` shows every one,
// and `time` leaves STATISTICS IO off, which by itself has a statement give up an order it could read in.
using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
var (every, timeOnly) = (args.Contains("all"), args.Contains("time"));
var parts = File.ReadAllText(Path.ChangeExtension(Here(), ".sql")).Split("\ngo\n");
var server = new SqlConnectionStringBuilder(Reference.Database());
var database = server.InitialCatalog;
using (var admin = new SqlConnection(new SqlConnectionStringBuilder(server.ConnectionString) { InitialCatalog = "" }.ConnectionString))
{
    admin.Open();
    Run(admin, $"alter database {database} set single_user with rollback immediate; drop database {database}; create database {database}");
}
using var real = new SqlConnection(server.ConnectionString);
using var here = new Simulation().CreateDbConnection();
real.Open();
here.Open();
var said = new List<string>();
real.InfoMessage += (_, e) => said.Add(e.Message);
here.InfoMessage += (_, e) => said.Add(e.Message);
foreach (var statement in parts[0].Split("\n;;\n"))
{
    Run(real, statement);
    Run(here, statement);
}
if (!timeOnly)
{
    Run(real, "set statistics io on");
    Run(here, "set statistics io on");
}
var (asked, flagged) = (0, 0);
foreach (var line in parts[1].Split('\n'))
{
    var query = line.Trim();
    if (query.Length == 0 || query.StartsWith("--"))
        continue;
    asked++;
    // The second run of each, its plan compiled and its pages read.
    _ = (Measure(real, query), Measure(here, query));
    var (theirs, ours) = (Measure(real, query), Measure(here, query));
    var slow = ours.Reads > (5 * theirs.Reads) + 30 || ours.Milliseconds > (5 * theirs.Milliseconds) + 40;
    var differ = theirs.Rows != ours.Rows;
    if (!slow && !differ && !every)
        continue;
    flagged += slow || differ ? 1 : 0;
    Console.WriteLine($"{(slow ? "SLOW" : differ ? "ROWS" : "ok  ")} reads {theirs.Reads,6} / {ours.Reads,6}  ms {theirs.Milliseconds,4} / {ours.Milliseconds,4}  {query}");
    if (differ)
        Console.WriteLine($"       real {theirs.Rows} | here {ours.Rows}");
}
Console.WriteLine($"asked {asked}, flagged {flagged}");

static string Here([CallerFilePath] string source = "") => source;

static void Run(DbConnection connection, string sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    command.CommandTimeout = 120;
    _ = command.ExecuteNonQuery();
}

// What a query writes is rolled back.
(long Reads, long Milliseconds, string Rows) Measure(DbConnection connection, string sql)
{
    using var transaction = connection.BeginTransaction();
    said.Clear();
    var clock = Stopwatch.StartNew();
    var rows = "";
    try
    {
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        command.CommandTimeout = 60;
        using var reader = command.ExecuteReader();
        do
        {
            var (count, digest) = (0, 0L);
            while (reader.Read())
            {
                count++;
                for (var i = 0; i < reader.FieldCount; i++)
                    digest += reader.IsDBNull(i) ? 0 : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture).Sum(static character => (long)character);
            }
            if (reader.FieldCount > 0)
                rows += $"{count}:{digest} ";
        } while (reader.NextResult());
        rows += "/" + reader.RecordsAffected;
    }
    catch (DbException refused)
    {
        rows = "refused: " + refused.Message.Split('\n')[0];
    }
    var took = clock.ElapsedMilliseconds;
    transaction.Rollback();
    return (said.SelectMany(static message => Regex.Matches(message, @"logical reads (\d+)").Select(static match => long.Parse(match.Groups[1].Value))).Sum(), took, rows);
}
