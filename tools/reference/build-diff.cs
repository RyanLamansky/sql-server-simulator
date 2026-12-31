#:project ../fuzz/shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=disable
// build-diff.cs [<catalog> ...] [--show <n>]: what a server knows of itself, read from a real one (SLT_SERVER) and from the simulator and compared row by row:
// configuration options, messages, languages, collations, time zones, the Extended Events, trace and audit catalogs, the columns of system views, the parameters of
// system procedures. A new build of SQL Server changes some of them, and those are the ones to bring over.
// build-diff.cs --zones <first year> <last year>: every time zone's offset at every hour of those years.
// build-diff.cs --write-events: writes src/SqlServerSimulator/ExtendedEvents/Metadata/*.tsv anew from the real server.
using System.Data.Common;
using System.Globalization;
using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
using var real = new SqlConnection(Reference.Database());
using var here = new Simulation().CreateDbConnection();
real.Open();
here.Open();

if (args.Contains("--write-events"))
{
    WriteEvents();
    return;
}
if (args.FirstOrDefault() == "--zones")
{
    if (args.Length != 3)
    {
        Console.Error.WriteLine("--zones <first year> <last year>");
        Environment.Exit(2);
    }
    CompareZones(int.Parse(args[1]), int.Parse(args[2]));
    return;
}

// Of a view or procedure only one side has, the columns say nothing: the simulator lacks some, which docs/catalog-views.md lists.
var catalogs = new Dictionary<string, string>
{
    ["configurations"] = "select configuration_id, name, minimum, maximum, description, is_dynamic, is_advanced from sys.configurations",
    ["messages"] = "select message_id, severity, is_event_logged, text from sys.messages where language_id = 1033",
    ["languages"] = "select langid, dateformat, datefirst, name, alias, months, shortmonths, days, lcid, msglangid from sys.syslanguages",
    ["collations"] = "select name, description from fn_helpcollations()",
    ["zones"] = "select name, current_utc_offset, is_currently_dst from sys.time_zone_info",
    ["types"] = "select name, system_type_id, user_type_id, max_length, precision, scale, collation_name, is_nullable from sys.types where is_user_defined = 0",
    ["xe-packages"] = "select name, description, capabilities_desc from sys.dm_xe_packages",
    ["xe-objects"] = "select p.name, o.object_type, o.name, o.type_name, o.capabilities_desc, o.description from sys.dm_xe_objects o join sys.dm_xe_packages p on p.guid = o.package_guid",
    ["xe-columns"] = "select object_name, column_id, name, type_name, column_type, column_value, description from sys.dm_xe_object_columns",
    ["xe-maps"] = "select name, map_key, map_value from sys.dm_xe_map_values",
    ["trace-events"] = "select e.trace_event_id, e.name, c.name from sys.trace_events e join sys.trace_categories c on c.category_id = e.category_id",
    ["trace-columns"] = "select b.trace_event_id, c.name, c.type_name, c.max_size, c.is_filterable, c.is_repeatable from sys.trace_event_bindings b join sys.trace_columns c on c.trace_column_id = b.trace_column_id",
    ["trace-subclasses"] = "select trace_event_id, trace_column_id, subclass_name, subclass_value from sys.trace_subclass_values",
    ["audit-actions"] = "select action_id, name, class_desc, covering_action_name, parent_class_desc, containing_group_name from sys.dm_audit_actions",
    ["audit-classes"] = "select class_type, class_type_desc, securable_class_desc from sys.dm_audit_class_type_map",
    ["stopwords"] = "select stopword, language_id from sys.fulltext_system_stopwords",
    ["spatial"] = "select spatial_reference_id, authority_name, authorized_spatial_reference_id, well_known_text, unit_of_measure, unit_conversion_factor from sys.spatial_reference_systems",
    ["counters"] = "select distinct rtrim(object_name), rtrim(counter_name), cntr_type from sys.dm_os_performance_counters",
    ["waits"] = "select wait_type from sys.dm_os_wait_stats",
    ["permissions"] = "select class_desc, permission_name, type, covering_permission_name, parent_class_desc, parent_covering_permission_name from sys.fn_builtin_permissions(default)",
    ["views"] = "select name from sys.all_objects where type = 'V' and schema_id = 4",
    ["procedures"] = "select name, type from sys.all_objects where type in ('P', 'X', 'PC') and schema_id = 4",
    ["view-columns"] = "select o.name, c.column_id, c.name, type_name(c.user_type_id), c.max_length, c.precision, c.scale, c.is_nullable from sys.all_columns c join sys.all_objects o on o.object_id = c.object_id where o.type = 'V' and o.schema_id = 4",
    ["parameters"] = "select o.name, c.parameter_id, c.name, type_name(c.user_type_id), c.max_length, c.is_output from sys.all_parameters c join sys.all_objects o on o.object_id = c.object_id where o.type = 'P' and o.schema_id = 4",
};
var at = Array.IndexOf(args, "--show");
var show = at < 0 ? 5 : at + 1 < args.Length && int.TryParse(args[at + 1], out var rows) ? rows : 20;
var asked = args.Where((a, i) => at < 0 || (i != at && i != at + 1)).ToArray();
if (asked.Except(catalogs.Keys).FirstOrDefault() is { } unknown)
{
    Console.Error.WriteLine($"No catalog {unknown}: {string.Join(' ', catalogs.Keys)}");
    Environment.Exit(2);
}
foreach (var (name, sql) in catalogs.Where(c => asked.Length == 0 || asked.Contains(c.Key)))
{
    try
    {
        var (theirs, ours) = (Rows(real, sql), Rows(here, sql));
        if (name is "view-columns" or "parameters")
        {
            var both = theirs.Select(Owner).Intersect(ours.Select(Owner)).ToHashSet();
            _ = (theirs.RemoveWhere(r => !both.Contains(Owner(r))), ours.RemoveWhere(r => !both.Contains(Owner(r))));
        }
        var (missing, extra) = (theirs.Except(ours).Order(StringComparer.Ordinal).ToArray(), ours.Except(theirs).Order(StringComparer.Ordinal).ToArray());
        Console.WriteLine($"{name}: real {theirs.Count}, here {ours.Count}, on real alone {missing.Length}, here alone {extra.Length}");
        foreach (var row in missing.Take(show))
            Console.WriteLine("   real " + Shown(row));
        foreach (var row in extra.Take(show))
            Console.WriteLine("   here " + Shown(row));
    }
    catch (DbException refused)
    {
        Console.WriteLine($"{name}: {(refused is SqlException ? "real" : "here")} {refused.Message}");
    }
}

static string Owner(string row) => row[..row.IndexOf('|')];

static string Shown(string row) => row.Length > 220 ? row[..220] + "…" : row;

static HashSet<string> Rows(DbConnection connection, string sql) => [.. List(connection, sql).Select(row => string.Join('|', row.Select(value => value.ReplaceLineEndings(" "))))];

static List<string[]> List(DbConnection connection, string sql)
{
    using var command = connection.CreateCommand();
    command.CommandText = sql;
    command.CommandTimeout = 600;
    using var reader = command.ExecuteReader();
    var rows = new List<string[]>();
    while (reader.Read())
        rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "NULL" : reader.GetValue(i) is byte[] bytes ? Convert.ToHexString(bytes) : Convert.ToString(reader.GetValue(i), CultureInfo.InvariantCulture))]);
    return rows;
}

// A scan of days misses the shifts that last hours, which some zones have had.
void CompareZones(int first, int last)
{
    var differ = new SortedSet<string>(StringComparer.Ordinal);
    for (var year = first; year <= last; year++)
    {
        var sql = $"""
            with t as (select dateadd(hour, value, convert(datetime2(0), '{year}-01-01')) t from generate_series(0, 8783))
            select z.name, checksum_agg(checksum(datepart(tz, t at time zone 'UTC' at time zone z.name), t)) from sys.time_zone_info z cross join t group by z.name
            """;
        var (theirs, ours) = (Rows(real, sql), Rows(here, sql));
        foreach (var row in theirs.Except(ours).Concat(ours.Except(theirs)))
            _ = differ.Add($"{Owner(row)} {year}");
    }
    Console.WriteLine($"{first} to {last}: {differ.Count} zones and years differ");
    foreach (var each in differ)
        Console.WriteLine("   " + each);
}

void WriteEvents()
{
    static string Of(string column) => $"isnull(replace(replace(replace(replace(convert(nvarchar(max), {column}), N'\\', N'\\\\'), nchar(9), N'\\t'), nchar(10), N'\\n'), nchar(13), N'\\r'), N'\\N')";
    static string Guid(string column) => $"isnull(lower(convert(nvarchar(40), {column})), N'')";
    var packages = List(real, $"select {Of("name")}, {Guid("guid")}, {Of("description")}, {Of("capabilities")}, {Of("capabilities_desc")}, convert(nvarchar(40), module_guid), convert(nvarchar(40), module_address, 1) from sys.dm_xe_packages");
    // Where a module lies is the run's own, so a package keeps the address it had.
    var kept = File.ReadLines(Metadata("Packages")).Select(line => line.Split('\t')).ToDictionary(row => row[1], row => row[6]);
    var package = new Dictionary<string, string> { [""] = "" };
    for (var i = 0; i < packages.Count; i++)
    {
        _ = package.TryAdd(packages[i][1], i.ToString());
        packages[i][6] = kept.GetValueOrDefault(packages[i][1], packages[i][6]);
    }
    var objects = List(real, $"select {Of("name")}, {Of("object_type")}, {Guid("package_guid")}, {Of("description")}, {Of("capabilities")}, {Of("capabilities_desc")}, {Of("type_name")}, {Guid("type_package_guid")}, {Of("type_size")} from sys.dm_xe_objects");
    var place = new Dictionary<(string Package, string Name), int>();
    for (var i = 0; i < objects.Count; i++)
    {
        _ = place.TryAdd((objects[i][2], objects[i][0]), i);
        (objects[i][2], objects[i][7]) = (package[objects[i][2]], package[objects[i][7]]);
    }
    var columns = List(real, $"select {Guid("object_package_guid")}, {Of("object_name")}, {Of("name")}, {Of("column_id")}, {Of("type_name")}, {Guid("type_package_guid")}, {Of("column_type")}, {Of("column_value")}, {Of("capabilities")}, {Of("capabilities_desc")}, {Of("description")} from sys.dm_xe_object_columns");
    foreach (var column in columns)
        column[5] = package[column[5]];
    var maps = List(real, $"select {Guid("object_package_guid")}, {Of("name")}, {Of("map_key")}, {Of("map_value")} from sys.dm_xe_map_values");
    Write("Packages", packages.Select(row => string.Join('\t', row)));
    Write("Objects", objects.Select(row => string.Join('\t', row)));
    Write("ObjectColumns", Grouped(columns));
    Write("MapValues", Grouped(maps));

    // Rows of one object follow a line that names it by its place among the objects.
    IEnumerable<string> Grouped(List<string[]> rows)
    {
        var last = -1;
        foreach (var row in rows)
        {
            if (place[(row[0], row[1])] is var at && at != last)
                yield return "@" + (last = at);
            yield return string.Join('\t', row[2..]);
        }
    }

    static void Write(string name, IEnumerable<string> lines)
    {
        File.WriteAllText(Metadata(name), string.Join('\n', lines) + "\n");
        Console.WriteLine(Metadata(name));
    }

    static string Metadata(string name, [CallerFilePath] string source = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(source), "../../src/SqlServerSimulator/ExtendedEvents/Metadata", name + ".tsv"));
}
