using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Parser.Tokens;
using SqlServerSimulator.Storage;
using System.Collections.Concurrent;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary><c>configuration_id</c> of <c>disallow results from triggers</c>.</summary>
    private const int DisallowResultsFromTriggersConfigurationId = 114;

    /// <summary><c>configuration_id</c> of <c>nested triggers</c>.</summary>
    private const int NestedTriggersConfigurationId = 115;

    /// <summary><c>configuration_id</c> of <c>show advanced options</c>.</summary>
    private const int ShowAdvancedOptionsConfigurationId = 518;

    /// <summary><c>configuration_id</c> of <c>default trace enabled</c>.</summary>
    private const int DefaultTraceEnabledConfigurationId = 1568;

    /// <summary><c>configuration_id</c> of <c>clr enabled</c>.</summary>
    internal const int ClrEnabledConfigurationId = 1562;

    /// <summary><c>configuration_id</c> of <c>clr strict security</c>.</summary>
    private const int ClrStrictSecurityConfigurationId = 1587;

    /// <summary><c>configuration_id</c> of <c>contained database authentication</c>.</summary>
    private const int ContainedDatabaseAuthenticationConfigurationId = 16393;

    /// <summary><c>configuration_id</c> of <c>Ole Automation Procedures</c>.</summary>
    private const int OleAutomationConfigurationId = 16388;

    /// <summary><c>configuration_id</c> of <c>xp_cmdshell</c>.</summary>
    private const int XpCmdShellConfigurationId = 16390;

    private static readonly SqlType[] SpConfigureSchema =
    [
        SqlType.NVarchar, SqlType.Int32, SqlType.Int32, SqlType.Int32, SqlType.Int32,
    ];

    private static readonly string[] SpConfigureColumnNames =
    [
        "name", "minimum", "maximum", "config_value", "run_value",
    ];

    /// <summary>
    /// Server-configuration values written by <c>sp_configure</c>, keyed by
    /// <c>configuration_id</c>. An option absent here reports the stock
    /// defaults <c>BuiltInResources.ConfigurationData</c> carries. Each entry
    /// holds the pending value <c>sp_configure</c> set (<c>config_value</c> /
    /// <c>sys.configurations.value</c>) and the installed one
    /// <c>RECONFIGURE</c> promoted it to (<c>run_value</c> /
    /// <c>value_in_use</c>) — the split real SQL Server keeps, and the reason
    /// a configuration change without <c>RECONFIGURE</c> has no effect.
    /// Server-scoped: every connection into this simulation reads the same
    /// values, matching a real instance.
    /// </summary>
    internal readonly ConcurrentDictionary<int, (int Configured, int InUse)> ServerConfiguration = new(concurrencyLevel: 1, capacity: 0);

    /// <summary>
    /// The installed value of the <c>nested triggers</c> server option. When
    /// <c>false</c>, an AFTER trigger doesn't fire while another AFTER trigger
    /// is running anywhere up the stack — only the first AFTER level runs.
    /// INSTEAD OF triggers nest regardless (probe-confirmed against SQL Server
    /// 2025). Also disables direct recursion, since a trigger re-firing itself
    /// is an AFTER trigger running under an AFTER trigger.
    /// </summary>
    internal bool NestedTriggersEnabled => this.ConfigurationInUse(NestedTriggersConfigurationId) != 0;

    /// <summary>
    /// The installed value of <c>disallow results from triggers</c>: while
    /// on, a statement that would send a result set while a trigger runs — in
    /// its body or in a procedure or dynamic batch it reaches — raises Msg 524
    /// instead (<c>StatementLifecycle.Run</c>), so no trigger sends rows; a
    /// CLR routine's pipe refuses its own (<see cref="ClrProcedurePipe"/>).
    /// </summary>
    internal bool DisallowsResultsFromTriggers => this.ConfigurationInUse(DisallowResultsFromTriggersConfigurationId) != 0;

    /// <summary><c>configuration_id</c> of <c>default full-text language</c>.</summary>
    private const int DefaultFullTextLanguageConfigurationId = 1126;

    /// <summary>The installed <c>default full-text language</c>, an LCID: what a full-text index column given no <c>LANGUAGE</c> keeps.</summary>
    internal int DefaultFullTextLanguage => this.ConfigurationInUse(DefaultFullTextLanguageConfigurationId);

    /// <summary><c>configuration_id</c> of <c>server trigger recursion</c>.</summary>
    private const int ServerTriggerRecursionConfigurationId = 116;

    /// <summary>The installed <c>server trigger recursion</c>: whether a server-scope trigger re-fires for an event its own body raises.</summary>
    internal bool ServerTriggerRecursion => this.ConfigurationInUse(ServerTriggerRecursionConfigurationId) != 0;

    /// <summary><c>configuration_id</c> of <c>two digit year cutoff</c>.</summary>
    private const int TwoDigitYearCutoffConfigurationId = 1127;

    /// <summary>The installed <c>two digit year cutoff</c>, one instance per value.</summary>
    /// <remarks>Read every request, so a server that never wrote it skips the stock-defaults scan.</remarks>
    internal TwoDigitYearCutoff TwoDigitYearCutoffInUse =>
        this.ServerConfiguration.TryGetValue(TwoDigitYearCutoffConfigurationId, out var setting)
            ? TwoDigitYearCutoff.For(setting.InUse)
            : TwoDigitYearCutoff.Default;

    /// <summary><c>configuration_id</c> of <c>default language</c>.</summary>
    private const int DefaultLanguageConfigurationId = 124;

    /// <summary>
    /// The installed <c>default language</c>, by langid: what a login created
    /// without one — by <c>CREATE LOGIN</c> or <c>sp_addlogin</c> — keeps as
    /// its default, and what <c>sp_defaultlanguage</c> without a language
    /// sets; a login made earlier keeps its own (probed 2026-10-17 against
    /// SQL Server 2025).
    /// </summary>
    internal Language DefaultLoginLanguage
    {
        get
        {
            var langId = this.ConfigurationInUse(DefaultLanguageConfigurationId);
            foreach (var language in Language.All)
            {
                if (language.LangId == langId)
                    return language;
            }
            return Language.Default;
        }
    }

    /// <summary><c>configuration_id</c> of <c>user options</c>.</summary>
    private const int UserOptionsConfigurationId = 1534;

    /// <summary>
    /// The installed <c>user options</c>: the <c>@@OPTIONS</c> bits a session
    /// starts with (<see cref="SimulatedDbConnection.StartLoginSession"/>).
    /// </summary>
    internal int UserOptions => this.ServerConfiguration.TryGetValue(UserOptionsConfigurationId, out var setting) ? setting.InUse : 0;

    /// <summary>
    /// The installed value of <c>clr strict security</c>, 1 unless
    /// <c>sp_configure</c> and <c>RECONFIGURE</c> turned it off: while on,
    /// <c>CREATE ASSEMBLY</c> takes only an assembly the server trusts (Msg
    /// 10343).
    /// </summary>
    internal bool ClrStrictSecurity => this.ConfigurationInUse(ClrStrictSecurityConfigurationId) != 0;

    /// <summary>
    /// The installed value of <c>clr enabled</c>: whether registered CLR code
    /// may run, Msg 6263 refusing it otherwise
    /// (<see cref="RequireClrEnabled"/>). It starts as <see cref="EnableClr"/>,
    /// so a simulation opted into CLR runs it until <c>sp_configure</c> and
    /// <c>RECONFIGURE</c> turn the option off, while one that isn't never holds
    /// an assembly to run.
    /// </summary>
    internal bool ClrEnabled => this.ConfigurationInUse(ClrEnabledConfigurationId) != 0;

    /// <summary>
    /// Raises Msg 6263 unless <c>clr enabled</c> is installed as 1: the gate
    /// on executing a CLR procedure, trigger, function, aggregate or
    /// user-defined type's code. Real creates every kind with the option off
    /// and refuses only running one (probed 2026-10-07 and 2026-10-17 against
    /// SQL Server 2025).
    /// </summary>
    internal void RequireClrEnabled()
    {
        if (!this.ClrEnabled)
            throw SimulatedSqlException.ClrExecutionDisabled();
    }

    /// <summary>
    /// <see cref="RequireClrEnabled"/> for a reference a statement compiles —
    /// a CLR function, table-valued function or aggregate, or a user-defined
    /// type's member or conversion — which real refuses as the batch compiles,
    /// a skipped branch's included; a module body binding at <c>CREATE</c>
    /// passes, as real creates the module with the option off (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static void RequireClrWhileCompiling(BatchContext batch)
    {
        if (!batch.CreateTimeBinding || batch.CompilingForRun)
            batch.Connection.Simulation.RequireClrEnabled();
    }

    /// <summary>
    /// The installed value of <c>default trace enabled</c>, 1 unless
    /// <c>sp_configure</c> and <c>RECONFIGURE</c> turned it off: while on,
    /// <c>sys.traces</c> lists the default trace.
    /// </summary>
    internal bool DefaultTraceEnabled => this.ConfigurationInUse(DefaultTraceEnabledConfigurationId) != 0;

    /// <summary>
    /// <c>blocked process threshold (s)</c>: how long a lock wait goes on
    /// before each <c>blocked_process_report</c> about it, 0 for none.
    /// </summary>
    internal int BlockedProcessThresholdSeconds => this.ConfigurationInUse(BlockedProcessThresholdConfigurationId);

    private const int BlockedProcessThresholdConfigurationId = 1569;

    /// <summary>
    /// The installed value of <c>remote query timeout (s)</c>, 600 unless
    /// <c>sp_configure</c> and <c>RECONFIGURE</c> changed it: how long the
    /// provider lets a query or call on a linked server run before giving up,
    /// 0 for no limit, unless the server's own <c>query timeout</c> option
    /// names one (<see cref="LinkedServer.QueryTimeoutSeconds"/>).
    /// </summary>
    internal int RemoteQueryTimeoutSeconds => this.ConfigurationInUse(RemoteQueryTimeoutConfigurationId);

    private const int MaxTextReplSizeConfigurationId = 1536;

    /// <summary>The installed <c>max text repl size (B)</c>: the longest large value a captured column takes, or -1 for no limit.</summary>
    internal int MaxTextReplSize => this.ConfigurationInUse(MaxTextReplSizeConfigurationId);

    private const int RemoteQueryTimeoutConfigurationId = 1520;

    /// <summary>
    /// The installed value of <paramref name="configurationId"/>, falling back
    /// to the stock default when <c>sp_configure</c> never wrote it.
    /// </summary>
    private int ConfigurationInUse(int configurationId) =>
        this.ServerConfiguration.TryGetValue(configurationId, out var setting)
            ? setting.InUse
            : this.ConfigurationDefault(IndexOfConfiguration(configurationId)).ValueInUse;

    /// <summary>
    /// The pair an option reports until <c>sp_configure</c> writes it: the
    /// stock default, save <c>clr enabled</c>, which starts as
    /// <see cref="EnableClr"/>.
    /// </summary>
    internal (int Value, int ValueInUse) ConfigurationDefault(int index)
    {
        var option = BuiltInResources.ConfigurationData[index];
        return option.Id == ClrEnabledConfigurationId && this.EnableClr ? (1, 1) : (option.Value, option.ValueInUse);
    }

    private static int IndexOfConfiguration(int configurationId)
    {
        for (var i = 0; i < BuiltInResources.ConfigurationData.Length; i++)
        {
            if (BuiltInResources.ConfigurationData[i].Id == configurationId)
                return i;
        }
        throw new InvalidOperationException($"configuration_id {configurationId} is not in ConfigurationData.");
    }

    /// <summary>
    /// <c>sp_configure [@configname [, @configvalue]]</c> — reads or writes the
    /// server-configuration catalog. No arguments lists every visible option
    /// ordered by name; a name alone reports that one option; a name plus a
    /// value stages the change and surfaces the sev-0 <strong>Msg 15457</strong>
    /// "Run the RECONFIGURE statement to install" notice without returning rows.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Probe-confirmed against SQL Server 2025: the name argument prefix-matches
    /// (<c>'nested'</c> finds <c>nested triggers</c>), an ambiguous prefix is
    /// <strong>Msg 15124</strong>, an unknown name — or an advanced option while
    /// <c>show advanced options</c>' installed value is 0 — is <strong>Msg
    /// 15123</strong>, and a value outside the option's minimum / maximum is
    /// <strong>Msg 15129</strong>. The advanced-option gate reads the
    /// <em>installed</em> value, so hiding takes effect only after RECONFIGURE.
    /// </para>
    /// <para>
    /// The staged value lands in <see cref="ServerConfiguration"/> whatever the
    /// option, so every option round-trips through <c>sys.configurations</c>;
    /// one carries behavior where a feature reads its installed value
    /// (<see cref="ConfigurationInUse"/>), <c>clr enabled</c> starting from the
    /// <see cref="EnableClr"/> host opt-in (<see cref="ConfigurationDefault"/>).
    /// A write by a session without <c>ALTER SETTINGS</c> is Msg 15247.
    /// Real also returns a <c>duplicate_options</c> result set alongside
    /// Msg 15124, which isn't modeled.
    /// </para>
    /// </remarks>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpConfigure(BatchContext batch, string procedureName)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;

        var (configName, configValue) = ParseSpConfigureArgs(arguments);
        var simulation = batch.Connection.Simulation;
        if (configName is null)
        {
            yield return new SimulatedSqlResultSet(SpConfigureSchema, SpConfigureColumnNames, ListConfigurationOptions(simulation)) { OrderColumns = [0] };
            yield break;
        }

        var index = ResolveConfigurationOption(simulation, configName);
        var option = BuiltInResources.ConfigurationData[index];
        if (configValue is not { } requested)
        {
            yield return new SimulatedSqlResultSet(SpConfigureSchema, SpConfigureColumnNames, [ConfigurationOptionRow(simulation, index)]);
            yield break;
        }

        // A write takes ALTER SETTINGS (serveradmin carries it); reading
        // takes nothing (probed 2026-09-29 against SQL Server 2025).
        if (!simulation.SessionHoldsServerPermission(batch.Connection, Permission.AlterSettings))
            throw SimulatedSqlException.UserDoesNotHavePermission();
        if (requested < option.Minimum || requested > option.Maximum)
            throw SimulatedSqlException.InvalidConfigurationValue(requested, option.Name);
        // The Linux server takes no write to these, the value it already
        // holds included, and stages nothing (probed 2026-10-17 against SQL
        // Server 2025) — so xp_cmdshell and the OLE Automation procedures
        // stay blocked.
        switch (option.Id)
        {
            case 1517 or 1532 or 1580 or OleAutomationConfigurationId or XpCmdShellConfigurationId or 16403:
                throw AtSystemProcedureLine(procedureName, SimulatedSqlException.ConfigurationOptionNotSupported(option.Name), 177);
            case 1613:
                throw AtSystemProcedureLine(procedureName, SimulatedSqlException.TieredMemoryNotSupported(), 177);
            case 16400:
                throw AtSystemProcedureLine(procedureName, SimulatedSqlException.ConfigurationChangeNotSupported(option.Name), 164);
        }

        // Real reports the move from the option's staged value, and reports it
        // even when the value doesn't change ("changed from 1 to 1"), in the
        // error log too (probed 2026-10-16 against SQL Server 2025).
        var stock = simulation.ConfigurationDefault(index);
        var previous = simulation.ServerConfiguration.TryGetValue(option.Id, out var current) ? current.Configured : stock.Value;
        _ = simulation.ServerConfiguration.AddOrUpdate(
            option.Id,
            (requested, stock.ValueInUse),
            (_, existing) => (requested, existing.InUse));
        var changed = $"Configuration option '{option.Name}' changed from {previous} to {requested}. Run the RECONFIGURE statement to install.";
        batch.Connection.PendingMessages.Enqueue(SimulatedSqlException.SystemProcedureMessage(batch, procedureName, 196, 15457, changed));
        simulation.ErrorLog.Write(batch.CurrentStatement.UtcNow, ErrorLog.SessionProcess(batch.Connection.Spid), changed);
    }

    /// <summary>
    /// <c>RECONFIGURE [WITH OVERRIDE]</c> — installs every value
    /// <c>sp_configure</c> has staged, promoting <c>config_value</c> to
    /// <c>run_value</c>. Real validates the staged values against the running
    /// server's state and <c>WITH OVERRIDE</c> waives that check; the simulator
    /// validates at <c>sp_configure</c> time only, so the clause parses and
    /// makes no difference. A session without <c>ALTER SETTINGS</c> gets
    /// Msg 5812.
    /// </summary>
    private static void ParseReconfigureStatement(BatchContext batch)
    {
        var context = batch.Parser;
        if (context.GetNextOptional() is ReservedKeyword { Keyword: Keyword.With })
        {
            if (context.GetNextRequired() is not UnquotedString withOption || !BuiltInToken.Equals(withOption.ToString(), "OVERRIDE"))
                throw SimulatedSqlException.SyntaxErrorNear(context);
            context.MoveNextOptional();
        }

        if (batch.IsSkipping)
            return;
        if (!batch.Connection.Simulation.SessionHoldsServerPermission(batch.Connection, Permission.AlterSettings))
            throw SimulatedSqlException.ReconfigurePermissionDenied();

        var simulation = batch.Connection.Simulation;
        var configuration = simulation.ServerConfiguration;
        var adHocWas = simulation.AdHocDistributedQueriesEnabled;
        var cutoffWas = simulation.ConfigurationInUse(TwoDigitYearCutoffConfigurationId);
        var clrWas = simulation.ClrEnabled;
        foreach (var entry in configuration)
            configuration[entry.Key] = (entry.Value.Configured, entry.Value.Configured);
        simulation.SettleDefaultTrace();
        // Compiled plans over an ad hoc rowset or a CLR routine were checked
        // against their option when they compiled, and a plan's date literals
        // were read through the cutoff, so a change to any of them retires them.
        var cutoffMoved = simulation.ConfigurationInUse(TwoDigitYearCutoffConfigurationId) != cutoffWas;
        if (simulation.AdHocDistributedQueriesEnabled != adHocWas || simulation.ClrEnabled != clrWas || cutoffMoved)
            simulation.BumpSchemaVersion();
    }

    /// <summary>
    /// Every option <c>sp_configure</c>'s no-argument form lists — advanced
    /// options only while <c>show advanced options</c> is installed as 1 —
    /// ordered by name the way real emits them.
    /// </summary>
    private static List<SqlValue[]> ListConfigurationOptions(Simulation simulation)
    {
        var showAdvanced = simulation.ConfigurationInUse(ShowAdvancedOptionsConfigurationId) != 0;
        var rows = new List<SqlValue[]>();
        for (var i = 0; i < BuiltInResources.ConfigurationData.Length; i++)
        {
            if (BuiltInResources.ConfigurationData[i].IsAdvanced && !showAdvanced)
                continue;
            rows.Add(ConfigurationOptionRow(simulation, i));
        }

        rows.Sort(static (a, b) => string.Compare(a[0].AsString, b[0].AsString, StringComparison.OrdinalIgnoreCase));
        return rows;
    }

    private static SqlValue[] ConfigurationOptionRow(Simulation simulation, int index)
    {
        var option = BuiltInResources.ConfigurationData[index];
        var (configured, inUse) = BuiltInResources.EffectiveConfigurationValues(simulation, index);
        return
        [
            SqlValue.FromNVarchar(option.Name),
            SqlValue.FromInt32(option.Minimum),
            SqlValue.FromInt32(option.Maximum),
            SqlValue.FromInt32(configured),
            SqlValue.FromInt32(inUse),
        ];
    }

    /// <summary>
    /// Matches <paramref name="configName"/> to a configuration option by exact
    /// name or unique prefix, skipping advanced options while they're hidden.
    /// Raises <strong>Msg 15123</strong> (no match) or <strong>Msg 15124</strong>
    /// (ambiguous prefix).
    /// </summary>
    private static int ResolveConfigurationOption(Simulation simulation, string configName)
    {
        var name = configName.Trim();
        var showAdvanced = simulation.ConfigurationInUse(ShowAdvancedOptionsConfigurationId) != 0;
        var match = -1;
        var matches = 0;
        for (var i = 0; i < BuiltInResources.ConfigurationData.Length; i++)
        {
            var candidate = BuiltInResources.ConfigurationData[i].Name;
            if (BuiltInResources.ConfigurationData[i].IsAdvanced && !showAdvanced)
                continue;
            if (string.Equals(candidate, name, StringComparison.OrdinalIgnoreCase))
                return i;
            if (!candidate.StartsWith(name, StringComparison.OrdinalIgnoreCase))
                continue;
            match = i;
            matches++;
        }

        return matches switch
        {
            0 => throw SimulatedSqlException.ConfigurationOptionDoesNotExist(name),
            1 => match,
            _ => throw SimulatedSqlException.ConfigurationOptionNotUnique(name),
        };
    }

    private static (string? Name, int? Value) ParseSpConfigureArgs(List<ProcArgument> arguments)
    {
        string? name = null;
        int? value = null;
        var positional = 0;
        foreach (var arg in arguments)
        {
            if (arg.Name is null)
            {
                switch (positional++)
                {
                    case 0: name = ConfigureStringArg(arg); break;
                    case 1: value = ConfigureIntArg(arg); break;
                    default: break;
                }
                continue;
            }

            switch (arg.Name)
            {
                case var n when BuiltInToken.Equals(n, "configname"): name = ConfigureStringArg(arg); break;
                case var n when BuiltInToken.Equals(n, "configvalue"): value = ConfigureIntArg(arg); break;
                default: break;
            }
        }

        return (name, value);
    }

    private static string? ConfigureStringArg(ProcArgument arg) =>
        arg.IsDefault || arg.Value.IsNull ? null : arg.Value.CoerceTo(SqlType.NVarchar).AsString;

    private static int? ConfigureIntArg(ProcArgument arg) =>
        arg.IsDefault || arg.Value.IsNull ? null : ScalarArguments.CoerceProcedureParameter(arg.Value, SqlType.Int32);
}
