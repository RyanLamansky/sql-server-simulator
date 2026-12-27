using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;

namespace ConcurrencyRunner;

/// <summary>
/// Plays one scenario's steps against one server and records what each did,
/// in terms that don't depend on the server: sessions by letter, and no
/// session ids, database name or generated constraint names.
/// </summary>
internal sealed partial class ScenarioRun(string connectionString, string database) : IAsyncDisposable
{
    // How long a statement that neither finishes nor waits on a lock is given
    // before it is reported as still running, and how long a cycle of waits is
    // given to be broken: real's deadlock monitor looks every five seconds.
    // Real takes most of a second to generate a certificate's key pair.
    private static readonly TimeSpan Unfinished = TimeSpan.FromMilliseconds(700);
    private static readonly TimeSpan KeyGenerated = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan DeadlockBroken = TimeSpan.FromSeconds(12);

    // How long a step is given before the scenario is given up as hung.
    private static readonly TimeSpan Hung = TimeSpan.FromSeconds(25);

    private const string DropEverything = """
        declare @sql nvarchar(max) = '';
        select @sql += concat('alter table ', quotename(object_schema_name(parent_object_id)), '.', quotename(object_name(parent_object_id)), ' drop constraint ', quotename(name), ';') from sys.foreign_keys;
        select @sql += concat('drop ', case type when 'V' then 'view ' when 'P' then 'procedure ' when 'SN' then 'synonym ' when 'SO' then 'sequence ' else 'function ' end, quotename(schema_name(schema_id)), '.', quotename(name), ';') from sys.objects where type in ('V', 'P', 'FN', 'IF', 'TF', 'FS', 'SN', 'SO');
        select @sql += isnull((select string_agg(concat('drop table ', quotename(schema_name(schema_id)), '.', quotename(name)), ';') within group (order by is_edge desc) from sys.tables), '');
        select @sql += concat(';drop type ', quotename(schema_name(schema_id)), '.', quotename(name)) from sys.types where is_user_defined = 1;
        select @sql += concat(';drop symmetric key ', quotename(name)) from sys.symmetric_keys where name not like '#%';
        select @sql += concat(';drop assembly ', quotename(name)) from sys.assemblies where is_user_defined = 1;
        select @sql += concat(';drop certificate ', quotename(name)) from sys.certificates where name not like '#%';
        select @sql += concat(';drop asymmetric key ', quotename(name)) from sys.asymmetric_keys;
        select @sql += concat(';drop database scoped credential ', quotename(name)) from sys.database_scoped_credentials;
        if exists (select 1 from sys.symmetric_keys where symmetric_key_id = 101) set @sql += ';drop master key';
        select @sql += concat(';drop schema ', quotename(name)) from sys.schemas where schema_id between 5 and 16383;
        select @sql += concat(';alter role ', quotename(user_name(role_principal_id)), ' drop member ', quotename(user_name(member_principal_id))) from sys.database_role_members where member_principal_id > 1;
        select @sql += concat(';drop ', iif(type = 'R', 'role ', 'user '), quotename(name)) from sys.database_principals where principal_id between 5 and 16383 order by type;
        exec (@sql);
        """;

    private readonly SortedDictionary<char, Session> sessions = [];
    private readonly List<string> transcript = [];
    private SqlConnection observer = null!;
    private TimeSpan unfinished;

    private sealed class Session(SqlConnection connection, int id)
    {
        public readonly SqlConnection Connection = connection;
        public readonly int Id = id;
        public Task<string>? Running;
        public (SqlCommand Command, SqlDataReader Reader)? Open;
    }

    /// <summary>The transcript of <paramref name="scenario"/>'s steps, one entry per line.</summary>
    public async Task<List<string>> Play(Scenario scenario)
    {
        this.unfinished = scenario.Steps.Any(static step => step.Contains("create certificate", StringComparison.Ordinal) || step.Contains("create asymmetric key", StringComparison.Ordinal)) ? KeyGenerated : Unfinished;
        this.observer = new SqlConnection(connectionString);
        await this.observer.OpenAsync();
        await Must($"if db_id('{database}') is null create database {database}");
        await Must($"use {database}");
        await Must(DropEverything);
        // What an earlier scenario had its sessions read would be read here too.
        await Must("if (select is_read_committed_snapshot_on from sys.databases where database_id = db_id()) = 1 alter database current set read_committed_snapshot off");
        foreach (var step in scenario.Steps)
        {
            try
            {
                await this.Take(step).WaitAsync(Hung);
            }
            catch (TimeoutException)
            {
                this.transcript.Add($"HUNG at: {step}");
                return this.transcript;
            }
        }
        foreach (var (letter, session) in this.sessions)
        {
            if (session.Running is not null)
                this.transcript.Add($"{letter} is left waiting");
        }
        return this.transcript;

        async Task Must(string sql)
        {
            if (await Execute(this.observer, sql) is var outcome && outcome.StartsWith("Msg ", StringComparison.Ordinal))
                throw new InvalidOperationException($"{database}: {outcome}");
        }
    }

    private async Task Take(string step)
    {
        if (step is "locks" or "waits")
        {
            this.transcript.Add(step);
            this.transcript.AddRange(await (step == "locks" ? this.Locks() : this.Waits()));
            return;
        }
        if (StepPattern.Match(step) is not { Success: true } match)
            throw new FormatException($"Not a step: {step}");
        var (who, rows, verb, sql) = (match.Groups[1].Value[0], match.Groups[2].Value, match.Groups[3].Value[0], match.Groups[4].Value);
        var text = SessionIdPattern.Replace(sql, id => this.sessions[id.Groups[1].Value[0]].Id.ToString());
        switch (who)
        {
            // Setup says nothing unless it fails.
            case 'S':
                if (await Execute(this.observer, text) is var set && set.StartsWith("Msg ", StringComparison.Ordinal))
                    this.transcript.Add($"setup: {set}");
                return;
            case 'O':
                this.transcript.Add($"O: {sql}");
                this.transcript.Add($"  {await Execute(this.observer, text)}");
                return;
        }

        if (!this.sessions.TryGetValue(who, out var session))
            this.sessions[who] = session = await this.Connect();
        // A step for a session still busy waits for it, as a client would, and
        // for whatever its finishing lets go on.
        if (session.Running is { } busy)
        {
            _ = await Task.WhenAny(busy, Task.Delay(DeadlockBroken));
            await this.Settle();
        }
        this.Report();
        this.transcript.Add(step);
        switch (verb)
        {
            case '?':
                break;
            case '!':
                session.Open!.Value.Command.Cancel();
                await Quietly(session.Open.Value.Reader.DisposeAsync().AsTask());
                session.Open = null;
                break;
            case '+':
                session.Running = Guard(async () =>
                {
                    var read = await Drain(session.Open!.Value.Reader);
                    await session.Open.Value.Reader.DisposeAsync();
                    session.Open = null;
                    return $"read on: {read}";
                });
                break;
            default:
                session.Running = rows.Length == 0 ? Execute(session.Connection, text) : Guard(() => ReadSome(session, text, int.Parse(rows)));
                break;
        }
        await this.Settle();
        this.Report();
        if (session.Running is not null)
            this.transcript.Add($"  {who} waits");
    }

    private async Task<Session> Connect()
    {
        var connection = new SqlConnection($"{connectionString};Database={database}");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "select @@spid";
        return new Session(connection, Convert.ToInt32(await command.ExecuteScalarAsync()));
    }

    // Notes every statement that has finished.
    private void Report()
    {
        foreach (var (letter, session) in this.sessions)
        {
            if (session.Running is not { IsCompleted: true } done)
                continue;
            session.Running = null;
            this.transcript.Add($"  {letter}: {done.Result}");
        }
    }

    // Returns once every running statement has finished or waits on a lock —
    // read off the server's own list, twice running — or has been given its
    // time. A cycle of waits is one the server is about to break.
    private async Task Settle()
    {
        var started = DateTime.UtcNow;
        var steady = 0;
        var before = "";
        while (true)
        {
            var running = this.sessions.Values.Where(session => session.Running is { IsCompleted: false }).ToList();
            if (running.Count == 0)
                return;
            var blockers = await this.Blockers(running);
            var elapsed = DateTime.UtcNow - started;
            var now = string.Join(',', running.Select(session => $"{session.Id}<{blockers.GetValueOrDefault(session.Id)}"));
            steady = now == before ? steady + 1 : 0;
            before = now;
            if (running.TrueForAll(session => blockers.ContainsKey(session.Id)) && steady >= 2 && !(Cycles(blockers) && elapsed < DeadlockBroken))
                return;
            if (elapsed >= this.unfinished && !Cycles(blockers))
                return;
            await Task.WhenAny([Task.Delay(10), .. running.Select(session => session.Running!)]);
        }
    }

    private async Task<Dictionary<int, int>> Blockers(List<Session> running)
    {
        var blockers = new Dictionary<int, int>();
        await using var command = this.observer.CreateCommand();
        command.CommandText = $"select session_id, blocking_session_id from sys.dm_os_waiting_tasks where wait_type like 'LCK%' and session_id in ({string.Join(',', running.Select(session => session.Id))})";
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            blockers[Convert.ToInt32(reader.GetValue(0))] = reader.IsDBNull(1) ? 0 : Convert.ToInt32(reader.GetValue(1));
        return blockers;
    }

    private static bool Cycles(Dictionary<int, int> blockers) => blockers.Keys.Any(start =>
    {
        var at = start;
        for (var hops = 0; hops <= blockers.Count && blockers.TryGetValue(at, out var next); hops++)
        {
            if (next == start)
                return true;
            at = next;
        }
        return false;
    });

    // The locks the scenario's sessions hold or wait for, counted by object and index.
    private async Task<IEnumerable<string>> Locks()
    {
        var rows = await this.Observe($"""
            select l.request_session_id, l.resource_type, l.request_mode, l.request_status, n.name, count(*)
            from sys.dm_tran_locks l
            left join sys.partitions p on p.hobt_id = l.resource_associated_entity_id and l.resource_type in ('KEY', 'RID', 'PAGE')
            cross apply (select case
                when l.resource_type = 'OBJECT' then object_name(l.resource_associated_entity_id)
                when p.object_id is not null then concat(object_name(p.object_id), '.', p.index_id) end) n (name)
            where l.request_session_id in ({this.Ids()}) and l.resource_database_id = db_id() and l.resource_type in ('OBJECT', 'PAGE', 'KEY', 'RID') and n.name is not null
            group by l.request_session_id, l.resource_type, l.request_mode, l.request_status, n.name
            """);
        // An object lock counts once per lock partition on a server with many
        // processors, so only the others are counted.
        return rows.ConvertAll(row => $"  {this.Letter(row[0])} {row[1]} {row[2]} {row[3]} {row[4]}{(row[1] == "OBJECT" ? "" : $" x{row[5]}")}").Distinct().Order(StringComparer.Ordinal).DefaultIfEmpty("  none");
    }

    private async Task<IEnumerable<string>> Waits() =>
        (await this.Observe($"select session_id, wait_type, blocking_session_id from sys.dm_os_waiting_tasks where wait_type like 'LCK%' and session_id in ({this.Ids()})"))
            .ConvertAll(row => $"  {this.Letter(row[0])} {row[1]} behind {this.Letter(row[2])}").Distinct().Order(StringComparer.Ordinal).DefaultIfEmpty("  none");

    private string Ids() => string.Join(',', this.sessions.Values.Select(session => session.Id));

    private string Letter(string id) => this.sessions.FirstOrDefault(session => session.Value.Id.ToString() == id).Key is var letter and not '\0' ? letter.ToString() : "?";

    private async Task<List<string[]>> Observe(string sql)
    {
        var rows = new List<string[]>();
        await using var command = this.observer.CreateCommand();
        command.CommandText = sql;
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
            rows.Add([.. Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "" : reader.GetValue(i).ToString()!.Trim())]);
        return rows;
    }

    private static Task<string> Execute(SqlConnection connection, string sql) => Guard(async () =>
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        await using var reader = await command.ExecuteReaderAsync();
        return await Drain(reader);
    });

    private static async Task<string> ReadSome(Session session, string sql, int rows)
    {
        var command = session.Connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = 60;
        var reader = await command.ExecuteReaderAsync();
        var read = new List<string>();
        while (read.Count < rows && await reader.ReadAsync())
            read.Add(Cell(reader, 0));
        session.Open = (command, reader);
        return $"reading: {string.Join(' ', read)}";
    }

    private static async Task<string> Drain(SqlDataReader reader)
    {
        const int Shown = 12;
        var said = new StringBuilder();
        do
        {
            if (reader.FieldCount == 0)
                continue;
            var (count, rows) = (0, new List<string>());
            while (await reader.ReadAsync())
            {
                if (count++ < Shown)
                    rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => Cell(reader, i))));
            }
            _ = said.Append($"{count} rows [{string.Join(' ', rows)}{(count > Shown ? " …" : "")}] ");
        }
        while (await reader.NextResultAsync());
        if (reader.RecordsAffected >= 0)
            _ = said.Append($"{reader.RecordsAffected} affected");
        return said.Length == 0 ? "done" : said.ToString().TrimEnd();
    }

    private static string Cell(SqlDataReader reader, int column) =>
        reader.IsDBNull(column) ? "NULL" : reader.GetValue(column).ToString()!.Trim() is { Length: > 24 } wide ? wide[..24] + "…" : reader.GetValue(column).ToString()!.Trim();

    private static async Task<string> Guard(Func<Task<string>> body)
    {
        try
        {
            return await body();
        }
        catch (SqlException error)
        {
            var message = GeneratedNamePattern.Replace(error.Message.ReplaceLineEndings(" "), "$1__$2");
            message = DatabasePattern.Replace(ProcessPattern.Replace(message, "Process ID n"), "db");
            return $"Msg {error.Number} state {error.State}: {message}";
        }
        catch (InvalidOperationException error)
        {
            return $"{error.GetType().Name}: {error.Message}";
        }
    }

    private static async Task Quietly(Task task)
    {
        try
        {
            await task;
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or TimeoutException)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var session in this.sessions.Values)
        {
            session.Open?.Command.Cancel();
            await Quietly(session.Connection.CloseAsync().WaitAsync(TimeSpan.FromSeconds(5)));
        }
        if (this.observer is not null)
        {
            await Quietly(Execute(this.observer, DropEverything).WaitAsync(TimeSpan.FromSeconds(5)));
            await Quietly(this.observer.CloseAsync().WaitAsync(TimeSpan.FromSeconds(5)));
        }
    }

    [GeneratedRegex(@"^([A-FSO])(?:~(\d+))?([:?!+])\s*(.*)$")]
    private static partial Regex StepPattern { get; }

    [GeneratedRegex(@"\{([A-F])\}")]
    private static partial Regex SessionIdPattern { get; }

    [GeneratedRegex(@"\b(PK|UQ|FK|CK|DF)__(\w+?)__[0-9A-F]{8,16}\b")]
    private static partial Regex GeneratedNamePattern { get; }

    [GeneratedRegex(@"Process ID \d+")]
    private static partial Regex ProcessPattern { get; }

    [GeneratedRegex(@"\bzz_concurrency_\d+\b")]
    private static partial Regex DatabasePattern { get; }
}
