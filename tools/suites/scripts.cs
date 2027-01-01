#:project ../fuzz/shared/FuzzShared.csproj
#:property PublishAot=false
#:property Nullable=enable
#:property WarningLevel=0
// scripts.cs <list file or folder> [--database zz_scripts] [--bacpac <file>] [--apart] [--replace <text>=<text>]… [--call] [--out <file>]
//
// Plays a project's own SQL scripts on the real server SLT_SERVER names and on
// the simulator, batch by batch, and compares what each answers, then what the
// catalog holds of the objects they made. With --call it goes on to call every
// procedure and function and read every view, with several sets of made-up
// arguments each, each call rolled back. README.md names projects worth it.
//
// A list file has a path a line, in the order to play them; a folder is played
// in the order of its paths, numbers in them by value. A Markdown page stands
// for its ```sql examples, each a batch or several, without the USE that opens
// them. The database is dropped and made again on the real server, so its name
// must begin with zz_. With --bacpac the real server's is a database made
// before, taken as it stands, and the simulator imports that file for its own.
// With --apart each file is played in a session of its own and a transaction
// rolled back at its end, where its batches leave one open.
//
// The scripts are a stranger's, and two things keep them in that database: both
// sides play them as its user dbo, impersonated with no way back, whom the
// server lets write nowhere else; and a batch whose words reach past it (USE, a
// name in another database, a login, a server setting, a file) is left out on
// both sides. Read them first all the same.
using System.Data;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using SqlServerSimulator;

if (args.Length == 0 || args[0].StartsWith("--", StringComparison.Ordinal))
    return Usage();
var database = "zz_scripts";
var output = "scripts.diff";
var calls = false;
var apart = false;
string? bacpac = null;
List<(string From, string To)> replacements = [];
for (var i = 1; i < args.Length; i++)
{
    switch (args[i])
    {
        case "--call": calls = true; break;
        case "--apart": apart = true; break;
        case "--bacpac" when i + 1 < args.Length: bacpac = args[++i]; break;
        case "--database" when i + 1 < args.Length: database = args[++i]; break;
        case "--out" when i + 1 < args.Length: output = args[++i]; break;
        case "--replace" when i + 1 < args.Length && args[i + 1].IndexOf('=') is > 0 and var at: replacements.Add((args[++i][..at], args[i][(at + 1)..])); break;
        default: return Usage();
    }
}
if (!database.StartsWith("zz_", StringComparison.Ordinal) || !Regex.IsMatch(database, @"^\w+$"))
{
    Console.Error.WriteLine("The database is dropped first, so its name has to begin with zz_.");
    return 2;
}
var files = Directory.Exists(args[0])
    ? [.. Directory.EnumerateFiles(args[0], "*.*", SearchOption.AllDirectories).Where(static path => Path.GetExtension(path) is ".sql" or ".md").OrderBy(static path => Regex.Replace(path, @"\d+", static number => number.Value.PadLeft(12, '0')), StringComparer.Ordinal)]
    : File.ReadAllLines(args[0]).Where(static line => line.Length != 0).ToArray();

var simulation = new Simulation();
if (bacpac is not null)
    simulation.ImportBacpac(bacpac, out _, new BacpacImportOptions { DatabaseName = database });
var listener = await simulation.ListenLocalAsync(0, CancellationToken.None);
var real = new Side(Environment.GetEnvironmentVariable("SLT_SERVER") ?? throw new InvalidOperationException("Set SLT_SERVER to the reference server's connection string."), database, makes: bacpac is null);
var here = new Side($"Server=127.0.0.1,{listener.Port};User ID=sa;Password=any;TrustServerCertificate=True;Encrypt=False", database, makes: bacpac is null);
using var found = new StreamWriter(output) { AutoFlush = true };

// What reaches past the database, by its own words: comments aside, and in
// strings too, since a string may be run.
var comments = new Regex(@"--[^\r\n]*|/\*.*?\*/", RegexOptions.Singleline);
var reachesOut = new Regex(
    @"\buse\s+(?!hint\b|plan\b)[\w\[""]"
    + @"|\b(shutdown|backup|restore|reconfigure|kill|xp_\w+|sp_configure|sp_add\w*(login|server|srvrolemember|message|job\w*|schedule|alert|operator)|sp_(drop|grant|revoke|deny)login|sp_dropserver|sp_dropmessage|sp_defaultdb|sp_dboption|sp_changedbowner|bulk\s+insert|openrowset|opendatasource|openquery)\b"
    + @"|\b(create|alter|drop)\s+(login|server|credential|endpoint|database|availability|resource|workload|event\s+session|cryptographic)\b"
    + $@"|(?<![\w.\]""])[\[""]?({string.Join('|', real.OtherDatabases().Select(Regex.Escape))})[\]""]?\s*\.",
    RegexOptions.IgnoreCase);

var played = new Tally();
var left = 0;
foreach (var file in files)
{
    var text = Path.GetExtension(file) == ".md" ? Examples(File.ReadAllText(file)) : File.ReadAllText(file);
    foreach (var (from, to) in replacements)
        text = text.Replace(from, to, StringComparison.OrdinalIgnoreCase);
    var (number, before) = (0, played.Differ);
    if (apart)
    {
        real.Reconnect();
        here.Reconnect();
        Compare(file, "begin tran", new Tally(), keepsTransaction: true);
    }
    foreach (var batch in Regex.Split(text, @"(?im)^[ \t]*go[ \t]*;?[ \t]*(?:--.*)?\r?$"))
    {
        if (string.IsNullOrWhiteSpace(batch))
            continue;
        number++;
        if (reachesOut.IsMatch(comments.Replace(batch, " ")))
            left++;
        else
            Compare($"{Path.GetFileName(file)} #{number}", batch.Trim(), played, keepsTransaction: true);
    }
    if (apart)
        Compare(file, "if @@trancount > 0 rollback", new Tally(), keepsTransaction: false);
    if (played.Differ > before)
        Console.WriteLine($"{Path.GetFileName(file)}: {number} batches, {played.Differ - before} differ");
}
played.Print("batches", $", {left} left out");

var (realRows, hereRows) = (real.Catalog(), here.Catalog());
var unlike = realRows.Except(hereRows).Select(static row => "real: " + row).Concat(hereRows.Except(realRows).Select(static row => "here: " + row)).ToList();
Console.WriteLine($"catalog: {realRows.Count} rows, {unlike.Count} on one side alone");
foreach (var row in unlike)
    found.WriteLine("=== catalog " + row);

if (calls)
{
    var called = new Tally();
    foreach (var module in real.Modules())
    {
        for (var set = 0; set < (module.Parameters.Count == 0 ? 1 : Module.Sets); set++)
            Compare($"{module.Name} {set}", module.Call(set), called, keepsTransaction: false);
    }
    called.Print("calls", "");
}
await listener.DisposeAsync();
return 0;

static string Examples(string page) => string.Join("\ngo\n", Regex.Matches(page, @"^([ \t]*)(?:>[ \t]*)?```(?:t?sql)[^\n]*\n(.*?)^\1(?:>[ \t]*)?```", RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase)
    .Select(static example => Regex.Replace(example.Groups[2].Value, @"^[ \t]*use[ \t]+\[?\w+\]?[ \t]*;?[ \t]*\r?$", "", RegexOptions.Multiline | RegexOptions.IgnoreCase)));

int Usage()
{
    Console.Error.WriteLine("usage: dotnet run -c Release tools/suites/scripts.cs -- <list file or folder> [--database zz_scripts] [--bacpac <file>] [--apart] [--replace <text>=<text>]… [--call] [--out <file>]");
    return 2;
}

void Compare(string name, string sql, Tally tally, bool keepsTransaction)
{
    var (realAnswer, realTime) = real.Run(sql, keepsTransaction);
    var (hereAnswer, hereTime) = here.Run(sql, keepsTransaction);
    tally.Count(name, realAnswer == hereAnswer, realTime, hereTime);
    if (realAnswer != hereAnswer)
        found.WriteLine($"=== {name}\n{(sql.Length > 900 ? sql[..900] + " …" : sql)}\n  real:\n      {realAnswer}\n  here:\n      {hereAnswer}");
}

/// <summary>How a run of batches came out, and which took far longer here than on the real server.</summary>
internal sealed class Tally
{
    public int Same, Differ;
    private double realTime, hereTime;
    private readonly List<(double Here, double Real, string Name)> slow = [];

    public void Count(string name, bool same, double real, double here)
    {
        _ = same ? this.Same++ : this.Differ++;
        this.realTime += real;
        this.hereTime += here;
        if (here > 100 && here > 4 * real)
            this.slow.Add((here, real, name));
    }

    public void Print(string what, string beside)
    {
        Console.WriteLine($"{this.Same + this.Differ} {what}{beside}, {this.Same} the same, {this.Differ} differ; real {this.realTime / 1000:F0} s, here {this.hereTime / 1000:F0} s");
        foreach (var (here, real, name) in this.slow.OrderByDescending(static entry => entry.Here).Take(10))
            Console.WriteLine($"  slow: {here:F0} ms, real {real:F0}, {name}");
    }
}

/// <summary>A procedure, function or view of the real server's, to be called with made-up arguments.</summary>
internal sealed class Module(string name, string type)
{
    /// <summary>Of arguments: all NULL, then small ones, zeros and empty text, lists, and others.</summary>
    public const int Sets = 5;

    public readonly string Name = name;
    public readonly List<(string Name, string Type, int Length, bool Output, List<(string Type, int Length)>? Columns)> Parameters = [];

    public string Call(int set)
    {
        if (type == "V")
            return $"select count(*) from {this.Name}; select top (20) * from {this.Name} order by 1";
        var (declared, filled, passed, outputs) = (new StringBuilder("begin tran; declare @r__ int"), new StringBuilder(), new List<string>(), new List<string>());
        foreach (var (index, parameter) in this.Parameters.Index())
        {
            var value = Argument(parameter.Type, set, index);
            if (parameter.Columns is { } columns)
            {
                value = $"@t__{index}";
                _ = declared.Append($", {value} {parameter.Type}");
                if (set != 0)
                    _ = filled.Append($"insert {value} values ({string.Join(", ", columns.Select((column, c) => Argument(column.Type, set, c)))}); ");
            }
            else if (parameter.Output)
            {
                value = $"@o__{index}";
                _ = declared.Append($", {value} {Declaration(parameter.Type, parameter.Length)}");
                outputs.Add(value);
                value += " output";
            }
            passed.Add(type == "P" ? $"{parameter.Name} = {value}" : value);
        }
        var arguments = string.Join(", ", passed);
        return declared.Append("; ").Append(filled).Append(type switch
        {
            "P" => $"exec @r__ = {this.Name} {arguments}; select @r__, @@trancount, @@error{string.Concat(outputs.Select(static value => ", " + value))}",
            "FN" => $"select {this.Name}({arguments})",
            _ => $"select * from {this.Name}({arguments})",
        }).Append("; if @@trancount > 0 rollback").ToString();
    }

    private static string Argument(string type, int set, int index) => set == 0 ? "null" : type switch
    {
        "int" or "bigint" or "smallint" or "tinyint" => set switch { 1 => "1", 2 => "0", 3 => $"{(index % 3) + 1}", _ => "7" },
        "bit" => $"{set % 2}",
        "decimal" or "numeric" or "float" or "real" or "money" or "smallmoney" => "1.5",
        "datetime" or "smalldatetime" or "date" or "datetime2" or "datetimeoffset" => set == 1 ? "'2024-01-02'" : "'2030-06-01T10:20:30'",
        "uniqueidentifier" => "'11111111-2222-3333-4444-555555555555'",
        "varbinary" or "binary" or "image" => "0x0102",
        "xml" => "'<a><b>1</b></a>'",
        "nvarchar" or "varchar" or "ntext" or "text" or "nchar" or "char" or "sysname" => set switch { 1 => "N'a'", 2 => "N''", 3 => new[] { "N'1,2,3'", "N'%'", "N'Host'", "N'en-US'" }[index % 4], _ => "N'Name'" },
        _ => "null",
    };

    private static string Declaration(string type, int length) => type switch
    {
        "nvarchar" or "nchar" => $"{type}({(length < 0 ? "max" : length / 2)})",
        "varchar" or "char" or "varbinary" or "binary" => $"{type}({(length < 0 ? "max" : length)})",
        "ntext" or "text" => "nvarchar(max)",
        "image" => "varbinary(max)",
        "decimal" or "numeric" => type + "(18, 4)",
        _ => type,
    };
}

/// <summary>One of the two servers, its database made anew.</summary>
internal sealed class Side
{
    private readonly string database;
    private readonly List<string> said = [];
    private SqlConnection connection;

    public Side(string server, string name, bool makes)
    {
        this.database = new SqlConnectionStringBuilder(server) { InitialCatalog = name, Pooling = false }.ConnectionString;
        if (makes)
        {
            using var master = new SqlConnection(server);
            master.Open();
            using var command = master.CreateCommand();
            command.CommandTimeout = 120;
            command.CommandText = $"if db_id('{name}') is not null begin alter database {name} set single_user with rollback immediate; drop database {name} end; create database {name}";
            _ = command.ExecuteNonQuery();
        }
        this.connection = this.Open();
    }

    /// <summary>Begins a session of its own for what comes next.</summary>
    public void Reconnect()
    {
        this.connection.Dispose();
        this.connection = this.Open();
    }

    private SqlConnection Open()
    {
        var opened = new SqlConnection(this.database) { FireInfoMessageEventOnUserErrors = true };
        opened.InfoMessage += (_, e) =>
        {
            foreach (SqlError error in e.Errors)
                this.Say(error);
        };
        opened.Open();
        using var confine = opened.CreateCommand();
        confine.CommandText = "execute as user = 'dbo' with no revert";
        _ = confine.ExecuteNonQuery();
        return opened;
    }

    /// <summary>The server's databases but this one and <c>tempdb</c>.</summary>
    public List<string> OtherDatabases()
    {
        using var server = new SqlConnection(this.database);
        server.Open();
        using var command = server.CreateCommand();
        command.CommandText = "select name from sys.databases where name not in (db_name(), 'tempdb')";
        using var reader = command.ExecuteReader();
        List<string> names = [];
        while (reader.Read())
            names.Add(reader.GetString(0));
        return names;
    }

    // A missing object named in two parts is on line 12 of a module's
    // definition or on line 13, for the same statement: the server's own chance.
    private void Say(SqlError error) =>
        this.said.Add($"{error.Number}/{error.Class}/{error.State} L{(error is { Number: 208 or 13544, LineNumber: 13 } ? 12 : error.LineNumber)} {error.Procedure} {Settled(error.Message)}");

    /// <summary>
    /// What <paramref name="sql"/> answers, its rows, messages and errors in
    /// order, with a transaction it left open, rolled back unless
    /// <paramref name="keepsTransaction"/>, and how long it took.
    /// </summary>
    public (string Answer, double Milliseconds) Run(string sql, bool keepsTransaction)
    {
        this.said.Clear();
        var clock = Stopwatch.StartNew();
        var open = 0;
        try
        {
            if (this.connection.State != ConnectionState.Open)
            {
                this.connection.Dispose();
                this.connection = this.Open();
            }
            using var command = this.connection.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 60;
            using var reader = command.ExecuteReader();
            do
            {
                var rows = 0;
                while (reader.Read())
                {
                    if (++rows <= 30)
                        this.said.Add($"({string.Join(",", Enumerable.Range(0, reader.FieldCount).Select(i => Shown(reader, i)))})");
                }
                if (rows > 30)
                    this.said.Add($"{rows} rows");
            } while (reader.NextResult());
        }
        catch (SqlException failed)
        {
            foreach (SqlError error in failed.Errors)
                this.Say(error);
        }
        catch (Exception failed) when (failed is InvalidOperationException or IOException)
        {
            this.said.Add($"{failed.GetType().Name} {failed.Message}");
        }
        var taken = clock.Elapsed.TotalMilliseconds;
        if (this.connection.State == ConnectionState.Open)
        {
            using var left = this.connection.CreateCommand();
            left.CommandText = "select @@trancount";
            // A session showing plans answers with one.
            open = left.ExecuteScalar() is int depth ? depth : 0;
            if (open > 0 && !keepsTransaction)
            {
                left.CommandText = "rollback";
                _ = left.ExecuteNonQuery();
            }
        }
        if (open > 0)
            this.said.Add($"a transaction left open, {open} deep");
        return (string.Join("\n      ", this.said), taken);
    }

    private static string Shown(SqlDataReader reader, int column)
    {
        try
        {
            return reader.GetValue(column) switch
            {
                int when reader.GetName(column).EndsWith("object_id", StringComparison.OrdinalIgnoreCase) => "<id>",
                DateTime => "<time>",
                Guid => "<guid>",
                byte[] bytes => Convert.ToHexString(bytes)[..Math.Min(20, bytes.Length * 2)],
                string text => Settled(text),
                var value => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? "",
            };
        }
        catch (Exception failed) when (failed is OverflowException or InvalidCastException or FileNotFoundException)
        {
            return failed.GetType().Name;
        }
    }

    // Without what each server makes up: generated names, ids and hashes.
    private static string Settled(string text)
    {
        text = Regex.Replace(text, @"__[0-9A-F]{8}|_id_[0-9A-F]{32}|\b[0-9A-F]{16}\b|\b\d{7,10}\b", "#").ReplaceLineEndings(" ");
        return text.Length <= 160 ? text : text[..160];
    }

    /// <summary>A row for each column, object, index, foreign key, module and default.</summary>
    public HashSet<string> Catalog()
    {
        const string query = """
            select 'column' collate database_default, concat(object_schema_name(c.object_id), '.', object_name(c.object_id)) collate database_default, c.name collate database_default,
                type_name(c.user_type_id) collate database_default, c.max_length, c.is_nullable, c.is_identity, c.column_id
            from sys.columns c join sys.objects o on o.object_id = c.object_id where o.is_ms_shipped = 0
            union all select 'object', schema_name(schema_id), name, type collate database_default, null, null, null, null from sys.objects where is_ms_shipped = 0 and name not like '%[_][_]%'
            union all select 'index', object_name(i.object_id), i.name, i.type_desc collate database_default, i.is_unique, i.is_primary_key, null, (select count(*) from sys.index_columns x where x.object_id = i.object_id and x.index_id = i.index_id)
            from sys.indexes i join sys.objects o on o.object_id = i.object_id where o.is_ms_shipped = 0 and i.name not like '%[_][_]%'
            union all select 'foreign key', object_name(parent_object_id), iif(is_system_named = 1, '', name), object_name(referenced_object_id), delete_referential_action, update_referential_action, is_disabled, is_not_trusted from sys.foreign_keys
            union all select 'module', object_name(object_id), convert(varchar(40), hashbytes('sha1', definition), 2), null, uses_ansi_nulls, uses_quoted_identifier, null, null from sys.sql_modules
            union all select 'default', object_name(parent_object_id), col_name(parent_object_id, parent_column_id), definition, null, null, null, null from sys.default_constraints
            """;
        using var command = this.Query(query);
        using var reader = command.ExecuteReader();
        HashSet<string> rows = [];
        while (reader.Read())
            _ = rows.Add(string.Join("|", Enumerable.Range(0, reader.FieldCount).Select(reader.GetValue)));
        return rows;
    }

    /// <summary>The database's procedures, functions and views with their parameters.</summary>
    public List<Module> Modules()
    {
        Dictionary<string, List<(string, int)>> tableTypes = [];
        using (var command = this.Query("""
            select concat(quotename(schema_name(t.schema_id)), '.', quotename(t.name)), type_name(c.system_type_id), c.max_length
            from sys.table_types t join sys.columns c on c.object_id = t.type_table_object_id where c.is_identity = 0 and c.is_computed = 0 order by 1, c.column_id
            """))
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (!tableTypes.TryGetValue(reader.GetString(0), out var columns))
                    tableTypes[reader.GetString(0)] = columns = [];
                columns.Add((reader.GetString(1), reader.GetInt16(2)));
            }
        }

        List<Module> modules = [];
        using (var command = this.Query("""
            select concat(quotename(schema_name(o.schema_id)), '.', quotename(o.name)), rtrim(o.type), p.name,
                isnull((select concat(quotename(schema_name(t.schema_id)), '.', quotename(t.name)) from sys.table_types t where t.user_type_id = p.user_type_id), type_name(p.system_type_id)), p.max_length, p.is_output
            from sys.objects o left join sys.parameters p on p.object_id = o.object_id and p.parameter_id > 0
            where o.type in ('P', 'FN', 'IF', 'TF', 'V') and o.is_ms_shipped = 0 order by 1, p.parameter_id
            """))
        {
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                if (modules.Count == 0 || modules[^1].Name != reader.GetString(0))
                    modules.Add(new Module(reader.GetString(0), reader.GetString(1)));
                if (!reader.IsDBNull(2))
                    modules[^1].Parameters.Add((reader.GetString(2), reader.IsDBNull(3) ? "" : reader.GetString(3), reader.GetInt16(4), reader.GetBoolean(5), reader.IsDBNull(3) ? null : tableTypes.GetValueOrDefault(reader.GetString(3))));
            }
        }
        return modules;
    }

    private SqlCommand Query(string sql)
    {
        if (this.connection.State != ConnectionState.Open)
            this.connection = this.Open();
        var command = this.connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 120;
        return command;
    }
}
