using System.Collections;
using Microsoft.Data.SqlClient;
using Microsoft.SqlServer.Management.Smo;

namespace SmoSweep;

// Walks the SMO object graph reachable from a Server, draining every Property.Value
// and Script()-ing every IScriptable, recording one Outcome per member.
//
// Every risky read runs on a background worker thread with a Join-timeout: SMO calls
// are synchronous and a pathological catalog query can hang the in-process simulator
// engine in a CPU-bound loop that cannot be cooperatively cancelled. On timeout we
// record an engine_error tagged TIMEOUT (naming the last member reached via a
// per-call heartbeat) and continue; the abandoned worker is a background thread that
// Program shed via Environment.Exit at the end. Only the main thread mutates the
// shared outcome list — workers fill a private buffer that main merges only on a
// clean, in-time completion, so an abandoned worker can never race the report.
sealed class Sweeper
{
    const int DrainTimeoutMs = 15000;
    const int ScriptTimeoutMs = 15000;
    const int MaterializeTimeoutMs = 20000;

    readonly List<Outcome> _outcomes = [];
    readonly string _dbName;

    public Sweeper(string dbName) => _dbName = dbName;

    public IReadOnlyList<Outcome> Outcomes => _outcomes;

    // ---- serial entry point (baseline; --workers 1) ------------------------

    public void Run(Server server)
    {
        WalkServerLevel(server);
        if (!TryResolveDb(server, out var db)) return;
        WalkDatabaseHeader(db);
        Progress("db.Tables (+ columns/indexes/fks/checks/triggers/stats)");
        WalkCollection("Table", () => db.Tables, o => Qual(o), o => ((Table)o).Properties, true, TableScript(),
            o => WalkTableSubObjects((Table)o, Qual(o)));
        WalkDatabaseNonTableObjects(db);
    }

    // ---- parallel entry point (--workers N > 1) ----------------------------
    //
    // SMO's Server/Database object graph hangs off a single ServerConnection that cannot
    // run concurrent queries, so one Server cannot be parallelized. Instead the per-table
    // sub-walk (the bulk of the ~48k outcomes) is fanned across N independent Server
    // objects, each on its own SqlConnection to the same self-hosted listener — the
    // simulator's TDS listener handles concurrent sessions. The primary connection walks
    // server-level + db-header collections serially, then materializes the table LIST once;
    // workers each own a connection and drain their assigned subset into a private buffer.
    // Non-table db collections run concurrently on the primary. Buffers merge only after
    // every task settles (or the overall cap fires), so a still-running worker never races
    // the merge; Report.Write sorts, so ordering stays deterministic regardless of finish
    // order. A worker whose connection dies records the error and is skipped — the others
    // finish.
    public void RunParallel(Func<Server> factory, int workers, int overallCapMs)
    {
        var primary = factory();
        WalkServerLevel(primary);
        if (!TryResolveDb(primary, out var db)) return;
        WalkDatabaseHeader(db);

        var tableNames = MaterializeTableList(db);
        Progress($"fan-out: {tableNames.Count} tables across {workers} workers (+1 primary non-table task)");

        // Round-robin partition balances load across workers (column counts vary widely).
        var buckets = new List<(string schema, string name)>[workers];
        for (int i = 0; i < workers; i++)
            buckets[i] = [];
        for (int i = 0; i < tableNames.Count; i++)
            buckets[i % workers].Add(tableNames[i]);

        var workerSweepers = new Sweeper?[workers];
        var workerTasks = new Task[workers];
        for (int i = 0; i < workers; i++)
        {
            int idx = i;
            workerTasks[idx] = Task.Run(() =>
            {
                var sub = new Sweeper(_dbName);
                workerSweepers[idx] = sub;
                sub.RunTableWorker(factory, buckets[idx], idx);
            });
        }

        // Non-table db collections run on the primary connection in a private buffer,
        // concurrent with the table workers. The primary connection is used by the main
        // thread (server-level + header, already complete) and then exclusively by this
        // task — never two threads at once.
        var primarySub = new Sweeper(_dbName);
        var nonTableTask = Task.Run(() => primarySub.WalkDatabaseNonTableObjects(db));

        var all = new List<Task>(workerTasks) { nonTableTask };
        bool allDone = Task.WaitAll([.. all], overallCapMs);
        if (!allDone)
            LeftOut($"the time allowed, {overallCapMs / 1000} s, ran out");

        // Merge after every task has settled (or the cap fired): safe because each sub
        // buffer is written only by its own worker thread and no task is still writing to
        // a buffer we read here (incomplete tasks are skipped, not drained mid-flight).
        if (nonTableTask.IsCompletedSuccessfully)
            _outcomes.AddRange(primarySub.Outcomes);
        else
            LeftOut("what isn't a table");

        for (int i = 0; i < workers; i++)
        {
            if (workerTasks[i].IsCompletedSuccessfully && workerSweepers[i] is { } s)
                _outcomes.AddRange(s.Outcomes);
            else
                LeftOut($"worker {i}'s {buckets[i].Count} tables");
        }
    }

    // ---- shared walk pieces (used by both serial and parallel paths) -------

    void WalkServerLevel(Server server)
    {
        Progress("server (scalar/settings/config)");
        GuardedDrain("Server", "server", () => server.Properties);
        GuardedDrain("ServerInformation", "server.Information", () => server.Information.Properties);
        GuardedDrain("ServerSettings", "server.Settings", () => server.Settings.Properties);
        DrainConfiguration(server);

        Progress("server.Logins");
        WalkCollection("Login", () => server.Logins, o => ((Login)o).Name, o => ((Login)o).Properties, scriptable: true, DefaultScript());
        Progress("server.Roles");
        WalkCollection("ServerRole", () => server.Roles, o => ((ServerRole)o).Name, o => ((ServerRole)o).Properties, scriptable: true, DefaultScript());
        Progress("server.Endpoints");
        WalkCollection("Endpoint", () => server.Endpoints, o => ((Endpoint)o).Name, o => ((Endpoint)o).Properties, scriptable: true, DefaultScript());

        Progress("server.Databases (properties only)");
        WalkCollection("Database", () => server.Databases, o => ((Database)o).Name, o => ((Database)o).Properties, scriptable: false, null);
    }

    bool TryResolveDb(Server server, out Database db)
    {
        try
        {
            db = server.Databases[_dbName];
            if (db is null) throw new InvalidOperationException("null");
            return true;
        }
        catch (Exception ex)
        {
            RecordError("Database", _dbName, "<resolve>", ex);
            db = null!;
            return false;
        }
    }

    void WalkDatabaseHeader(Database db)
    {
        string dn = db.Name;
        Progress($"db[{dn}] (properties / options)");
        GuardedDrain("Database", dn, () => db.Properties);
        GuardedDrain("DatabaseOptions", $"{dn}.DatabaseOptions", () => db.DatabaseOptions.Properties);

        Progress("db.FileGroups");
        WalkCollection("FileGroup", () => db.FileGroups, o => ((FileGroup)o).Name, o => ((FileGroup)o).Properties, false, null, o =>
        {
            var fg = (FileGroup)o;
            WalkCollection("DataFile", () => fg.Files, f => ((DataFile)f).Name, f => ((DataFile)f).Properties, false, null);
        });
        Progress("db.LogFiles");
        WalkCollection("LogFile", () => db.LogFiles, o => ((LogFile)o).Name, o => ((LogFile)o).Properties, false, null);

        Progress("db.Schemas");
        WalkCollection("Schema", () => db.Schemas, o => ((Schema)o).Name, o => ((Schema)o).Properties, true, DefaultScript());
    }

    // Materialize the table identity list (schema + name only) on the primary connection.
    // Name/Schema are populated by the collection query, so this fires one cheap query and
    // does not trigger per-table property-bag population.
    List<(string schema, string name)> MaterializeTableList(Database db)
    {
        var list = new List<(string, string)>();
        var hb = new Heartbeat("Tables <list>");
        Exception? err = null;
        bool done = RunGuarded(() =>
        {
            try
            {
                foreach (Table t in db.Tables)
                    list.Add((t.Schema, t.Name));
            }
            catch (Exception ex) { err = ex; }
        }, MaterializeTimeoutMs, hb);

        if (!done)
            RecordTimeout("Table", "<list>", "<materialize>", MaterializeTimeoutMs, hb.Member);
        else if (err is not null)
            RecordError("Table", "<list>", "<materialize>", err);
        return list;
    }

    // One worker: owns a fresh Server/connection, materializes its own Table objects, and
    // drains the assigned subset into this (private) Sweeper's buffer. A dead connection is
    // recorded and the worker returns — sibling workers are unaffected.
    void RunTableWorker(Func<Server> factory, List<(string schema, string name)> assigned, int idx)
    {
        Server ws;
        try { ws = factory(); }
        catch (Exception ex) { RecordError("Table", $"<worker {idx}>", "<connect>", ex); return; }

        Database wdb;
        try
        {
            wdb = ws.Databases[_dbName];
            if (wdb is null) throw new InvalidOperationException("null");
        }
        catch (Exception ex) { RecordError("Table", $"<worker {idx}>", "<db resolve>", ex); return; }

        // Table objects belong to this worker's connection (SMO objects are not shareable
        // across connections), so each worker materializes its own into a lookup.
        var lookup = new Dictionary<string, Table>(StringComparer.Ordinal);
        var hb = new Heartbeat($"worker {idx} Tables <materialize>");
        Exception? matErr = null;
        bool done = RunGuarded(() =>
        {
            try
            {
                foreach (Table t in wdb.Tables)
                    lookup[$"{t.Schema}.{t.Name}"] = t;
            }
            catch (Exception ex) { matErr = ex; }
        }, MaterializeTimeoutMs, hb);

        if (!done) { RecordTimeout("Table", $"<worker {idx}>", "<materialize>", MaterializeTimeoutMs, hb.Member); return; }
        if (matErr is not null) { RecordError("Table", $"<worker {idx}>", "<materialize>", matErr); return; }

        WorkerProgress(idx, $"start ({assigned.Count} tables)");
        foreach (var (schema, name) in assigned)
        {
            string qn = $"{schema}.{name}";
            if (!lookup.TryGetValue(qn, out var t))
            {
                RecordError("Table", qn, "<resolve>", new InvalidOperationException("not found on worker connection"));
                continue;
            }
            WalkOneTable(t, qn);
            WorkerProgress(idx, qn);
        }
        WorkerProgress(idx, "done");
    }

    // The per-table unit of work: drain the Table's own properties, Script() it, then walk
    // its Columns/Indexes/ForeignKeys/Checks/Triggers/Statistics. Mirrors the body the
    // serial Tables WalkCollection performs per item (drain + script + subWalk).
    void WalkOneTable(Table t, string tn)
    {
        GuardedDrain("Table", tn, () => t.Properties);
        GuardedScript("Table", tn, t, TableScript());
        WalkTableSubObjects(t, tn);
    }

    void WalkTableSubObjects(Table t, string tn)
    {
        WalkCollection("Column", () => t.Columns, c => $"{tn}.{((Column)c).Name}", c => ((Column)c).Properties, false, null);
        WalkCollection("Index", () => t.Indexes, i => $"{tn}.{((Microsoft.SqlServer.Management.Smo.Index)i).Name}", i => ((Microsoft.SqlServer.Management.Smo.Index)i).Properties, true, DefaultScript());
        WalkCollection("ForeignKey", () => t.ForeignKeys, k => $"{tn}.{((ForeignKey)k).Name}", k => ((ForeignKey)k).Properties, true, DefaultScript());
        WalkCollection("Check", () => t.Checks, c => $"{tn}.{((Check)c).Name}", c => ((Check)c).Properties, false, null);
        WalkCollection("TableTrigger", () => t.Triggers, g => $"{tn}.{((Trigger)g).Name}", g => ((Trigger)g).Properties, true, DefaultScript());
        WalkCollection("Statistic", () => t.Statistics, s => $"{tn}.{((Statistic)s).Name}", s => ((Statistic)s).Properties, false, null);
    }

    void WalkDatabaseNonTableObjects(Database db)
    {
        Progress("db.Views");
        WalkCollection("View", () => db.Views, o => Qual(o), o => ((View)o).Properties, true, DefaultScript());
        Progress("db.StoredProcedures");
        WalkCollection("StoredProcedure", () => db.StoredProcedures, o => Qual(o), o => ((StoredProcedure)o).Properties, true, DefaultScript());
        Progress("db.UserDefinedFunctions");
        WalkCollection("UserDefinedFunction", () => db.UserDefinedFunctions, o => Qual(o), o => ((UserDefinedFunction)o).Properties, true, DefaultScript());
        Progress("db.Sequences");
        WalkCollection("Sequence", () => db.Sequences, o => Qual(o), o => ((Sequence)o).Properties, true, DefaultScript());
        Progress("db.UserDefinedDataTypes");
        WalkCollection("UserDefinedDataType", () => db.UserDefinedDataTypes, o => Qual(o), o => ((UserDefinedDataType)o).Properties, true, DefaultScript());
        Progress("db.UserDefinedTableTypes");
        WalkCollection("UserDefinedTableType", () => db.UserDefinedTableTypes, o => Qual(o), o => ((UserDefinedTableType)o).Properties, true, DefaultScript());
        Progress("db.Synonyms");
        WalkCollection("Synonym", () => db.Synonyms, o => Qual(o), o => ((Synonym)o).Properties, true, DefaultScript());
        Progress("db.Users");
        WalkCollection("User", () => db.Users, o => ((User)o).Name, o => ((User)o).Properties, true, DefaultScript());
        Progress("db.Roles");
        WalkCollection("DatabaseRole", () => db.Roles, o => ((DatabaseRole)o).Name, o => ((DatabaseRole)o).Properties, true, DefaultScript());
        Progress("db.Triggers (DDL)");
        WalkCollection("DatabaseDdlTrigger", () => db.Triggers, o => ((DatabaseDdlTrigger)o).Name, o => ((DatabaseDdlTrigger)o).Properties, true, DefaultScript());
        Progress("db.ExtendedProperties");
        WalkCollection("ExtendedProperty", () => db.ExtendedProperties, o => ((ExtendedProperty)o).Name, o => ((ExtendedProperty)o).Properties, false, null);
        Progress("db.DatabaseScopedConfigurations");
        WalkCollection("DatabaseScopedConfiguration", () => db.DatabaseScopedConfigurations, o => ((DatabaseScopedConfiguration)o).Name, o => ((DatabaseScopedConfiguration)o).Properties, false, null);
    }

    // ---- collection driver -------------------------------------------------

    void WalkCollection(
        string objectType,
        Func<IEnumerable> getColl,
        Func<object, string> name,
        Func<object, PropertyCollection> props,
        bool scriptable,
        ScriptingOptions? scriptOpts,
        Action<object>? subWalk = null)
    {
        // Materialize under guard: SMO fires the collection's catalog query lazily on
        // first enumeration, which is itself a hang candidate.
        var items = new List<object>();
        var hb = new Heartbeat($"{objectType} <materialize>");
        Exception? matErr = null;
        bool done = RunGuarded(() =>
        {
            try
            {
                foreach (var o in getColl())
                    items.Add(o);
            }
            catch (Exception ex) { matErr = ex; }
        }, MaterializeTimeoutMs, hb);

        if (!done)
        {
            RecordTimeout(objectType, "<collection>", "<materialize>", MaterializeTimeoutMs, hb.Member);
            return;
        }
        if (matErr is not null)
        {
            RecordError(objectType, "<collection>", "<materialize>", matErr);
            return;
        }

        foreach (var item in items)
        {
            string n;
            try { n = name(item); }
            catch (Exception ex) { RecordError(objectType, "<unnamed>", "<Name>", ex); continue; }

            Trace($"ITEM {objectType} {n}");
            // A shipped system module's definition is SQL Server's own T-SQL
            // source: never fetch it (black-box rule). Its text-derived
            // properties and Script() are skipped on both sides so the diff
            // stays aligned.
            bool shippedModule = IsShippedModuleName(n);
            GuardedDrain(objectType, n, () => props(item), shippedModule ? DefinitionProperties : null);

            if (scriptable && item is IScriptable s && !shippedModule)
                GuardedScript(objectType, n, s, scriptOpts);

            if (subWalk is not null)
            {
                try { subWalk(item); }
                catch (Exception ex) { RecordError(objectType, n, "<subWalk>", ex); }
            }
        }
    }

    // ---- guarded property drain --------------------------------------------

    static readonly HashSet<string> DefinitionProperties = new(StringComparer.Ordinal)
    {
        "Text", "TextBody", "TextHeader", "BodyStartIndex", "HasColumnSpecification",
    };

    static bool IsShippedModuleName(string name) =>
        name.StartsWith("sys.", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("INFORMATION_SCHEMA.", StringComparison.OrdinalIgnoreCase);

    void GuardedDrain(string objectType, string objectName, Func<PropertyCollection> get, HashSet<string>? skip = null)
    {
        var buf = new List<Outcome>();
        var hb = new Heartbeat("<Properties>");
        bool done = RunGuarded(() => DrainInto(buf, objectType, objectName, get, hb, skip), DrainTimeoutMs, hb);
        if (done)
            _outcomes.AddRange(buf);
        else
            RecordTimeout(objectType, objectName, hb.Member, DrainTimeoutMs, hb.Member);
    }

    static void DrainInto(List<Outcome> buf, string objectType, string objectName, Func<PropertyCollection> get, Heartbeat hb, HashSet<string>? skip)
    {
        PropertyCollection props;
        try { props = get(); }
        catch (Exception ex) { buf.Add(Classify(objectType, objectName, "<Properties>", ex)); return; }

        int count;
        try { count = props.Count; }
        catch (Exception ex) { buf.Add(Classify(objectType, objectName, "<Properties.Count>", ex)); return; }

        for (int i = 0; i < count; i++)
        {
            // GetPropertyObject(i, doNotLoadValue: true) resolves the Property wrapper
            // (and its Name) from static metadata without firing the lazy population
            // query — so an engine error attributes to the real member name and the
            // sim/live diff join lines up.
            Property p;
            try { p = props.GetPropertyObject(i, true); }
            catch (Exception ex) { buf.Add(Classify(objectType, objectName, $"<index {i}>", ex)); continue; }

            if (skip is not null && skip.Contains(p.Name))
                continue;
            hb.Member = p.Name;
            Trace($"DRAIN {objectType} {objectName}.{p.Name}");
            try
            {
                object? v = props[i].Value;
                buf.Add(new Outcome(objectType, objectName, p.Name, "ok", null, Report.Trunc(Stringify(v))));
            }
            catch (Exception ex)
            {
                buf.Add(Classify(objectType, objectName, p.Name, ex));
            }
        }
    }

    // server.Configuration exposes ConfigProperty (RunValue/ConfigValue), not the
    // generic PropertyCollection.
    void DrainConfiguration(Server server)
    {
        Progress("server.Configuration");
        var buf = new List<Outcome>();
        var hb = new Heartbeat("<Configuration>");
        bool done = RunGuarded(() =>
        {
            IEnumerable props;
            try { props = server.Configuration.Properties; }
            catch (Exception ex) { buf.Add(Classify("ServerConfiguration", "server.Configuration", "<Properties>", ex)); return; }

            foreach (ConfigProperty p in props)
            {
                hb.Member = p.DisplayName;
                try
                {
                    buf.Add(new Outcome("ServerConfiguration", "server.Configuration", $"{p.DisplayName}.RunValue", "ok", null, Stringify(p.RunValue)));
                    buf.Add(new Outcome("ServerConfiguration", "server.Configuration", $"{p.DisplayName}.ConfigValue", "ok", null, Stringify(p.ConfigValue)));
                }
                catch (Exception ex)
                {
                    buf.Add(Classify("ServerConfiguration", "server.Configuration", p.DisplayName, ex));
                }
            }
        }, DrainTimeoutMs, hb);

        if (done)
            _outcomes.AddRange(buf);
        else
            RecordTimeout("ServerConfiguration", "server.Configuration", hb.Member, DrainTimeoutMs, hb.Member);
    }

    // ---- guarded scripting -------------------------------------------------

    void GuardedScript(string objectType, string objectName, IScriptable s, ScriptingOptions? opts)
    {
        Outcome? result = null;
        var hb = new Heartbeat("Script()");
        bool done = RunGuarded(() =>
        {
            try
            {
                var lines = opts is null ? s.Script() : s.Script(opts);
                int n = 0;
                foreach (var _ in lines) n++;
                result = new Outcome(objectType, objectName, "Script()", "ok", null, $"{n} line(s)");
            }
            catch (Exception ex)
            {
                result = new Outcome(objectType, objectName, "Script()", "script_error", Report.Trunc(Flatten(ex), 400), null);
            }
        }, ScriptTimeoutMs, hb);

        if (done && result is not null)
            _outcomes.Add(result);
        else
            _outcomes.Add(new Outcome(objectType, objectName, "Script()", "script_error", $"TIMEOUT after {ScriptTimeoutMs}ms", null));
    }

    // ---- watchdog ----------------------------------------------------------

    // Runs body on a background thread; returns true if it finished within timeout.
    // A timed-out thread is abandoned (background) and shed by Environment.Exit.
    static bool RunGuarded(Action body, int timeoutMs, Heartbeat hb)
    {
        var t = new Thread(() => { try { body(); } catch { /* body records its own errors */ } })
        {
            IsBackground = true,
            Name = "smo-sweep-guard",
        };
        t.Start();
        bool finished = t.Join(timeoutMs);
        if (!finished)
            LeftOut($"{hb.Member}, not read in {timeoutMs / 1000} s");
        return finished;
    }

    sealed class Heartbeat
    {
        public volatile string Member;
        public Heartbeat(string initial) => Member = initial;
    }

    // ---- classification & helpers ------------------------------------------

    void RecordError(string objectType, string objectName, string member, Exception ex) =>
        _outcomes.Add(Classify(objectType, objectName, member, ex));

    void RecordTimeout(string objectType, string objectName, string member, int ms, string lastMember) =>
        _outcomes.Add(new Outcome(objectType, objectName, member, "engine_error",
            $"TIMEOUT after {ms}ms (last member: {lastMember})", null));

    static Outcome Classify(string objectType, string objectName, string member, Exception ex)
    {
        if (HasSqlException(ex, out var sqlMsg))
            return new Outcome(objectType, objectName, member, "engine_error", Report.Trunc(sqlMsg, 400), null);
        return new Outcome(objectType, objectName, member, "smo_default", Report.Trunc(Flatten(ex), 400), null);
    }

    static bool HasSqlException(Exception ex, out string message)
    {
        for (Exception? e = ex; e is not null; e = e.InnerException)
        {
            if (e is SqlException sql)
            {
                // From severity 20 on, the connection is gone, and with it
                // whatever its walk would have read.
                if (sql.Class >= 20 && Interlocked.Exchange(ref lost, 1) == 0)
                    LeftOut($"what a lost connection had yet to read: {sql.Message}");
                message = $"Msg {sql.Number}: {sql.Message}";
                return true;
            }
        }
        message = "";
        return false;
    }

    static string Qual(object o)
    {
        dynamic d = o;
        try { return $"{d.Schema}.{d.Name}"; }
        catch { return (string)d.Name; }
    }

    static string? Stringify(object? v) => v switch
    {
        null => null,
        byte[] b => $"0x{Convert.ToHexString(b)}",
        string s => s,
        IEnumerable e => string.Join(",", e.Cast<object?>().Take(20).Select(x => x?.ToString())),
        _ => v.ToString(),
    };

    static string Flatten(Exception ex)
    {
        var parts = new List<string>();
        for (Exception? e = ex; e is not null; e = e.InnerException)
            parts.Add($"{e.GetType().Name}: {e.Message}");
        return string.Join(" <- ", parts);
    }

    static ScriptingOptions DefaultScript() => new() { SchemaQualify = true };

    static ScriptingOptions TableScript() => new()
    {
        SchemaQualify = true,
        DriAll = true,
        Indexes = true,
        Triggers = true,
        ExtendedProperties = true,
    };

    // Progress goes to an AutoFlush log file so the last collection reached is
    // visible even when a member read hangs the in-process engine (buffered stdout
    // would not flush until exit).
    static readonly StreamWriter ProgressLog = CreateProgressLog();

    static StreamWriter CreateProgressLog()
    {
        Directory.CreateDirectory(Reports);
        return new StreamWriter(ReportPath($"progress-{Environment.GetCommandLineArgs().ElementAtOrDefault(1)}.log"), append: false) { AutoFlush = true };
    }

    private static int omissions, lost;

    /// <summary>How many parts of the walk have no answer in the report.</summary>
    internal static int Omissions => omissions;

    internal static void LeftOut(string what)
    {
        Interlocked.Increment(ref omissions);
        Console.Error.WriteLine($"LEFT OUT: {what}");
    }

    /// <summary>Where the reports go, which git ignores.</summary>
    internal static string Reports => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../TestResults/smo-sweep"));

    internal static string ReportPath(string name) => Path.Combine(Reports, name);

    // The progress log is a single StreamWriter shared across the primary and every worker
    // thread; StreamWriter is not thread-safe, so all writes take this lock. Console has its
    // own internal synchronization.
    static readonly object LogLock = new();

    static void Progress(string what)
    {
        Console.WriteLine($"  .. {what}");
        lock (LogLock)
            ProgressLog.WriteLine($"{DateTime.Now:HH:mm:ss}  {what}");
    }

    // Per-worker breadcrumb to the flushed log, so a stall is locatable to the worker and
    // the last table it reached. Log-only (no console) to keep parallel output readable.
    static void WorkerProgress(int idx, string what)
    {
        lock (LogLock)
            ProgressLog.WriteLine($"{DateTime.Now:HH:mm:ss}  [w{idx}] {what}");
    }

    // Fine-grained per-member breadcrumb to the flushed log; the last line before a
    // stall names the hanging operation. Enabled by SMO_SWEEP_TRACE=1.
    static readonly bool TraceEnabled = Environment.GetEnvironmentVariable("SMO_SWEEP_TRACE") == "1";

    public static void LogSql(string sql)
    {
        lock (LogLock)
            ProgressLog.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  SQL>>> {sql}\nSQL<<<");
    }

    static void Trace(string what)
    {
        if (TraceEnabled)
            lock (LogLock)
                ProgressLog.WriteLine($"{DateTime.Now:HH:mm:ss.fff}  {what}");
    }
}
