using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

namespace BacpacRunner;

/// <summary>
/// Imports a bacpac and says what of it was left out, and then, given the
/// database it was exported from, whether each column of each table and view
/// holds there what it holds here.
/// </summary>
internal static class Program
{
    private const string Usage = "usage: bacpac <file.bacpac> [<database on SLT_SERVER>] [--only <text in a table's or view's name>]";

    private static int Main(string[] args)
    {
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var only = Array.IndexOf(args, "--only") is > 0 and var at && at + 1 < args.Length ? args[at + 1] : null;
        var given = only is null ? args : [.. args.Where((_, i) => i != Array.IndexOf(args, "--only") && i != Array.IndexOf(args, "--only") + 1)];
        if (given is not ([_] or [_, _]) || !File.Exists(given[0]))
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }

        // Found out ahead of the import.
        using var theirs = given.Length == 2 ? Connect(given[1]) : null;
        if (given.Length == 2 && theirs is null)
            return 2;

        var simulation = new Simulation();
        var clock = Stopwatch.StartNew();
        simulation.ImportBacpac(given[0], out var result, new BacpacImportOptions { DatabaseName = "imported" });
        Console.WriteLine($"imported in {clock.Elapsed.TotalSeconds:F1} s, {result.Skipped.Count} skipped, {result.Warnings.Count} warnings");
        foreach (var kind in result.Skipped.GroupBy(static skipped => $"{skipped.ElementType}: {skipped.Reason}").OrderByDescending(static kind => kind.Count()))
            Console.WriteLine($"  skipped {kind.Count(),5}  {kind.Key}, {string.Join(", ", kind.Take(5).Select(static one => one.ElementName))}{(kind.Count() > 5 ? "…" : "")}");
        foreach (var kind in result.Warnings.GroupBy(static warning => warning[..Math.Min(warning.Length, 160)]).OrderByDescending(static kind => kind.Count()))
            Console.WriteLine($"  warning {kind.Count(),5}  {kind.Key}");
        if (theirs is null)
            return result.Skipped.Count == 0 ? 0 : 1;

        using var ours = simulation.CreateDbConnection();
        ours.ConnectionString = "Database=imported";
        ours.Open();
        var (compared, differing) = Compare(ours, theirs, only);
        if (compared == 0)
            Console.Error.WriteLine("Nothing was compared.");
        return compared == 0 ? 2 : differing == 0 && result.Skipped.Count == 0 ? 0 : 1;
    }

    private static SqlConnection? Connect(string database)
    {
        if (Environment.GetEnvironmentVariable("SLT_SERVER") is not { Length: > 0 } server)
        {
            Console.Error.WriteLine("Set SLT_SERVER to the connection string of the server that has the database.");
            return null;
        }
        var connection = new SqlConnection(new SqlConnectionStringBuilder(server) { InitialCatalog = database }.ConnectionString);
        try
        {
            connection.Open();
            return connection;
        }
        catch (SqlException refused)
        {
            connection.Dispose();
            Console.Error.WriteLine($"Can't open {database}: {refused.Message}");
            return null;
        }
    }

    private static (int Compared, int Differing) Compare(DbConnection ours, DbConnection theirs, string? only)
    {
        const string List = """
            select concat(quotename(schema_name(o.schema_id)), '.', quotename(o.name)), o.type, quotename(c.name), type_name(c.system_type_id)
            from sys.objects o join sys.columns c on c.object_id = o.object_id
            where o.type in ('U', 'V') and o.is_ms_shipped = 0 and c.is_hidden = 0
            order by 1, c.column_id
            """;
        var here = Read(ours, List);
        var there = Read(theirs, List);
        var known = here.Select(static row => (row[0], row[2])).ToHashSet();
        var differing = 0;
        foreach (var missing in there.Where(row => !known.Contains((row[0], row[2]))).GroupBy(static row => row[0]))
        {
            Console.WriteLine($"{missing.Key} lacks {string.Join(", ", missing.Select(static row => row[2]))} here");
            differing++;
        }
        var compared = 0;
        foreach (var source in there.Where(row => known.Contains((row[0], row[2])) && (only is null || ((string)row[0]).Replace("[", "").Replace("]", "").Contains(only, StringComparison.OrdinalIgnoreCase))).GroupBy(static row => (string)row[0]))
        {
            var columns = source.Select(static row => ((string)row[2], $"{row[3]}")).ToList();
            var query = Digest(source.Key, columns);
            var clock = Stopwatch.StartNew();
            var (a, elapsed) = (Answer(ours, query), clock.Elapsed);
            var b = Answer(theirs, query);
            compared++;
            if (a.SequenceEqual(b))
                continue;
            differing++;
            Console.WriteLine($"{source.Key} differs ({elapsed.TotalSeconds:F1} s)");
            if (a.Length == b.Length)
            {
                for (var i = 0; i < a.Length; i++)
                {
                    if (!Equals(a[i], b[i]))
                        Console.WriteLine($"    {(i == 0 ? "rows" : columns[(i - 1) / 2].Item1 + (i % 2 == 1 ? " not null" : " values"))}: {a[i]} here, {b[i]} there");
                }
            }
            else
            {
                Console.WriteLine($"    here  {string.Join(' ', a)[..Math.Min(200, string.Join(' ', a).Length)]}\n    there {string.Join(' ', b)[..Math.Min(200, string.Join(' ', b).Length)]}");
            }
        }
        Console.WriteLine($"{compared} tables and views compared, {differing} differ");
        return (compared, differing);
    }

    /// <summary>One row for the whole of a table or view: its rows, and for each column how many aren't NULL and the sum of a hash of each value.</summary>
    private static string Digest(string source, List<(string Name, string Type)> columns) =>
        $"select count_big(*){string.Concat(columns.Select(static column => $", count({column.Name}), sum(convert(bigint, substring(hashbytes('md5', {AsBytes(column.Name, column.Type)}), 1, 4)))"))} from {source}";

    // As bytes that say the same on both: a float's shortest text that reads
    // back as it, and what has no conversion to bytes by its text.
    private static string AsBytes(string name, string type) => type switch
    {
        "float" or "real" => $"convert(varbinary(max), convert(varchar(60), {name}, 3))",
        "xml" or "json" or "sql_variant" or "hierarchyid" or "ntext" => $"convert(varbinary(max), convert(nvarchar(max), {name}))",
        "text" => $"convert(varbinary(max), convert(varchar(max), {name}))",
        "geography" or "geometry" => $"convert(varbinary(max), {name}.STAsBinary())",
        _ => $"convert(varbinary(max), {name})",
    };

    private static object[] Answer(DbConnection connection, string query)
    {
        try
        {
            return Read(connection, query)[0];
        }
        catch (DbException error)
        {
            return [error.Message];
        }
    }

    private static List<object[]> Read(DbConnection connection, string query)
    {
        using var command = connection.CreateCommand();
        command.CommandText = query;
        command.CommandTimeout = 600;
        using var reader = command.ExecuteReader();
        var rows = new List<object[]>();
        while (reader.Read())
        {
            var row = new object[reader.FieldCount];
            _ = reader.GetValues(row);
            rows.Add(row);
        }
        return rows;
    }
}
