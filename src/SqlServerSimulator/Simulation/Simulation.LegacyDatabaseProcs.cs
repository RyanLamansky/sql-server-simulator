using SqlServerSimulator.Parser;
using SqlServerSimulator.Parser.Expressions;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    private static readonly SystemProcedureParameter[] DbCmptLevelParameters =
    [
        new("dbname", SqlType.NVarchar, 128, SqlValue.Null(SqlType.NVarchar)),
        new("new_cmptlevel", SqlType.TinyInt, 0, SqlValue.Null(SqlType.TinyInt)),
    ];

    private static readonly SystemProcedureParameter[] RenameDbParameters =
    [
        new("dbname", SqlType.NVarchar, 128),
        new("newname", SqlType.NVarchar, 128),
    ];

    /// <summary>
    /// <c>sp_dbcmptlevel [@dbname [, @new_cmptlevel]]</c>, the pre-2005 spelling
    /// of <c>ALTER DATABASE … SET COMPATIBILITY_LEVEL</c> old install scripts
    /// call: with no database it lists the valid levels (Msg 15048 at class 0),
    /// with no level it reports the current one (Msg 15054), and a missing
    /// database is Msg 15010, a level outside 100 through 170 Msg 15416 and a
    /// call inside a transaction Msg 15002 — each from real's line in the
    /// procedure and returning 1 (probed 2026-10-15 against SQL Server 2025).
    /// Real's procedure goes on past the first two, sending a blank line and
    /// then the database list or the valid levels, which aren't sent here:
    /// a system procedure's error ends it.
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpDbCmptLevel(BatchContext batch, string calledAs, string? returnCode)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;
        var values = BindSystemProcedureArguments("sp_dbcmptlevel", calledAs, arguments, DbCmptLevelParameters);
        if (values[0].IsNull)
        {
            QueueProcedureMessage(batch, calledAs, 15048, SimulatedSqlException.InvalidCompatibilityLevel().Message, 42);
            SetReturnCode(batch, returnCode, 0);
            yield break;
        }

        var name = values[0].AsString;
        if (!this.Databases.TryGetValue(name, out var database))
            throw AtSystemProcedureLine(calledAs, SimulatedSqlException.HelpDatabaseDoesNotExist(name), 54);

        if (values[1].IsNull)
        {
            QueueProcedureMessage(batch, calledAs, 15054, $"The current compatibility level is {(int)database.CompatibilityLevel}.", 69);
            SetReturnCode(batch, returnCode, 0);
            yield break;
        }

        var level = values[1].CoerceTo(SqlType.TinyInt).AsByte;
        if (level is not (100 or 110 or 120 or 130 or 140 or 150 or 160 or 170))
            throw AtSystemProcedureLine(calledAs, SimulatedSqlException.DbCmptLevelUsage(), 77);
        if (batch.Connection.CurrentTransaction is not null)
            throw AtSystemProcedureLine(calledAs, SimulatedSqlException.ProcedureCannotRunInTransaction("sp_dbcmptlevel"), 97);
        foreach (var outcome in this.RunStatements(batch, [$"alter database {QuoteIdentifier(name)} set compatibility_level = {level}"]))
            yield return outcome;
        SetReturnCode(batch, returnCode, 0);
    }

    private static readonly SystemProcedureParameter[] VardecimalParameters =
    [
        new("dbname", SqlType.NVarchar, 128, SqlValue.Null(SqlType.NVarchar)),
        new("vardecimal_storage_format", SqlType.Varchar, 3, SqlValue.Null(SqlType.Varchar)),
    ];

    private static readonly SqlType[] VardecimalSchema = [SqlType.SystemName, VarcharSqlType.Get(3, Collation.Baseline, Coercibility.Implicit)];

    private static readonly string[] VardecimalColumnNames = ["Database Name", "Vardecimal State"];

    /// <summary>
    /// <c>sp_db_vardecimal_storage_format [@dbname [, @vardecimal_storage_format]]</c>,
    /// a 2005 setting every user database has had on since, which the
    /// database scripts SSMS generates still turn on: setting it changes
    /// nothing, and without a value it reports one database's state or
    /// every one's (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    private IEnumerable<SimulatedStatementOutcome> InvokeSpDbVardecimalStorageFormat(BatchContext batch, string calledAs, string? returnCode)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;
        var values = BindSystemProcedureArguments("sp_db_vardecimal_storage_format", calledAs, arguments, VardecimalParameters);
        var named = values[0].IsNull ? null : values[0].AsString;
        if (named is not null && !this.Databases.ContainsKey(named))
            throw AtSystemProcedureLine(calledAs, SimulatedSqlException.HelpDatabaseDoesNotExist(named), 29);
        if (named is null || values[1].IsNull)
        {
            var rows = new List<SqlValue[]>();
            foreach (var (database, _) in DbId.DatabasesWithIds(this))
            {
                if (named is null || this.Databases[named] == database)
                    rows.Add([SqlValue.FromSystemName(database.Name), SqlValue.FromString(VardecimalSchema[1], IsSystemDatabaseName(database.Name) ? "OFF" : "ON")]);
            }
            yield return new SimulatedSqlResultSet(VardecimalSchema, VardecimalColumnNames, rows);
        }
        else if (!BuiltInToken.EqualsAny(values[1].AsString, "ON", "OFF"))
        {
            throw AtSystemProcedureLine(calledAs, SimulatedSqlException.RaiserrorTypeMismatch(1), 39);
        }
        else if (IsSystemDatabaseName(named))
        {
            throw AtSystemProcedureLine(calledAs, SimulatedSqlException.VardecimalInSystemDatabase(named), 65);
        }
        SetReturnCode(batch, returnCode, 0);
    }

    /// <summary>
    /// <c>sp_renamedb @dbname, @newname</c>: <c>sp_rename</c>'s database form
    /// — the rename <c>ALTER DATABASE … MODIFY NAME</c> makes, with its Msg
    /// 5021 notice — attributing its own refusals to the procedure as called.
    /// </summary>
    private static IEnumerable<SimulatedStatementOutcome> InvokeSpRenameDb(BatchContext batch, string calledAs)
    {
        var arguments = ParseExecArguments(batch.Parser, batch);
        if (batch.IsSkipping)
            yield break;
        var values = BindSystemProcedureArguments("sp_renamedb", calledAs, arguments, RenameDbParameters);
        RenameDatabase(batch, RequireValidName(values[0]), RequireValidName(values[1]), calledAs);
    }

    /// <summary>An informational message a procedure sends from its own line.</summary>
    private static void QueueProcedureMessage(BatchContext batch, string calledAs, int number, string message, int line)
    {
        var info = batch.InfoMessage(@class: 10, state: 1, number: number, message: message);
        info.LineNumber = line;
        info.Procedure = calledAs;
        batch.Connection.PendingMessages.Enqueue(info);
    }
}
