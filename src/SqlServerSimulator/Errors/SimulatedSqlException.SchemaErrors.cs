using System.Globalization;
using SqlServerSimulator.Parser;

namespace SqlServerSimulator;

partial class SimulatedSqlException
{
    /// <summary>
    /// Mimics SQL Server error 1701: a CREATE or ALTER TABLE whose smallest
    /// row can never fit within the per-row size limit (8060 bytes), naming
    /// that size and its overhead (probed 2026-10-01 against SQL Server 2025).
    /// It ends the batch and the transaction (probed 2026-12-31).
    /// </summary>
    internal static SimulatedSqlException RowSizeExceedsMaximum(string tableName, int minimum, int overhead, int max) =>
        new($"Creating or altering table '{tableName}' failed because the minimum row size would be {minimum}, including {overhead} bytes of internal overhead. This exceeds the maximum allowable table row size of {max} bytes.", 1701, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 15048: the integer supplied to
    /// <c>SET COMPATIBILITY_LEVEL</c> is not one of the supported values.
    /// </summary>
    /// <remarks>
    /// The valid-values list and exact phrasing are version-dependent: SQL
    /// Server periodically drops the oldest legacy modes as new releases
    /// add a higher level. The text here was validated against SQL Server
    /// 2025 (compatibility level 170); future releases may need the list
    /// updated to drop earlier values.
    /// </remarks>
    internal static SimulatedSqlException InvalidCompatibilityLevel() =>
        new($"Valid values of the database compatibility level are 100, 110, 120, 130, 140, 150, 160 or 170.", 15048, 16, 1);

    /// <summary>Mimics SQL Server error 15416: <c>sp_dbcmptlevel</c> given a level outside the valid ones (probed 2026-10-15 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DbCmptLevelUsage() =>
        new("Usage: sp_dbcmptlevel [dbname [, compatibilitylevel]]", 15416, 16, 1);

    /// <summary>
    /// Msg 2714, an object name already taken. The state names the kind of
    /// object being created — 6 for a table or schema, 3 for a view, procedure
    /// or function, 2 for a trigger, 8 for a sequence or synonym and 5 for a
    /// constraint, which <see cref="ConstraintNameTaken"/> raises — and the name
    /// is the leaf, but for a sequence or synonym as the statement wrote it
    /// (probed 2026-09-24 against SQL Server 2025).
    /// Raised at run time it ends the batch as an error does under
    /// <c>SET XACT_ABORT ON</c>, whatever the option says — probed the same day
    /// for every kind but the two <see cref="NameTakenEndingOnlyStatement"/>
    /// covers.
    /// </summary>
    internal static SimulatedSqlException ThereIsAlreadyAnObject(string name, byte state = 6) =>
        new($"There is already an object named '{name}' in the database.", 2714, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Msg 2714 for <c>CREATE SYNONYM</c> (state 8), <c>CREATE SCHEMA</c>
    /// (state 6, followed there by Msg 2759) and <c>CREATE EVENT
    /// NOTIFICATION</c> (state 21, probed 2026-10-20), which unlike the other objects'
    /// end only their statement and leave the transaction committable (probed
    /// 2026-09-24 against SQL Server 2025) — and for a temp table a batch
    /// creates twice (state 1), a compile error, so nothing the batch holds
    /// has run and a dynamic batch's caller goes on (probed 2026-09-26).
    /// </summary>
    internal static SimulatedSqlException NameTakenEndingOnlyStatement(string name, byte state) =>
        new($"There is already an object named '{name}' in the database.", 2714, 16, state);

    /// <summary>
    /// Msg 2714 state 5 for a constraint whose explicit name another object in
    /// the schema holds — another constraint, or a table, view or any other
    /// object, since they share one namespace — followed by Msg 1750 (probed
    /// 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ConstraintNameTaken(string name) =>
        FollowedByConstraintNotCreated(ThereIsAlreadyAnObject(name, state: 5));

    /// <summary>
    /// Mimics SQL Server error 8168: one <c>CREATE TABLE</c> names two of its
    /// constraints alike (probed 2026-09-24 against SQL Server 2025), state 0;
    /// two of its inline indexes alike are state 1 (probed 2026-10-06).
    /// </summary>
    internal static SimulatedSqlException DuplicateNameInStatement(string name, byte state = 0) =>
        new($"Cannot create, drop, enable, or disable more than one constraint, column, index, or trigger named '{name}' in this context. Duplicate names are not allowed.", 8168, 16, state) { RefusedRecompilingDeferred = true };

    /// <summary>The Msg 1750 alone, as a <c>CATCH</c> reads a <see cref="CaughtAsConstraintNotCreated"/>.</summary>
    internal static SimulatedSqlException ConstraintNotCreated => new("Could not create constraint or index. See previous errors.", 1750, 16, 0);

    /// <summary>
    /// Pairs <paramref name="error"/> with the Msg 1750 real sends after every
    /// failure to create a constraint or index — a name collision, a duplicate
    /// key, an unmatched or ill-typed foreign key, a second primary key or
    /// <c>ROWGUIDCOL</c> — as one exception, whose batch-ending behavior is
    /// <paramref name="error"/>'s. The trailer's state varies by the failure
    /// (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    /// <remarks>
    /// The pair ends the batch whatever the first error's own class: nothing
    /// after a refused constraint runs (probed 2026-10-01 against SQL Server
    /// 2025 for Msg 1505, 1711, 1761, 1785 and 2714).
    /// </remarks>
    internal static SimulatedSqlException FollowedByConstraintNotCreated(SimulatedSqlException error, byte state = 1) =>
        FollowedBy(error, new("Could not create constraint or index. See previous errors.", 1750, 16, state), endsBatch: true);

    /// <summary>
    /// The pair for a constraint real refuses compiling the statement, from
    /// the table's definition alone — a key, a reference or a default over a
    /// column that doesn't exist, a second primary key or default: it ends the
    /// batch, or the <c>EXEC</c>'s, past a <c>TRY</c> in its own scope, and
    /// leaves the transaction as it was (probed 2026-10-19 and 2026-12-30
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ConstraintRefusedCompiling(SimulatedSqlException error)
    {
        var pair = FollowedBy(error, new("Could not create constraint or index. See previous errors.", 1750, 16, 0));
        pair.RefusedRecompilingDeferred = true;
        return pair;
    }

    /// <summary>This error as one of the statement's own compile, which ends the batch past a <c>TRY</c> in its scope and leaves the transaction as it was.</summary>
    internal SimulatedSqlException RefusedCompiling()
    {
        this.RefusedRecompilingDeferred = true;
        return this;
    }

    /// <summary>
    /// Pairs <paramref name="error"/> with the Msg 3727 real sends after a
    /// constraint drop it refuses — a name that isn't a constraint (Msg 3728),
    /// or a key a foreign key references (Msg 3725) — probed 2026-09-24
    /// against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException FollowedByConstraintNotDropped(SimulatedSqlException error) =>
        FollowedBy(error, new("Could not drop constraint. See previous errors.", 3727, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 3748, then Msg 3727: <c>DROP CONSTRAINT … WITH
    /// (MAXDOP = …)</c> or <c>MOVE TO</c> names a nonclustered key constraint
    /// (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DropNonClusteredWithClusteredClause(string constraintName) =>
        FollowedByConstraintNotDropped(new($"Cannot drop non-clustered index '{constraintName}' using drop clustered index clause.", 3748, 16, 2));

    /// <summary>Mimics SQL Server error 1917: <c>CREATE INDEX … WITH (ONLINE = ON)</c> on a local temporary table.</summary>
    internal static SimulatedSqlException TemporaryTableIndexBuiltOnline() =>
        new("Cannot create, rebuild or drop an index on a local temporary table online. Perform the index operation offline.", 1917, 16, 1);

    /// <summary>Mimics SQL Server error 11426: <c>ALTER COLUMN … WITH (ONLINE = ON)</c> on a local temporary table.</summary>
    internal static SimulatedSqlException TemporaryTableColumnAlteredOnline() =>
        new("Cannot alter a column on a local temporary table online. Perform the alter operation offline.", 11426, 16, 1);

    /// <summary>Mimics SQL Server error 1758: an <c>ALTER TABLE … DROP</c> of several things, one <c>WITH (ONLINE = ON)</c>.</summary>
    internal static SimulatedSqlException OnlineChangeStandsAlone() =>
        new("Only a single constraint can be added or dropped online with no other operations in the same statement.", 1758, 16, 1);

    /// <summary>
    /// Pairs <paramref name="error"/> with the Msg 5069 real sends after an
    /// <c>ALTER DATABASE</c> fails running rather than parsing: its target
    /// refused (Msg 5011), a read-only database (Msg 3906) or a system
    /// database's Query Store (Msg 12438). A value the statement's own grammar
    /// rules out, such as an unknown compatibility level (Msg 15048), gets none
    /// (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FollowedByAlterDatabaseFailed(SimulatedSqlException error) =>
        FollowedBy(error, new("ALTER DATABASE statement failed.", 5069, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 5083: an <c>ALTER DATABASE … SET
    /// ALLOW_SNAPSHOT_ISOLATION</c> with a termination clause (<c>WITH NO_WAIT</c>
    /// / <c>ROLLBACK …</c>), which every other probed option accepts (probed
    /// 2026-09-24 against SQL Server 2025). Real follows it with Msg 5069.
    /// </summary>
    internal static SimulatedSqlException TerminationWithVersioningChange() =>
        new("The termination option is not supported when making versioning state changes.", 5083, 16, 1);

    /// <summary>
    /// Pairs <paramref name="error"/> with the Msg 225 real sends after an
    /// alias type's base type is refused (probed 2026-09-24 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException FollowedByUdtParametersInvalid(SimulatedSqlException error, string typeName) =>
        FollowedBy(error, new($"The parameters supplied for the UDT \"{typeName}\" are not valid.", 225, 16, 1) { TerminatesBatch = true });

    /// <summary>
    /// Msg 2724 for <c>CREATE TYPE … FROM char</c> and its kin: a base type
    /// written without the length it needs (state 1), or with a second
    /// argument it takes none of (state 4, state 5 for the fractional-second
    /// types). Real follows it with Msg 225.
    /// </summary>
    internal static SimulatedSqlException AliasBaseNeedsLength(string baseType, byte state = 1) =>
        new($"Parameter or variable '{baseType}' has an invalid data type.", 2724, 16, state);

    /// <summary>
    /// Mimics SQL Server error 159: a one-part <c>DROP INDEX</c> name with no
    /// <c>ON table</c> (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DropIndexNeedsTableAndIndex() =>
        new("Must specify the table name and index name for the DROP INDEX statement.", 159, 15, 1);

    /// <summary>
    /// Pairs a view's or inline function's body binder error — a missing
    /// object (Msg 208), column (Msg 207) or qualifier (Msg 4104) — with the
    /// Msg 4413 real sends after
    /// it, naming only the outermost view a nested reference passed through,
    /// so an inner view's trailer is replaced rather than repeated (probed
    /// 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FollowedByViewBindingFailure(SimulatedSqlException error, Parser.MultiPartName writtenName, string moduleName)
    {
        List<SimulatedError> entries = [.. error.Errors.Where(entry => entry.Number != 4413)];
        // The body's own error names the module it bound in, the innermost
        // one when they nest; the trailer names the reference as written, and
        // a schema-qualified one at line 12 (probed 2026-09-26 against SQL
        // Server 2025).
        foreach (var entry in entries)
        {
            if (entry.Procedure.Length == 0)
                entry.Procedure = moduleName;
        }
        var trailer = new SimulatedSqlException($"Could not use view or function '{writtenName.Written}' because of binding errors.", 4413, 16, 1);
        if (writtenName.Count < 2)
            return BindingWithBatch(FollowedBy(FromErrors(entries), trailer));
        // When every body entry already carries the line it bound at — a
        // missing qualified object's 12 — the whole report is pinned, so a
        // procedure body adds no offset to it; an entry still waiting for the
        // statement's line (a missing column's) leaves the trailer's 12 to be
        // offset as the statement's is.
        if (entries.TrueForAll(static entry => entry.LineNumber != 0))
            return BindingWithBatch(FollowedBy(FromErrors(entries), trailer).PinLine(12, keepStamped: true));
        trailer.Errors[0].LineNumber = 12;
        return BindingWithBatch(FollowedBy(FromErrors(entries), trailer));

        // The body binds as the statement compiles, so its missing object
        // refuses the batch there rather than deferring with the statement
        // (probed 2026-10-19 against SQL Server 2025).
        SimulatedSqlException BindingWithBatch(SimulatedSqlException report)
        {
            report.BindsWithBatch = true;
            // Kept, or each query reading ahead to its FROM would bind the
            // module twice, at every level of a chain of them.
            report.RaisedByFromInOrder = error.RaisedByFromInOrder;
            return report;
        }
    }

    /// <summary>
    /// One exception carrying <paramref name="error"/>'s entries then
    /// <paramref name="trailer"/>'s, whose batch-ending behavior is
    /// <paramref name="error"/>'s, or the batch's end when
    /// <paramref name="endsBatch"/>; a <c>CATCH</c> reads the trailer, the
    /// last entry, as real's does.
    /// </summary>
    private static SimulatedSqlException FollowedBy(SimulatedSqlException error, SimulatedSqlException trailer, bool endsBatch = false)
    {
        List<SimulatedError> entries = [.. error.Errors, .. trailer.Errors];
        return new(string.Join(Environment.NewLine, entries.Select(entry => entry.Message)), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(entries))
        {
            AbortsAsUnderXactAbort = endsBatch || error.AbortsAsUnderXactAbort,
            TerminatesBatch = trailer.TerminatesBatch,
        };
    }

    /// <summary>
    /// Mimics SQL Server error 2010: an <c>ALTER</c> (or the ALTER leg of a
    /// <c>CREATE OR ALTER</c>) names an existing object whose kind differs
    /// from the statement's own verb — <c>ALTER VIEW</c> over a table,
    /// <c>ALTER FUNCTION</c> over a procedure, or an <c>ALTER FUNCTION</c>
    /// that would change the function's own kind (scalar ↔ inline TVF ↔
    /// multi-statement TVF). Probe-confirmed against SQL Server 2025
    /// (2026-07-31): Class 16 State 1, and the name echoes what the statement
    /// wrote (an unqualified reference stays unqualified; brackets are
    /// stripped).
    /// </summary>
    internal static SimulatedSqlException CannotAlterIncompatibleObjectType(MultiPartName name) =>
        new($"Cannot perform alter on '{name}' because it is an incompatible object type.", 2010, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 166: a name carrying a database prefix, the
    /// current database's included, where <paramref name="statement"/> takes
    /// none. Real names a module's <c>CREATE</c>, <c>ALTER</c> and <c>CREATE OR
    /// ALTER</c> alike <c>CREATE/ALTER VIEW</c> and so on (probed against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException NameMayNotBeDatabaseQualified(string statement) =>
        new($"'{statement}' does not allow specifying the database name as a prefix to the object name.", 166, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 117: an object name carries more prefixes than
    /// the statement allows — a four-part (server-qualified) name where at
    /// most <c>database.schema</c> is legal.
    /// </summary>
    internal static SimulatedSqlException TooManyNamePrefixes(MultiPartName name, int maximum) => TooManyNamePrefixes(name.ToString(), maximum);

    /// <summary>
    /// Msg 117 at state 2 for a variable's type name written with more than a
    /// schema prefix (probed 2026-10-11 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TooManyTypeNamePrefixes(string name) =>
        new($"The type name '{name}' contains more than the maximum number of prefixes. The maximum is 1.", 117, 15, 2);

    /// <summary><see cref="TooManyTypeNamePrefixes"/> of an <c>xml schema collection</c> (probed 2027-01-01 against SQL Server 2025).</summary>
    internal static SimulatedSqlException TooManyXmlSchemaCollectionNamePrefixes(MultiPartName name) =>
        new($"The xml schema collection name '{name}' contains more than the maximum number of prefixes. The maximum is 1.", 117, 15, 2);

    /// <summary>Msg 117 of a queue named with a server prefix (probed 2027-01-01 against SQL Server 2025).</summary>
    internal static SimulatedSqlException TooManyQueueNamePrefixes(MultiPartName name) =>
        new($"The queue name '{name}' contains more than the maximum number of prefixes. The maximum is 2.", 117, 15, 1);

    /// <inheritdoc cref="TooManyNamePrefixes(MultiPartName, int)"/>
    internal static SimulatedSqlException TooManyNamePrefixes(string name, int maximum) =>
        new($"The object name '{name}' contains more than the maximum number of prefixes. The maximum is {maximum}.", 117, 15, 1);

    /// <summary>
    /// Msg 117 for an <c>ALTER TABLE</c> target naming a server, at
    /// <paramref name="nameLine"/>, followed — when the statement goes on to a
    /// column of its own (<c>ADD c</c>, <c>ALTER COLUMN c</c>, <c>DROP COLUMN
    /// c</c>), the <paramref name="column"/> name — by Msg 102 near that name
    /// at its own line (probed 2026-10-16 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AlterTableNameNamesServer(MultiPartName name, int nameLine, Token? column)
    {
        var tooMany = TooManyNamePrefixes(name.Written, 2);
        tooMany.Errors[0].LineNumber = nameLine;
        if (column is null)
            return tooMany;
        var nearColumn = SyntaxErrorNear(column);
        nearColumn.Errors[0].LineNumber = column.LineNumber;
        return FollowedBy(tooMany, nearColumn);
    }

    /// <summary>
    /// Mimics SQL Server error 7202: an <c>OPENQUERY</c> (or four-part name)
    /// references a linked-server name that isn't registered in
    /// <c>sys.servers</c>. Wording probe-confirmed against SQL Server 2025;
    /// Class 11 State 2, which a caller passing a NULL name may make 1.
    /// </summary>
    internal static SimulatedSqlException LinkedServerNotFound(string serverName, byte state = 2) =>
        new($"Could not find server '{serverName}' in sys.servers. Verify that the correct server name was specified. If necessary, execute the stored procedure sp_addlinkedserver to add the server to sys.servers.", 7202, 11, state);

    /// <summary>
    /// Mimics SQL Server error 911: <c>USE &lt;db&gt;</c> targets a database
    /// that doesn't exist in this <see cref="Simulation"/>. Wording
    /// probe-confirmed against SQL Server 2025: literal database name in
    /// single quotes, full sentence with the "Make sure that the name is
    /// entered correctly." suffix. Class 16 State 1. A <c>USE</c>'s
    /// (<paramref name="endsBatch"/>) met running a dynamic batch acts as under
    /// <c>XACT_ABORT</c>: the caller's batch ends and its transaction rolls
    /// back unless a <c>TRY</c> around the call catches it (probed 2026-10-02
    /// against SQL Server 2025), as does an <c>EXEC</c> naming one, at state 4
    /// (probed 2026-12-30).
    /// </summary>
    internal static SimulatedSqlException DatabaseDoesNotExist(string databaseName, bool endsBatch = false, byte state = 1) =>
        new($"Database '{databaseName}' does not exist. Make sure that the name is entered correctly.", 911, 16, state) { AbortsAsUnderXactAbort = endsBatch };

    /// <summary>
    /// Mimics SQL Server error 2702: a <c>CREATE</c>, <c>ALTER</c> or
    /// <c>TRUNCATE TABLE</c> or a <c>SELECT … INTO</c> names its table in a
    /// database that isn't there. It ends the batch it is compiled for and
    /// leaves a caller's going, its transaction open (probed 2027-01-01
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NamedDatabaseMissing(string databaseName, byte state = 2) =>
        new($"Database '{databaseName}' does not exist.", 2702, 16, state);

    /// <summary>
    /// Mimics SQL Server error 5011: <c>ALTER DATABASE &lt;name&gt;</c> names a
    /// database this <see cref="Simulation"/> doesn't host. Wording
    /// probe-confirmed against SQL Server 2025 (severity 14, state 5), where a
    /// trailing Msg 5069 (<c>ALTER DATABASE statement failed.</c>) follows it —
    /// the simulator surfaces the informative first error alone, the same
    /// stance it takes on the Msg 300 / 297 pair.
    /// </summary>
    internal static SimulatedSqlException CannotAlterDatabase(string databaseName) =>
        new($"User does not have permission to alter database '{databaseName}', the database does not exist, or the database is not in a state that allows access checks.", 5011, 14, 5);

    /// <summary>
    /// Mimics SQL Server error 15309: <c>ALTER DATABASE … SET TRUSTWORTHY</c>
    /// names <c>model</c> or <c>tempdb</c>, whose trustworthy state real pins
    /// (<c>master</c> and <c>msdb</c> both accept the option). Probe-confirmed
    /// against SQL Server 2025 — class 16 state 1, with a trailing Msg 5069 the
    /// simulator omits like every other ALTER DATABASE failure.
    /// </summary>
    internal static SimulatedSqlException CannotAlterTrustworthyState() =>
        new("Cannot alter the trustworthy state of the model or tempdb databases.", 15309, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 5600: <c>ALTER DATABASE … SET DB_CHAINING</c>
    /// names <c>master</c>, <c>model</c> or <c>tempdb</c>, whose chaining state
    /// real pins on (<c>msdb</c>, also chained by default, accepts the option).
    /// Probe-confirmed against SQL Server 2025 — class 16 state 2, raised for
    /// either value asked for, with a trailing Msg 5069 the simulator omits.
    /// </summary>
    internal static SimulatedSqlException CannotSetCrossDatabaseChaining() =>
        new("The Cross Database Chaining option cannot be set to the specified value on the specified database.", 5600, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 3906: a write reached a database whose access
    /// mode is <c>READ_ONLY</c>. Probe-confirmed against SQL Server 2025
    /// (2026-08-04, states re-probed 2026-08-08) — class 16, with the database
    /// name in double quotes, and the identical wording for DML and DDL alike.
    /// Real names the database that would have been written, so a three-part
    /// write out of another session database reports the target's name. The
    /// state is 1 everywhere but <c>ALTER TABLE</c>, whose every sub-action
    /// (ADD / DROP / ALTER COLUMN / ADD / DROP CONSTRAINT / CHECK / NOCHECK /
    /// REBUILD) reports state 12.
    /// </summary>
    /// <remarks>
    /// Real follows the <c>ALTER DATABASE</c> refusal with a trailing Msg 5069,
    /// which the simulator flattens the way it flattens the other ALTER
    /// DATABASE failures above.
    /// </remarks>
    internal static SimulatedSqlException DatabaseIsReadOnly(string databaseName, byte state = 1) =>
        new($"Failed to update database \"{databaseName}\" because the database is read-only.", 3906, 16, state);

    /// <summary>
    /// Mimics SQL Server error 7690: a full-text statement ran against a
    /// read-only database. Real reports the full-text subsystem's own error
    /// here rather than the Msg 3906 every other statement takes, and states
    /// the statement: <c>CREATE FULLTEXT CATALOG</c> 100, <c>DROP FULLTEXT
    /// CATALOG</c> 102, <c>CREATE FULLTEXT INDEX</c> 103, <c>DROP FULLTEXT
    /// INDEX</c> 105 (probe-confirmed against SQL Server 2025, 2026-08-08).
    /// </summary>
    internal static SimulatedSqlException FullTextOperationOnReadOnlyDatabase(byte state) =>
        new("Full-text operation failed because database is read only.", 7690, 16, state);

    /// <summary>Mimics SQL Server error 5082: <c>ALLOW_SNAPSHOT_ISOLATION</c> and <c>READ_COMMITTED_SNAPSHOT</c> in one <c>ALTER DATABASE … SET</c> list (probed 2026-12-28 against SQL Server 2025).</summary>
    internal static SimulatedSqlException VersioningChangeWithAnotherState(string databaseName) =>
        new($"Cannot change the versioning state on database \"{databaseName}\" together with another database state.", 5082, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 5062: one <c>ALTER DATABASE … SET</c> list
    /// names two options that set the same state, such as two of the Service
    /// Broker switches; <paramref name="option"/> is the second. Raised while
    /// the batch compiles. State 5 for those, 3 for two access modes, user
    /// access modes or states, and 1 for an option given two values (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DatabaseOptionConflicts(string option, byte state) =>
        new($"The option \"{option}\" conflicts with another requested option. The options cannot both be requested at the same time.", 5062, 16, state);

    /// <summary>
    /// Mimics SQL Server error 5058: <c>ALTER DATABASE … SET</c> names an
    /// option that database pins — <c>READ_ONLY</c> / <c>READ_WRITE</c> on
    /// <c>master</c> or <c>tempdb</c>. Probe-confirmed against SQL Server 2025
    /// (2026-08-04): class 16, state <strong>5</strong> for <c>master</c> and
    /// <strong>4</strong> for <c>tempdb</c>, echoing the option asked for.
    /// <c>model</c> and <c>msdb</c> both accept it.
    /// </summary>
    internal static SimulatedSqlException OptionCannotBeSetInDatabase(string option, string databaseName) =>
        OptionCannotBeSetInDatabase(option, databaseName, Collation.Baseline.Equals(databaseName, Simulation.TempdbDatabaseName) ? (byte)4 : (byte)5);

    /// <summary>
    /// Msg 5058 at the state real gives <paramref name="option"/>, which
    /// varies by option (probed 2026-10-09 against SQL Server 2025:
    /// HONOR_BROKER_PRIORITY 10, MIXED_PAGE_ALLOCATION 9, SUPPLEMENTAL_LOGGING
    /// 2 in <c>master</c> and 1 in <c>tempdb</c>).
    /// </summary>
    internal static SimulatedSqlException OptionCannotBeSetInDatabase(string option, string databaseName, byte state) =>
        new($"Option '{option}' cannot be set in database '{databaseName}'.", 5058, 16, state);

    /// <summary>
    /// Mimics SQL Server error 12807: an <c>ALTER DATABASE … SET</c> option
    /// only a contained database takes, named in lower case whatever its
    /// spelling (probed 2026-10-09 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OptionNeedsContainedDatabase(string option) =>
        new($"The option '{option}' cannot be set on non-contained database.", 12807, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 12824: <c>ALTER DATABASE … SET CONTAINMENT =
    /// PARTIAL</c> or <c>CREATE DATABASE … CONTAINMENT = PARTIAL</c> while the
    /// server option is off, naming the verb (probed 2026-10-09 against
    /// SQL Server 2025; the double space is real's).
    /// </summary>
    internal static SimulatedSqlException ContainedDatabaseAuthenticationRequired(string verb = "alter") =>
        new($"The sp_configure value 'contained database authentication' must be set to 1 in order to {verb} a contained database.  You may need to use RECONFIGURE to set the value_in_use.", 12824, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 12808: <c>CREATE DATABASE … WITH</c> an option
    /// only a contained database takes, on one created with containment NONE,
    /// named in lower case (probed 2026-10-15 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OptionNeedsContainment(string option) =>
        new($"The option '{option}' cannot be set on a database while containment is being set to NONE.", 12808, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1829: <c>CREATE DATABASE … FOR ATTACH</c> or
    /// <c>FOR ATTACH_REBUILD_LOG</c> with no file list (probed 2026-10-15
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AttachNeedsPrimaryFile() =>
        new("The FOR ATTACH option requires that at least the primary file be specified.", 1829, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 22487: a Synapse statement — <c>CREATE</c>,
    /// <c>ALTER</c> or <c>DROP WORKLOAD CLASSIFIER</c> — raised while the
    /// batch compiles (probed 2026-10-15 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SynapseOnlyStatement(string statement) =>
        new($"{statement} is allowed only when connected to Synapse frontend.", 22487, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 33106: <c>ALTER DATABASE … SET ENCRYPTION</c>
    /// on a database with no database encryption key (probed 2026-10-09
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NoDatabaseEncryptionKey() =>
        new("Cannot change database encryption state because no database encryption key is set.", 33106, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 942: a reference to an offline database — a
    /// <c>USE</c>, a three-part name, a call into it — as the statement runs.
    /// It ends the batch past any <c>TRY</c> and rolls the transaction back
    /// (probed 2026-10-10 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DatabaseIsOffline(string databaseName) =>
        new($"Database '{databaseName}' cannot be opened because it is offline.", 942, 14, 4) { AbortsTransaction = true };

    /// <summary>
    /// Mimics SQL Server error 3908: a write that changes rows in a database in
    /// emergency mode. A <c>TRY</c> catches it; uncaught, it ends the batch
    /// and leaves an open transaction committable (probed 2026-10-10 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotBeginTransactionInEmergencyDatabase(string databaseName) =>
        new($"Could not run BEGIN TRANSACTION in database '{databaseName}' because the database is in emergency mode or is damaged and must be restarted.", 3908, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 5070: <c>ALTER DATABASE … SET</c> a new state
    /// <c>WITH NO_WAIT</c> while another session uses the database (probed
    /// 2026-10-10 against SQL Server 2025, which answers it after a wait of
    /// its own).
    /// </summary>
    internal static SimulatedSqlException DatabaseStateInUse(string databaseName) =>
        new($"Database state cannot be changed while other users are using the database '{databaseName}'", 5070, 16, 2);


    /// <summary>
    /// Mimics SQL Server error 15702: <c>ALTER DATABASE … SET
    /// AUTOMATIC_TUNING</c> on <c>master</c> or <c>tempdb</c> (probed
    /// 2026-10-09 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AutomaticTuningOnSystemDatabase(string databaseName) =>
        new($"Cannot perform action because Automatic Tuning cannot be enabled on system database {databaseName}.", 15702, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 33401: <c>ALTER DATABASE … SET FILESTREAM</c>
    /// on any system database (probed 2026-10-09 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FileStreamOptionsOnSystemDatabase(string databaseName) =>
        new($"FILESTREAM database options cannot be set on system databases such as '{databaseName}'.", 33401, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10770: <c>REMOTE_DATA_ARCHIVE = ON ( … )</c>
    /// without both a server and a credential, a compile error (probed
    /// 2026-10-09 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RemoteDataArchiveOptionsRequired() =>
        new("The SERVER option and one of CREDENTIAL or FEDERATED_SERVICE_ACCOUNT = ON options are required for setting REMOTE_DATA_ARCHIVE on a database.", 10770, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 190, which <c>ALTER DATABASE … SET
    /// TWO_DIGIT_YEAR_CUTOFF</c> raises for a year outside 1753–9999 (probed
    /// 2026-10-09 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidDateOrTimeInStatement() =>
        new("An invalid date or time was specified in the statement.", 190, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 12438: <c>ALTER DATABASE … SET QUERY_STORE</c>
    /// named <c>master</c> or <c>tempdb</c>, the two databases real refuses to
    /// host a Query Store on. Class 16 state 1, and — probe-confirmed against
    /// SQL Server 2025 (2026-08-08) — every form of the option raises it, the
    /// <c>= OFF</c> and <c>CLEAR</c> ones included, all wording the refusal as
    /// being about enabling. <c>model</c> and <c>msdb</c> accept the option.
    /// </summary>
    /// <remarks>
    /// Real follows it with a trailing Msg 5069, which the simulator flattens
    /// the way it flattens the other ALTER DATABASE failures here.
    /// </remarks>
    internal static SimulatedSqlException QueryStoreCannotBeEnabledOnSystemDatabase(string databaseName) =>
        new($"Cannot perform action because Query Store cannot be enabled on system database {databaseName}.", 12438, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15664: a <c>sp_set_session_context</c> call
    /// targeted a key previously set with <c>@read_only = 1</c> in this
    /// session. Wording probe-confirmed against SQL Server 2025. Class 16 State 1.
    /// </summary>
    internal static SimulatedSqlException SessionContextKeyIsReadOnly(string key) =>
        new($"Cannot set key '{key}' in the session context. The key has been set as read_only for this session.", 15664, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15666: an <c>sp_set_session_context</c> key that
    /// is empty or longer than 256 bytes (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException SessionContextKeyTooLong(string key) =>
        new($"Cannot set key '{key}' in the session context. The size of the key cannot exceed 256 bytes.", 15666, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15600 as <c>sp_set_session_context</c> raises it,
    /// naming the internal <c>sp_set_connection_context</c>: a MAX-typed or xml
    /// value, or a NULL or non-numeric <c>@read_only</c> (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidConnectionContextOption() =>
        new("An invalid parameter or option was specified for procedure 'sp_set_connection_context'.", 15600, 16, 1);

    /// <summary>
    /// Mimics SQL Server errors 16903 and 16914: <c>sp_set_session_context</c>
    /// given fewer than two arguments or more than three (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ConnectionContextParameterCount(bool tooMany) => tooMany
        ? new("The \"sp_set_connection_context\" procedure was called with too many parameters.", 16914, 16, 1)
        : new("The \"sp_set_connection_context\" procedure was called with an incorrect number of parameters.", 16903, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 225: the parameters supplied to a system
    /// procedure are not valid — raised here for a NULL / missing <c>@key</c>
    /// to <c>sp_set_session_context</c>. Class 16 State 1.
    /// </summary>
    internal static SimulatedSqlException InvalidProcedureParameters(string procedureName) =>
        new($"The parameters supplied for the procedure \"{procedureName}\" are not valid.", 225, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 225 for <c>TRIGGER_NESTLEVEL</c>: a trigger
    /// type other than <c>AFTER</c> / <c>IOT</c>, an event category other than
    /// <c>DML</c> / <c>DDL</c>, a type without a category, or <c>IOT</c> with
    /// <c>DDL</c>.
    /// </summary>
    internal static SimulatedSqlException TriggerNestLevelParametersNotValid() =>
        new("The parameters supplied for the built-in function \"Trigger_NestLevel\" are not valid.", 225, 16, 10);

    /// <summary>
    /// Mimics SQL Server error 2520: <c>DBCC SHRINKDATABASE(&lt;name&gt;)</c>
    /// names a database not present in this <see cref="Simulation"/>. Distinct
    /// from the <c>USE</c> path's Msg 911 — DBCC reports its own wording.
    /// Probe-confirmed against SQL Server 2025: Class 16, the "querying the
    /// sys.databases catalog view" suffix, state 12 from <c>SHRINKDATABASE</c>
    /// and 5 from the other DBCC commands.
    /// </summary>
    internal static SimulatedSqlException CouldNotFindDatabase(string databaseName, byte state = 12) =>
        new($"Could not find database '{databaseName}'. The database either does not exist, or was dropped before a statement tried to use it. Verify if the database exists by querying the sys.databases catalog view.", 2520, 16, state);

    /// <summary>
    /// Mimics SQL Server error 2501: <c>DBCC SHOW_STATISTICS</c> or
    /// <c>DBCC CHECKIDENT</c> could not resolve its first argument to a table or object. Probe-confirmed against
    /// SQL Server 2025: Class 16 State 45, and the name echoes the caller's raw
    /// (bracketed) input verbatim inside double quotes.
    /// </summary>
    internal static SimulatedSqlException CannotFindTableOrObject(string name) =>
        new($"Cannot find a table or object with the name \"{name}\". Check the system catalog.", 2501, 16, 45);

    /// <summary>
    /// Mimics SQL Server error 2767: <c>DBCC SHOW_STATISTICS</c> resolved the
    /// table but the named statistic isn't backed by any index on it. Probe-
    /// confirmed against SQL Server 2025: Class 16 State 1.
    /// </summary>
    internal static SimulatedSqlException CouldNotLocateStatistics(string statisticsName) =>
        new($"Could not locate statistics '{statisticsName}' in the system catalogs.", 2767, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2583: a <c>DBCC</c> statement given too few or
    /// too many parameters. Probed 2026-09-25 against SQL Server 2025 on
    /// <c>DBCC INPUTBUFFER</c>, state 3.
    /// </summary>
    internal static SimulatedSqlException DbccWrongParameterCount(byte state = 3) =>
        new("An incorrect number of parameters was given to the DBCC statement.", 2583, 16, state);

    /// <summary>
    /// Mimics SQL Server error 2532: a <c>DBCC</c> statement's <c>WITH</c>
    /// list names an option the command doesn't take. Probed 2026-09-25
    /// against SQL Server 2025 on <c>DBCC INPUTBUFFER … WITH TABLERESULTS</c>.
    /// </summary>
    internal static SimulatedSqlException DbccWithOptionNotValid(byte state = 1) =>
        new("One or more WITH options specified are not valid for this command.", 2532, 16, state);

    /// <summary>
    /// Mimics SQL Server error 2571: a <c>DBCC</c> command the session lacks
    /// the permission for — <c>DBCC INPUTBUFFER</c> of another session without
    /// <c>VIEW SERVER STATE</c>. Severity 14, state 10, probed 2026-09-25
    /// against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException DbccPermissionDenied(string userName, string command, byte state = 10) =>
        new($"User '{userName}' does not have permission to run DBCC {command}.", 2571, 14, state);

    /// <summary>
    /// Mimics SQL Server error 7955: <c>DBCC INPUTBUFFER</c> of a session id
    /// no session holds. State 1, probed 2026-10-04 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException InvalidSpidSpecified(long spid) =>
        new($"Invalid SPID {spid} specified.", 7955, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 7960: <c>DBCC INPUTBUFFER</c> naming a request
    /// id the session has no request under. Probed 2026-09-25 against SQL
    /// Server 2025.
    /// </summary>
    internal static SimulatedSqlException InvalidSpidOrBatchId(long spid, long batchId) =>
        new($"An invalid server process identifier (SPID) {spid} or batch ID {batchId} was specified.", 7960, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2560: a <c>DBCC</c> statement's parameter is
    /// unusable. Probe-confirmed against SQL Server 2025: state 9 for
    /// <c>DBCC SHOW_STATISTICS(NULL, NULL)</c>'s missing first parameter, 14
    /// for a <c>DBCC CHECKIDENT</c> reseed value outside the column's type.
    /// </summary>
    internal static SimulatedSqlException DbccParameterIsIncorrect(int parameterNumber, byte state = 9) =>
        new($"Parameter {parameterNumber} is incorrect for this DBCC statement.", 2560, 16, state);

    /// <summary>Mimics SQL Server error 112: a variable in a filtered index's or statistic's <c>WHERE</c>.</summary>
    internal static SimulatedSqlException VariablesNotAllowedInCreateIndex() => VariablesNotAllowed("CREATE INDEX");

    /// <summary>
    /// Mimics SQL Server error 112: a declared variable in a statement that
    /// takes none — a column's <c>DEFAULT</c>, <c>CHECK</c> or computed
    /// expression in <c>CREATE TABLE</c> (a table variable's <c>DECLARE</c>
    /// included) and <c>ALTER TABLE … ADD</c> (probed 2026-10-06 against SQL
    /// Server 2025). An undeclared one is still Msg 137.
    /// </summary>
    internal static SimulatedSqlException VariablesNotAllowed(string statement) =>
        new($"Variables are not allowed in the {statement} statement.", 112, 15, 4);

    /// <summary>
    /// Mimics SQL Server error 10620: a filtered index's or statistic's
    /// <c>WHERE</c> compares a column with a literal NULL.
    /// </summary>
    internal static SimulatedSqlException FilterComparesToNullLiteral(bool statistics, string objectName, string tableName) =>
        new($"Filtered {(statistics ? "statistics" : "index")} '{objectName}' cannot be created on table '{tableName}' because the filter expression contains a comparison with a literal NULL value. Rewrite the comparison to use the IS [NOT] NULL comparison operator to test for NULL values.", 10620, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10735 for a filtered statistic's WHERE clause
    /// (probed 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IncorrectFilteredStatisticsWhereClause(string statisticsName, string tableName) =>
        new($"Incorrect WHERE clause for filtered statistics '{statisticsName}' on table '{tableName}'.", 10735, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10735: a filtered index's WHERE clause isn't an
    /// AND of column-against-constant comparisons (probed 2026-09-24 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IncorrectFilteredIndexWhereClause(string indexName, string tableName) =>
        new($"Incorrect WHERE clause for filtered index '{indexName}' on table '{tableName}'.", 10735, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 7997: <c>DBCC CHECKIDENT</c> named a table with
    /// no identity column (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NoIdentityColumn(string tableName) =>
        new($"'{tableName}' does not contain an identity column.", 7997, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2760: a statement referenced a schema that
    /// doesn't exist (or whose principal the caller can't access). Probe-
    /// confirmed wording — real SQL Server uses the same Msg / wording for
    /// <c>CREATE TABLE missingschema.t</c>, <c>CREATE SCHEMA dbo</c> (when
    /// targeting a built-in / reserved schema), and a few other lookups.
    /// Uncaught it ends the batch and its transaction, and a TRY catching it
    /// has the transaction doomed (probed 2027-01-01 against SQL Server 2025)
    /// — but it ends only the statement for <c>CREATE SYNONYM</c>.
    /// </summary>
    internal static SimulatedSqlException SpecifiedSchemaNameDoesNotExist(string schemaName, bool terminatesBatch = true) =>
        new($"The specified schema name \"{schemaName}\" either does not exist or you do not have permission to use it.", 2760, 16, 1) { TerminatesBatch = terminatesBatch, AbortsAsUnderXactAbort = terminatesBatch };

    /// <summary>
    /// Msg 2797: an unqualified <c>CREATE</c> (or <c>SELECT … INTO</c>) by a
    /// principal whose <c>DEFAULT_SCHEMA</c> names no schema. Ends the batch
    /// for a table, type, sequence or XML schema collection (state 2), though
    /// a <c>TRY</c> can still catch it, and only the statement for a module or
    /// a synonym (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DefaultSchemaDoesNotExist(byte state, bool terminatesBatch) =>
        new("The default schema does not exist.", 2797, 16, state) { TerminatesBatch = terminatesBatch };

    /// <summary>
    /// Mimics SQL Server error 2705: <c>SELECT … INTO target</c> produced a
    /// projection with two columns of the same name. Wording probe-confirmed
    /// against SQL Server 2025: the table name is the SELECT INTO target
    /// (not yet created at this point — the error fires during the schema
    /// inference walk, before the heap table is allocated).
    /// </summary>
    internal static SimulatedSqlException DuplicateColumnInSelectInto(string columnName, string targetTableName) =>
        new($"Column names in each table must be unique. Column name '{columnName}' in table '{targetTableName}' is specified more than once.", 2705, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 1038: a <c>SELECT INTO</c> projection
    /// contains an unnamed column (an arithmetic expression / function call
    /// without an explicit <c>AS alias</c>). Regular SELECTs allow unnamed
    /// columns (the column is just rendered with an empty header); SELECT
    /// INTO needs a name to declare on the destination table. Verbatim
    /// wording from SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException SelectIntoMissingColumnName() =>
        new("An object or column name is missing or empty. For SELECT INTO statements, verify each column has a name. For other statements, look for empty alias names. Aliases defined as \"\" or [] are not allowed. Change the alias to a valid name.", 1038, 15, 5);

    /// <summary>
    /// Mimics SQL Server error 3701: <c>DROP TABLE</c> targeted a name that
    /// doesn't exist. Real SQL Server suppresses this when <c>IF EXISTS</c>
    /// is present; callers should branch on the parsed flag and only construct
    /// this when the table is genuinely missing. Wording probe-confirmed
    /// against SQL Server 2025 for both regular and temp table targets
    /// (the name is shown verbatim, so <c>#foo</c> appears with its hash).
    /// </summary>
    internal static SimulatedSqlException CannotDropTableDoesNotExist(string name) =>
        new($"Cannot drop the table '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 1801: <c>CREATE DATABASE</c> named a database
    /// that already exists. Probe-confirmed verbatim wording (Class 16,
    /// State 3) against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException DatabaseAlreadyExists(string name, byte state = 3) =>
        new($"Database '{name}' already exists. Choose a different database name.", 1801, 16, state);

    /// <summary>
    /// Mimics SQL Server error 5016: <c>ALTER DATABASE … MODIFY NAME</c> on a
    /// system database (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException CannotRenameSystemDatabase(string name) =>
        new($"Cannot change the name of the system database {name}.", 5016, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 12104: <c>ALTER DATABASE CURRENT</c> while the
    /// session sits in a system database, whatever the action (probed
    /// 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException AlterCurrentSystemDatabase(string name) =>
        new($"ALTER DATABASE CURRENT failed because '{name}' is a system database. System databases cannot be altered by using the CURRENT keyword. Use the database name to alter a system database.", 12104, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>database</c> wording variant:
    /// <c>DROP DATABASE</c> named a database that doesn't exist (and
    /// <c>IF EXISTS</c> was absent). Distinct Class / State from the DROP TABLE
    /// 3701 variant — probe-confirmed Class 11, State 1 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException CannotDropDatabaseNotFound(string name) =>
        new($"Cannot drop the database '{name}', because it does not exist or you do not have permission.", 3701, 11, 1);

    /// <summary>
    /// Mimics SQL Server error 3702: <c>DROP DATABASE</c> targeted a database
    /// currently in use, by the session itself (state 3) or another (state 4,
    /// probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotDropDatabaseInUse(string name, byte state) =>
        new($"Cannot drop database \"{name}\" because it is currently in use.", 3702, 16, state);

    /// <summary>
    /// Mimics SQL Server error 5030: a rename (state 2) of a database another
    /// session kept on using (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DatabaseNotExclusivelyLocked(string name, byte state) =>
        new($"The database {name} could not be exclusively locked to perform the operation.", 5030, 16, state);

    /// <summary>
    /// Mimics SQL Server error 5075 for each of <paramref name="dependents"/> —
    /// <c>column 't.c'</c>, <c>object 'v'</c>, <c>statistics 't.ix'</c> — then
    /// Msg 5072: <c>ALTER DATABASE … COLLATE</c> of a database holding what
    /// real binds to its collation (probed 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DatabaseCollationInUse(List<string> dependents, string name, string collation)
    {
        SimulatedSqlException? errors = null;
        foreach (var dependent in dependents)
        {
            var error = new SimulatedSqlException($"The {dependent} is dependent on database collation. The database collation cannot be changed if a schema-bound object depends on it. Remove the dependencies on the database collation and then retry the operation.", 5075, 16, 1);
            errors = errors is null ? error : FollowedBy(errors, error);
        }
        return NewCollationFailed(errors!, name, collation);
    }

    /// <summary>What refused <c>ALTER DATABASE … COLLATE</c>, then Msg 5072.</summary>
    internal static SimulatedSqlException NewCollationFailed(SimulatedSqlException refusal, string name, string collation) =>
        FollowedBy(refusal, new($"ALTER DATABASE failed. The default collation of database '{name}' cannot be set to {collation}.", 5072, 16, 1));

    /// <summary>Mimics SQL Server error 5030 at state 5, then Msg 5072: <c>ALTER DATABASE … COLLATE</c> of a database another session kept on using (probed 2026-12-28 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DatabaseCollationNotSet(string name, string collation) =>
        NewCollationFailed(DatabaseNotExclusivelyLocked(name, state: 5), name, collation);

    /// <summary>
    /// Mimics SQL Server error 3708: <c>DROP DATABASE</c> targeted a system
    /// database (<c>master</c> / <c>tempdb</c> / <c>model</c> / <c>msdb</c>).
    /// The offending name is shown verbatim — probe-confirmed (Class 16,
    /// State 1) against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException CannotDropSystemDatabase(string name) =>
        new($"Cannot drop the database '{name}' because it is a system database.", 3708, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>synonym</c> wording variant:
    /// <c>DROP SYNONYM</c> targeted a name that doesn't exist (and
    /// <c>IF EXISTS</c> was absent). Probe-confirmed verbatim against SQL
    /// Server 2025 (2026-07-21).
    /// </summary>
    internal static SimulatedSqlException CannotDropSynonymDoesNotExist(string name) =>
        new($"Cannot drop the synonym '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 3705: a <c>DROP</c> statement named an object of
    /// the wrong kind — <c>DROP TABLE</c> over a synonym, or <c>DROP SYNONYM</c>
    /// over a table / view / procedure / function / sequence / trigger. The
    /// message names the statement that was issued, the object's actual kind,
    /// and the <c>DROP</c> form that would work. Probe-confirmed verbatim
    /// against SQL Server 2025 for every kind above; the object name appears
    /// exactly as written in the statement.
    /// </summary>
    /// <param name="attemptedDropKind">The object kind the statement named (<c>TABLE</c> / <c>SYNONYM</c>).</param>
    /// <param name="name">The target name as written.</param>
    /// <param name="actualKind">Lower-case noun for what the object really is ("synonym", "table valued function", …).</param>
    /// <param name="correctDropKind">The kind word of the <c>DROP</c> form that would succeed.</param>
    internal static SimulatedSqlException CannotUseDropWithObjectKind(string attemptedDropKind, string name, string actualKind, string correctDropKind) =>
        new($"Cannot use DROP {attemptedDropKind} with '{name}' because '{name}' is a {actualKind}. Use DROP {correctDropKind}.", 3705, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 5313: a reference resolved to a synonym whose
    /// base object doesn't exist. Synonym base names bind lazily — <c>CREATE
    /// SYNONYM</c> succeeds over a missing (or cross-database missing) base and
    /// the failure surfaces at first use. Probe-confirmed verbatim against SQL
    /// Server 2025, with the synonym name rendered as written at the use site
    /// (unqualified stays unqualified).
    /// </summary>
    /// <param name="name">The synonym name as written at the use site.</param>
    /// <param name="state">
    /// State 1 when the base name resolves to nothing at all; State 224 when it
    /// resolves to an object of a kind the reference can't use (a procedure or
    /// sequence named in a FROM clause) — both probe-confirmed.
    /// </param>
    internal static SimulatedSqlException SynonymRefersToInvalidObject(string name, byte state) =>
        new($"Synonym '{name}' refers to an invalid object.", 5313, 16, state);

    /// <summary>
    /// Mimics SQL Server error 470: a synonym's base object is itself a
    /// synonym. Real SQL Server accepts the <c>CREATE SYNONYM</c> and rejects
    /// the chain at first use; the message double-quotes both names, the
    /// referencing one as written at the use site and the referenced one as
    /// stored. Probe-confirmed verbatim against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException SynonymChainingNotAllowed(string referencing, string referenced) =>
        new($"The synonym \"{referencing}\" referenced synonym \"{referenced}\". Synonym chaining is not allowed.", 470, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>function</c> wording variant:
    /// <c>DROP FUNCTION</c> targeted a name that doesn't exist. Real SQL Server
    /// reuses Msg 3701 (Class 11, State 5) across DROP TABLE / DROP FUNCTION /
    /// DROP PROCEDURE / etc., swapping only the object-type noun in the
    /// message body. Probe-confirmed verbatim against SQL Server 2025 for
    /// DROP FUNCTION.
    /// </summary>
    internal static SimulatedSqlException CannotDropFunctionDoesNotExist(string name) =>
        new($"Cannot drop the function '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>Mimics SQL Server error 3701 for <c>DROP AGGREGATE</c> naming no aggregate.</summary>
    internal static SimulatedSqlException CannotDropAggregateDoesNotExist(string name) =>
        new($"Cannot drop the aggregate function '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>view</c> wording variant.
    /// Real SQL Server reuses Msg 3701 across DROP TABLE / FUNCTION / VIEW /
    /// PROCEDURE / etc., swapping only the object-type noun. Probe-confirmed
    /// against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException CannotDropViewDoesNotExist(string name) =>
        new($"Cannot drop the view '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>procedure</c> wording variant.
    /// Probe-confirmed verbatim against SQL Server 2025 (2026-05-12): same
    /// number / class / state as DROP TABLE / FUNCTION / VIEW, with only the
    /// object-type noun changed.
    /// </summary>
    internal static SimulatedSqlException CannotDropProcedureDoesNotExist(string name) =>
        new($"Cannot drop the procedure '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>sequence</c> wording variant.
    /// Probe-confirmed verbatim against SQL Server 2025: same number / class /
    /// state as DROP TABLE / FUNCTION / VIEW / PROCEDURE; the object-type
    /// noun is the only difference.
    /// </summary>
    internal static SimulatedSqlException CannotDropSequenceDoesNotExist(string name) =>
        new($"Cannot drop the sequence '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>trigger</c> wording variant.
    /// Probe-confirmed verbatim against SQL Server 2025 (2026-05-13): same
    /// number / class / state as DROP TABLE / FUNCTION / VIEW / PROCEDURE /
    /// SEQUENCE; the object-type noun is the only difference.
    /// </summary>
    internal static SimulatedSqlException CannotDropTriggerDoesNotExist(string name) =>
        new($"Cannot drop the trigger '{name}', because it does not exist or you do not have permission.", 3701, 11, 5);

    /// <summary>
    /// Mimics SQL Server error 8197 — <c>CREATE TRIGGER</c> referenced a
    /// table that doesn't exist or isn't valid as a trigger parent
    /// (views aren't supported as AFTER-trigger parents — INSTEAD OF only).
    /// Probe-confirmed verbatim against SQL Server 2025: Class 16, State 4,
    /// attributed to the trigger by its unqualified name as a CREATE-time bind
    /// error is (2026-09-23).
    /// </summary>
    /// <param name="name">The parent as written.</param>
    /// <param name="triggerName">The trigger, which the error is attributed to.</param>
    /// <param name="state">4 for a parent that doesn't exist, 6 for a view an AFTER trigger names (probed 2026-09-30).</param>
    internal static SimulatedSqlException ObjectDoesNotExistForTrigger(string name, string triggerName, byte state)
    {
        var exception = new SimulatedSqlException($"The object '{name}' does not exist or is invalid for this operation.", 8197, 16, state);
        exception.Errors[0].Procedure = triggerName;
        return exception;
    }

    /// <summary>
    /// Mimics SQL Server error 2111: a second <c>INSTEAD OF &lt;action&gt;</c>
    /// trigger was declared on the same target. SQL Server allows at most
    /// one INSTEAD OF trigger per action per object; the parent-kind label
    /// is <c>table</c> when the parent is a heap table and <c>view</c>
    /// when the parent is a view. Probe-confirmed verbatim wording.
    /// </summary>
    internal static SimulatedSqlException InsteadOfTriggerAlreadyExists(string triggerName, string parentKind, string parentName, string actionName) =>
        new($"Cannot create trigger '{triggerName}' on {parentKind} '{parentName}' because an INSTEAD OF {actionName} trigger already exists on this object.", 2111, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 2110: an <c>ALTER TRIGGER</c> (or the ALTER leg
    /// of a <c>CREATE OR ALTER</c>) names an existing trigger but an
    /// <c>ON</c> target other than the one it is attached to. Both names echo
    /// what the statement wrote. Probe-confirmed against SQL Server 2025:
    /// Class 15, State 1.
    /// </summary>
    internal static SimulatedSqlException CannotAlterTriggerOnDifferentObject(MultiPartName triggerName, MultiPartName parentName) =>
        new($"Cannot alter trigger '{triggerName}' on '{parentName}' because this trigger does not belong to this object. Specify the correct trigger name or the correct target object name.", 2110, 15, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 334: a DML statement whose <c>OUTPUT</c> clause
    /// returns rows to the client (no <c>INTO</c>) targets a table carrying an
    /// enabled trigger. Both channels would be the statement's result set, and
    /// real refuses the combination rather than interleaving them.
    /// </summary>
    /// <remarks>
    /// Probe-confirmed against SQL Server 2025, including two things the
    /// message text doesn't say. The gate is a trigger for the statement's
    /// <b>own action</b> — an INSERT-only trigger blocks
    /// <c>INSERT … OUTPUT</c> but not <c>UPDATE … OUTPUT</c> — despite the
    /// wording claiming "any enabled triggers"; and <paramref name="target"/>
    /// is the target <b>as written</b>, so a qualified reference reports
    /// <c>dbo.m</c>, a bare one <c>m</c>, and MERGE reports its alias.
    /// INSTEAD OF counts alongside AFTER, a disabled trigger doesn't, and
    /// <c>OUTPUT … INTO</c> is exempt. The check is compile-time: it fires
    /// from an un-taken <c>IF</c> branch too.
    /// </remarks>
    internal static SimulatedSqlException OutputWithoutIntoOnTriggeredTarget(string target) =>
        new($"The target table '{target}' of the DML statement cannot have any enabled triggers if the statement contains an OUTPUT clause without INTO clause.", 334, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3616: an error of severity 11 or higher was
    /// raised while a trigger body ran and the body's own <c>TRY</c> /
    /// <c>CATCH</c> handled it. Real still aborts the batch and rolls back the
    /// firing statement together with everything the trigger wrote — handling
    /// the error inside the body doesn't rescue it (probe-confirmed verbatim
    /// against SQL Server 2025). An error the body leaves *un*handled
    /// propagates with its own number instead, so this fires only for the
    /// swallowed case. Uncaught it ends every caller's batch too (probed
    /// 2026-12-29).
    /// </summary>
    internal static SimulatedSqlException ErrorRaisedDuringTriggerExecution() =>
        new("An error was raised during trigger execution. The batch has been aborted and the user transaction, if any, has been rolled back.", 3616, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11700: <c>CREATE SEQUENCE</c> declared
    /// <c>INCREMENT BY 0</c>. Probe-confirmed verbatim wording against
    /// SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException SequenceIncrementCannotBeZero(string fullName) =>
        new($"The increment for sequence object '{fullName}' cannot be zero.", 11700, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11702: <c>CREATE SEQUENCE</c> declared a
    /// type that isn't one of the integer family or <c>decimal(p, 0)</c> /
    /// <c>numeric(p, 0)</c>. Probe-confirmed verbatim wording against SQL
    /// Server 2025.
    /// </summary>
    internal static SimulatedSqlException SequenceInvalidType(string fullName) =>
        new($"The sequence object '{fullName}' must be of data type int, bigint, smallint, tinyint, or decimal or numeric with a scale of 0, or any user-defined data type that is based on one of the above integer data types.", 11702, 16, 2) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11708: a sequence option's value is outside
    /// the sequence's data type (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceArgumentOutOfRange(string argument) =>
        new($"An invalid value was specified for argument '{argument}' for the given data type.", 11708, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11703: <c>CREATE SEQUENCE</c> declared a
    /// <c>START WITH</c> outside the <c>[MINVALUE, MAXVALUE]</c> range
    /// (either explicit values, or one explicit and the other defaulted).
    /// Probe-confirmed verbatim wording.
    /// </summary>
    internal static SimulatedSqlException SequenceStartOutOfRange(string fullName) =>
        new($"The start value for sequence object '{fullName}' must be between the minimum and maximum value of the sequence object.", 11703, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11704: an <c>ALTER SEQUENCE</c> leaves the
    /// sequence's current value — <c>sys.sequences.current_value</c>, as
    /// <paramref name="currentValue"/> renders it — outside its new range.
    /// Catchable, and ends the batch uncaught (probed 2026-10-04 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceCurrentValueOutOfRange(string currentValue, string name) =>
        new($"The current value '{currentValue}' for sequence object '{name}' must be between the minimum and maximum value of the sequence object.", 11704, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11705: a sequence's minimum is not below its
    /// maximum, equal bounds included, checked ahead of the start value's
    /// range (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceMinNotBelowMax(string name) =>
        new($"The minimum value for sequence object '{name}' must be less than its maximum value.", 11705, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11706: <c>CACHE 0</c> (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceCacheMustBePositive(string name) =>
        new($"The cache size for sequence object '{name}' must be greater than 0.", 11706, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 11710 / 11711: an <c>ALTER SEQUENCE</c> naming
    /// <c>START WITH</c> or <c>AS</c>, which only <c>CREATE</c> takes (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceArgumentNotInAlter(string argument) =>
        argument == "AS"
            ? new("Argument 'AS' cannot be used in an ALTER SEQUENCE statement.", 11711, 15, 1)
            : new($"Argument '{argument}' cannot be used in an ALTER SEQUENCE statement.", 11710, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11712: a sequence option written twice, a
    /// <c>NO</c> form and its positive counting as the same option (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceArgumentRepeated(string argument) =>
        new($"Argument '{argument}' can not be specified more than once.", 11712, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11714: <c>CREATE SEQUENCE</c> of a temporary
    /// name (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidSequenceName(string name) =>
        new($"Invalid sequence name '{name}'.", 11714, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11715: an <c>ALTER SEQUENCE</c> with no option
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AlterSequenceWithoutOptions() =>
        new("No properties specified for ALTER SEQUENCE.", 11715, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11716 / 11717 / 11718: an <c>OVER</c> on
    /// <c>NEXT VALUE FOR</c> that partitions, sits in a default, an
    /// <c>UPDATE</c> or a <c>MERGE</c>, or is empty (probed 2026-10-04 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NextValueForPartitionBy() =>
        new("NEXT VALUE FOR function does not support the PARTITION BY clause.", 11716, 15, 1);

    /// <inheritdoc cref="NextValueForPartitionBy"/>
    internal static SimulatedSqlException NextValueForOverNotAllowed() =>
        new("NEXT VALUE FOR function does not support the OVER clause in default constraints, UPDATE statements, or MERGE statements.", 11717, 15, 1);

    /// <inheritdoc cref="NextValueForPartitionBy"/>
    internal static SimulatedSqlException NextValueForEmptyOver() =>
        new("NEXT VALUE FOR function does not support an empty OVER clause.", 11718, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11736: two references to one sequence in a
    /// <c>SET</c>, a <c>DECLARE</c> or a variable-assigning <c>SELECT</c>,
    /// refused compiling the statement (probed 2026-10-04 and 2026-12-31
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NextValueForTwiceInAssignment() =>
        new SimulatedSqlException("Only one instance of NEXT VALUE FOR function per sequence object is allowed in SET or SELECT with variable assignment.", 11736, 16, 1).RefusedCompiling();

    /// <summary>
    /// Mimics SQL Server error 11732 / 11733, which <c>sp_sequence_get_range</c>
    /// raises from its internal procedure: a range past a no-cycle sequence's
    /// bound, which ends the batch uncaught, and a range size that isn't
    /// positive (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceRangeExceedsLimit(string name) =>
        FromSequenceRangeInternal(new($"The requested range for sequence object '{name}' exceeds the maximum or minimum limit. Retry with a smaller range.", 11732, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true });

    /// <inheritdoc cref="SequenceRangeExceedsLimit"/>
    internal static SimulatedSqlException SequenceRangeSizeNotPositive() =>
        FromSequenceRangeInternal(new("Parameter '@range_size' must be a positive integer.", 11733, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true });

    /// <summary>
    /// Mimics the Msg 208 <c>sp_sequence_get_range</c> raises, at state 134
    /// from its internal procedure, for a name that isn't a sequence (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceRangeObjectNotFound(string name) =>
        FromSequenceRangeInternal(new($"Invalid object name '{name}'.", 208, 16, 134) { AbortsAsUnderXactAbort = true });

    private static SimulatedSqlException FromSequenceRangeInternal(SimulatedSqlException error)
    {
        error.PreserveDiagnostics(1, "sys.sp_sequence_get_range_internal");
        return error;
    }

    /// <summary>
    /// Mimics SQL Server error 11731 — a multi-row <c>VALUES</c> row
    /// constructor references a sequence that a target column's DEFAULT also
    /// uses, without that column appearing in the INSERT's column list.
    /// Probe-confirmed against SQL Server 2025: the single-row form is
    /// <em>accepted</em> (both references then yield the same value); only the
    /// multi-row constructor is rejected, at bind time.
    /// </summary>
    internal static SimulatedSqlException SequenceDefaultColumnMustBeListed() =>
        new("A column that uses a sequence object in the default constraint must be present in the target columns list, if the same sequence object appears in a row constructor.", 11731, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11720: <c>NEXT VALUE FOR</c> was used in a
    /// clause that disallows it (TOP / OVER / OUTPUT / ON / WHERE / GROUP BY
    /// / HAVING / ORDER BY). Probe-confirmed verbatim wording.
    /// </summary>
    internal static SimulatedSqlException NextValueForNotAllowedHere() =>
        new("NEXT VALUE FOR function is not allowed in the TOP, OVER, OUTPUT, ON, WHERE, GROUP BY, HAVING, or ORDER BY clauses.", 11720, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11719: <c>NEXT VALUE FOR</c> inside a nested
    /// query or a stored expression — a derived table, a CTE, a subquery, an
    /// <c>APPLY</c> body, a view / user-defined-function body, a computed
    /// column, a <c>CHECK</c> constraint, a table type's column default.
    /// Probe-confirmed (SQL Server 2025) wording, severity and state; real
    /// binds it at parse, so the whole batch is refused and the sequence
    /// does not advance.
    /// </summary>
    internal static SimulatedSqlException NextValueForNotAllowedNested() =>
        new(
            "NEXT VALUE FOR function is not allowed in check constraints, default objects, computed columns, views, "
            + "user-defined functions, user-defined aggregates, user-defined table types, sub-queries, common table "
            + "expressions, derived tables or return statements.",
            11719, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11741: <c>NEXT VALUE FOR</c> inside an arm of
    /// the conditional family. Probe-confirmed — real's message names
    /// <c>CHOOSE</c> as well, but a <c>CHOOSE</c> argument is accepted there,
    /// so the simulator accepts it too.
    /// </summary>
    internal static SimulatedSqlException NextValueForNotAllowedInConditional() =>
        new("NEXT VALUE FOR function cannot be used within CASE, CHOOSE, COALESCE, IIF, ISNULL and NULLIF.", 11741, 15, 1);

    /// <summary>
    /// A table variable's column defaulting to a sequence that doesn't exist as
    /// the batch compiles — never created, or created by the same batch — which
    /// real meets binding the declaration and answers with nothing at all: the
    /// batch ends before anything in it runs, with no message, its DONE
    /// carrying no error and <c>@@ERROR</c> left as it was (probed 2026-10-04
    /// and 2026-10-08 against SQL Server 2025). Never sent as it stands; see
    /// <see cref="EndsCompileSilently"/>.
    /// </summary>
    internal static SimulatedSqlException TableVariableDefaultSequenceMissing() =>
        new(SevereErrorMessage, 0, 11, 0)
        {
            EndsCompileSilently = true,
            RaisedByClient = true,
        };

    /// <summary>
    /// What a procedure's or dynamic batch's silently failed compile
    /// (<see cref="TableVariableDefaultSequenceMissing"/>) becomes once a
    /// <c>TRY</c> is open around the call or <c>XACT_ABORT</c> is on: real
    /// ends the caller's whole batch, no <c>CATCH</c> running, with a DONE
    /// carrying the error bit and nothing ahead of it, which SqlClient reports
    /// as its own class-11 Msg 0. Under <c>XACT_ABORT</c> the transaction rolls
    /// back and that DONE is the batch's own; a <c>TRY</c> leaves the
    /// transaction committable and the error bit on the DONEPROC closing the
    /// outermost call (probed 2026-10-08 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CalledCompileEndedSilently(bool xactAbort) =>
        new(SevereErrorMessage, 0, 11, 0)
        {
            AbortsTransaction = xactAbort,
            ClosesAbandonedScopes = !xactAbort,
            RaisedByClient = true,
            TerminatesBatch = true,
        };

    /// <summary>
    /// Mimics SQL Server error 11730: a DEFAULT constraint's <c>NEXT VALUE
    /// FOR</c> named the sequence with a database part (probed 2026-10-02
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SequenceDatabaseNameInDefault() =>
        new("Database name cannot be specified for the sequence object in default constraints.", 11730, 15, 1);

    /// <summary>Mimics SQL Server error 11725: <c>NEXT VALUE FOR</c> passed to an aggregate. Probe-confirmed.</summary>
    internal static SimulatedSqlException NextValueForNotAllowedInAggregate() =>
        new("An expression that contains a NEXT VALUE FOR function cannot be passed as an argument to an aggregate.", 11725, 15, 1);

    /// <summary>Mimics SQL Server error 11721: <c>NEXT VALUE FOR</c> in a statement carrying DISTINCT or a set operator. Probe-confirmed.</summary>
    internal static SimulatedSqlException NextValueForNotAllowedWithDedup() =>
        new(
            "NEXT VALUE FOR function cannot be used directly in a statement that uses a DISTINCT, UNION, UNION ALL, EXCEPT or INTERSECT operator.",
            11721, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11727: two <c>NEXT VALUE FOR</c> references to
    /// one sequence in a statement whose <c>OVER</c> definitions differ, the
    /// absence of one included (probed 2026-09-29 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NextValueForOverMismatch() =>
        new("NEXT VALUE FOR functions for a given sequence object must have exactly the same OVER clause definition.", 11727, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11723: <c>NEXT VALUE FOR</c> in a statement
    /// that carries an <c>ORDER BY</c>, where the reference names no
    /// <c>OVER</c> clause of its own. Probe-confirmed — an <c>OVER</c> is the
    /// one thing that lifts this refusal, and it lifts no other one.
    /// </summary>
    internal static SimulatedSqlException NextValueForNotAllowedWithOrderBy() =>
        new(
            "NEXT VALUE FOR function cannot be used directly in a statement that contains an ORDER BY clause unless the OVER clause is specified.",
            11723, 15, 1);

    /// <summary>Mimics SQL Server error 11738: <c>NEXT VALUE FOR</c> in a statement real declines to define it in, such as <c>PRINT</c>. Probe-confirmed.</summary>
    internal static SimulatedSqlException NextValueForNotAllowedInThisContext() =>
        new("The use of NEXT VALUE FOR function is not allowed in this context.", 11738, 15, 1);

    /// <summary>Mimics SQL Server error 11739: <c>NEXT VALUE FOR</c> in a row-limited statement (<c>TOP</c> or <c>OFFSET</c>). Probe-confirmed.</summary>
    internal static SimulatedSqlException NextValueForNotAllowedWithRowLimit() =>
        new(
            "NEXT VALUE FOR function cannot be used if ROWCOUNT option has been set, or the query contains TOP or OFFSET.",
            11739, 15, 1);

    /// <summary>Mimics SQL Server error 11742: <c>NEXT VALUE FOR</c> written into a <c>MERGE</c> action. Probe-confirmed.</summary>
    internal static SimulatedSqlException NextValueForNotAllowedInMergeAction() =>
        new(
            "NEXT VALUE FOR function can only be used with MERGE if it is defined within a default constraint on the target table for insert actions.",
            11742, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11726: <c>NEXT VALUE FOR</c> resolved to an
    /// object that isn't a sequence. Probe-confirmed: real SQL Server uses
    /// the qualified <c>schema.name</c> form in the message.
    /// </summary>
    internal static SimulatedSqlException ObjectIsNotASequence(string fullName) =>
        new($"Object '{fullName}' is not a sequence object.", 11726, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 11728: a no-cycle sequence reached its
    /// boundary and a further <c>NEXT VALUE FOR</c> tried to advance past
    /// it. Probe-confirmed verbatim wording; the name carries no schema, in
    /// any schema (probed 2026-09-23).
    /// </summary>
    internal static SimulatedSqlException SequenceExhausted(string name) =>
        new($"The sequence object '{name}' has reached its minimum or maximum value. Restart the sequence object to allow new values to be generated.", 11728, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 219: <c>CREATE TYPE</c> targeted a name that
    /// already exists in the schema's type namespace. Probe-confirmed verbatim
    /// against SQL Server 2025 (2026-05-12) — the wording's
    /// "or you do not have permission to create it" tail mirrors the real
    /// server's permission/existence ambiguity (distinct from Msg 2714 which
    /// uses the cross-namespace object collision wording).
    /// Like Msg 2714 it ends the batch as an error does under
    /// <c>SET XACT_ABORT ON</c>, whatever the option says (probed 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException TypeAlreadyExists(string fullName) =>
        new($"The type '{fullName}' already exists, or you do not have permission to create it.", 219, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 222: <c>CREATE TYPE name FROM &lt;basetype&gt;</c>
    /// referenced a base type that doesn't resolve to a built-in or can't be
    /// an alias's base. Probe-confirmed verbatim wording against SQL Server
    /// 2025 — the base-type name appears in double-quotes inside the message
    /// text. Like the other CREATE TYPE refusals, it aborts as under
    /// <c>SET XACT_ABORT ON</c> (probed 2026-09-26).
    /// </summary>
    internal static SimulatedSqlException InvalidBaseTypeForAlias(string baseTypeName) =>
        new($"The base type \"{baseTypeName}\" is not a valid base type for the alias data type.", 222, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// SQL Server error 15226: <c>CREATE TYPE … FROM xml</c>, with or without
    /// a schema collection (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AliasTypeFromXml() =>
        new("Cannot create alias types from an XML datatype.", 15226, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// SQL Server error 13657: <c>CREATE TYPE … FROM json</c> (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AliasTypeFromJson() =>
        new("Cannot create alias types from a JSON data type.", 13657, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// SQL Server error 42212: <c>CREATE TYPE … FROM vector(n)</c> (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AliasTypeFromVector() =>
        new("Cannot create alias types from a vector datatype.", 42212, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Alias-type variant of Msg 2716: an alias-typed column / parameter /
    /// variable declaration carries a width specifier (e.g.
    /// <c>c dbo.MyAlias(100)</c>). Probe-confirmed State 3 against SQL Server
    /// 2025 — distinct from <c>CannotSpecifyColumnWidth</c> (State 1, used
    /// for builtin types). The alias's fully-qualified name
    /// (<c>schema.name</c>) lands in the message verbatim.
    /// </summary>
    internal static SimulatedSqlException CannotSpecifyColumnWidthOnAlias(string aliasFullName, int index) =>
        new($"Column, parameter, or variable #{index}: Cannot specify a column width on data type {aliasFullName}.", 2716, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 218: <c>DROP TYPE</c> targeted a name that
    /// doesn't exist (suppressed by <c>IF EXISTS</c>). It ends the batch and
    /// its transaction, or dooms one whose <c>TRY</c> catches it (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TypeDoesNotExist(string fullName) =>
        new($"Could not find the type '{fullName}'. Either it does not exist or you do not have the necessary permission.", 218, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 6328: <c>DROP XML SCHEMA COLLECTION</c> of one
    /// <paramref name="user"/>, a two-part name, is typed by (probed
    /// 2027-01-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException XmlSchemaCollectionInUse(string collection, string user) =>
        new($"Specified collection '{collection}' cannot be dropped because it is used by object '{user}'.", 6328, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 3732: <c>DROP TYPE</c> targeted a type that is
    /// still referenced by at least one procedure (or function / view, when
    /// those grow TVP parameters). Probe-confirmed verbatim wording against
    /// SQL Server 2025: the error names a single referencing object even
    /// when more than one exists, and the trailing "There may be other
    /// objects that reference this type." line is part of the canonical
    /// message. It behaves as under <c>SET XACT_ABORT ON</c> whatever the
    /// option: uncaught it ends the batch and rolls back an open transaction,
    /// while a <c>CATCH</c> still takes it (probed 2026-10-06 against SQL
    /// Server 2025, for a table type a procedure takes and an alias type a
    /// column uses alike).
    /// </summary>
    internal static SimulatedSqlException CannotDropTypeBecauseReferenced(string typeFullName, string referencingObject) =>
        new($"Cannot drop type '{typeFullName}' because it is being referenced by object '{referencingObject}'. There may be other objects that reference this type.", 3732, 16, 1) { AbortsAsUnderXactAbort = true };

    // The extended-property procedures raise their target-resolution errors
    // (Msg 15096 / 15135 / 15217 / 15233 / severity-16 15600) from inside the
    // engine, and each ends the batch and rolls the transaction back as under
    // SET XACT_ABORT ON; the severity-15 argument check ahead of them leaves
    // the caller's batch running (probed 2026-09-26 against SQL Server 2025).

    /// <summary>
    /// Mimics SQL Server error 15233: <c>sp_addextendedproperty</c> rejected
    /// a duplicate property name on the same target. Probe-confirmed verbatim
    /// wording against SQL Server 2025 — the target label varies by level
    /// (<c>'object specified'</c> for DB-level, <c>'&lt;schema&gt;'</c> for
    /// schema, <c>'&lt;schema&gt;.&lt;name&gt;'</c> for table / view / proc / func,
    /// <c>'&lt;schema&gt;.&lt;table&gt;.&lt;col&gt;'</c> for column).
    /// </summary>
    internal static SimulatedSqlException ExtendedPropertyAlreadyExists(string propertyName, string targetLabel) =>
        new($"Property cannot be added. Property '{propertyName}' already exists for '{targetLabel}'.", 15233, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 15217: <c>sp_updateextendedproperty</c> /
    /// <c>sp_dropextendedproperty</c> targeted a missing property. Same
    /// target-label convention as <see cref="ExtendedPropertyAlreadyExists"/>.
    /// </summary>
    /// <remarks>State 2 from the update, 1 from the drop (probed 2026-09-26).</remarks>
    internal static SimulatedSqlException ExtendedPropertyDoesNotExist(string propertyName, string targetLabel, byte state) =>
        new($"Property cannot be updated or deleted. Property '{propertyName}' does not exist for '{targetLabel}'.", 15217, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 15135: an extended-property sproc named an
    /// object that doesn't exist. Probe-confirmed wording against SQL Server
    /// 2025 — the target token is the missing-name (e.g. <c>'no_such_schema'</c>
    /// for level0, <c>'dbo.no_such_table'</c> for level1, <c>'dbo.t1.no_such_col'</c>
    /// for level2). The state names the level that failed to resolve.
    /// </summary>
    internal static SimulatedSqlException ExtendedPropertyTargetMissing(string targetLabel, byte state) =>
        new($"Object is invalid. Extended properties are not permitted on '{targetLabel}', or the object does not exist.", 15135, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 15097: an extended property's value of more than
    /// 7,500 bytes, the limit Microsoft documents for <c>@value</c>.
    /// </summary>
    internal static SimulatedSqlException ExtendedPropertyTooLong() =>
        new("The size associated with an extended property cannot be more than 7,500 bytes.", 15097, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15096: an extended-property procedure named a
    /// database-scoped host — a DDL trigger or a filegroup — that doesn't
    /// exist. Real says "adding" from the update and drop procedures too
    /// (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ExtendedPropertyHostMissing(string name, byte state) =>
        new($"Could not find object '{name}' or you do not have required permission or the object is not valid for adding extended property.", 15096, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Msg 15600 as an extended-property procedure's target resolution raises
    /// it — a level type that doesn't fit where it was given, a missing level
    /// name, a missing index — at severity 16, where the argument check ahead
    /// of it (<see cref="InvalidExtendedPropertyParameter"/>) is severity 15.
    /// </summary>
    internal static SimulatedSqlException InvalidExtendedPropertyLevel(string procLabel, byte state) =>
        new($"An invalid parameter or option was specified for procedure '{procLabel}'.", 15600, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 15600: an extended-property sproc received an
    /// unknown / unsupported parameter (positional rather than named, an
    /// out-of-range level type like <c>'BOGUS'</c>, a missing required arg).
    /// Verbatim wording probed against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException InvalidExtendedPropertyParameter(string procLabel) =>
        new($"An invalid parameter or option was specified for procedure '{procLabel}'.", 15600, 15, 1) { EndedCalledBatch = true };

    /// <summary>
    /// Mimics SQL Server error 15004: <c>sp_addlinkedserver</c> given a NULL
    /// <c>@server</c>, or <c>sys.sp_validname</c> a NULL or empty name.
    /// Probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException NameCannotBeNull() =>
        new("Name cannot be NULL.", 15004, 16, 1);

    /// <summary>
    /// Msg 15600 for <c>sp_settriggerorder</c> — an <c>@order</c> outside
    /// First / Last / None, or an <c>@stmttype</c> outside INSERT / UPDATE /
    /// DELETE. Shares the wording every system-procedure parameter miss uses.
    /// </summary>
    internal static SimulatedSqlException InvalidTriggerOrderParameter() => InvalidSystemProcedureOption("sp_settriggerorder");

    /// <summary>
    /// Mimics SQL Server error 15165: <c>sp_settriggerorder</c> named an
    /// object that doesn't resolve. Real folds "missing" and "no permission"
    /// into one message so the two are indistinguishable to the caller.
    /// Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException CouldNotFindObjectOrNoPermission(string name) =>
        new($"Could not find object '{name}' or you do not have permission.", 15165, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15125: the trigger named doesn't handle the
    /// requested statement type. The action is **lowercased** in the message
    /// whatever case the caller passed — unlike Msg 15130, which echoes both
    /// words verbatim (probe-confirmed against SQL Server 2025).
    /// </summary>
#pragma warning disable CA1308 // Real lowercases this action; the message text is the contract.
    internal static SimulatedSqlException TriggerIsNotATriggerForAction(string triggerName, string action) =>
        new($"Trigger '{triggerName}' is not a trigger for '{action.ToLowerInvariant()}'.", 15125, 16, 1);
#pragma warning restore CA1308

    /// <summary>
    /// Mimics SQL Server error 15130: a <c>First</c> (or <c>Last</c>) trigger
    /// is already registered for that action on the same table. Both the order
    /// word and the statement type are echoed **as the caller wrote them**
    /// (probe-confirmed: passing lowercase yields
    /// <c>'first' … 'insert'</c>). Re-ordering the trigger that already holds
    /// the slot is not a conflict.
    /// </summary>
    internal static SimulatedSqlException TriggerOrderAlreadyExists(string order, string statementType) =>
        new($"There already exists a '{order}' trigger for '{statementType}'.", 15130, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15133: <c>INSTEAD OF</c> triggers have no
    /// ordering — at most one exists per action, so First / Last are
    /// meaningless. Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException InsteadOfTriggerCannotBeOrdered(string triggerName) =>
        new($"INSTEAD OF trigger '{triggerName}' cannot be associated with an order.", 15133, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15123: <c>sp_configure</c> named an option that
    /// isn't in the configuration catalog — or one that is, but is advanced
    /// while <c>show advanced options</c> is installed as 0. Real folds both
    /// cases into the one message (probe-confirmed verbatim).
    /// </summary>
    internal static SimulatedSqlException ConfigurationOptionDoesNotExist(string name) =>
        new($"The configuration option '{name}' does not exist, or it may be an advanced option.", 15123, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15124: the name <c>sp_configure</c> was given is
    /// a prefix of more than one option. Real also returns the matching names as
    /// a <c>duplicate_options</c> result set; the simulator raises only.
    /// </summary>
    internal static SimulatedSqlException ConfigurationOptionNotUnique(string name) =>
        new($"The configuration option '{name}' is not unique.", 15124, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15129: the value <c>sp_configure</c> was given
    /// falls outside the option's minimum / maximum. The value is single-quoted
    /// even though it's numeric (probe-confirmed verbatim).
    /// </summary>
    internal static SimulatedSqlException InvalidConfigurationValue(int value, string name) =>
        new($"'{value}' is not a valid value for configuration option '{name}'.", 15129, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15392 (state 2): an <c>sp_configure</c> write
    /// to an option the Linux server doesn't support — <c>xp_cmdshell</c>,
    /// <c>Ole Automation Procedures</c>, <c>priority boost</c>, <c>set working
    /// set size</c>, <c>filestream access level</c>, <c>external xtp dll gen
    /// util enabled</c> (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ConfigurationOptionNotSupported(string name) =>
        new($"The specified option '{name}' is not supported by this edition of SQL Server and cannot be changed using sp_configure.", 15392, 16, 2);

    /// <summary>Mimics SQL Server error 5876: an <c>sp_configure</c> write to <c>max server tiered memory (MB)</c> on the Linux server.</summary>
    internal static SimulatedSqlException TieredMemoryNotSupported() =>
        new("Tiered Memory is not supported on this platform or in this edition of SQL Server.", 5876, 16, 1);

    /// <summary>Mimics SQL Server error 5870: an <c>sp_configure</c> write to <c>suppress recovery model errors</c> outside the edition that takes it.</summary>
    internal static SimulatedSqlException ConfigurationChangeNotSupported(string name) =>
        new($"Changes to server configuration option '{name}' are not supported in this edition of SQL Server.", 5870, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15015: <c>sp_dropserver</c> referenced a
    /// linked-server name that isn't registered. Wording probe-confirmed
    /// against SQL Server 2025 — the server name appears in single quotes;
    /// the trailing sentence points users at <c>sys.servers</c> /
    /// <c>sp_helpserver</c> for the available set.
    /// </summary>
    internal static SimulatedSqlException LinkedServerDoesNotExist(string serverName) =>
        new($"The server '{serverName}' does not exist. Use sp_helpserver to show available servers.", 15015, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2715 at a <c>DECLARE</c>, a procedure or
    /// function parameter, a function's return type (<paramref name="parameterName"/>
    /// empty, index 0) or an <c>sp_executesql</c> declaration: a type name
    /// that doesn't resolve. Real follows it with an informational Msg 2724
    /// naming the variable (probed 2026-09-30 against SQL Server 2025); a
    /// column's 2715 is state 6 and alone (<see cref="CannotFindDataType(ReadOnlySpan{char}, int)"/>),
    /// and so is a procedure call's table (<paramref name="parameterName"/>
    /// null), whose client named the type.
    /// </summary>
    internal static SimulatedSqlException CannotFindDataType(int parameterIndex, string typeFullName, string? parameterName)
    {
        var refused = Aggregate(
            [new($"Column, parameter, or variable #{parameterIndex}: Cannot find data type {typeFullName}.", 2715, 16, 3)],
            parameterName is null ? null : [new SimulatedError(@class: 0, lineNumber: 0, $"Parameter or variable '{parameterName}' has an invalid data type.", 2724, procedure: "", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 2)]);
        refused.CatchReadsFirstEntry = true;
        return refused;
    }

    /// <summary>
    /// Mimics SQL Server error 2724 state 3: a function parameter declared
    /// <c>timestamp</c> / <c>rowversion</c>, which only a procedure may take.
    /// Real names the first such parameter, once the body has bound (probed
    /// 2026-09-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FunctionParameterInvalidType(string parameterName) =>
        new($"Parameter or variable '{parameterName}' has an invalid data type.", 2724, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 2733: a scalar function declared to return
    /// <c>timestamp</c> / <c>rowversion</c> or a legacy LOB type, named in the
    /// message (probed 2026-09-30 and 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ReturnTypeInvalid(string typeName) =>
        new($"The {typeName} data type is invalid for return values.", 2733, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 346: <c>READONLY</c> on a parameter that isn't
    /// table-valued, reported at the parameter's own line (probed 2026-09-30
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ReadOnlyScalarParameter(string parameterName, int line)
    {
        var error = new SimulatedSqlException($"The parameter \"{parameterName}\" can not be declared READONLY since it is not a table-valued parameter.", 346, 15, 1);
        error.Errors[0].LineNumber = line;
        return error;
    }

    /// <summary>
    /// Mimics SQL Server error 1090 state 4: an inline table-valued function
    /// call passed <c>DEFAULT</c> to a table-valued parameter (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidDefaultForParameter(int parameterOrdinal) =>
        new($"Invalid default for parameter {parameterOrdinal}.", 1090, 16, 4);

    /// <summary>
    /// Mimics SQL Server error 352: a <c>CREATE PROCEDURE</c> / <c>CREATE
    /// FUNCTION</c> parameter was typed by a user-defined table type but
    /// didn't include the mandatory <c>READONLY</c> keyword. Probe-confirmed
    /// verbatim wording against SQL Server 2025 — the message names the
    /// parameter (with leading <c>@</c>) in double-quotes.
    /// </summary>
    internal static SimulatedSqlException TableValuedParameterMustBeReadOnly(string parameterName) =>
        new($"The table-valued parameter \"{parameterName}\" must be declared with the READONLY option.", 352, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 10700: a procedure body attempted to mutate
    /// (INSERT / UPDATE / DELETE / MERGE) a parameter declared with
    /// <c>READONLY</c> (the only shape supported is the table-valued
    /// parameter). Probe-confirmed verbatim wording against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException TableValuedParameterIsReadOnly(string parameterName) =>
        new($"The table-valued parameter \"{parameterName}\" is READONLY and cannot be modified.", 10700, 16, 1);

    /// <summary>
    /// Msg 349: a client calling a procedure passed it a table under a name
    /// that is none of its parameters', where any other value is Msg 8145.
    /// </summary>
    internal static SimulatedSqlException ProcedureHasNoParameterNamed(string procedureName, string parameterName) =>
        new($"The procedure \"{procedureName}\" has no parameter named \"@{parameterName}\".", 349, 16, 1);

    /// <summary>
    /// Msg 206 as a client's call of a procedure gets it, state 3: the table
    /// it passed is of <paramref name="given"/>, or goes to a parameter that
    /// is no table. Real names the procedure's own type first.
    /// </summary>
    internal static SimulatedSqlException TableTypeClash(string declared, string given) =>
        new($"Operand type clash: {declared} is incompatible with {given}", 206, 16, 3);

    /// <summary>
    /// Msg 8047: the type a client named for a table has a database in its
    /// name, or a server.
    /// </summary>
    internal static SimulatedSqlException TableTypeNamesDatabase(int position, string parameterName) =>
        new($"The incoming tabular data stream (TDS) remote procedure call (RPC) protocol stream is incorrect. Table-valued parameter {position} (\"{parameterName}\"), row 0, column 0: Data type 0xF3 (user-defined table type) has a non-zero length database name specified.  Database name is not allowed with a table-valued parameter, only schema name and type name are valid.", 8047, 16, 1);

    /// <summary>
    /// <paramref name="refused"/>, which filling the table a client passed as
    /// <paramref name="parameterName"/> raised, as the client gets it: at line
    /// 0, followed by Msg 8061 when it called a procedure
    /// (<paramref name="calls"/>), and by Msg 3621 when a row was refused
    /// rather than a column and no <c>XACT_ABORT</c> ends more than the
    /// statement (<paramref name="terminates"/>).
    /// </summary>
    internal static SimulatedSqlException TableValuedParameterRefused(SimulatedSqlException refused, string parameterName, bool calls, bool terminates)
    {
        var column = refused.Number is 271 or 273 or 1077;
        refused.PreserveDiagnostics(0, null);
        var errors = new List<SimulatedSqlException> { refused };
        if (calls)
        {
            var (number, state) = column ? (200, 7) : (refused.Number, refused.State);
            var described = new SimulatedSqlException($"The data for table-valued parameter \"{parameterName}\" doesn't conform to the table type of the parameter. SQL Server error is: {number}, state: {state}", 8061, 16, 1);
            described.PreserveDiagnostics(1, null);
            errors.Add(described);
        }
        return Aggregate(errors, column || !terminates ? null : [new(@class: 0, lineNumber: 1, message: "The statement has been terminated.", number: 3621, procedure: "", server: refused.Errors[0].Server, source: "SqlServerSimulator", state: 0)]);
    }

    /// <summary>
    /// Msg 500: a table a client passed has another number of columns than its
    /// type.
    /// </summary>
    internal static SimulatedSqlException TableValuedParameterColumnCountMismatch(int suppliedColumns, int requiredColumns) =>
        new($"Trying to pass a table-valued parameter with {suppliedColumns} column(s) where the corresponding user-defined table type requires {requiredColumns} column(s).", 500, 16, 1);

    /// <summary>
    /// Msg 1077: a table a client passed describes values for its type's
    /// identity column, NULLs or no rows included, rather than leaving it to
    /// the server's default.
    /// </summary>
    internal static SimulatedSqlException InsertIntoIdentityColumnNotAllowedOnTableVariables() =>
        new("INSERT into an identity column not allowed on table variables.", 1077, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 302: <c>newsequentialid()</c> appeared anywhere
    /// other than as the entire DEFAULT expression of a <c>uniqueidentifier</c>
    /// column. Wording verified against SQL Server 2025 — the simulator
    /// surfaces this whenever the parser sees the call outside that narrow
    /// context, including bare <c>SELECT NEWSEQUENTIALID()</c> and uses
    /// nested inside an arithmetic / function expression.
    /// </summary>
    internal static SimulatedSqlException NewSequentialIdNotInDefault() =>
        new("The newsequentialid() built-in function can only be used in a DEFAULT expression for a column of type 'uniqueidentifier' in a CREATE TABLE or ALTER TABLE statement. It cannot be combined with other operators to form a complex scalar expression.", 302, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 271: an INSERT or UPDATE targeted a column
    /// that the engine doesn't allow direct writes to — the canonical case
    /// here is a computed column. Message is verbatim from SQL Server 2025;
    /// the UNION-result wording is part of the standard text even though the
    /// simulator only triggers it from the computed-column path.
    /// </summary>
    internal static SimulatedSqlException ColumnCannotBeModified(string columnName, byte state = 1) =>
        new($"The column \"{columnName}\" cannot be modified because it is either a computed column or is the result of a UNION operator.", 271, 16, state);

    /// <summary>
    /// Mimics SQL Server error 1759: a computed column's expression refers
    /// to another computed column. SQL Server forbids this regardless of
    /// PERSISTED on either side; the simulator validates the rule during
    /// CREATE TABLE's two-pass column resolution.
    /// </summary>
    internal static SimulatedSqlException ComputedColumnReferencedInComputed(string referencedColumn, string tableName) =>
        new($"Computed column '{referencedColumn}' in table '{tableName}' is not allowed to be used in another computed-column definition.", 1759, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 8183: the column-constraint set declared on
    /// a computed column is incompatible with non-persisted storage. SQL
    /// Server fires this for IDENTITY, DEFAULT, explicit NULL/NOT NULL on a
    /// non-persisted computed column, and PERSISTED-with-explicit-NULL.
    /// Message text is fixed.
    /// </summary>
    internal static SimulatedSqlException ComputedColumnConstraintRequiresPersisted() =>
        new("Only UNIQUE or PRIMARY KEY constraints can be created on computed columns, while CHECK, FOREIGN KEY, and NOT NULL constraints require that computed columns be persisted.", 8183, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 544: an INSERT supplied an explicit value for
    /// an identity column without first issuing <c>SET IDENTITY_INSERT ... ON</c>
    /// for the destination table.
    /// </summary>
    internal static SimulatedSqlException CannotInsertExplicitIdentity(string tableName) =>
        new($"Cannot insert explicit value for identity column in table '{tableName}' when IDENTITY_INSERT is set to OFF.", 544, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 8101: a value would land in an identity column
    /// without a column list naming it. The simulator raises it from
    /// <c>OUTPUT … INTO &lt;target&gt;</c> when the projection is wider than the
    /// target's non-identity columns, so the positional fill would have to
    /// write the identity column.
    /// </summary>
    /// <remarks>
    /// Probe-confirmed against SQL Server 2025: this one names the OUTPUT
    /// target <em>schema-qualified</em> (<c>'dbo.OUTPUTTGT'</c>, or the bare
    /// <c>'#tmp'</c> form for a temp table) — unlike the sibling Msg 544 on the
    /// column-list form, which names the DML statement's own target table.
    /// The two disagree about which table they name; both are mirrored as-is.
    /// </remarks>
    internal static SimulatedSqlException ExplicitIdentityNeedsColumnList(string qualifiedTableName) =>
        new($"An explicit value for the identity column in table '{qualifiedTableName}' can only be specified when a column list is used and IDENTITY_INSERT is ON.", 8101, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 545: <c>SET IDENTITY_INSERT ... ON</c> is
    /// active, so the INSERT must list the identity column and supply an
    /// explicit value rather than relying on auto-generation.
    /// </summary>
    internal static SimulatedSqlException ExplicitIdentityRequired(string tableName) =>
        new($"Explicit value must be specified for identity column in table '{tableName}' either when IDENTITY_INSERT is set to ON or when a replication user is inserting into a NOT FOR REPLICATION identity column.", 545, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 193: a local temp table's name longer than the
    /// 116 characters tempdb leaves it (probed 2026-10-01 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException TempTableNameTooLong(string name) =>
        NameTooLong(name, 116, state: 1);

    /// <summary>
    /// Mimics SQL Server error 193 for a name past an object kind's own limit
    /// — a full-text catalog's 120 characters at state 3 (probed 2026-10-05
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NameTooLong(string name, int maximum, byte state) =>
        new($"The object or column name starting with '{name}' is too long. The maximum length is {maximum} characters.", 193, 15, state);

    /// <summary>
    /// Mimics SQL Server error 1702: more columns than a table can have, naming
    /// the first past the limit, state 2 for a sparse one; <c>ALTER TABLE</c>,
    /// <c>SELECT INTO</c>, a table type and a table variable raise it in the same
    /// words (probed 2026-10-01 and 2026-12-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TooManyColumns(string columnName, string tableName, int limit, byte state) =>
        new($"CREATE TABLE failed because column '{columnName}' in table '{tableName}' exceeds the maximum of {limit.ToString(CultureInfo.InvariantCulture)} columns.", 1702, 16, state);

    /// <summary>
    /// Mimics SQL Server error 286: a trigger body writing <c>INSERTED</c> or
    /// <c>DELETED</c> (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PseudoTableWrite() =>
        new("The logical tables INSERTED and DELETED cannot be updated.", 286, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4508: a view's body names a temporary table
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ViewOnTemporaryTable() =>
        new("Views or functions are not allowed on temporary tables. Table names that begin with '#' denote temporary tables.", 4508, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2772: a function's body names a temporary
    /// table (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TemporaryTableInFunction() =>
        new("Cannot access temporary tables from within a function.", 2772, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1088 at state 11: <c>SET IDENTITY_INSERT</c>
    /// named an object that doesn't exist, spelled as written.
    /// </summary>
    internal static SimulatedSqlException IdentityInsertObjectNotFound(string writtenName) =>
        new($"Cannot find the object \"{writtenName}\" because it does not exist or you do not have permissions.", 1088, 16, 11) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 8105: <c>SET IDENTITY_INSERT</c> named an
    /// object that exists but isn't a user table, a view say.
    /// </summary>
    internal static SimulatedSqlException IdentityInsertNotUserTable(string writtenName) =>
        new($"'{writtenName}' is not a user table. Cannot perform SET operation.", 8105, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 8107: <c>SET IDENTITY_INSERT</c> is already ON
    /// for one table and another <c>SET IDENTITY_INSERT</c> targeted a
    /// different table without first turning the first one OFF.
    /// </summary>
    internal static SimulatedSqlException IdentityInsertAlreadyOn(string heldTable, string requestedTable) =>
        new($"IDENTITY_INSERT is already ON for table '{heldTable}'. Cannot perform SET operation for table '{requestedTable}'.", 8107, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 8106: <c>SET IDENTITY_INSERT &lt;table&gt; ON</c>
    /// targeted a table with no identity column — probe-confirmed verbatim
    /// against SQL Server 2025 (2026-07-21).
    /// </summary>
    internal static SimulatedSqlException TableHasNoIdentityForSet(string tableName) =>
        new($"Table '{tableName}' does not have the identity property. Cannot perform SET operation.", 8106, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 8147: a column cannot be both <c>IDENTITY</c>
    /// and <c>NULL</c>, at state 2 from an <c>ALTER COLUMN</c>.
    /// </summary>
    internal static SimulatedSqlException IdentityOnNullableColumn(string columnName, string tableName, byte state = 1) =>
        new($"Could not create IDENTITY attribute on nullable column '{columnName}', table '{tableName}'.", 8147, 16, state);

    /// <summary>
    /// Mimics SQL Server error 8148: one column definition carries two inline
    /// constraints of the same kind — <c>b int CHECK (b &gt; 0) CHECK (b &lt; 10)</c>,
    /// two <c>DEFAULT</c>s, two <c>UNIQUE</c>s or two <c>PRIMARY KEY</c>s
    /// (probe-confirmed against SQL Server 2025 for each, including a named
    /// and an unnamed pair and a persisted computed column). Only the *column*
    /// form is restricted: a second table-level CHECK over the same column, or
    /// a later <c>ALTER TABLE … ADD CHECK</c>, is legal.
    /// <paramref name="constraintKind"/> is the keyword real echoes
    /// (<c>CHECK</c> / <c>DEFAULT</c> / <c>UNIQUE</c> / <c>PRIMARY KEY</c>).
    /// </summary>
    internal static SimulatedSqlException MultipleColumnConstraints(string constraintKind, string columnName, string tableName) =>
        constraintKind == "PRIMARY KEY"
            ? FollowedBy(MultipleColumnConstraintsAlone(constraintKind, columnName, tableName), MultiplePrimaryKey(tableName))
            : MultipleColumnConstraintsAlone(constraintKind, columnName, tableName);

    // Real follows a doubled column PRIMARY KEY with Msg 8110 (probed
    // 2026-09-24 against SQL Server 2025); state 0 for every kind.
    /// <summary>Msg 8148 for a second <c>INDEX</c> of one column's definition (probed 2026-12-28 against SQL Server 2025).</summary>
    internal static SimulatedSqlException MultipleColumnIndexes(string columnName, string tableName) =>
        new($"More than one column INDEX clause specified for column '{columnName}', table '{tableName}'.", 8148, 16, 1);

    /// <summary>Msg 10793: a column's own <c>INDEX</c> beside its own key, a <c>UNIQUE</c> one named alike (probed 2026-12-28 against SQL Server 2025).</summary>
    internal static SimulatedSqlException BothKeyAndIndexOnColumn(string columnName, string tableName) =>
        new($"Both an index and a PRIMARY KEY constraint have been defined inline, with the definition of column '{columnName}', table '{tableName}'. Defining both an index and a PRIMARY KEY constraint inline with the column definition is not allowed.", 10793, 16, 1);

    private static SimulatedSqlException MultipleColumnConstraintsAlone(string constraintKind, string columnName, string tableName) =>
        new($"More than one column {constraintKind} constraint specified for column '{columnName}', table '{tableName}'.", 8148, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 8151: one column definition carries both an
    /// inline <c>PRIMARY KEY</c> and an inline <c>UNIQUE</c> (either order).
    /// The same-kind pair is Msg 8148 instead.
    /// </summary>
    internal static SimulatedSqlException BothPrimaryKeyAndUniqueOnColumn(string columnName, string tableName) =>
        new($"Both a PRIMARY KEY and UNIQUE constraint have been defined for column '{columnName}', table '{tableName}'. Only one is allowed.", 8151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2749: the identity column's data type isn't in
    /// the supported list (int/bigint/smallint/tinyint/decimal-or-numeric with
    /// scale 0). The message text is the literal SQL Server wording. A column
    /// declaration is state 2, naming the column; <c>SELECT … INTO</c>'s
    /// <c>IDENTITY()</c> function is state 1 and names the type in the
    /// column's slot (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IdentityInvalidType(string columnName, byte state = 2) =>
        new($"Identity column '{columnName}' must be of data type int, bigint, smallint, tinyint, or decimal or numeric with a scale of 0, unencrypted, and constrained to be nonnullable.", 2749, 16, state);

    /// <summary>
    /// Mimics SQL Server error 2744: more than one column in a table was
    /// declared with the <c>IDENTITY</c> property.
    /// </summary>
    internal static SimulatedSqlException MultipleIdentityColumns(string tableName) =>
        new($"Multiple identity columns specified for table '{tableName}'. Only one identity column per table is allowed.", 2744, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 2752: an identity seed outside the column
    /// type's range (state 1) or written with a fractional part (state 2).
    /// </summary>
    internal static SimulatedSqlException IdentityInvalidSeed(string columnName, byte state) =>
        new($"Identity column '{columnName}' contains invalid SEED.", 2752, 16, state);

    /// <summary>
    /// Mimics SQL Server error 2753: an identity increment outside the column
    /// type's range (state 1), zero (state 2) or written with a fractional
    /// part (state 3). A negative increment is allowed.
    /// </summary>
    internal static SimulatedSqlException IdentityInvalidIncrement(string columnName, byte state) =>
        new($"Identity column '{columnName}' contains invalid INCREMENT.", 2753, 16, state);

    /// <summary>
    /// Mimics SQL Server error 177: <c>IDENTITY(type, seed, increment)</c> in
    /// the select list of a query without an <c>INTO</c> clause.
    /// </summary>
    internal static SimulatedSqlException IdentityFunctionWithoutInto() =>
        new("The IDENTITY function can only be used when the SELECT statement has an INTO clause.", 177, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1057: <c>SELECT … INTO</c> with the
    /// <c>IDENTITY()</c> function whose query is a set operation.
    /// </summary>
    internal static SimulatedSqlException IdentityFunctionWithSetOperator() =>
        new("The IDENTITY function cannot be used with a SELECT INTO statement containing a UNION, INTERSECT or EXCEPT operator.", 1057, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 8108: <c>SELECT … INTO</c>'s <c>IDENTITY()</c>
    /// function alongside a column that inherits the identity property from
    /// its source.
    /// </summary>
    internal static SimulatedSqlException IdentityFunctionWithInheritedIdentity(string tableName, string columnName) =>
        new($"Cannot add identity column, using the SELECT INTO statement, to table '{tableName}', which already has column '{columnName}' that inherits the identity property.", 8108, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 8109: two <c>IDENTITY()</c> functions in one
    /// <c>SELECT … INTO</c>.
    /// </summary>
    internal static SimulatedSqlException MultipleIdentityFunctions(string tableName) =>
        new($"Attempting to add multiple identity columns to table '{tableName}' using the SELECT INTO statement.", 8109, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2761: the <c>ROWGUIDCOL</c> property was declared
    /// on a column whose type isn't <c>uniqueidentifier</c>. Probe-confirmed
    /// wording / number / state (SQL Server 2025, 2026-07-17).
    /// </summary>
    internal static SimulatedSqlException RowGuidColRequiresUniqueIdentifier() =>
        new("The ROWGUIDCOL property can only be specified on the uniqueidentifier data type.", 2761, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 8196: more than one column in a table was
    /// declared with the <c>ROWGUIDCOL</c> property — state 1 within one
    /// column list, 16 for an <c>ALTER TABLE … ADD</c> onto a table that
    /// already has one (SQL Server 2025, probed 2026-07-17 and 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException MultipleRowGuidColumns(byte state = 1) =>
        new("Duplicate column specified as ROWGUIDCOL.", 8196, 16, state);

    /// <summary>
    /// Mimics SQL Server error 8115's IDENTITY-specific wording: the next
    /// identity value would overflow the column's underlying integer type.
    /// Distinct from <see cref="ArithmeticOverflow"/> in only one word
    /// (<c>IDENTITY</c> vs <c>expression</c>) but real SQL Server emits the
    /// IDENTITY variant for this code path.
    /// </summary>
    internal static SimulatedSqlException IdentityOverflow(string targetTypeName) =>
        new($"Arithmetic overflow error converting IDENTITY to data type {targetTypeName}.", 8115, 16, 1) { IsIdentityOverflow = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 8110: more than one column or table-level
    /// PRIMARY KEY clause was declared in a CREATE TABLE. State 0, probed
    /// 2026-09-24 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException MultiplePrimaryKey(string tableName) =>
        new($"Cannot add multiple PRIMARY KEY constraints to table '{tableName}'.", 8110, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 8111: a PRIMARY KEY constraint named a column
    /// that allows NULLs. Real SQL Server fires this only when the column was
    /// explicitly declared <c>NULL</c>; bare PK with no nullability stated
    /// silently flips the column to NOT NULL instead. Followed by Msg 1750
    /// state 0 from both <c>CREATE TABLE</c> and <c>ALTER TABLE</c> (probed
    /// 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException PrimaryKeyOnNullableColumn(string tableName) =>
        ConstraintRefusedCompiling(new($"Cannot define PRIMARY KEY constraint on nullable column in table '{tableName}'.", 8111, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 1919: a column whose type SQL Server doesn't
    /// allow as a key column appeared in a PRIMARY KEY or UNIQUE constraint or
    /// an index's key. Triggers for <c>text</c>, <c>ntext</c>, <c>image</c>, and
    /// any <c>varchar(MAX)</c> / <c>nvarchar(MAX)</c> / <c>varbinary(MAX)</c>, and
    /// at state 3 for a sparse column (probed 2026-09-25); a constraint or an
    /// index declared in CREATE TABLE follows it with Msg 1750 (probed
    /// 2026-09-30).
    /// </summary>
    internal static SimulatedSqlException KeyColumnInvalidType(string columnName, string tableName, byte state = 1) =>
        new($"Column '{columnName}' in table '{tableName}' is of a type that is invalid for use as a key column in an index.", 1919, 16, state);

    /// <summary>
    /// Mimics SQL Server error 16203: a scalar function declared
    /// <c>WITH INLINE = ON</c> has a body the optimizer can't inline (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InlineOptionNotValid() =>
        new("The option \"INLINE=ON\" is not valid for this function. Check the documentation for the constructs supported with INLINE option in a function.", 16203, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1977: <c>CREATE INDEX</c> keyed an <c>xml</c>
    /// column, which only an XML index may index (probed 2026-09-30 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IndexKeyOnXmlColumn(string indexName, string tableName, string columnName) =>
        new($"Could not create index '{indexName}' on table '{tableName}'. Only XML Index can be created on XML column '{columnName}'.", 1977, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1999: an index's <c>INCLUDE</c> list named a
    /// <c>text</c>, <c>ntext</c> or <c>image</c> column (probed 2026-09-30
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IncludedColumnInvalidType(string columnName, string tableName) =>
        new($"Column '{columnName}' in table '{tableName}' is of a type that is invalid for use as included column in an index.", 1999, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1711: <c>PRIMARY KEY</c> targeted a computed
    /// column that isn't <c>PERSISTED</c>. Probe-confirmed at CREATE TABLE
    /// (the ALTER-ADD-PK path raises Msg 8111 instead, via the non-persisted-
    /// implies-nullable shortcut). Real SQL Server uses identical wording.
    /// </summary>
    internal static SimulatedSqlException ComputedColumnPkRequiresPersisted(string columnName, string tableName) =>
        ConstraintRefusedCompiling(new($"Cannot define PRIMARY KEY constraint on column '{columnName}' in table '{tableName}'. The computed column has to be persisted and not nullable.", 1711, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 2113: an <c>INSTEAD OF DELETE</c> / <c>UPDATE</c>
    /// trigger on a table carrying a cascading foreign key. The two are
    /// mutually exclusive because the cascade writes the child rows itself,
    /// which an INSTEAD OF trigger exists to intercept.
    /// </summary>
    /// <remarks>
    /// The doubled space in "This is  because" is real's own, reproduced
    /// verbatim (probe-confirmed against SQL Server 2025).
    /// </remarks>
    internal static SimulatedSqlException InsteadOfTriggerOnCascadingForeignKey(string triggerName, string qualifiedTableName) =>
        new($"Cannot create INSTEAD OF DELETE or INSTEAD OF UPDATE TRIGGER '{triggerName}' on table '{qualifiedTableName}'. This is  because the table has a FOREIGN KEY with cascading DELETE or UPDATE.", 2113, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 1787: the same conflict reached from the other
    /// side — a cascading foreign key declared on a table that already carries
    /// an <c>INSTEAD OF DELETE</c> / <c>UPDATE</c> trigger. Names the table
    /// unqualified, followed by Msg 1750 (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CascadingForeignKeyOnInsteadOfTriggerTable(string constraintName, string tableName) =>
        FollowedByConstraintNotCreated(new($"Cannot define foreign key constraint '{constraintName}' with cascaded DELETE or UPDATE on table '{tableName}' because the table has an INSTEAD OF DELETE or UPDATE TRIGGER defined on it.", 1787, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 10609: a filtered index's <c>WHERE</c> predicate
    /// names a computed column. Real refuses it whether or not the column is
    /// <c>PERSISTED</c> (probe-confirmed both ways), and names the table
    /// two-part.
    /// </summary>
    internal static SimulatedSqlException FilteredIndexOnComputedColumn(string indexName, string qualifiedTableName, string columnName, bool forStatistics = false) =>
        new($"Filtered {(forStatistics ? "statistics" : "index")} '{indexName}' cannot be created on table '{qualifiedTableName}' because the column '{columnName}' in the filter expression is a computed column. Rewrite the filter expression so that it does not include this column.", 10609, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2729: a computed column named as an index,
    /// statistics or partition key whose expression isn't deterministic — the
    /// value would differ between the stored key and a fresh evaluation.
    /// Through a constraint, <paramref name="viaConstraint"/>, Msg 1750 follows
    /// it (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ComputedColumnNotDeterministicForIndex(string columnName, string tableName, bool viaConstraint)
    {
        var error = new SimulatedSqlException($"Column '{columnName}' in table '{tableName}' cannot be used in an index or statistics or as a partition key because it is non-deterministic.", 2729, 16, 1);
        return viaConstraint ? FollowedByConstraintNotCreated(error) : error;
    }

    /// <summary>
    /// Mimics SQL Server error 2709: a computed column named as an index or
    /// statistics key that calls a schema-bound function reading user data
    /// (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ComputedColumnAccessesDataForIndex(string columnName, string tableName, bool viaConstraint)
    {
        var error = new SimulatedSqlException($"Column '{columnName}' in table '{tableName}' cannot be used in an index or statistics or as a partition key because it does user or system data access.", 2709, 16, 1);
        return viaConstraint ? FollowedByConstraintNotCreated(error) : error;
    }

    /// <summary>
    /// Mimics SQL Server error 2799: a non-persisted computed column named as
    /// an index or statistics key whose expression touches <c>float</c> /
    /// <c>real</c> anywhere — real won't key on a value it can't reproduce bit
    /// for bit. Through a constraint, <paramref name="viaConstraint"/>, Msg
    /// 1750 follows it (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ComputedColumnImpreciseForIndex(string indexName, string tableName, string columnName, bool viaConstraint)
    {
        var error = new SimulatedSqlException($"Cannot create index or statistics '{indexName}' on table '{tableName}' because the computed column '{columnName}' is imprecise and not persisted. Consider removing column from index or statistics key or marking computed column persisted.", 2799, 16, 1);
        return viaConstraint ? FollowedByConstraintNotCreated(error) : error;
    }

    /// <summary>
    /// Mimics SQL Server error 8102: an UPDATE statement targeted an identity
    /// column. <c>SET IDENTITY_INSERT</c> only opens INSERT to identity
    /// values; UPDATE on an identity column is rejected unconditionally.
    /// </summary>
    internal static SimulatedSqlException CannotUpdateIdentityColumn(string columnName) =>
        new($"Cannot update identity column '{columnName}'.", 8102, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 273: an INSERT supplied an explicit value for
    /// a <c>rowversion</c> / <c>timestamp</c> column. The column is
    /// auto-generated; explicit values are never accepted (no
    /// <c>IDENTITY_INSERT</c> analog). Wording verbatim from the probed
    /// server, including the recommendation in the second sentence.
    /// </summary>
    internal static SimulatedSqlException CannotInsertExplicitTimestamp() =>
        new("Cannot insert an explicit value into a timestamp column. Use INSERT with a column list to exclude the timestamp column, or insert a DEFAULT into the timestamp column.", 273, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 272: an UPDATE statement's SET clause targeted
    /// a <c>rowversion</c> / <c>timestamp</c> column. The column is
    /// auto-bumped on every UPDATE; manual sets are never accepted.
    /// </summary>
    internal static SimulatedSqlException CannotUpdateTimestampColumn() =>
        new("Cannot update a timestamp column.", 272, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2738: a CREATE TABLE declared a second
    /// <c>rowversion</c> / <c>timestamp</c> column. SQL Server allows at most
    /// one per table. Wording verbatim — note the "timestamp" word in the
    /// message regardless of which spelling the user wrote.
    /// </summary>
    internal static SimulatedSqlException MultipleTimestampColumns(string tableName, string secondColumnName) =>
        new($"A table can only have one timestamp column. Because table '{tableName}' already has one, the column '{secondColumnName}' cannot be added.", 2738, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 15150: <c>DROP SCHEMA</c> targeted a built-in /
    /// reserved schema (<c>dbo</c>, <c>sys</c>, <c>INFORMATION_SCHEMA</c>,
    /// <c>guest</c>, …). Real SQL Server treats these as un-droppable even when
    /// empty; the simulator matches that rejection. Probe-confirmed verbatim
    /// against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException CannotDropProtectedSchema(string schemaName) =>
        new($"Cannot drop the schema '{schemaName}'.", 15150, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151 (drop-schema variant): <c>DROP SCHEMA</c>
    /// targeted a name that doesn't exist (suppressed by <c>IF EXISTS</c>).
    /// Probe-confirmed verbatim wording against SQL Server 2025; SQL Server
    /// reuses Msg 15151 for several "doesn't exist or no permission" lookups
    /// — the simulator surfaces the variant matching each statement's noun.
    /// </summary>
    internal static SimulatedSqlException CannotDropSchemaDoesNotExist(string schemaName) =>
        new($"Cannot drop the schema '{schemaName}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151 (alter-schema variant): <c>ALTER SCHEMA
    /// dest TRANSFER ...</c> named a destination schema that doesn't exist.
    /// Probe-confirmed verbatim wording — same Msg / Class / State as the
    /// drop-schema-missing variant, distinct only in the "alter" vs "drop"
    /// verb in the message body.
    /// </summary>
    internal static SimulatedSqlException CannotAlterSchemaDoesNotExist(string schemaName) =>
        new($"Cannot alter the schema '{schemaName}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151 (find-object variant): <c>ALTER SCHEMA
    /// ... TRANSFER source.obj</c> named a source object (table / view /
    /// function / procedure / sequence) that doesn't resolve. The object's
    /// leaf name is reported (probe-confirmed) — the qualifier doesn't appear
    /// in the canonical message.
    /// </summary>
    internal static SimulatedSqlException CannotFindObject(string objectLeafName) =>
        new($"Cannot find the object '{objectLeafName}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151 (find-type variant): <c>ALTER SCHEMA
    /// ... TRANSFER TYPE::source.name</c> named a user-defined type that
    /// doesn't resolve. Probe-confirmed wording variant — the canonical
    /// "type" noun replaces "object".
    /// </summary>
    internal static SimulatedSqlException CannotFindType(string typeLeafName) =>
        new($"Cannot find the type '{typeLeafName}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151 (find-xml-schema-collection variant):
    /// <c>ALTER SCHEMA … TRANSFER XML SCHEMA COLLECTION::name</c> named a
    /// collection that doesn't resolve (probed 2026-09-26).
    /// </summary>
    internal static SimulatedSqlException CannotFindXmlSchemaCollection(string leafName) =>
        new($"Cannot find the xml schema collection '{leafName}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3729: <c>DROP SCHEMA</c> rejected because the
    /// schema still contains at least one object. SQL Server names the first
    /// object found in the dependency-graph walk (which often happens to be
    /// an auto-named PK / UNIQUE / CHECK constraint rather than the table
    /// itself); the simulator picks a representative name from the same
    /// dict scan. Probe-confirmed verbatim wording against SQL Server 2025;
    /// it ends the batch and rolls the transaction back (probed 2026-10-04
    /// and 2026-12-27).
    /// </summary>
    internal static SimulatedSqlException CannotDropSchemaBecauseNotEmpty(string schemaName, string objectName) =>
        new SimulatedSqlException($"Cannot drop schema '{schemaName}' because it is being referenced by object '{objectName}'.", 3729, 16, 1).AbortingAsUnderXactAbort();

    /// <summary>
    /// Mimics SQL Server error 3729: a <c>DROP</c> targeted an object that a
    /// <c>WITH SCHEMABINDING</c> module references. <paramref name="statement"/>
    /// is the verb pair real echoes (<c>DROP TABLE</c> / <c>DROP VIEW</c> /
    /// <c>DROP FUNCTION</c>), the target is echoed as the statement spelled it
    /// (<c>'t'</c> unqualified, <c>'dbo.t'</c> qualified), and the blocking
    /// module surfaces as its bare leaf. Probe-confirmed verbatim against SQL
    /// Server 2025 — state 1, distinct from the ALTER form's state 3.
    /// </summary>
    internal static SimulatedSqlException CannotDropReferencedBySchemaBoundObject(
        string statement, string writtenName, string referencingName, byte state = 1) =>
        new($"Cannot {statement} '{writtenName}' because it is being referenced by object '{referencingName}'.", 3729, 16, state);

    /// <summary>
    /// Mimics SQL Server error 3729: an <c>ALTER</c> (or <c>CREATE OR
    /// ALTER</c>) of a view or function that a <c>WITH SCHEMABINDING</c>
    /// module references. Real omits the object kind here — the message reads
    /// <c>Cannot ALTER 'dbo.f'</c> — echoes the name as the statement spelled
    /// it, carries state 3, and attributes the error to the altered module as
    /// its Procedure. Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException CannotAlterReferencedBySchemaBoundObject(
        string writtenName, string moduleLeafName, string referencingName) =>
        new($"Cannot ALTER '{writtenName}' because it is being referenced by object '{referencingName}'.",
            new SimulatedError(@class: 16, lineNumber: 0,
                message: $"Cannot ALTER '{writtenName}' because it is being referenced by object '{referencingName}'.",
                number: 3729, procedure: moduleLeafName, server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 3));

    /// <summary>
    /// Mimics SQL Server error 15336: <c>sp_rename</c> targeted an object a
    /// <c>WITH SCHEMABINDING</c> module references, or a column such a module,
    /// a computed column or a CHECK constraint reads. Real echoes the
    /// <c>@objname</c> as passed — <c>'dbo.t'</c> for the object form,
    /// <c>'dbo.t.c'</c> for the column form — and raises the two from lines
    /// 794 and 774 of <c>sp_rename</c> (probed 2026-09-30 against SQL Server
    /// 2025), which is the line this carries until the procedure's error site
    /// stamps it.
    /// </summary>
    internal static SimulatedSqlException RenameParticipatesInEnforcedDependencies(string objName, bool column)
    {
        var message = $"Object '{objName}' cannot be renamed because the object participates in enforced dependencies.";
        return new(message, new SimulatedError(@class: 16, lineNumber: column ? 774 : 794, message, 15336, procedure: "sp_rename", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 1));
    }

    /// <summary>
    /// Mimics SQL Server error 15348: <c>ALTER SCHEMA … TRANSFER</c> targeted
    /// an object a <c>WITH SCHEMABINDING</c> module references. The message
    /// names nothing — probe-confirmed verbatim, including real's unspaced
    /// "schemabound". Transferring the schema-bound module itself is allowed.
    /// </summary>
    internal static SimulatedSqlException CannotTransferSchemaBoundObject() =>
        new("Cannot transfer a schemabound object.", 15348, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2720: a schema-bound module's body naming a
    /// system object, echoed as written (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException CannotSchemaBindSystemObject(string moduleKind, string qualifiedModuleName, string referencedName) =>
        new($"Cannot schema bind {moduleKind} '{qualifiedModuleName}' because it references system object '{referencedName}'.", 2720, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 2788: a schema-bound module's body naming a
    /// synonym (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SynonymInSchemaBoundObject() =>
        new("Synonyms are invalid in a schemabound object or a constraint expression.", 2788, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 4512: a <c>WITH SCHEMABINDING</c> body named a
    /// FROM-clause source with something other than a two-part name.
    /// <paramref name="moduleKind"/> is the word real echoes (<c>view</c> /
    /// <c>function</c>). Probe-confirmed verbatim against both a one-part
    /// (<c>FROM t</c>) and a three-part (<c>FROM master.dbo.t</c>) name.
    /// </summary>
    internal static SimulatedSqlException CannotSchemaBindInvalidName(
        string moduleKind, string qualifiedModuleName, string referencedName) =>
        new($"Cannot schema bind {moduleKind} '{qualifiedModuleName}' because name '{referencedName}' is invalid for schema binding. Names must be in two-part format and an object cannot reference itself.", 4512, 16, 3) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 4513: a <c>WITH SCHEMABINDING</c> body
    /// referenced a view or function that isn't itself schema bound — the rule
    /// that makes the dependency graph closed under schema binding.
    /// Probe-confirmed verbatim; state 2.
    /// </summary>
    internal static SimulatedSqlException CannotSchemaBindNotSchemaBound(
        string moduleKind, string qualifiedModuleName, string referencedName) =>
        new($"Cannot schema bind {moduleKind} '{qualifiedModuleName}'. '{referencedName}' is not schema bound.", 4513, 16, 2) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 2789 state 2: a <c>WITH SCHEMABINDING</c>
    /// function's table-valued parameter names its type in one part (probed
    /// 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SchemaBoundTableTypeNeedsTwoPartName(string typeName) =>
        new($"Must specify a two-part name for table '{typeName}' in a schemabound object or a constraint expression.", 2789, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 2792, once per site: a <c>WITH SCHEMABINDING</c>
    /// function that spells an alias type for a parameter, its scalar return
    /// type or a local variable (state 1, each at the line of its own site), or
    /// — when no such site exists — for a table column, which real reports once
    /// however many there are (state 2, probed 2026-09-29 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException SchemaBoundAliasType(List<(int State, int Line)> sites)
    {
        var errors = new List<SimulatedSqlException>(sites.Count);
        foreach (var (state, line) in sites)
            errors.Add(new SimulatedSqlException("Cannot specify a sql CLR type in a Schema-bound object or a constraint expression.", 2792, 16, (byte)state).PinLine(line));
        return Aggregate(errors);
    }

    /// <summary>
    /// Mimics SQL Server error 15530: <c>ALTER SCHEMA dest TRANSFER source.obj</c>
    /// rejected because <paramref name="objectLeafName"/> is already present
    /// in the destination schema. The canonical wording surfaces only the
    /// object's leaf (the destination schema isn't part of the message), and
    /// the noun is the class transferred — <c>object</c>, <c>type</c> or
    /// <c>xml schema collection</c>. Probe-confirmed verbatim against SQL
    /// Server 2025.
    /// </summary>
    internal static SimulatedSqlException ObjectAlreadyExistsInDestination(string objectLeafName, string noun = "object") =>
        new($"The {noun} with name \"{objectLeafName}\" already exists.", 15530, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15347: <c>ALTER SCHEMA TRANSFER</c> targeted
    /// an object that's owned by a parent (the common case is a DML trigger,
    /// whose schema follows its parent table / view automatically — the
    /// trigger can't be transferred independently). Probe-confirmed verbatim
    /// wording.
    /// </summary>
    internal static SimulatedSqlException CannotTransferObjectOwnedByParent() =>
        new("Cannot transfer an object that is owned by a parent object.", 15347, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13501: a column declared <c>GENERATED ALWAYS
    /// AS ROW START / END</c> must be typed <c>datetime2</c>. Probe-confirmed
    /// wording against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException TemporalGeneratedColumnInvalidType(string columnName, byte state = 1) =>
        new($"Temporal generated always column '{columnName}' has invalid data type.", 13501, 16, state);

    /// <summary>
    /// Mimics SQL Server error 13504: <c>PERIOD FOR SYSTEM_TIME (startCol, endCol)</c>
    /// was declared but no column was declared <c>GENERATED ALWAYS AS ROW
    /// START</c> to back it (or the start name didn't match any such column).
    /// Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException TemporalRowStartMissing() =>
        new("Temporal 'GENERATED ALWAYS AS ROW START' column definition missing.", 13504, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13505: symmetric to <see cref="TemporalRowStartMissing"/>
    /// — no <c>GENERATED ALWAYS AS ROW END</c> column matched the period
    /// definition's end name. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException TemporalRowEndMissing() =>
        new("Temporal 'GENERATED ALWAYS AS ROW END' column definition missing.", 13505, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13506: <c>PERIOD FOR SYSTEM_TIME (start, end)</c>
    /// names <c>start</c>, but the column either doesn't exist or isn't a
    /// <c>GENERATED ALWAYS AS ROW START</c> column. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException TemporalPeriodStartNotMatching() =>
        new("System-versioned table SYSTEM_TIME period definition start column name not matching 'GENERATED ALWAYS AS ROW START' column name.", 13506, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13507: symmetric to <see cref="TemporalPeriodStartNotMatching"/>
    /// — the period's end column name doesn't match any <c>GENERATED ALWAYS
    /// AS ROW END</c> column. Probe-confirmed wording (raised both when the
    /// referenced column doesn't exist and when it exists but isn't
    /// generated-as-row-end).
    /// </summary>
    internal static SimulatedSqlException TemporalPeriodEndNotMatching() =>
        new("System-versioned table SYSTEM_TIME period definition end column name not matching 'GENERATED ALWAYS AS ROW END' column name.", 13507, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13509: at least one column is declared
    /// <c>GENERATED ALWAYS AS ROW START / END</c> but the table has no
    /// <c>PERIOD FOR SYSTEM_TIME</c> declaration backing it. Probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException TemporalGeneratedColumnWithoutPeriod() =>
        new("Cannot create generated always column when SYSTEM_TIME period is not defined.", 13509, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13587: a period column on a system-versioned
    /// temporal table was declared with explicit <c>NULL</c>. Probe-confirmed
    /// wording (the implicit <c>NOT NULL</c> form is required).
    /// State 1 from a CREATE TABLE's own period, 3 from ALTER TABLE ADD PERIOD
    /// (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException TemporalPeriodColumnNullable(string columnName, byte state = 1) =>
        new($"Period column '{columnName}' in a system-versioned temporal table cannot be nullable.", 13587, 16, state);

    /// <summary>
    /// Mimics SQL Server error 13513: <c>PERIOD FOR SYSTEM_TIME</c> named two
    /// <c>datetime2</c> columns of different declared precision. Probe-confirmed
    /// wording against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException TemporalPeriodColumnPrecisionMismatch() =>
        new("SYSTEM_TIME period columns cannot have different datatype precision.", 13513, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13575: <c>ALTER TABLE … ADD PERIOD FOR
    /// SYSTEM_TIME</c> over a table holding a row whose end-of-period value
    /// isn't the maximum its declared precision can carry. Real checks the end
    /// column alone — a start ahead of its end passes. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException AddPeriodEndNotMaxDatetime(string qualifiedTableName) =>
        new($"ADD PERIOD FOR SYSTEM_TIME failed because table '{qualifiedTableName}' contains records where end of period is not equal to MAX datetime.", 13575, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 13597: <c>ALTER TABLE … ADD PERIOD FOR
    /// SYSTEM_TIME</c> on a table that already carries one. Real raises it
    /// ahead of every column check. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException TemporalPeriodAlreadyDefined(string qualifiedTableName, byte state = 2) =>
        new($"Temporal SYSTEM_TIME period is already defined on table '{qualifiedTableName}'.", 13597, 16, state);

    /// <summary>
    /// Mimics SQL Server error 4924: <c>ALTER TABLE … ADD PERIOD FOR
    /// SYSTEM_TIME</c> named a column the table doesn't have — which a computed
    /// column counts as, real not offering one as a period candidate at all.
    /// The table is named unqualified, as the sibling 4924 forms name it, at
    /// state 5 for the start column and 6 for the end (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException AddPeriodColumnDoesNotExist(string columnName, string tableName, byte state) =>
        new($"ADD PERIOD FOR SYSTEM_TIME failed because column '{columnName}' does not exist in table '{tableName}'.", 4924, 16, state);

    /// <summary>Msg 37345: a second <c>TRANSACTION_ID</c> / <c>SEQUENCE_NUMBER</c> column of one kind, <paramref name="spelling"/> as <c>GENERATED ALWAYS AS …</c>.</summary>
    internal static SimulatedSqlException LedgerColumnRepeated(string spelling, byte state) =>
        new($"Table cannot have more than one '{spelling}' column.", 37345, 16, state);

    /// <summary>Msg 37346: a <c>TRANSACTION_ID</c> / <c>SEQUENCE_NUMBER</c> column that isn't a <c>bigint</c>, its state the kind's as <see cref="LedgerColumnRepeated"/>'s.</summary>
    internal static SimulatedSqlException LedgerColumnInvalidType(string spelling, string columnName, byte state) =>
        new($"'{spelling}' column '{columnName}' has invalid data type.", 37346, 16, state);

    /// <summary>Msg 37347: a <c>TRANSACTION_ID START</c> / <c>SEQUENCE_NUMBER START</c> column declared <c>NULL</c>.</summary>
    internal static SimulatedSqlException LedgerStartColumnNullable(string spelling, string columnName) =>
        new($"'{spelling}' column '{columnName}' cannot be nullable.", 37347, 16, 1);

    /// <summary>Msg 37348: a <c>TRANSACTION_ID END</c> / <c>SEQUENCE_NUMBER END</c> column declared <c>NOT NULL</c>.</summary>
    internal static SimulatedSqlException LedgerEndColumnNotNullable(string spelling, string columnName) =>
        new($"'{spelling}' column '{columnName}' can only be nullable.", 37348, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13536: <c>INSERT</c> supplied an explicit
    /// value for a column declared <c>GENERATED ALWAYS AS ROW START / END</c>, or a ledger kind.
    /// Period columns are engine-populated and not user-writable. Probe-
    /// confirmed wording against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException CannotInsertExplicitGeneratedAlways(string qualifiedTableName) =>
        new($"Cannot insert an explicit value into a GENERATED ALWAYS column in table '{qualifiedTableName}'. Use INSERT with a column list to exclude the GENERATED ALWAYS column, or insert a DEFAULT into GENERATED ALWAYS column.", 13536, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13537: <c>UPDATE</c> set a value on a column
    /// declared <c>GENERATED ALWAYS AS ROW START / END</c>. Probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException CannotUpdateGeneratedAlways(string qualifiedTableName) =>
        new($"Cannot update GENERATED ALWAYS columns in table '{qualifiedTableName}'.", 13537, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13735: <c>ALTER COLUMN … { ADD | DROP } HIDDEN</c>
    /// named a column that isn't a period column (probed 2026-10-02 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException HiddenOnNonGeneratedColumn(string columnName, string tableName) =>
        new($"Cannot alter HIDDEN attribute on column '{columnName}' in table '{tableName}' because this column is not a generated always column.", 13735, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13535: a write to a system-versioned table met
    /// a row whose period another transaction started after this one began,
    /// so the version it would retire would end before it started. It ends
    /// the statement, the transaction staying open (probed 2026-10-03 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SystemTimeBeforePeriodStart(string qualifiedTableName) =>
        new($"Data modification failed on system-versioned table '{qualifiedTableName}' because transaction time was earlier than period start time for affected records.", 13535, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 13559: a direct <c>INSERT</c> targeted the
    /// history sibling of a system-versioned temporal table. History rows
    /// are populated by the engine via UPDATE / DELETE on the parent.
    /// Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException CannotInsertIntoTemporalHistoryTable(string qualifiedTableName) =>
        new($"Cannot insert rows in a temporal history table '{qualifiedTableName}'.", 13559, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13552: <c>DROP TABLE</c> rejected because the
    /// target is a system-versioned temporal table (parent or history). The
    /// caller must first <c>ALTER TABLE … SET (SYSTEM_VERSIONING = OFF)</c>.
    /// Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException CannotDropTemporalTable(string qualifiedTableName) =>
        new($"Drop table operation failed on table '{qualifiedTableName}' because it is not a supported operation on system-versioned temporal tables.", 13552, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13591: <c>ALTER TABLE … SET (SYSTEM_VERSIONING
    /// = OFF)</c> targeted a table that isn't system-versioned. Fires for
    /// plain regular tables and for the history sibling itself (the history
    /// sibling carries the <c>HISTORY_TABLE</c> role but doesn't "have"
    /// versioning — only the parent does). Probe-confirmed wording against
    /// SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException SystemVersioningNotOn(string qualifiedTableName) =>
        new($"SYSTEM_VERSIONING is not turned ON for table '{qualifiedTableName}'.", 13591, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13596: <c>ALTER TABLE … SET (SYSTEM_VERSIONING
    /// = ON)</c> — with no <c>HISTORY_TABLE</c> option — targeted a base table
    /// that's already system-versioned. Naming the *current* history table
    /// instead is accepted (it's how a retention period is changed in place);
    /// naming a different one raises
    /// <see cref="TemporalHistoryTableNameNotCorrect"/> /
    /// <see cref="TemporalTableAlreadyHasHistoryTable"/>. Probe-confirmed
    /// wording against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException SystemVersioningAlreadyOn(string qualifiedTableName) =>
        new($"SYSTEM_VERSIONING is already turned ON for table '{qualifiedTableName}'.", 13596, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13595: <c>ALTER TABLE … SET (SYSTEM_VERSIONING
    /// = ON (HISTORY_TABLE = name))</c> on an already-versioned base named an
    /// existing table other than the base's current history sibling.
    /// Probe-confirmed wording against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException TemporalHistoryTableNameNotCorrect(string qualifiedHistoryName, string qualifiedTableName) =>
        new($"Temporal history table name '{qualifiedHistoryName}' is not correct for current table '{qualifiedTableName}'.", 13595, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13757: same shape as
    /// <see cref="TemporalHistoryTableNameNotCorrect"/>, but the named history
    /// table doesn't resolve at all — real checks the existing link before it
    /// resolves the name, so an unresolvable name on an already-versioned base
    /// reports the link rather than Msg 4902. Probe-confirmed wording against
    /// SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException TemporalTableAlreadyHasHistoryTable(string qualifiedTableName) =>
        new($"Temporal table '{qualifiedTableName}' already has history table defined. Consider dropping system_versioning first if you want to use different history table.", 13757, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13514: the named history table is already
    /// serving as another base table's history sibling
    /// (<c>IsHistoryTable=true</c>) or is itself a system-versioned base.
    /// Probe-confirmed wording against SQL Server 2025 — identical from the
    /// <c>CREATE TABLE</c> and <c>ALTER TABLE</c> paths.
    /// </summary>
    internal static SimulatedSqlException HistoryTableAlreadyInUse(string qualifiedTableName) =>
        new($"History table '{qualifiedTableName}' is already in use.", 13514, 16, 1) { TerminatesBatch = true };

    /// <summary>
    /// Mimics SQL Server error 13515: the candidate history table carries a
    /// PRIMARY KEY / UNIQUE constraint or a unique index of its own. Real
    /// checks this before the foreign-key, constraint and IDENTITY rejections
    /// and before any column-shape comparison. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableHasUniqueKeys(string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because history table '{qualifiedHistoryName}' has custom unique keys defined. Consider dropping all unique keys and trying again.", 13515, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13516: the candidate history table declares
    /// FOREIGN KEY constraints. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableHasForeignKeys(string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because history table '{qualifiedHistoryName}' has foreign keys defined. Consider dropping all foreign keys and trying again.", 13516, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13517: the candidate history table declares
    /// CHECK constraints. DEFAULT constraints are *not* covered — real accepts
    /// a history table carrying them (probe-confirmed). Probe-confirmed
    /// wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableHasConstraints(string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because history table '{qualifiedHistoryName}' has table or column constraints defined. Consider dropping all table and column constraints and trying again.", 13517, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13518: the candidate history table has an
    /// IDENTITY column. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableHasIdentityColumn(string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because history table '{qualifiedHistoryName}' has IDENTITY column specification. Consider dropping all IDENTITY column specifications and trying again.", 13518, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13523: base and candidate history table have
    /// different column counts. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableColumnCountMismatch(string qualifiedTableName, int baseColumnCount, string qualifiedHistoryName, int historyColumnCount) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because table '{qualifiedTableName}' has {baseColumnCount} columns and table '{qualifiedHistoryName}' has {historyColumnCount} columns.", 13523, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13524: the columns at the same 1-based ordinal
    /// have different names. Real walks the ordinals in order and reports the
    /// first column that differs in name, type, collation or nullability — so
    /// a name mismatch at a later ordinal loses to a type mismatch at an
    /// earlier one. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableColumnNameMismatch(string historyColumnName, int ordinal, string qualifiedHistoryName, string baseColumnName, string qualifiedTableName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because column '{historyColumnName}' at ordinal {ordinal} in history table '{qualifiedHistoryName}' has a different name than the column '{baseColumnName}' at the same ordinal in table '{qualifiedTableName}'.", 13524, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13525: matching columns have different declared
    /// types, rendered in their full declaration form (<c>nvarchar(60)</c>,
    /// <c>datetime2(3)</c>, <c>nvarchar(max)</c> in lower case). Probe-confirmed
    /// wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableColumnTypeMismatch(string columnName, string historyType, string qualifiedHistoryName, string baseType, string qualifiedTableName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because column '{columnName}' has data type {historyType.Replace("(MAX)", "(max)", StringComparison.Ordinal)} in history table '{qualifiedHistoryName}' which is different from corresponding column type {baseType.Replace("(MAX)", "(max)", StringComparison.Ordinal)} in table '{qualifiedTableName}'.", 13525, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13526: matching columns resolve to different
    /// collations. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableColumnCollationMismatch(string columnName, string qualifiedTableName, string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because column '{columnName}' does not have the same collation in tables '{qualifiedTableName}' and '{qualifiedHistoryName}'.", 13526, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13531: matching columns differ in nullability,
    /// in either direction. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableColumnNullabilityMismatch(string columnName, string qualifiedTableName, string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because column '{columnName}' does not have the same nullability attribute in tables '{qualifiedTableName}' and '{qualifiedHistoryName}'.", 13531, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13574: the candidate history table declares a
    /// <c>PERIOD FOR SYSTEM_TIME</c> of its own — checked ahead of every other
    /// history-table rejection. Probe-confirmed wording.
    /// </summary>
    internal static SimulatedSqlException HistoryTableContainsPeriod(string qualifiedHistoryName) =>
        new($"Setting SYSTEM_VERSIONING to ON failed because temporal history table '{qualifiedHistoryName}' contains SYSTEM_TIME period.", 13574, 16, 1) { TerminatesBatch = true, AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13743: <c>HISTORY_RETENTION_PERIOD</c> was given
    /// a count of zero or less. Probe-confirmed wording, which renders the
    /// offending number without quotes.
    /// </summary>
    internal static SimulatedSqlException InvalidHistoryRetentionPeriod(string value) =>
        new($"{value} is not a valid value for system versioning history retention period.", 13743, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13744: <c>HISTORY_RETENTION_PERIOD</c> named a
    /// unit outside DAY(S) / WEEK(S) / MONTH(S) / YEAR(S). Severity 15 (not
    /// 16 like the rest of the family) and the unit is echoed as written —
    /// both probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException InvalidHistoryRetentionUnit(string unit) =>
        new($"'{unit}' is not a valid history retention period unit for system versioning.", 13744, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 13765: a finite <c>HISTORY_RETENTION_PERIOD</c>
    /// was asked for on a base whose history table carries no clustered index
    /// leading with the period end column — the index real's aged-data cleanup
    /// task seeks through. State 1 when the history table has no clustered
    /// index at all, state 2 when it has one that leads with another column;
    /// both probe-confirmed, as is the wording and the database-qualified
    /// naming of both tables.
    /// </summary>
    internal static SimulatedSqlException FiniteRetentionRequiresHistoryClusteredIndex(string qualifiedTableName, string qualifiedHistoryName, byte state) =>
        new($"Setting finite retention period failed on system-versioned temporal table '{qualifiedTableName}' because the history table '{qualifiedHistoryName}' does not contain required clustered index. Consider creating a clustered columnstore or B-tree index starting with the column that matches end of SYSTEM_TIME period, on the history table.", 13765, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 13766: <c>DROP INDEX</c> targeted the clustered
    /// index a finite-retention history table needs. Real releases it once the
    /// corresponding base is back at INFINITE retention (or versioning is off),
    /// which is what the message's second sentence points at. Probe-confirmed
    /// wording; the index is named <c>schema.table.index</c> like Msg 3701's.
    /// </summary>
    internal static SimulatedSqlException CannotDropRetentionCleanupIndex(string qualifiedTableName, string indexName) =>
        new($"Cannot drop the clustered index '{qualifiedTableName}.{indexName}' because it is being used for automatic cleanup of aged data. Consider setting HISTORY_RETENTION_PERIOD to INFINITE on the corresponding system-versioned temporal table if you need to drop this index.", 13766, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4902: <c>ALTER TABLE</c> named a target that
    /// doesn't resolve to an existing table. The qualified name is reported
    /// verbatim in double-quotes (distinct from the single-quoted form Msg
    /// 208 uses for un-qualified DML name resolution). Probe-confirmed
    /// wording against SQL Server 2025: <c>ALTER TABLE dbo.tNoSuch SET
    /// (SYSTEM_VERSIONING = OFF)</c> on a missing target raises this rather
    /// than the generic Msg 208.
    /// </summary>
    internal static SimulatedSqlException CannotFindObjectForAlterTable(string nameAsWritten) =>
        new($"Cannot find the object \"{nameAsWritten}\" because it does not exist or you do not have permissions.", 4902, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1762 — a FOREIGN KEY declares <c>SET DEFAULT</c>
    /// while one or more of its referencing columns is NOT NULL and carries no
    /// DEFAULT — the action would have nothing to set. Probe-confirmed against
    /// SQL Server 2025, including the <c>"</c>-quoted constraint name (Msg 1776
    /// beside it uses <c>'</c>), and that a *nullable* referencing column
    /// without a default is accepted, since NULL is then the settable value.
    /// Real raises this at CREATE / ALTER, not on the first cascading delete.
    /// Its SET NULL sibling, Msg 1761, refuses a NOT NULL referencing column
    /// outright and is followed by Msg 1750 (probed 2026-10-01).
    /// </summary>
    internal static SimulatedSqlException ForeignKeySetNullOnNotNullColumn(string foreignKeyName) =>
        FollowedByConstraintNotCreated(new($"Cannot create the foreign key \"{foreignKeyName}\" with the SET NULL referential action, because one or more referencing columns are not nullable.", 1761, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1763, then Msg 1750: a FOREIGN KEY naming a
    /// table in another database, spelled as written (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyCrossDatabase(string writtenName) =>
        FollowedByConstraintNotCreated(new($"Cross-database foreign key references are not supported. Foreign key '{writtenName}'.", 1763, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1766, then Msg 1750 at state 0: a permanent
    /// table's FOREIGN KEY referencing a temporary table, named by its first
    /// referencing column (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyToTemporaryTable(string name) =>
        FollowedByConstraintNotCreated(new($"Foreign key references to temporary tables are not supported. Foreign key '{name}'.", 1766, 16, 0), state: 0);

    /// <summary>
    /// Mimics SQL Server error 8139: a FOREIGN KEY whose referenced column
    /// list differs in length from its own, which the statement is refused for
    /// as it compiles (probed 2026-10-01 and 2026-12-30 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyColumnCountMismatch(string tableName) =>
        new($"Number of referencing columns in foreign key differs from number of referenced columns, table '{tableName}'.", 8139, 16, 0) { RefusedRecompilingDeferred = true };

    /// <summary>
    /// Mimics SQL Server error 8136: a FOREIGN KEY lists a column twice, then
    /// Msg 8139 where the lists differ in length once each column counts once
    /// (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyDuplicateColumns(string tableName, bool countsDiffer)
    {
        var duplicate = new SimulatedSqlException($"Duplicate columns specified in FOREIGN KEY constraint key list, table '{tableName}'.", 8136, 16, 1);
        var refusal = countsDiffer ? FollowedBy(duplicate, ForeignKeyColumnCountMismatch(tableName)) : duplicate;
        refusal.RefusedRecompilingDeferred = true;
        refusal.CatchReadsFirstEntry = true;
        return refusal;
    }

    /// <summary>
    /// Mimics SQL Server error 1774, then Msg 1750: a FOREIGN KEY that names
    /// no referenced columns has more or fewer of its own than the referenced
    /// table's primary key (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyPrimaryKeyCountMismatch(string foreignKeyName, string referencedTableName) =>
        FollowedByConstraintNotCreated(new($"The number of columns in the referencing column list for foreign key '{foreignKeyName}' does not match those of the primary key in the referenced table '{referencedTableName}'.", 1774, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1762 — a FOREIGN KEY declares <c>SET DEFAULT</c>
    /// with a NOT NULL referencing column that has no default — then Msg 1750.
    /// </summary>
    internal static SimulatedSqlException ForeignKeySetDefaultWithoutDefault(string foreignKeyName) =>
        FollowedByConstraintNotCreated(new($"Cannot create the foreign key \"{foreignKeyName}\" with the SET DEFAULT referential action, because one or more referencing not-nullable columns lack a default constraint.", 1762, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1788, then Msg 1750: a FOREIGN KEY from an
    /// identity column declares any cascading action, <c>ON DELETE CASCADE</c>
    /// included (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CascadingForeignKeyOnIdentity(string foreignKeyName, string tableName, string columnName) =>
        FollowedByConstraintNotCreated(new($"Cascading foreign key '{foreignKeyName}' cannot be created where the referencing column '{tableName}.{columnName}' is an identity column.", 1788, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 8112: a single CREATE TABLE declares more than
    /// one CLUSTERED key constraint. Probe-confirmed against SQL Server 2025 —
    /// the inline-pair case has its own message, distinct from the Msg 1902 the
    /// CREATE INDEX and ALTER TABLE ADD CONSTRAINT paths raise (which names the
    /// existing clustered index; this one can't, since neither exists yet),
    /// an inline clustered index counting too (probed 2026-12-30).
    /// </summary>
    internal static SimulatedSqlException MultipleClusteredConstraints(string tableName) =>
        new($"Cannot add more than one clustered index for constraints on table '{tableName}'.", 8112, 16, 0) { RefusedRecompilingDeferred = true };

    /// <summary>
    /// Mimics SQL Server error 1776: a FOREIGN KEY's referenced column list
    /// doesn't match any PRIMARY KEY or UNIQUE constraint on the referenced
    /// table, followed by Msg 1750. Probe-confirmed verbatim wording against
    /// SQL Server 2025, and the pair's states (0, then 1) on 2026-09-24.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyNoMatchingKey(string referencedTable, string foreignKeyName) =>
        FollowedByConstraintNotCreated(new($"There are no primary or candidate keys in the referenced table '{referencedTable}' that match the referencing column list in the foreign key '{foreignKeyName}'.", 1776, 16, 0) { AbortsAsUnderXactAbort = true });

    /// <summary>
    /// Mimics SQL Server error 1770: a FOREIGN KEY's referenced column list
    /// names a column the referenced table doesn't have, followed by Msg 1750
    /// (probed 2026-09-28 against SQL Server 2025). Like every FOREIGN KEY
    /// definition error it ends the batch and rolls the transaction back, from
    /// <c>CREATE TABLE</c> as from <c>ALTER TABLE</c>.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyReferencesInvalidColumn(string foreignKeyName, string columnName, string referencedTable) =>
        FollowedByConstraintNotCreated(new($"Foreign key '{foreignKeyName}' references invalid column '{columnName}' in referenced table '{referencedTable}'.", 1770, 16, 0) { AbortsAsUnderXactAbort = true });

    /// <summary>
    /// Mimics SQL Server error 1778 (another type — <c>numeric</c> and
    /// <c>decimal</c> counting as two, an alias type as its base), 1753 (the
    /// same type at another length, precision or scale) and 1757 (another
    /// collation): a FOREIGN KEY column pair that differs, followed by
    /// Msg 1750 (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyColumnMismatch(int number, string referencedColumn, string referencingColumn, string foreignKeyName) =>
        FollowedByConstraintNotCreated(new(number switch
        {
            1753 => $"Column '{referencedColumn}' is not the same length or scale as referencing column '{referencingColumn}' in foreign key '{foreignKeyName}'. Columns participating in a foreign key relationship must be defined with the same length and scale.",
            1757 => $"Column '{referencedColumn}' is not of same collation as referencing column '{referencingColumn}' in foreign key '{foreignKeyName}'.",
            _ => $"Column '{referencedColumn}' is not the same data type as referencing column '{referencingColumn}' in foreign key '{foreignKeyName}'.",
        }, number, 16, 0)
        { AbortsAsUnderXactAbort = true });

    /// <summary>
    /// The class-0 Msg 1756 a temporary table's FOREIGN KEY draws in place of
    /// the constraint, which isn't created (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    internal static string TemporaryTableForeignKeySkippedMessage(string tableName) =>
        $"Skipping FOREIGN KEY constraint '{tableName}' definition for temporary table. FOREIGN KEY constraints are not enforced on local or global temporary tables.";

    /// <summary>
    /// Mimics SQL Server error 1775, followed by Msg 1750: a FOREIGN KEY
    /// written without a referenced column list points at a table whose
    /// primary key is disabled (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyReferencesDisabledPrimaryKey(string foreignKeyName, string referencedTable, string primaryKeyName) =>
        FollowedByConstraintNotCreated(new($"Cannot create foreign key '{foreignKeyName}' because it references object '{referencedTable}' whose PRIMARY KEY index '{primaryKeyName}' is disabled.", 1775, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 1773: a FOREIGN KEY written without a
    /// referenced column list points at a table carrying no PRIMARY KEY, so
    /// the implied column list has nothing to resolve against. Real reports
    /// this rather than Msg 1776, which is the explicit-list message, and
    /// follows it with the same Msg 1750. Probe-confirmed verbatim wording
    /// against SQL Server 2025 — a referenced table carrying only a UNIQUE
    /// constraint reports it too, since the implied list reads the primary key
    /// alone — and the pair's states (0, then 1) and the referenced table named
    /// as the statement wrote it on 2026-09-24.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyImplicitReferenceWithoutPrimaryKey(string foreignKeyName, string referencedTable) =>
        FollowedByConstraintNotCreated(new($"Foreign key '{foreignKeyName}' has implicit reference to object '{referencedTable}' which does not have a primary key defined on it.", 1773, 16, 0) { AbortsAsUnderXactAbort = true });

    /// <summary>
    /// Mimics SQL Server error 1764: a FOREIGN KEY's referencing column is a
    /// computed column that isn't PERSISTED. Raised by the table-level
    /// <c>CREATE TABLE</c> and <c>ALTER TABLE ADD CONSTRAINT</c> forms; the
    /// inline column form raises Msg 8183 at parse instead, before the
    /// constraint reaches resolution (probe-confirmed split). Msg 1776 wins
    /// when both apply. Real follows it with Msg 1750 state 1 (probed
    /// 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyOnNonPersistedComputedColumn(string columnName, string tableName) =>
        FollowedByConstraintNotCreated(NonPersistedComputedColumnInConstraint(columnName, tableName, "FOREIGN KEY CONSTRAINT"), state: 1);

    /// <summary>
    /// Mimics SQL Server error 1784: a FOREIGN KEY references a computed column
    /// that isn't PERSISTED, though a UNIQUE key or index holds it. The message
    /// gives the table's name without its schema, however the key wrote it, and
    /// real follows it with Msg 1750 state 1 (probed 2026-12-24 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException ForeignKeyReferencesNonPersistedComputedColumn(string foreignKeyName, string tableName, string columnName) =>
        FollowedByConstraintNotCreated(new($"Cannot create the foreign key '{foreignKeyName}' because the referenced column '{tableName}.{columnName}' is a non-persisted computed column.", 1784, 16, 1), state: 1);

    /// <summary>
    /// Mimics SQL Server error 1764 for a CHECK constraint whose predicate
    /// references a computed column that isn't PERSISTED. Raised by the
    /// table-level <c>CREATE TABLE</c> / <c>DECLARE @t TABLE</c> /
    /// <c>CREATE TYPE … AS TABLE</c> forms, by <c>ALTER TABLE … ADD
    /// CONSTRAINT … CHECK</c> (<c>WITH NOCHECK</c> included), and by an
    /// inline CHECK on a persisted computed column that reaches a
    /// non-persisted computed peer. A CHECK inline on the non-persisted
    /// column itself raises Msg 8183 at parse instead. Probe-confirmed to
    /// beat Msg 8141, so this walk runs ahead of the peer-reference gate.
    /// Real follows it with Msg 1750 state 0 (probed 2026-09-24 for
    /// <c>CREATE TABLE</c>).
    /// </summary>
    internal static SimulatedSqlException CheckConstraintOnNonPersistedComputedColumn(string columnName, string tableName) =>
        ConstraintRefusedCompiling(NonPersistedComputedColumnInConstraint(columnName, tableName, "CHECK CONSTRAINT"));

    /// <summary>
    /// Shared Msg 1764 body. Real names the offending constraint family in the
    /// quoted slot (<c>FOREIGN KEY CONSTRAINT</c> / <c>CHECK CONSTRAINT</c>)
    /// and capitalizes "Computed Column" — its wording, not a typo.
    /// </summary>
    private static SimulatedSqlException NonPersistedComputedColumnInConstraint(string columnName, string tableName, string constraintKind) =>
        new($"Computed Column '{columnName}' in table '{tableName}' is invalid for use in '{constraintKind}' because it is not persisted.", 1764, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1765: a FOREIGN KEY whose referencing column is
    /// computed declared <c>ON DELETE SET NULL</c> or <c>ON DELETE SET
    /// DEFAULT</c> — neither can write a computed column, so only NO ACTION and
    /// CASCADE (which removes the whole row) are allowed. Checked ahead of the
    /// ON UPDATE gate (Msg 1715), matching real's probed precedence.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyComputedColumnDeleteAction(string foreignKeyName, string columnName) =>
        new($"Foreign key '{foreignKeyName}' creation failed. Only NO ACTION and CASCADE referential delete actions are allowed for referencing computed column '{columnName}'.", 1765, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1715: a FOREIGN KEY whose referencing column is
    /// computed declared any ON UPDATE action other than NO ACTION. Every one
    /// of the others would have to write the computed column (CASCADE included,
    /// unlike the ON DELETE case), so NO ACTION is the only legal update action.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyComputedColumnUpdateAction(string foreignKeyName, string columnName) =>
        new($"Foreign key '{foreignKeyName}' creation failed. Only NO ACTION referential update action is allowed for referencing computed column '{columnName}'.", 1715, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3726: <c>DROP TABLE</c> targeted a table that
    /// is still referenced by at least one FOREIGN KEY constraint from
    /// another (or the same) table. <paramref name="tableName"/> is the name
    /// as the statement wrote it, minus brackets — real echoes the written
    /// form rather than qualifying or unqualifying it. Real also emits a
    /// trailing Msg 1753 with the FK name list, which the simulator omits
    /// (informational only).
    /// </summary>
    internal static SimulatedSqlException CannotDropTableReferencedByForeignKey(string tableName) =>
        new($"Could not drop object '{tableName}' because it is referenced by a FOREIGN KEY constraint.", 3726, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 4712 — <c>TRUNCATE TABLE</c> targeted a table
    /// another table's FOREIGN KEY references, enabled or not, raised when the
    /// statement runs and naming the table as written (probed 2026-09-24 and
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotTruncateTableReferencedByForeignKey(string tableName) =>
        new($"Cannot truncate table '{tableName}' because it is being referenced by a FOREIGN KEY constraint.", 4712, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1785: a newly declared FOREIGN KEY with a
    /// non-NO-ACTION referential action would close a cascade cycle or
    /// introduce multiple cascade paths to the same table. Real SQL Server
    /// performs this analysis at CREATE TABLE / ALTER TABLE ADD CONSTRAINT
    /// time; the simulator walks the existing FK graph during the same
    /// CREATE pass.
    /// </summary>
    internal static SimulatedSqlException CascadeCycleOrMultiplePathsRejected(string constraintName, string tableName) =>
        FollowedByConstraintNotCreated(new($"Introducing FOREIGN KEY constraint '{constraintName}' on table '{tableName}' may cause cycles or multiple cascade paths. Specify ON DELETE NO ACTION or ON UPDATE NO ACTION, or modify other FOREIGN KEY constraints.", 1785, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1779: <c>ALTER TABLE … ADD CONSTRAINT … PRIMARY
    /// KEY</c> attempted to add a second PRIMARY KEY to a table that already
    /// declares one. Probe-confirmed verbatim wording against SQL Server 2025
    /// (2026-05-13); followed by Msg 1750 state 0 (probed 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException PrimaryKeyAlreadyExists(string tableName) =>
        ConstraintRefusedCompiling(new($"Table '{tableName}' already has a primary key defined on it.", 1779, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1505: <c>ALTER TABLE … ADD CONSTRAINT …
    /// PRIMARY KEY / UNIQUE</c> would create a unique index over existing
    /// data containing duplicate key tuples. Real SQL Server wraps the
    /// duplicate-on-create message in CREATE-UNIQUE-INDEX framing
    /// (distinct from the runtime INSERT-time Msg 2627). Also raised for
    /// <c>CREATE UNIQUE INDEX ON &lt;view&gt;</c> over duplicate view rows.
    /// <paramref name="formattedKeyValues"/> is the rendered tuple text without
    /// enclosing parens (via <c>FormatIndexKeyValues</c>).
    /// It behaves as an error does under
    /// <c>SET XACT_ABORT ON</c> whatever the option says (probed 2026-09-24
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DuplicateKeyOnCreate(string qualifiedTableName, string indexName, string formattedKeyValues) =>
        new($"The CREATE UNIQUE INDEX statement terminated because a duplicate key was found for the object name '{qualifiedTableName}' and the index name '{indexName}'. The duplicate key value is ({formattedKeyValues}).", 1505, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 1781: <c>ALTER TABLE … ADD CONSTRAINT …
    /// DEFAULT</c> for a column that already has a default constraint.
    /// Real SQL Server allows at most one default per column.
    /// </summary>
    internal static SimulatedSqlException ColumnAlreadyHasDefault() =>
        ConstraintRefusedCompiling(new("Column already has a DEFAULT bound to it.", 1781, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 1754, then Msg 1750: a <c>DEFAULT</c> declared
    /// on an identity column, inline or through <c>ADD … DEFAULT … FOR</c>
    /// (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DefaultOnIdentityColumn(string tableName, string columnName) =>
        ConstraintRefusedCompiling(new($"Defaults cannot be created on columns with an IDENTITY attribute. Table '{tableName}', column '{columnName}'.", 1754, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1755, then Msg 1750: a <c>DEFAULT</c> on a
    /// <c>rowversion</c> column, declared with it or added (probed 2026-12-30
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DefaultOnTimestampColumn(string tableName, string columnName) =>
        ConstraintRefusedCompiling(new($"Defaults cannot be created on columns of data type timestamp. Table '{tableName}', column '{columnName}'.", 1755, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1900: an inline clustered index with a filter,
    /// at class 15 whatever <c>sys.messages</c> says (probed 2026-12-30 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FilteredClusteredIndex() =>
        new("Cannot create a clustered index with a predicate clause. Filtered clustered indexes are not supported.", 1900, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1752: <c>ALTER TABLE … ADD CONSTRAINT …
    /// DEFAULT (…) FOR col</c> named a column that doesn't exist on the
    /// target table, or — at state 1 — a DEFAULT of any kind named a vector
    /// column (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DefaultColumnInvalid(string columnName, string tableName, byte state = 0) =>
        new($"Column '{columnName}' in table '{tableName}' is invalid for creating a default constraint.", 1752, 16, state);

    /// <summary>
    /// Mimics SQL Server error 1767: a <c>FOREIGN KEY</c> — declared by
    /// <c>CREATE TABLE</c> or added by <c>ALTER TABLE</c> — referencing a
    /// table that doesn't exist, named as written, then Msg 1750 state 1.
    /// Probed 2026-09-25 against SQL Server 2025.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyReferencesInvalidTable(string foreignKeyName, string referencedTable) =>
        FollowedByConstraintNotCreated(new($"Foreign key '{foreignKeyName}' references invalid table '{referencedTable}'.", 1767, 16, 0) { AbortsAsUnderXactAbort = true });

    /// <summary>
    /// Mimics SQL Server error 1769: <c>ADD CONSTRAINT … FOREIGN KEY (col)
    /// REFERENCES …</c> named a child column that doesn't exist on the
    /// referencing table.
    /// </summary>
    internal static SimulatedSqlException ForeignKeyInvalidColumn(string columnName, string tableName, string foreignKeyName) =>
        new($"Foreign key '{foreignKeyName}' references invalid column '{columnName}' in referencing table '{tableName}'.", 1769, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1911: <c>ADD CONSTRAINT … UNIQUE (col)</c>
    /// named a column that doesn't exist on the target table. Real SQL
    /// Server uses this same Msg for any "index-or-key referenced a missing
    /// column" path.
    /// </summary>
    internal static SimulatedSqlException IndexColumnMissing(string columnName, byte state = 1) =>
        new($"Column name '{columnName}' does not exist in the target table, index or view.", 1911, 16, state);

    /// <summary>
    /// Mimics SQL Server error 129: an index's <c>FILLFACTOR</c> outside 1 to
    /// 100 (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FillFactorOutOfRange(int value) =>
        new($"Fillfactor {value} is not a valid percentage; fillfactor must be between 1 and 100.", 129, 15, 1);

    // CREATE INDEX … WITH (DROP_EXISTING = ON)'s refusals, probed 2026-09-26
    // against SQL Server 2025.

    /// <summary>
    /// Msg 155 for an index <c>WITH</c> option name the statement doesn't take,
    /// naming the statement as real does — <c>CREATE INDEX</c>, <c>ALTER
    /// INDEX</c>, <c>ALTER INDEX REBUILD</c> or <c>ALTER TABLE</c> (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UnrecognizedIndexOption(string optionName, string statement) =>
        new($"'{optionName}' is not a recognized {statement} option.", 155, 15, 1);

    /// <summary>Msg 122: <c>COMPRESSION_DELAY</c> on a rowstore index.</summary>
    internal static SimulatedSqlException CompressionDelayRequiresColumnstore() =>
        new("The COMPRESSION_DELAY option is allowed only with CREATE or ALTER COLUMNSTORE INDEX syntax.", 122, 15, 1);

    /// <summary>
    /// Msg 1758: an <c>ALTER TABLE … ADD</c> building a constraint with
    /// <c>ONLINE = ON</c> beside anything else it adds, a column the
    /// constraint is declared on included (probed 2026-10-07 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException OnlineConstraintNotAlone() =>
        new("Only a single constraint can be added or dropped online with no other operations in the same statement.", 1758, 16, 1);

    /// <summary>Msg 11431: <c>MAX_DURATION</c> without <c>RESUMABLE = ON</c>.</summary>
    internal static SimulatedSqlException MaxDurationRequiresResumable() =>
        new("The MAX_DURATION option is not permitted as the RESUMABLE option is not turned 'ON'.", 11431, 15, 1);

    /// <summary>Msg 7999: no index of that name to replace.</summary>
    internal static SimulatedSqlException IndexNotFoundForDropExisting(string indexName, string tableName) =>
        new($"Could not find any index named '{indexName}' for table '{tableName}'.", 7999, 16, 9);

    /// <summary>Msg 1925: replacing a clustered index with a nonclustered one.</summary>
    internal static SimulatedSqlException DropExistingClusteredToNonclustered() =>
        new("Cannot convert a clustered index to a nonclustered index by using the DROP_EXISTING option. To change the index type from clustered to nonclustered, delete the clustered index, and then create a nonclustered index by using two separate statements.", 1925, 16, 2);

    /// <summary>Msg 1907: recreating a PRIMARY KEY / UNIQUE constraint's index, or the unique index a foreign key is bound to, as anything but the index it enforces — state 1 for one not unique or filtered, 2 for another key.</summary>
    internal static SimulatedSqlException DropExistingConstraintMismatch(string indexName, byte state) =>
        new($"Cannot recreate index '{indexName}'. The new index definition does not match the constraint being enforced by the existing index.", 1907, 16, state);

    /// <summary>Msg 1930: making a nonclustered index a foreign key is bound to clustered (probed 2027-01-01 against SQL Server 2025).</summary>
    internal static SimulatedSqlException DropExistingReferencedToClustered() =>
        new("Cannot convert a nonclustered index to a clustered index because a foreign key constraint references the index. Remove the foreign key constraint and then retry the operation.", 1930, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1927: <c>CREATE STATISTICS</c> named something
    /// the table already carries. Statistics share the per-table name space
    /// with indexes and key constraints, so an index's name collides here too
    /// (probe-confirmed against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException StatisticsAlreadyExist(string tableName, string statisticsName) =>
        new($"There are already statistics on table '{tableName}' named '{statisticsName}'.", 1927, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 3701: <c>DROP STATISTICS</c> named one the table
    /// doesn't carry, or, at state 6, a table that doesn't exist (probed
    /// 2026-12-27 against SQL Server 2025). Severity 11, unlike the severity-14 DROP
    /// refusals in the permission family (probe-confirmed).
    /// </summary>
    internal static SimulatedSqlException CannotDropStatistics(string qualifiedName, byte state = 7) =>
        new($"Cannot drop the statistics '{qualifiedName}', because it does not exist or you do not have permission.", 3701, 11, state);

    /// <summary>
    /// Mimics SQL Server error 3728: <c>ALTER TABLE … DROP CONSTRAINT</c>
    /// named a constraint that doesn't exist on the target table. Probe-
    /// confirmed wording — name appears single-quoted — followed by Msg 3727.
    /// </summary>
    internal static SimulatedSqlException NotAConstraint(string name) =>
        FollowedByConstraintNotDropped(new($"'{name}' is not a constraint.", 3728, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 3733, then Msg 3727: <c>DROP CONSTRAINT</c>
    /// naming another table's constraint (probed 2026-10-01 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException ConstraintNotOfTable(string name, string tableName) =>
        FollowedByConstraintNotDropped(new($"Constraint '{name}' does not belong to table '{tableName}'.", 3733, 16, 2));

    /// <summary>
    /// Mimics SQL Server error 7613 state 1: <c>ALTER TABLE … DROP
    /// CONSTRAINT</c> of the key a full-text index uses, naming the bare table,
    /// followed by Msg 3727 (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FullTextKeyConstraintDropped(string constraintName, string tableName) =>
        FollowedByConstraintNotDropped(FullTextKeyIndexDropped(constraintName, tableName, state: 1));

    /// <summary>
    /// Mimics SQL Server error 3734: <c>ALTER TABLE … DROP CONSTRAINT</c>
    /// targeted the primary key of a table that still has an XML or spatial
    /// index, followed by Msg 3727 (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PrimaryKeyDropBlockedByXmlOrSpatialIndex(string constraintName) =>
        FollowedByConstraintNotDropped(new($"Could not drop the primary key constraint '{constraintName}' because the table has an XML or spatial index.", 3734, 16, 1));

    /// <summary>
    /// Mimics SQL Server error 3725: <c>ALTER TABLE … DROP CONSTRAINT</c>
    /// targeted a PRIMARY KEY / UNIQUE constraint still referenced by an
    /// incoming FOREIGN KEY. Probe-confirmed wording verbatim, followed by
    /// Msg 3727.
    /// </summary>
    internal static SimulatedSqlException ConstraintReferencedByForeignKey(string constraintName, string referencingTable, string referencingFkName) =>
        FollowedByConstraintNotDropped(new($"The constraint '{constraintName}' is being referenced by table '{referencingTable}', foreign key constraint '{referencingFkName}'.", 3725, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 4917: <c>ALTER TABLE … (CHECK | NOCHECK)
    /// CONSTRAINT name</c> named a constraint that doesn't exist on the
    /// target table. Probe-confirmed verbatim (distinct from Msg 3728's
    /// <c>'name' is not a constraint.</c> shape — same scope, different
    /// wording per the action verb).
    /// </summary>
    internal static SimulatedSqlException ConstraintDoesNotExist(string name) =>
        FollowedByConstraintNotToggled(new($"Constraint '{name}' does not exist.", 4917, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 11415, then Msg 4916: <c>ALTER TABLE … (CHECK |
    /// NOCHECK) CONSTRAINT</c> naming a key or default constraint, which take
    /// no such toggle (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ConstraintCannotBeToggled(string name) =>
        FollowedByConstraintNotToggled(new($"Object '{name}' cannot be disabled or enabled. This action applies only to foreign key and check constraints.", 11415, 16, 1));

    /// <summary>
    /// Pairs <paramref name="error"/> with the Msg 4916 real sends after a
    /// constraint toggle it refuses (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    private static SimulatedSqlException FollowedByConstraintNotToggled(SimulatedSqlException error) =>
        FollowedBy(error, new("Could not enable or disable the constraint. See previous errors.", 4916, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 1913: <c>CREATE INDEX</c> with a name that
    /// already exists on the target table. Probe-confirmed verbatim
    /// against SQL Server 2025 — message names the index and the table as
    /// the statement wrote it, and the state is 1 for a relational index,
    /// 211 for a spatial one and 201 for an XML one (probed 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException IndexAlreadyExists(string indexName, string writtenTableName, byte state = 1) =>
        new($"The operation failed because an index or statistics with name '{indexName}' already exists on table '{writtenTableName}'.", 1913, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 7642: <c>CREATE FULLTEXT CATALOG</c> over a name
    /// the database already has (probed 2026-09-24 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FullTextCatalogAlreadyExists(string name) =>
        new($"A full-text catalog named '{name}' already exists in this database. Use a different name.", 7642, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 7652: a second <c>CREATE FULLTEXT INDEX</c> on a
    /// table, named as the statement wrote it (probed 2026-09-24 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FullTextIndexAlreadyExists(string writtenTableName) =>
        new($"A full-text index for table or indexed view '{writtenTableName}' has already been created.", 7652, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 8150: one column definition carries two
    /// nullability markers, <c>NULL</c> or <c>NOT NULL</c> in any pairing
    /// (probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MultipleNullConstraints(string columnName, string tableName) =>
        new($"Multiple NULL constraints were specified for column '{columnName}', table '{tableName}'.", 8150, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 8140: a column-level <c>FOREIGN KEY</c> names
    /// more than one column, on its own side or the referenced one (probed
    /// 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ColumnForeignKeyHasManyKeys(string tableName) =>
        new($"More than one key specified in column level FOREIGN KEY constraint, table '{tableName}'.", 8140, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 1909: an index names one column twice — state 1
    /// within its key list, state 2 when the <c>INCLUDE</c> list repeats a key
    /// or itself — naming the repeat as written (probed 2026-09-25 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DuplicateIndexColumn(string columnName, byte state) =>
        new($"Cannot use duplicate column names in index. Column name '{columnName}' listed more than once.", 1909, 16, state);

    /// <summary>
    /// Mimics SQL Server error 1916: <c>IGNORE_DUP_KEY</c> was set on a
    /// <c>CREATE INDEX</c> that isn't UNIQUE. Probe-confirmed verbatim, including
    /// the lowercase option name and State 4, and probe-confirmed to fire ahead of
    /// table / column / duplicate-name resolution — it is a statement-shape check,
    /// so the message names nothing.
    /// </summary>
    internal static SimulatedSqlException IgnoreDupKeyOnNonUniqueIndex() =>
        new("CREATE INDEX options nonunique and ignore_dup_key are mutually exclusive.", 1916, 16, 4);

    /// <summary>
    /// Mimics SQL Server error 1915: <c>ALTER INDEX … SET (IGNORE_DUP_KEY = ON)</c>
    /// against a non-unique index. Distinct number <i>and</i> wording from the
    /// CREATE-time <see cref="IgnoreDupKeyOnNonUniqueIndex"/> (1916) — both
    /// probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException IgnoreDupKeyOnNonUniqueIndexAlter(string indexName) =>
        new($"Cannot alter a non-unique index with ignore_dup_key index option. Index '{indexName}' is non-unique.", 1915, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10618: <c>IGNORE_DUP_KEY = ON</c> on a filtered
    /// index. The verb differs between the two paths — <c>"Cannot create
    /// filtered index"</c> at CREATE, <c>"Cannot alter filtered index"</c> at
    /// ALTER — under one message number; both probe-confirmed.
    /// </summary>
    /// <remarks>Real names the table two-part (probe-confirmed: <c>sx.g2</c>).</remarks>
    internal static SimulatedSqlException IgnoreDupKeyOnFilteredIndex(string verb, string indexName, string tableName) =>
        new($"Cannot {verb} filtered index '{indexName}' on table '{tableName}' because the statement sets the IGNORE_DUP_KEY option to ON. Rewrite the statement so that it does not use the IGNORE_DUP_KEY option.", 10618, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1990: <c>IGNORE_DUP_KEY</c> on an index over a
    /// view. Probe-confirmed verbatim; names neither the view nor the index.
    /// </summary>
    internal static SimulatedSqlException IgnoreDupKeyOnViewIndex() =>
        new("Cannot define an index on a view with ignore_dup_key index option. Remove ignore_dup_key option and verify that view definition does not allow duplicates, or do not index view.", 1990, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1979: <c>ALTER INDEX … SET (IGNORE_DUP_KEY = …)</c>
    /// against the index backing a PRIMARY KEY or UNIQUE constraint. Real accepts
    /// the option in the constraint's own declaration but refuses to change it
    /// afterwards — both halves probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException IgnoreDupKeyOnConstraintIndex(string indexName) =>
        new($"Cannot use index option ignore_dup_key to alter index '{indexName}' as it enforces a primary or unique constraint.", 1979, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10601: an <c>INCLUDE</c> list on a
    /// <c>CLUSTERED</c> index, which carries every non-key column already.
    /// Probe-confirmed verbatim and probe-confirmed to fire ahead of table /
    /// view / column resolution and ahead of Msg 1916 — it is a
    /// statement-shape check, so the message names neither index nor table.
    /// An index declared inline in <c>CREATE TABLE</c> reports it as a
    /// class-15 syntax error at state 2 (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException IncludedColumnsOnClusteredIndex(bool inline = false) =>
        inline
            ? new("Cannot specify included columns for a clustered index.", 10601, 15, 2)
            : new("Cannot specify included columns for a clustered index.", 10601, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2727: <c>ALTER INDEX</c> named an index the table
    /// doesn't carry. Probe-confirmed verbatim, at the unusual Level 11.
    /// </summary>
    internal static SimulatedSqlException CannotFindIndex(string indexName) =>
        new($"Cannot find index '{indexName}'.", 2727, 11, 1);

    /// <summary>
    /// Mimics SQL Server error 1088: <c>ALTER INDEX … ON &lt;table&gt;</c> named a
    /// missing object. Probe-confirmed verbatim (the object name is wrapped in
    /// double quotes, unlike most resolution errors' single quotes) at State 9.
    /// </summary>
    internal static SimulatedSqlException CannotFindObjectForAlterIndex(string objectName) =>
        new($"Cannot find the object \"{objectName}\" because it does not exist or you do not have permissions.", 1088, 16, 9);

    /// <summary>
    /// Mimics SQL Server error 155: an unrecognized option name inside
    /// <c>ALTER INDEX … SET (…)</c> — "ALTER INDEX SET option" for an index
    /// option <c>SET</c> can't change (<c>FILLFACTOR</c>, <c>ONLINE</c> …),
    /// "ALTER INDEX option" for any other name (probed 2026-09-26 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException UnrecognizedAlterIndexOption(string optionName, bool indexOption = false) =>
        new($"'{optionName}' is not a recognized ALTER INDEX{(indexOption ? " SET" : "")} option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 155 for an <c>UPDATE STATISTICS</c> option,
    /// naming it as written (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException UnrecognizedUpdateStatisticsOption(string optionName) =>
        new($"'{optionName}' is not a recognized UPDATE STATISTICS option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1052: two <c>UPDATE STATISTICS</c> options that
    /// exclude each other, named in real's fixed order (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException ConflictingUpdateStatisticsOptions(string first, string second) =>
        new($"Conflicting UPDATE STATISTICS options \"{first}\" and \"{second}\".", 1052, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1039: an <c>UPDATE STATISTICS</c> option or a
    /// module's <c>WITH</c> option written twice (probed 2026-09-25 and
    /// 2026-09-26), named in capitals.
    /// </summary>
    internal static SimulatedSqlException OptionSpecifiedMoreThanOnce(string optionName) =>
        new($"Option '{optionName}' is specified more than once.", 1039, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 9108: <c>UPDATE STATISTICS … INCREMENTAL = ON</c>
    /// over a statistic on an unpartitioned table (probed 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException StatisticsCannotBeIncremental(byte state = 2) =>
        new("This type of statistics is not supported to be incremental.", 9108, 16, state);

    /// <summary>
    /// Mimics SQL Server error 9111: <c>UPDATE STATISTICS … RESAMPLE ON
    /// PARTITIONS</c> over a statistic that isn't incremental (probed
    /// 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException OnPartitionsNeedsIncrementalStatistics() =>
        new("UPDATE STATISTICS ON PARTITIONS syntax is not supported for non-incremental statistics.", 9111, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2706: <c>UPDATE STATISTICS</c> named no table —
    /// state 6 for a missing name, 7 for a view with no index (probed
    /// 2026-09-25).
    /// </summary>
    internal static SimulatedSqlException TableDoesNotExist(string tableName, byte state) =>
        new($"Table '{tableName}' does not exist.", 2706, 16, state);

    /// <summary>
    /// Mimics SQL Server error 4920: <c>ALTER TABLE … { ENABLE | DISABLE }
    /// TRIGGER</c> named a trigger the table doesn't have (probed 2026-09-25
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AlterTableTriggerMissing(string triggerName, string tableName) =>
        new($"ALTER TABLE failed because trigger '{triggerName}' on table '{tableName}' does not exist.", 4920, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 155 for <c>ALTER TABLE … SET (LOCK_ESCALATION = x)</c>
    /// naming an escalation it doesn't know (probed 2026-09-25 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException NotARecognizedAlterTableOption(string optionName) =>
        new($"'{optionName}' is not a recognized ALTER TABLE option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1973: an operation that a disabled index can't
    /// take — <c>SET (…)</c> or <c>REORGANIZE</c> against one. Probe-confirmed
    /// verbatim.
    /// </summary>
    internal static SimulatedSqlException OperationOnDisabledIndex(string indexName, string tableName) =>
        new($"Cannot perform the specified operation on disabled index '{indexName}' on table '{tableName}'.", 1973, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 155: an unrecognized option name inside
    /// <c>ALTER INDEX … REORGANIZE WITH (…)</c>. REORGANIZE's option block has
    /// its own wording — probe-confirmed, the message names the form where the
    /// <c>SET</c> / <c>RESUME</c> blocks report the plain
    /// <see cref="UnrecognizedAlterIndexOption"/> text.
    /// </summary>
    internal static SimulatedSqlException UnrecognizedAlterIndexReorganizeOption(string optionName) =>
        new($"'{optionName}' is not a recognized ALTER INDEX REORGANIZE option.", 155, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 153: an index option given a value its grammar
    /// doesn't take (<c>LOB_COMPACTION = 1</c> where only <c>ON</c> / <c>OFF</c>
    /// is legal). Probe-confirmed verbatim, including the option name echoed as
    /// the statement spelled it and the generic "INDEX statement" framing.
    /// </summary>
    internal static SimulatedSqlException InvalidUsageOfIndexOption(string optionName, string statement = "INDEX", byte state = 1) =>
        new($"Invalid usage of the option {optionName} in the {statement} statement.", 153, 15, state);

    /// <summary>
    /// Mimics SQL Server error 6333: <c>CREATE [PRIMARY] XML INDEX … WITH
    /// (DROP_EXISTING = ON)</c> naming no XML index of the table, state 201
    /// for the primary form and 203 for a secondary one (probed 2026-10-07
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException XmlIndexNotFoundToDrop(bool primary, string indexName, string writtenTableName) =>
        new($"Could not find {(primary ? "PRIMARY XML" : "XML")} index named '{indexName}' on table '{writtenTableName}'", 6333, 16, primary ? (byte)201 : (byte)203);

    /// <summary>
    /// Msg 6333 state 202: a secondary XML index whose <c>USING XML INDEX</c>
    /// names no primary XML index of the table (probed 2026-10-16 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UsingPrimaryXmlIndexNotFound(string indexName, string writtenTableName) =>
        new($"Could not find PRIMARY XML index named '{indexName}' on table '{writtenTableName}'", 6333, 16, 202);

    /// <summary>
    /// Mimics SQL Server error 1914 state 2: <c>CREATE INDEX</c> naming a
    /// synonym, function or procedure, named as written (probed 2026-10-05
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IndexOnNonTableObject(string writtenName) =>
        new($"Index cannot be created on object '{writtenName}' because the object is not a user table or view.", 1914, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 1944: an index whose fixed-length key columns
    /// alone pass its kind's limit (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IndexKeyTooLarge(string indexName, int length, bool clustered, int limit) =>
        new($"Index '{indexName}' was not created because the index key size is at least {length} bytes. The {(clustered ? "clustered" : "nonclustered")} index key size cannot exceed {limit} bytes. If the index key includes implicit key columns, the index key size cannot exceed 2600 bytes.", 1944, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1946 state 3: a written row's key passes its
    /// index's limit. Uncaught it ends the batch and rolls the transaction
    /// back (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IndexEntryTooLong(int length, string indexName, int limit, bool clustered) =>
        new($"Operation failed. The index entry of length {length} bytes for the index '{indexName}' exceeds the maximum length of {limit} bytes for {(clustered ? "clustered" : "nonclustered")} indexes.", 1946, 16, 3) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 1904: an index or key of more than 32 columns,
    /// the table named as written (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TooManyIndexKeyColumns(string indexName, string tableName, int count) =>
        new($"The index '{indexName}' on table '{tableName}' has {count} columns in the key list. The maximum limit for index key column list is 32.", 1904, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1910: a thousandth nonclustered index (probed
    /// 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TooManyNonclusteredIndexes(string indexName) =>
        new($"Could not create nonclustered index '{indexName}' because it exceeds the maximum of 999 allowed per table or view.", 1910, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10611: a filtered index comparing a column with
    /// a constant the column would have to be converted to (probed 2026-10-05
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FilterConstantOfHigherPrecedence(string indexName, string tableName, string columnName) =>
        new($"Filtered index '{indexName}' cannot be created on table '{tableName}' because the column '{columnName}' in the filter expression is compared with a constant of higher data type precedence or of a different collation. Converting a column to the data type of a constant is not supported for filtered indexes. To resolve this error, explicitly convert the constant to the same data type and collation as the column '{columnName}'.", 10611, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10612: a filtered index comparing a column with
    /// a constant its type can't read (probed 2026-12-30 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException FilterConstantNotConvertible(string indexName, string tableName, string columnName) =>
        new($"Filtered index '{indexName}' cannot be created on table '{tableName}' because the column '{columnName}' in the filter expression is compared with a constant that cannot be converted to the data type of the column. Rewrite the filter expression so that it does not include this comparison.", 10612, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 10619: a filtered index's predicate reading a
    /// CLR-typed column (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FilteredIndexOnClrColumn(string indexName, string tableName, string columnName) =>
        new($"Filtered index '{indexName}' cannot be created on table '{tableName}' because the column '{columnName}' in the filter expression is of a CLR data type. Rewrite the filter expression so that it does not include this column.", 10619, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1974 state 4: <c>ALTER TABLE</c> adding a column
    /// to a table whose clustered index is disabled, the table named bare
    /// (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException OperationOnTableWithDisabledClusteredIndex(string tableName, string indexName) =>
        new($"Cannot perform the specified operation on table '{tableName}' because its clustered index '{indexName}' is disabled.", 1974, 16, 4);

    /// <summary>
    /// Mimics SQL Server error 1987 state 2: a nonclustered index over a table
    /// whose clustered index is disabled, the table named as written (probed
    /// 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException NonclusteredOnDisabledClustered(string indexName, string tableName) =>
        new($"Cannot create nonclustered index '{indexName}' on table '{tableName}' because its clustered index is disabled.", 1987, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 1987 state 1: an <c>ALTER INDEX</c>
    /// <c>REBUILD</c>, <c>REORGANIZE</c> or <c>SET</c> of an index that rests
    /// on a disabled one — <paramref name="kind"/> naming it as real does
    /// (<c>nonclustered index</c>, <c>primary xml index</c>, <c>EXTENDED
    /// INDEX</c> for a spatial one, <c>JSON index</c>) under a disabled
    /// clustered index, or <c>XML INDEX</c> under a disabled primary XML index
    /// (probed 2026-10-20 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException AlterOnDisabledParent(string kind, string indexName, string tableName, bool parentIsPrimaryXml = false) =>
        new($"Cannot alter {kind} '{indexName}' on table '{tableName}' because its {(parentIsPrimaryXml ? "primary xml" : "clustered")} index is disabled.", 1987, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1943: <c>REORGANIZE</c> of an index whose page
    /// locks are off, an XML index's named on its node table (probed
    /// 2026-10-20 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ReorganizeWithoutPageLocks(string indexName, string tableName) =>
        new($"The index \"{indexName}\" on table \"{tableName}\" cannot be reorganized because page level locking is disabled.", 1943, 16, 1);

    /// <summary>Mimics SQL Server error 3745: <c>ONLINE = ON</c> dropping a nonclustered index (probed 2026-10-05).</summary>
    internal static SimulatedSqlException OnlyClusteredIndexDropsOnline() =>
        new("Only a clustered index can be dropped online.", 3745, 16, 1);

    /// <summary>Mimics SQL Server error 3744: an online <c>DROP INDEX</c> listing more than one index (probed 2026-10-05).</summary>
    internal static SimulatedSqlException OnlineDropIndexMustStandAlone() =>
        new("Only a single clause is allowed in a statement where an index is dropped online.", 3744, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3748: <c>MAXDOP</c> or <c>MOVE TO</c> dropping a
    /// nonclustered index, named as written with the index (probed 2026-10-05).
    /// </summary>
    internal static SimulatedSqlException NonclusteredDropWithClusteredClause(string writtenName) =>
        new($"Cannot drop non-clustered index '{writtenName}' using drop clustered index clause.", 3748, 16, 1);

    /// <summary>Mimics SQL Server error 3739: <c>DROP STATISTICS</c> naming an index's statistic (probed 2026-10-05).</summary>
    internal static SimulatedSqlException CannotDropIndexStatistics(string writtenName) =>
        new($"Cannot DROP the index '{writtenName}' because it is not a statistics collection.", 3739, 11, 1);

    /// <summary>Mimics SQL Server error 1053: <c>DROP STATISTICS name ON table</c> (probed 2026-10-05).</summary>
    internal static SimulatedSqlException DropStatisticsNeedsObjectDotName() =>
        new("For DROP STATISTICS, you must provide both the object (table or view) name and the statistics name, in the form \"objectname.statisticsname\".", 1053, 15, 1);

    /// <summary>Mimics SQL Server error 155: an option <c>CREATE STATISTICS</c> doesn't take (probed 2026-10-05).</summary>
    internal static SimulatedSqlException UnrecognizedCreateStatisticsOption(string optionName) =>
        new($"'{optionName}' is not a recognized CREATE STATISTICS option.", 155, 15, 1);

    /// <summary>Mimics SQL Server error 1052: two sampling choices in one <c>CREATE STATISTICS</c> (probed 2026-10-05).</summary>
    internal static SimulatedSqlException ConflictingCreateStatisticsOptions(string first, string second) =>
        new($"Conflicting CREATE STATISTICS options \"{first}\" and \"{second}\".", 1052, 15, 1);

    /// <summary>Mimics SQL Server error 9105: a <c>STATS_STREAM</c> no statistic produced (probed 2026-10-05).</summary>
    internal static SimulatedSqlException StatisticsStreamCorrupt() =>
        new("The provided statistics stream is corrupt.", 9105, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1940 for what a view without a unique clustered
    /// index can't take, naming the view as written: statistics (state 1) and
    /// a nonclustered columnstore index (state 2), schema bound or not
    /// (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ViewWithoutUniqueClusteredIndex(string writtenViewName, bool statistics) =>
        new($"Cannot create {(statistics ? "statistics" : "index")} on view '{writtenViewName}'. It does not have a unique clustered index.", 1940, 16, statistics ? (byte)1 : (byte)2);

    /// <summary>Mimics SQL Server error 35305: a clustered columnstore index on a view (probed 2026-10-06 against SQL Server 2025).</summary>
    internal static SimulatedSqlException ClusteredColumnstoreOnView() =>
        new("The statement failed because a clustered columnstore index cannot be created on a view. Consider creating a nonclustered columnstore index on the view, creating a clustered columnstore index on the base table or creating an index without the COLUMNSTORE keyword on the view.", 35305, 16, 1);

    /// <summary>Mimics SQL Server error 1939: statistics on a view that isn't schema bound, named bare (probed 2026-10-05).</summary>
    internal static SimulatedSqlException StatisticsOnViewNotSchemaBound(string viewName) =>
        new($"Cannot create statistics on view '{viewName}' because the view is not schema bound.", 1939, 16, 1);

    /// <summary>Mimics SQL Server error 1909: a statistic naming one column twice (probed 2026-10-05).</summary>
    internal static SimulatedSqlException DuplicateStatisticsColumn(string columnName) =>
        new($"Cannot use duplicate column names in statistics. Column name '{columnName}' listed more than once.", 1909, 16, 1);

    /// <summary>Mimics SQL Server error 1977: a statistic over an <c>xml</c> column, the table named as written (probed 2026-10-05).</summary>
    internal static SimulatedSqlException StatisticsOnXmlColumn(string statisticsName, string tableName, string columnName) =>
        new($"Could not create statistics '{statisticsName}' on table '{tableName}'. Only XML Index can be created on XML column '{columnName}'.", 1977, 16, 1);

    /// <summary>Mimics SQL Server error 1092: <c>STATS_STREAM</c> without exactly one statistic named (probed 2026-10-05).</summary>
    internal static SimulatedSqlException StatsStreamNeedsOneStatistic(int count) =>
        new($"In this context {count} statistics name(s) cannot be specified for option 'STATS_STREAM'.", 1092, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1070: a <c>CREATE INDEX</c> option real dropped,
    /// echoed as written (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IndexOptionNoLongerSupported(string optionName) =>
        new($"CREATE INDEX option '{optionName}' is no longer supported.", 1070, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 11438: an index built with <c>RESUMABLE = ON</c>
    /// but not <c>ONLINE = ON</c> (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ResumableRequiresOnline() =>
        new("The RESUMABLE option cannot be set to 'ON' when the ONLINE option is set to 'OFF'.", 11438, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 7729: a partition number given where nothing is
    /// partitioned. Real splits the message by which object it could name — the
    /// index for <c>ALTER INDEX &lt;name&gt; … PARTITION = n</c> (State 1), the
    /// table for the <c>ON PARTITIONS (…)</c> data-compression sub-clause
    /// (State 3) — while keeping "alter index statement" in the wording of the
    /// first even when an <c>ALTER TABLE … REBUILD</c> raised it.
    /// Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException PartitionNumberOnUnpartitionedIndex(string indexName) =>
        new($"Cannot specify partition number in the alter index statement as the index '{indexName}' is not partitioned.", 7729, 16, 1);

    /// <inheritdoc cref="PartitionNumberOnUnpartitionedIndex"/>
    internal static SimulatedSqlException PartitionNumberOnUnpartitionedTable(string tableName) =>
        new($"Cannot specify partition number in the alter table statement as the table '{tableName}' is not partitioned.", 7729, 16, 3);

    /// <summary>
    /// The <c>CREATE TABLE</c> form of <see cref="PartitionNumberOnUnpartitionedIndex"/>:
    /// a storage option's <c>ON PARTITIONS</c> names the create index statement
    /// and an empty index (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PartitionNumberOnUnpartitionedCreate(string indexName = "") =>
        new($"Cannot specify partition number in the create index statement as the index '{indexName}' is not partitioned.", 7729, 16, 3);

    /// <summary>
    /// The <c>CREATE TABLE</c> wording of <see cref="PartitionNumberOnUnpartitionedCreate"/>,
    /// which a heap's own <c>ON PARTITIONS</c> list earns (probed 2026-10-05
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PartitionNumberOnUnpartitionedCreateTable(string tableName) =>
        new($"Cannot specify partition number in the create table statement as the table '{tableName}' is not partitioned.", 7729, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 7735: the rebuild / reorganize flavour of the
    /// same refusal, which real raises where the statement named no single index
    /// — <c>ALTER INDEX ALL</c> and <c>ALTER TABLE … REBUILD</c>. The message
    /// names the first index the statement would have touched, or the table when
    /// there is none, and echoes the statement that raised it. Probe-confirmed
    /// verbatim in all four combinations.
    /// </summary>
    internal static SimulatedSqlException RebuildPartitionOnUnpartitioned(bool alterIndex, string? indexName, string tableName) =>
        new(
            indexName is null
                ? $"Cannot specify partition number in alter {(alterIndex ? "index" : "table")} statement to rebuild or reorganize a partition of table '{tableName}' as table is not partitioned."
                : $"Cannot specify partition number in alter {(alterIndex ? "index" : "table")} statement to rebuild or reorganize a partition of index '{indexName}' as index is not partitioned.",
            7735,
            16,
            1);

    /// <summary>
    /// Mimics SQL Server error 10638: <c>ALTER INDEX &lt;name&gt; …
    /// RESUME</c> / <c>PAUSE</c> / <c>ABORT</c> against an index carrying no
    /// paused resumable operation. The simulator never starts one, so every such
    /// statement lands here. Probe-confirmed verbatim, including the unqualified
    /// table name and real's State split — 1 for <c>RESUME</c>, 2 for
    /// <c>PAUSE</c> and <c>ABORT</c>.
    /// </summary>
    internal static SimulatedSqlException NoPendingResumableIndexOperation(string form, string indexName, string tableName) =>
        new(
            $"ALTER INDEX '{form}' failed. There is no pending resumable index operation for the index '{indexName}' on '{tableName}'.",
            10638,
            16,
            form == "RESUME" ? (byte)1 : (byte)2);

    /// <summary>
    /// Mimics SQL Server error 10680: the <c>ALTER INDEX ALL</c> flavour of
    /// <see cref="NoPendingResumableIndexOperation"/>, at real's unusual
    /// Level 11 and a single State for all three forms. Probe-confirmed
    /// verbatim.
    /// </summary>
    internal static SimulatedSqlException NoPendingResumableIndexOperationForAll(string form, string tableName) =>
        new($"ALTER INDEX ALL '{form}' failed. There is no pending resumable index operation on '{tableName}'.", 10680, 11, 1);

    /// <summary>
    /// Mimics SQL Server error 8655: a table carrying a <i>disabled clustered</i>
    /// index can't be queried or modified at all, because the clustered index
    /// <i>is</i> the table's storage on real. Probe-confirmed verbatim for both
    /// SELECT and INSERT. DDL is exempt — <c>ALTER INDEX … REBUILD</c> and
    /// <c>DROP INDEX</c> still work, which is how the table is recovered.
    /// </summary>
    internal static SimulatedSqlException QueryProcessorDisabledIndex(string indexName, string tableName) =>
        new($"The query processor is unable to produce a plan because the index '{indexName}' on table or view '{tableName}' is disabled.", 8655, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 1902: a <c>CREATE CLUSTERED INDEX</c> targeted a
    /// table that already carries a clustered index (a clustered PRIMARY KEY /
    /// UNIQUE constraint or a prior clustered index). Probe-confirmed verbatim
    /// against SQL Server 2025 — unqualified table name, names the existing
    /// clustered index, Level 16 State 3.
    /// </summary>
    internal static SimulatedSqlException MoreThanOneClusteredIndex(string tableName, string existingClusteredName) =>
        new($"Cannot create more than one clustered index on table '{tableName}'. Drop the existing clustered index '{existingClusteredName}' before creating another.", 1902, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 226: a database-level statement inside a user
    /// transaction — state 5 for CREATE DATABASE, 6 for ALTER DATABASE (probed
    /// 2026-09-27); <see cref="ScopedConfigurationInTransaction"/> is state 7.
    /// </summary>
    internal static SimulatedSqlException DatabaseStatementInTransaction(string statement, byte state) =>
        new($"{statement} statement not allowed within multi-statement transaction.", 226, 16, state);

    /// <summary>
    /// Msg 226 state 7, for <c>ALTER DATABASE SCOPED CONFIGURATION</c>: unlike
    /// its siblings it behaves as under <c>XACT_ABORT</c> — uncaught it ends
    /// the batch and rolls the transaction back, caught it dooms it (probed
    /// 2026-09-27 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ScopedConfigurationInTransaction() =>
        new("ALTER DATABASE SCOPED CONFIGURATION statement not allowed within multi-statement transaction.", 226, 16, 7) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 3749: <c>DROP INDEX table.index</c> named an XML
    /// or spatial index, which only the <c>index ON table</c> form may drop.
    /// Real's wording says "XML Index" for a spatial one too.
    /// </summary>
    internal static SimulatedSqlException XmlIndexDropNeedsOnSyntax(string writtenName, byte state = 1) =>
        new($"Cannot drop XML Index '{writtenName}' using old 'Table.Index' syntax, use 'Index ON Table' syntax instead.", 3749, 16, state);

    /// <summary>
    /// Mimics SQL Server error 1088: <c>CREATE INDEX</c> (or any
    /// catalog-scoped reference) named a target object that doesn't exist.
    /// Distinct from Msg 208 (which surfaces from DML) — Msg 1088 is the
    /// CREATE-INDEX / sp_help-shaped diagnostic. State 12 for a relational
    /// index; an XML index raises state 201 and a spatial index 202 (probed
    /// 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotFindObjectForCreateIndex(string qualifiedName, byte state = 12) =>
        new($"Cannot find the object \"{qualifiedName}\" because it does not exist or you do not have permissions.", 1088, 16, state);

    /// <summary>
    /// The indexed-view qualifying battery real SQL Server runs at
    /// <c>CREATE INDEX</c>. Every message below is verbatim from SQL Server
    /// 2025, including its quoting: most quote the view with <c>"</c>, but
    /// Msg 10116 / 10138 / 1949 use <c>'</c>, and Msg 8662 alone names the
    /// index as well and carries State 0 where the rest carry State 1. The
    /// view name is database-qualified (<c>db.schema.view</c>) throughout.
    /// </summary>
    internal static SimulatedSqlException IndexedViewHasDistinct(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains the DISTINCT keyword. Consider removing DISTINCT from the view or not indexing the view. Alternatively, consider replacing DISTINCT with GROUP BY or COUNT_BIG(*) to simulate DISTINCT on grouping columns.", 10100, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewHasTopOrOffset(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains the TOP or OFFSET keyword. Consider removing the TOP or OFFSET or not indexing the view.", 10101, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewHasOuterJoin(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it uses a LEFT, RIGHT, or FULL OUTER join, and no OUTER joins are allowed in indexed views. Consider using an INNER join instead.", 10113, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewHasSetOperator(string qualifiedViewName) =>
        new($"Cannot create index on view '{qualifiedViewName}' because it contains one or more UNION, INTERSECT, or EXCEPT operators. Consider creating a separate indexed view for each query that is an input to the UNION, INTERSECT, or EXCEPT operators of the original view.", 10116, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewHasDisallowedAggregate(string qualifiedViewName, string aggregateName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it uses aggregate \"{aggregateName}\". Consider eliminating the aggregate, not indexing the view, or using alternate aggregates. For example, for AVG substitute SUM and COUNT_BIG, or for COUNT, substitute COUNT_BIG.", 10125, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewHasSubquery(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains one or more subqueries. Consider changing the view to use only joins instead of subqueries. Alternatively, consider not indexing this view.", 10127, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewUsesCount(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it uses the aggregate COUNT. Use COUNT_BIG instead.", 10136, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewMissingCountBig(string qualifiedViewName) =>
        new($"Cannot create index on view '{qualifiedViewName}' because its select list does not include a proper use of COUNT_BIG. Consider adding COUNT_BIG(*) to select list.", 10138, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewSumsNullableExpression(string indexName, string qualifiedViewName) =>
        new($"Cannot create the clustered index \"{indexName}\" on view \"{qualifiedViewName}\" because the view references an unknown value (SUM aggregate of nullable expression). Consider referencing only non-nullable values in SUM. ISNULL() may be useful for this.", 8662, 16, 0);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewIsNondeterministic(string qualifiedViewName, string functionName) =>
        new($"Cannot create index on view '{qualifiedViewName}'. The function '{functionName}' yields nondeterministic results. Use a deterministic system function, or modify the user-defined function to return deterministic results.", 1949, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewReferencesCte(string qualifiedViewName, string cteName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it references common table expression \"{cteName}\". Views referencing common table expressions cannot be indexed. Consider not indexing the view, or removing the common table expression from the view definition.", 10137, 16, 1);

    /// <inheritdoc cref="IndexedViewHasDistinct"/>
    internal static SimulatedSqlException IndexedViewHasSelfJoin(string qualifiedViewName, string qualifiedTableName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\". The view contains a self join on \"{qualifiedTableName}\".", 1947, 16, 1);

    /// <summary>
    /// The rest of the indexed-view battery, verbatim from SQL Server 2025
    /// (probed 2026-10-04): the view database-qualified throughout, quoted as
    /// real quotes each, and Msg 8668 / 8660 naming the index too at State 0.
    /// </summary>
    internal static SimulatedSqlException IndexedViewReferencesDerivedTable(string qualifiedViewName, string alias) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it references derived table \"{alias}\" (defined by SELECT statement in FROM clause). Consider removing the reference to the derived table or not indexing the view.", 10109, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewReferencesTableValuedFunction(string qualifiedViewName, string functionName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it references the inline or multistatement table-valued function \"{functionName}\". Consider expanding the function definition by hand in the view definition, or not indexing the view.", 10129, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewUsesOpenJson(string qualifiedViewName) =>
        new($"Cannot create index on the view '{qualifiedViewName}' because it uses OPENJSON.", 10148, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewUsesXmlMethod(string qualifiedViewName) =>
        new($"Cannot create index on view '{qualifiedViewName}'. It contains one or more XML data type methods.", 1985, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasPivot(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it uses the PIVOT operator. Consider not indexing this view.", 10114, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewUsesStarOperator(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because the view uses the \"*\" operator to select columns. Consider referencing columns by name instead.", 10117, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasGroupingSets(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains a CUBE, ROLLUP, or GROUPING SETS operator. Consider not indexing this view.", 10119, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasHaving(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains a HAVING clause. Consider removing the HAVING clause.", 10121, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasImplicitDateConversion(string qualifiedViewName) =>
        new($"Cannot create index on view '{qualifiedViewName}' because the view uses an implicit conversion from string to datetime or smalldatetime. Use an explicit CONVERT with a deterministic style value.", 10139, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasTableHint(string qualifiedViewName) =>
        new($"Cannot create index on view '{qualifiedViewName}' because the view contains a table hint. Consider removing the hint.", 10140, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasApply(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains an APPLY. Consider not indexing the view, or removing APPLY.", 10142, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasWindow(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\" because it contains a ranking or aggregate window function. Remove the function from the view definition or, alternatively, do not index the view.", 10143, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewReferencesView(string qualifiedViewName, string referencedView) =>
        new($"Cannot create index on view '{qualifiedViewName}' because it references another view '{referencedView}'. Consider expanding referenced view's definition by hand in indexed view definition.", 1937, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewUsesNondeterministicFunction(string qualifiedViewName, string functionName) =>
        new($"Cannot create index on the '{qualifiedViewName}' view because it uses the nondeterministic user-defined function '{functionName}'. Remove the reference to the function, or make it deterministic.", 1956, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1964: an indexed view's <c>WHERE</c>, join or
    /// <c>GROUP BY</c> holds a <c>float</c> or <c>real</c> constant (probed
    /// 2026-10-06 against SQL Server 2025: <c>WHERE d &gt; 1.5e0</c>), where
    /// one only projected passes.
    /// </summary>
    internal static SimulatedSqlException IndexedViewHasImpreciseConstant(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\". The view contains an imprecise constant.", 1964, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewFiltersOnImpreciseColumn(string qualifiedViewName, string columnName) =>
        new($"Cannot create index on view '{qualifiedViewName}' because column '{columnName}' that is referenced by the view in the WHERE or GROUP BY clause is imprecise. Consider eliminating the column from the view, or altering the column to be precise.", 1962, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasNondeterministicConvert(string qualifiedViewName) =>
        new($"Cannot create index on view \"{qualifiedViewName}\". The view contains a convert that is imprecise or non-deterministic.", 1963, 16, 1);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewHasExpressionOverAggregate(string indexName, string qualifiedViewName) =>
        new($"Cannot create the clustered index '{indexName}' on view '{qualifiedViewName}' because the select list of the view contains an expression on result of aggregate function or grouping column. Consider removing expression on result of aggregate function or grouping column from select list.", 8668, 16, 0);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewGroupByNotProjected(string indexName, string qualifiedViewName) =>
        new($"Cannot create the clustered index \"{indexName}\" on view \"{qualifiedViewName}\" because the select list of the view definition does not include all columns in the GROUP BY clause. Consider adding these columns to the select list.", 8660, 16, 0);

    /// <inheritdoc cref="IndexedViewReferencesDerivedTable"/>
    internal static SimulatedSqlException IndexedViewKeyNotGrouped(string indexName, string qualifiedViewName) =>
        new($"Cannot create the clustered index \"{indexName}\" on view \"{qualifiedViewName}\" because the index key includes columns that are not in the GROUP BY clause. Consider eliminating columns that are not in the GROUP BY clause from the index key.", 8661, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 1901: an index key column of a view whose value
    /// is imprecise and computed — a float expression — rather than a column
    /// read straight (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ViewIndexKeyImprecise(string indexName, string viewName, string columnName) =>
        new($"Cannot create index or statistics '{indexName}' on view '{viewName}' because key column '{columnName}' is imprecise, computed and not persisted. Consider removing reference to column in view index or statistics key or changing column to be precise. If column is computed in base table consider marking it PERSISTED there.", 1901, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 478: <c>TABLESAMPLE</c> in a view's or inline
    /// function's definition, refused at <c>CREATE</c> (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException TableSampleInModuleDefinition() =>
        new("The TABLESAMPLE clause cannot be used in a view definition or inline table function definition.", 478, 16, 0);

    /// <summary>Mimics SQL Server error 476: a <c>TABLESAMPLE</c> percentage outside 0 – 100, shown to six decimals.</summary>
    internal static SimulatedSqlException TableSamplePercentOutOfRange(double percent, string table) =>
        new(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Invalid PERCENT tablesample size \"{percent:F6}\" for table \"{table}\". The PERCENT tablesample size must be between 0 and 100."), 476, 15, 0);

    /// <summary>
    /// Mimics SQL Server error 477: a <c>TABLESAMPLE … ROWS</c> count or
    /// <c>REPEATABLE</c> seed that isn't an integer — state 0 for a value not
    /// of an integer type or NULL, state 1 for one that doesn't fold to a
    /// <c>bigint</c>.
    /// </summary>
    internal static SimulatedSqlException TableSampleValueNotInteger(string table, byte state) =>
        new($"Invalid ROWS value or REPEATABLE seed in the TABLESAMPLE clause for table \"{table}\". The value or seed must be an integer.", 477, 15, state);

    /// <summary>Mimics SQL Server error 479: a <c>TABLESAMPLE … ROWS</c> count or <c>REPEATABLE</c> seed below 1.</summary>
    internal static SimulatedSqlException TableSampleValueNotPositive(long value, string table) =>
        new($"Invalid ROWS value or REPEATABLE seed \"{value}\" in the TABLESAMPLE clause for table \"{table}\". The value or seed must be greater than 0.", 479, 15, 0);

    /// <summary>Mimics SQL Server error 482: a <c>TABLESAMPLE</c> percentage that doesn't fold to a non-NULL <c>float</c>.</summary>
    internal static SimulatedSqlException TableSampleNotConstant() =>
        new("Non-constant or invalid expression is in the TABLESAMPLE or the REPEATABLE clause.", 482, 15, 2);

    /// <summary>Mimics SQL Server error 497: a variable in a <c>TABLESAMPLE</c> or <c>REPEATABLE</c> clause.</summary>
    internal static SimulatedSqlException TableSampleVariable() =>
        new("Variables are not allowed in the TABLESAMPLE or REPEATABLE clauses.", 497, 15, 1);

    /// <summary>
    /// Mimics SQL Server error 1902 for a view: a second clustered index
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException MoreThanOneClusteredIndexOnView(string viewName, string existingIndexName) =>
        new($"Cannot create more than one clustered index on view '{viewName}'. Drop the existing clustered index '{existingIndexName}' before creating another.", 1902, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 10610: a filtered nonclustered index on a view
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException FilteredIndexOnView(string indexName, string viewName) =>
        new($"Filtered index '{indexName}' cannot be created on object '{viewName}' because it is not a user table. Filtered indexes are only supported on tables. If you are trying to create a filtered index on a view, consider creating an indexed view with the filter expression incorporated in the view definition.", 10610, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3729 state 2: <c>TRUNCATE TABLE</c> of a table
    /// an indexed view reads (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotTruncateReferencedByIndexedView(string writtenTable, string viewName) =>
        new($"Cannot TRUNCATE TABLE '{writtenTable}' because it is being referenced by object '{viewName}'.", 3729, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 8171: <c>NOEXPAND</c> on an object that is no
    /// indexed view, state 2 in a read — at the line after the object's name —
    /// and state 1 on a write's target (probed 2026-10-04 against SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException NoExpandHintInvalid(string objectName, byte state) =>
        new($"Hint 'noexpand' on object '{objectName}' is invalid.", 8171, 16, state);

    /// <summary>
    /// Msg 8171, state 1 — a bulk-load table hint (<c>IGNORE_CONSTRAINTS</c>,
    /// <c>IGNORE_TRIGGERS</c>, and on a write's target also
    /// <c>KEEPIDENTITY</c> / <c>KEEPDEFAULTS</c>) outside
    /// <c>INSERT … SELECT … FROM OPENROWSET(BULK …)</c>, named as written
    /// (probed 2026-10-05 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException BulkTableHintInvalid(string hint, string objectName) =>
        new($"Hint '{hint}' on object '{objectName}' is invalid.", 8171, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1939: <c>CREATE INDEX</c> on a view that wasn't
    /// declared <c>WITH SCHEMABINDING</c>. Probe-confirmed wording (SQL Server
    /// 2025, 2026-07-17) uses the view's <b>leaf</b> name (unqualified),
    /// unlike Msg 1940 / 1941 which qualify it — mirrored verbatim.
    /// </summary>
    internal static SimulatedSqlException CannotIndexViewNotSchemaBound(string viewLeafName) =>
        new($"Cannot create index on view '{viewLeafName}' because the view is not schema bound.", 1939, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1940: an index other than a UNIQUE CLUSTERED
    /// one is created on a schema-bound view that doesn't yet have a unique
    /// clustered index (the first index on a view must be unique clustered).
    /// Probe-confirmed wording; the view name is schema-qualified.
    /// </summary>
    internal static SimulatedSqlException CannotIndexViewNoUniqueClustered(string qualifiedViewName) =>
        new($"Cannot create index on view '{qualifiedViewName}'. It does not have a unique clustered index.", 1940, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1941: a non-unique CLUSTERED index is created on
    /// a view (only unique clustered indexes are allowed on a view). Probe-
    /// confirmed wording; the view name is schema-qualified.
    /// </summary>
    internal static SimulatedSqlException CannotIndexViewNonUniqueClustered(string qualifiedViewName) =>
        new($"Cannot create nonunique clustered index on view '{qualifiedViewName}' because only unique clustered indexes are allowed. Consider creating unique clustered index instead.", 1941, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 3701 with the <c>index</c> wording variant:
    /// <c>DROP INDEX name ON table</c> targeted an index that doesn't
    /// exist. State 6 when the parent table itself is missing; State 7
    /// when the table exists but has no such index. Probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException CannotDropIndexDoesNotExist(string qualifiedTableName, string indexName, byte state) =>
        new($"Cannot drop the index '{qualifiedTableName}.{indexName}', because it does not exist or you do not have permission.", 3701, 11, state);

    /// <summary>
    /// Mimics SQL Server error 3723: <c>DROP INDEX</c> targeted a system
    /// index that backs a PRIMARY KEY or UNIQUE constraint (state 4), or a
    /// unique index a FOREIGN KEY rests on (state 6). Real SQL Server forbids
    /// dropping the index directly; the caller must drop the constraint
    /// instead. Probe-confirmed wording and states (the FOREIGN KEY form
    /// probed 2026-10-02 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ExplicitDropIndexNotAllowed(string qualifiedTableName, string indexName, string constraintKindWord, byte state) =>
        new($"An explicit DROP INDEX is not allowed on index '{qualifiedTableName}.{indexName}'. It is being used for {constraintKindWord} constraint enforcement.", 3723, 16, state);

    /// <summary>
    /// Mimics SQL Server error 4901: <c>ALTER TABLE ADD col TYPE NOT NULL</c>
    /// against a non-empty table when the column is neither nullable, has
    /// a DEFAULT, nor is IDENTITY / TIMESTAMP. Probe-confirmed verbatim
    /// against SQL Server 2025. Wording is the full canonical paragraph;
    /// it's one string by design.
    /// </summary>
    internal static SimulatedSqlException AddColumnRequiresDefaultOrNullable(string columnName, string tableName) =>
        new($"ALTER TABLE only allows columns to be added that can contain nulls, or have a DEFAULT definition specified, or the column being added is an identity or timestamp column, or alternatively if none of the previous conditions are satisfied the table must be empty to allow addition of this column. Column '{columnName}' cannot be added to non-empty table '{tableName}' because it does not satisfy these conditions.", 4901, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4924: <c>ALTER TABLE DROP COLUMN</c> named
    /// a column that doesn't exist on the target table. Probe-confirmed.
    /// </summary>
    internal static SimulatedSqlException DropColumnDoesNotExist(string columnName, string tableName) =>
        new($"ALTER TABLE DROP COLUMN failed because column '{columnName}' does not exist in table '{tableName}'.", 4924, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4923: <c>ALTER TABLE DROP COLUMN</c> would
    /// leave the table no data column — a computed column isn't one — naming
    /// the column whose drop would, after every name and dependency check
    /// passed (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DropColumnLeavesNoDataColumn(string columnName, string tableName) =>
        new($"ALTER TABLE DROP COLUMN failed because '{columnName}' is the only data column in table '{tableName}'. A table must have at least one data column.", 4923, 16, 1);

    /// <summary>
    /// Mimics SQL Server's Msg 264 — an UPDATE's SET list or an INSERT's column
    /// list names one column twice, raised while compiling and naming the
    /// column as declared. Probe-confirmed against SQL Server 2025 (2026-09-24).
    /// </summary>
    internal static SimulatedSqlException ColumnAssignedMoreThanOnce(string columnName) =>
        new($"The column name '{columnName}' is specified more than once in the SET clause or column list of an INSERT. A column cannot be assigned more than one value in the same clause. Modify the clause to make sure that a column is updated only once. If this statement updates or inserts columns into a view, column aliasing can conceal the duplication in your code.", 264, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2705 for a column list — <c>CREATE TABLE</c>,
    /// a table variable, a table type, an <c>ALTER TABLE … ADD</c> list — that
    /// repeats a name, or an ADD naming a column the table already has.
    /// </summary>
    internal static SimulatedSqlException DuplicateColumnInTable(string columnName, string tableName, byte state) =>
        new($"Column names in each table must be unique. Column name '{columnName}' in table '{tableName}' is specified more than once.", 2705, 16, state);

    /// <summary>
    /// Mimics SQL Server error 4924: <c>ALTER TABLE ALTER COLUMN</c> named
    /// a column that doesn't exist on the target table. Probe-confirmed
    /// (same error code as the DROP COLUMN variant, distinct phrasing).
    /// </summary>
    internal static SimulatedSqlException AlterColumnDoesNotExist(string columnName, string tableName, byte state = 1) =>
        new($"ALTER TABLE ALTER COLUMN failed because column '{columnName}' does not exist in table '{tableName}'.", 4924, 16, state);

    /// <summary>
    /// Mimics SQL Server error 4919: <c>ALTER COLUMN … { ADD | DROP }
    /// PERSISTED</c> on a column that isn't computed — real reports it at
    /// state 0 (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException PersistedOnNonComputedColumn(string columnName) =>
        new($"PERSISTED attribute cannot be altered on column '{columnName}' because this column is not computed.", 4919, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 4928: <c>ALTER TABLE ALTER COLUMN</c>
    /// targeted a column kind that can't be altered. <paramref name="kindWord"/>
    /// is the quoted descriptor (<c>"COMPUTED"</c> for computed columns,
    /// <c>"timestamp"</c> for rowversion). Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException CannotAlterColumnOfKind(string columnName, string kindWord) =>
        new($"Cannot alter column '{columnName}' because it is '{kindWord}'.", 4928, 16, 1);

    /// <summary>
    /// Distinguishes blocker kinds for <see cref="ColumnHasDependencies"/>'s
    /// per-error noun: <c>Object</c> renders as <c>"The object 'X'"</c>,
    /// <c>Index</c> as <c>"The index 'X'"</c>, <c>Column</c> as <c>"The column 'X'"</c>.
    /// </summary>
    internal enum AlterColumnBlockerKind
    {
        Object,
        Index,
        Column,
        Statistics,
    }

    /// <summary>
    /// Mimics SQL Server error 5074, once per object that keeps
    /// <c>ALTER TABLE { DROP | ALTER } COLUMN</c> from touching a column —
    /// <c>The object</c> for a constraint or schema-bound module, <c>The
    /// index</c>, <c>The column</c> for a computed column — then Msg 4922
    /// state 9 naming the verb, each its own error (probed 2026-09-25 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ColumnHasDependencies(string verb, string columnName, List<(string Name, AlterColumnBlockerKind Kind)> blockers)
    {
        var errors = new List<SimulatedSqlException>(blockers.Count + 1);
        foreach (var (name, kind) in blockers)
        {
            var noun = kind switch
            {
                AlterColumnBlockerKind.Index => "index",
                AlterColumnBlockerKind.Column => "column",
                AlterColumnBlockerKind.Statistics => "statistics",
                _ => "object",
            };
            errors.Add(new($"The {noun} '{name}' is dependent on column '{columnName}'.", 5074, 16, 1));
        }
        errors.Add(new($"{(verb.StartsWith("RENAME", StringComparison.Ordinal) ? "" : "ALTER TABLE ")}{verb} {columnName} failed because one or more objects access this column.", 4922, 16, 9));
        return Aggregate(errors);
    }

    /// <summary>
    /// Mimics SQL Server error 4927: <c>ALTER COLUMN</c> to <c>timestamp</c> /
    /// <c>rowversion</c> (probed 2026-10-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotAlterColumnToTimestamp(string columnName) =>
        new($"Cannot alter column '{columnName}' to be data type timestamp.", 4927, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 515: <c>ALTER COLUMN</c> flipped a column to
    /// NOT NULL but at least one existing row holds NULL in that column.
    /// Probe-confirmed wording reuses the standard INSERT-NULL message
    /// (<c>Cannot insert the value NULL into column 'X', table 'Y'</c>).
    /// </summary>
    internal static SimulatedSqlException AlterColumnNullInNonNullColumn(string columnName, string qualifiedTableName) =>
        new($"Cannot insert the value NULL into column '{columnName}', table '{qualifiedTableName}'; column does not allow nulls. UPDATE fails.", 515, 16, 2);

    /// <summary>
    /// Mimics SQL Server error 15182: a <c>REVOKE</c> or <c>DENY</c> of
    /// <c>CONNECT</c> from <c>guest</c> in <c>master</c> or <c>tempdb</c>,
    /// whose guest access can't be turned off (probed 2026-09-28 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotDisableGuestAccess() =>
        new("Cannot disable access to the guest user in master or tempdb.", 15182, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15023: <c>CREATE USER name</c> or <c>CREATE ROLE name</c>
    /// when a principal of that name already exists in the database. Probe-confirmed
    /// wording (the message is identical for the two CREATE cases; SQL Server uses
    /// the principal-type column to disambiguate in catalog views).
    /// State 10 for a rename onto a taken name (probed 2026-09-25), 14 for a
    /// server role's (probed 2026-10-21).
    /// </summary>
    internal static SimulatedSqlException PrincipalAlreadyExists(string name, byte state = 1) =>
        new($"User, group, or role '{name}' already exists in the current database.", 15023, 16, state);

    /// <summary>
    /// Mimics SQL Server error 37525: <c>CREATE LOGIN … FROM EXTERNAL PROVIDER</c>
    /// on an instance with no Microsoft Entra ID configured, as the simulator's
    /// server is (probed 2026-10-21 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ExternalProviderNotConfigured() =>
        new("Command 'CREATE LOGIN FROM EXTERNAL PROVIDER' is not supported as Azure Active Directory is not configured for this instance.", 37525, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15025: <c>CREATE LOGIN name</c> when a server
    /// principal of that name already exists — state 1 for a SQL login's
    /// statement, 2 for a Windows login's (probed 2026-10-17 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException ServerPrincipalAlreadyExists(string name, byte state = 1) =>
        new($"The server principal '{name}' already exists.", 15025, 16, state);

    /// <summary>
    /// Msg 15151 state 4: <c>CREATE LOGIN … FROM WINDOWS</c> of a well-known
    /// account the Linux server finds but can't make a login for (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException CannotCreateLogin(string name) =>
        new($"Cannot create the login '{name}', because it does not exist or you do not have permission.", 15151, 16, 4);

    /// <summary>
    /// Msg 15401: a Windows principal the server's account lookup can't find —
    /// class 16 from <c>CREATE</c> / <c>DROP LOGIN</c>, class 11 from
    /// <c>sp_grantlogin</c> and <c>sp_denylogin</c>'s own check (probed
    /// 2026-10-17 against SQL Server 2025), and state 2 from <c>ALTER USER …
    /// WITH LOGIN</c> naming no login at all (probed 2026-10-21).
    /// </summary>
    internal static SimulatedSqlException WindowsPrincipalNotFound(string name, byte level, byte state = 1) =>
        new($"Windows NT user or group '{name}' not found. Check the name again.", 15401, level, state);

    /// <summary>
    /// Msg 15407: a Windows login named without its <c>domain\</c> part —
    /// class 16 from <c>CREATE LOGIN … FROM WINDOWS</c>, class 11 from the
    /// Windows-login procedures (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException InvalidWindowsName(string name, byte level) =>
        new($"'{name}' is not a valid Windows NT name. Give the complete name: <domain\\username>.", 15407, level, 1);

    /// <summary>
    /// Msg 15404: <c>xp_logininfo</c> (or <c>EXECUTE AS LOGIN</c> of a group)
    /// failing to look a Windows account up, with the lookup's error code and a
    /// state per cause. It acts as under <c>XACT_ABORT</c>: uncaught it ends the
    /// batch and rolls the transaction back, caught it dooms it (probed
    /// 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException WindowsPrincipalLookupFailed(string name, byte state, string code) =>
        new($"Could not obtain information about Windows NT group/user '{name}', error code {code}.", 15404, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>Msg 15080: an <c>ALTER LOGIN</c> option a Windows login doesn't take (probed 2026-10-17 against SQL Server 2025).</summary>
    internal static SimulatedSqlException OptionNotForWindowsLogin(string option) =>
        new($"Cannot use parameter {option} for a Windows login.", 15080, 16, 1);

    /// <summary>Msg 15419: a <c>CREATE LOGIN … SID</c> of another length than sixteen bytes.</summary>
    internal static SimulatedSqlException LoginSidWrongLength() =>
        new("Supplied parameter sid should be binary(16).", 15419, 16, 1);

    /// <summary>Msg 15433: a <c>CREATE LOGIN … SID</c> a server principal already holds, or one of zeros.</summary>
    internal static SimulatedSqlException LoginSidInUse() =>
        new("Supplied parameter sid is in use.", 15433, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151 for <c>ALTER LOGIN</c> / <c>DROP LOGIN</c>
    /// on a nonexistent login, in its verb-bearing login wording — probe-confirmed against SQL
    /// Server 2025: <c>Cannot alter the login 'x', because it does not exist
    /// or you do not have permission.</c> (and the same with "drop").
    /// </summary>
    internal static SimulatedSqlException CannotAlterOrDropLogin(string verb, string name) =>
        new($"Cannot {verb} the login '{name}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15517: <c>EXECUTE AS USER = 'x'</c> when the
    /// target database principal doesn't exist, can't be impersonated, or the
    /// caller lacks IMPERSONATE. The name is double-quoted. Probe-confirmed
    /// (2026-07-21) — including the quirk that <c>EXECUTE AS USER = 'dbo'</c>
    /// raises this even for a sysadmin session.
    /// </summary>
    /// <remarks>Ends the batch and rolls the transaction back as under
    /// <c>SET XACT_ABORT ON</c>, as does its server-principal sibling Msg 15406
    /// (probed 2026-09-27 against SQL Server 2025).</remarks>
    internal static SimulatedSqlException CannotExecuteAsDatabasePrincipal(string name) =>
        new($"Cannot execute as the database principal because the principal \"{name}\" does not exist, this type of principal cannot be impersonated, or you do not have permission.", 15517, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 15406: <c>EXECUTE AS LOGIN = 'l'</c> when the
    /// target server principal doesn't exist, can't be impersonated, or the
    /// caller lacks IMPERSONATE. The name is double-quoted. Probe-confirmed
    /// (2026-07-21).
    /// </summary>
    internal static SimulatedSqlException CannotExecuteAsServerPrincipal(string name) =>
        new($"Cannot execute as the server principal because the principal \"{name}\" does not exist, this type of principal cannot be impersonated, or you do not have permission.", 15406, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 916: a session running under a restricted
    /// security context (an impersonated database user, or an authenticated
    /// login mapped to a non-<c>dbo</c> user) tried to switch databases via
    /// <c>USE</c> / <c>ChangeDatabase</c>. The principal name is a login name,
    /// or the WITHOUT-LOGIN user's <c>S-1-9-3-…</c> SID string. Session stays in
    /// the current database. Probe-confirmed (2026-07-21): severity 14, state 2.
    /// </summary>
    internal static SimulatedSqlException CannotAccessDatabaseUnderSecurityContext(string principalName, string databaseName, byte state = 2) =>
        new($"The server principal \"{principalName}\" is not able to access the database \"{databaseName}\" under the current security context.", 916, 14, state) { AbortsAsUnderXactAbort = state == 4 };

    /// <summary>
    /// Mimics SQL Server error 18456: an in-process connection-string login
    /// (<c>User ID=</c>) failed to authenticate against the <c>CREATE LOGIN</c>
    /// registry, or it holds no <c>CONNECT SQL</c> — a <c>DENY</c>, or a
    /// revoked grant, which real reports identically (probed 2026-09-29
    /// against SQL Server 2025). Both front doors raise it through
    /// <see cref="Simulation.RefuseLogin"/>.
    /// </summary>
    internal static SimulatedSqlException LoginFailed(string userName) =>
        new($"Login failed for user '{userName}'.", 18456, 14, 1);

    /// <summary>
    /// Mimics SQL Server error 4019 (class 11): the language a client's login
    /// asked to start in names no language the server has; Msg 18456 follows
    /// and the login fails (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException LoginLanguageNotFound(string language) =>
        new($"Language requested in login '{language}' is not an official language name on this SQL Server. Login fails.", 4019, 11, 1);

    /// <summary>
    /// Mimics SQL Server error 18470: the right password for a login
    /// <c>ALTER LOGIN … DISABLE</c> turned off — a wrong one is still the
    /// plain Msg 18456 (probed 2026-09-29 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException LoginDisabled(string userName) =>
        new($"Login failed for user '{userName}'. Reason: The account is disabled.", 18470, 14, 1);

    /// <summary>Mimics SQL Server error 18488: the right password for a login that must change it as it connects.</summary>
    internal static SimulatedSqlException LoginMustChangePassword(string userName) =>
        new($"Login failed for user '{userName}'.  Reason: The password of the account must be changed.", 18488, 14, 1);

    /// <summary>Mimics SQL Server error 18463: the password a login connects with to replace its own is the one it has.</summary>
    internal static SimulatedSqlException NewPasswordUsedAlready(string userName) =>
        new($"The login failed for user \"{userName}\". The password change failed. The password cannot be used at this time. ", 18463, 14, 1);

    /// <summary>
    /// Mimics SQL Server error 4063, the one error a login survives: its
    /// database can't be opened, and the client would have its default one
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException UsingDefaultDatabaseInstead(string databaseName, string defaultDatabaseName) =>
        new($"Cannot open database \"{databaseName}\" that was requested by the login. Using the user default database \"{defaultDatabaseName}\" instead.", 4063, 11, 1);

    /// <summary>Mimics SQL Server error 4064: a login that names no database can't open its own default database; a Msg 18456 follows on the wire.</summary>
    internal static SimulatedSqlException CannotOpenUserDefaultDatabase() =>
        new("Cannot open user default database. Login failed.", 4064, 11, 1);

    /// <summary>
    /// Mimics SQL Server errors 18464 and 18466: the password a login connects
    /// with to replace its own (SqlClient's <c>ChangePassword</c>) doesn't meet
    /// the policy, being too short or not complex enough.
    /// </summary>
    internal static SimulatedSqlException NewPasswordRefused(string userName, bool tooShort) =>
        new($"Login failed for user '{userName}'. Reason: Password change failed. The password does not meet operating system policy requirements because it is {(tooShort ? "too short" : "not complex enough")}.", tooShort ? 18464 : 18466, 14, 1);

    /// <summary>
    /// Mimics SQL Server error 4060: a login couldn't open the requested
    /// database (missing, or not accessible to the mapped principal). The
    /// database name is double-quoted, severity 11. On the wire this is
    /// followed by a Msg 18456; the in-process front door surfaces the 4060
    /// alone (single-error divergence documented in <c>permissions.md</c>).
    /// </summary>
    internal static SimulatedSqlException CannotOpenDatabaseRequestedByLogin(string databaseName) =>
        new($"Cannot open database \"{databaseName}\" requested by the login. The login failed.", 4060, 11, 1);

    /// <summary>
    /// Mimics SQL Server error 2749: an <c>ALTER COLUMN</c> on an IDENTITY
    /// column tried to change the underlying type to something outside the
    /// integer / decimal-scale-0 family. Probe-confirmed wording against SQL
    /// Server 2025.
    /// </summary>
    internal static SimulatedSqlException IdentityColumnMustBeIntegerType(string columnName) =>
        new($"Identity column '{columnName}' must be of data type int, bigint, smallint, tinyint, or decimal or numeric with a scale of 0, unencrypted, and constrained to be nonnullable.", 2749, 16, 3);

    /// <summary>
    /// Mimics SQL Server error 13599: <c>ALTER COLUMN</c> targeted a column
    /// declared <c>GENERATED ALWAYS AS ROW START / END</c> on a
    /// system-versioned temporal table. Probe-confirmed wording against SQL
    /// Server 2025.
    /// </summary>
    internal static SimulatedSqlException PeriodColumnCannotBeAltered(string columnName) =>
        new($"Period column '{columnName}' in a system-versioned temporal table cannot be altered.", 13599, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13510: <c>SYSTEM_VERSIONING = ON</c> was
    /// requested on a table without a <c>PERIOD FOR SYSTEM_TIME</c> declaration
    /// (and with no <c>LEDGER=ON</c> option). Probe-confirmed wording against
    /// SQL Server 2025, including the state split — <c>CREATE TABLE … WITH</c>
    /// reports state 2, <c>ALTER TABLE … SET</c> state 1.
    /// </summary>
    internal static SimulatedSqlException SystemVersioningRequiresPeriod(byte state = 2) =>
        new($"Cannot set SYSTEM_VERSIONING to ON when SYSTEM_TIME period is not defined and the LEDGER=ON option is not specified.", 13510, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 12002: <c>CREATE SPATIAL INDEX</c> referenced a
    /// column whose type isn't <c>geometry</c> or <c>geography</c>. Probe-
    /// confirmed wording against SQL Server 2025 (note the trailing space
    /// before the period in `or geography .`, which the real server emits).
    /// </summary>
    internal static SimulatedSqlException SpatialIndexRequiresSpatialColumn(string columnName, string tableName) =>
        new($"The requested spatial index on column '{columnName}' of table '{tableName}' could not be created because the column type is not geometry or geography . Specify a column name that refers to a column with a geometry or geography data type.", 12002, 16, 1);

    // CREATE SPATIAL INDEX's refusals below were probed 2026-10-05 against SQL
    // Server 2025; a table is named as the statement wrote it.

    /// <summary>Msg 6334: an XML or spatial index on a view.</summary>
    internal static SimulatedSqlException XmlOrSpatialIndexOnNonTable(string writtenName) =>
        new($"Could not create the XML or spatial index on object '{writtenName}' because that object is not a table. Create the index on the base table column.", 6334, 16, 1);

    /// <summary>Msg 6342 state 202: a spatial index on a non-persisted computed column.</summary>
    internal static SimulatedSqlException XmlOrSpatialIndexOnComputedColumn(string indexName, string writtenTable, string columnName) =>
        new($"Cannot create primary xml, selective xml or spatial index '{indexName}' on table '{writtenTable}', column '{columnName}', because the column is computed.", 6342, 16, 202);

    /// <summary>Msg 12008: a spatial index on a table without a clustered primary key.</summary>
    internal static SimulatedSqlException SpatialIndexNeedsClusteredPrimaryKey(string writtenTable) =>
        new($"Table '{writtenTable}' does not have a clustered primary key as required by the spatial index. Make sure that the primary key column exists on the table before creating a spatial index.", 12008, 16, 1);

    /// <summary>Msg 6330 state 201: an XML index on a column that isn't <c>xml</c>.</summary>
    internal static SimulatedSqlException XmlIndexOnNonXmlColumn(string columnName, string writtenTable) =>
        new($"Column '{columnName}' on table '{writtenTable}' is not of type XML, which is required to create an XML index on it.", 6330, 16, 201);

    /// <summary>Msg 6331 state 201: a second primary XML index on one column, naming the one it already has.</summary>
    internal static SimulatedSqlException SecondPrimaryXmlIndex(string existingIndexName, string columnName, string writtenTable) =>
        new($"Primary XML Index '{existingIndexName}' already exists on column '{columnName}' on table '{writtenTable}', and multiple Primary XML Indexes per column are not allowed.", 6331, 16, 201);

    /// <summary>
    /// Msg 6332 state 201: a primary XML index on a table whose primary key
    /// isn't clustered or has 32 columns, or that has none — a clustered
    /// unique index doesn't stand in for it (probed 2026-10-16 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException PrimaryXmlIndexNeedsClusteredPrimaryKey(string writtenTable) =>
        new($"Table '{writtenTable}' needs to have a clustered primary key with less than 32 columns in it in order to create a primary XML index on it.", 6332, 16, 201);

    /// <summary>Msg 6336 state 201: a primary XML index over a clustered primary key past 128 bytes, its columns' declared lengths summed.</summary>
    internal static SimulatedSqlException PrimaryXmlIndexKeyTooWide(string writtenTable, int bytes) =>
        new($"Maximum size of primary index of table '{writtenTable}' is {bytes} bytes. CREATE XML INDEX requires that such size should be limited to 128 bytes", 6336, 16, 201);

    /// <summary>Msg 12016: a primary key past a spatial index's 31 columns or 895 bytes.</summary>
    internal static SimulatedSqlException SpatialIndexPrimaryKeyTooWide(string writtenTable, int columns, int bytes) =>
        new($" Creating a spatial index requires that the primary key in the base table satisfy the following restrictions. The maximum number of primary-key columns is 31.  The maximum combined per-row size of the primary-key columns is 895 bytes. The primary key on the base table '{writtenTable}' has {columns} columns, and contains {bytes} bytes. Alter the base table to satisfy the primary-key restrictions imposed by the spatial index.", 12016, 16, 1);

    /// <summary>Msg 12003: a USING scheme that isn't one of the column type's two, quoted as written.</summary>
    internal static SimulatedSqlException SpatialTessellationSchemeNotFound(string writtenScheme, string typeName) =>
        new($"Could not find spatial tessellation scheme '{writtenScheme}' for column of type {typeName}. Specify a valid tessellation scheme name in your USING clause.", 12003, 16, 1);

    /// <summary>Msg 12007: a geometry index without <c>BOUNDING_BOX</c>.</summary>
    internal static SimulatedSqlException SpatialIndexBoundingBoxRequired() =>
        new("The CREATE SPATIAL INDEX statement is missing the required parameter 'BOUNDING_BOX'. Validate the statement against the index-creation syntax.", 12007, 16, 1);

    /// <summary>Msg 12005: a parameter the index can't take — a geography box or an AUTO scheme's grids (state 1, as written), numeric grids (29) or a fractional cell count (40).</summary>
    internal static SimulatedSqlException SpatialIndexParametersIncorrect(string near, byte state) =>
        new($"Incorrect parameters were passed to the CREATE SPATIAL INDEX statement near '{near}'. Validate the statement against the index-creation syntax.", 12005, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>Msg 12006: a spatial index parameter, or one of its parts, given twice.</summary>
    internal static SimulatedSqlException SpatialIndexDuplicateParameter() =>
        new("Duplicate parameters were passed to the create index statement. Validate the statement against the index-creation syntax.", 12006, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>Msg 12014: a box or grid list missing parts — state 1 positional (as written), 4 for a named box.</summary>
    internal static SimulatedSqlException SpatialIndexParameterIncomplete(string parameter, byte state) =>
        new($"The '{parameter}' parameter of CREATE SPATIAL INDEX is incompletely defined. If the parameter has more than one part, all the parts must be defined.", 12014, 16, state) { AbortsAsUnderXactAbort = true };

    /// <summary>Msg 12013: a bounding box whose maximum doesn't pass its minimum.</summary>
    internal static SimulatedSqlException SpatialIndexBoundInverted(string maximum, string minimum) =>
        new($"The value of parameter '{maximum}' of CREATE SPATIAL INDEX must be greater than the value of parameter '{minimum}'.", 12013, 16, 1);

    /// <summary>Msg 12012: <c>CELLS_PER_OBJECT</c> below 1.</summary>
    internal static SimulatedSqlException SpatialIndexCellsTooFew() =>
        new("The value of parameter 'CELLS_PER_OBJECT' of CREATE SPATIAL INDEX must be greater than 0.", 12012, 16, 1);

    /// <summary>Msg 12011: <c>CELLS_PER_OBJECT</c> above 8192.</summary>
    internal static SimulatedSqlException SpatialIndexCellsTooMany() =>
        new("The value of parameter 'CELLS_PER_OBJECT' of CREATE SPATIAL INDEX must be less than 8193.", 12011, 16, 2);

    /// <summary>Msg 153: a relational option a spatial index refuses — state 2 for <c>IGNORE_DUP_KEY</c> as written, 3 for <c>ONLINE = ON</c> / <c>RESUMABLE = ON</c>.</summary>
    internal static SimulatedSqlException InvalidSpatialIndexOptionUsage(string option, byte state) =>
        new($"Invalid usage of the option {option} in the CREATE SPATIAL INDEX statement.", 153, 15, state);

    /// <summary>
    /// Msg 6312: <c>XML_SCHEMA_NAMESPACE</c>'s third argument names a namespace
    /// the collection holds no components in, compared exactly (probed
    /// 2026-10-20 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException XmlSchemaNamespaceNotInCollection(string namespaceName, string collectionName) =>
        new($"Could not find schema components with target namespace '{namespaceName}' in collection '{collectionName}'.", 6312, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 6314: <c>XML_SCHEMA_NAMESPACE</c> named a
    /// schema/collection pair that doesn't resolve. Probe-confirmed wording
    /// against SQL Server 2025, including the space before the colon and
    /// that only the collection name (not the relational schema) is quoted;
    /// real raises this even for the built-in <c>sys</c> collection.
    /// </summary>
    internal static SimulatedSqlException XmlSchemaCollectionNotInMetadata(string collectionName) =>
        new($"Collection specified does not exist in metadata : '{collectionName}'", 6314, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 297 state 3 from <c>sp_rename</c>: the caller
    /// sees the object but holds no <c>ALTER</c> on it (probed 2026-10-04
    /// against SQL Server 2025 — an object it can't see is Msg 15225 instead).
    /// </summary>
    internal static SimulatedSqlException RenameNotPermitted() =>
        new("The user does not have permission to perform this action.", new SimulatedError(@class: 16, lineNumber: 0, "The user does not have permission to perform this action.", 297, procedure: "sp_rename", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 3));

    /// <summary>
    /// Mimics SQL Server error 15225: <c>sp_rename</c> could not find the
    /// object to rename (the table / object path, i.e. a NULL <c>@objtype</c>).
    /// Severity 11, state 1, probe-confirmed wording against SQL Server 2025
    /// (2026-07-23) — <paramref name="itemType"/> renders <c>(null)</c> when
    /// <c>@objtype</c> was omitted, else the supplied type verbatim. Attributed
    /// to <c>sp_rename</c> so <c>ERROR_PROCEDURE()</c> / <c>SqlException.Procedure</c>
    /// match real.
    /// </summary>
    internal static SimulatedSqlException RenameItemNotFound(string objectName, string databaseName, string itemType) =>
        RenameError($"No item by the name of '{objectName}' could be found in the current database '{databaseName}', given that @itemtype was input as '{itemType}'.", 15225);

    /// <summary>
    /// Mimics SQL Server error 15248: <c>sp_rename</c>'s <c>@objname</c> is
    /// ambiguous or the supplied <c>@objtype</c> is wrong — the path real takes
    /// when a COLUMN / INDEX target can't be resolved (missing parent table, or
    /// no such column / index on an existing table). Severity 11, state 1,
    /// probe-confirmed wording (SQL Server 2025, 2026-07-23).
    /// </summary>
    internal static SimulatedSqlException RenameAmbiguousOrWrongType(string objectType) =>
        RenameError($"Either the parameter @objname is ambiguous or the claimed @objtype ({objectType}) is wrong.", 15248);

    /// <summary>
    /// Mimics SQL Server error 15333: <c>sp_rename</c> was given a column, an
    /// index or a statistic qualified by a database other than the current one
    /// (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RenameInAnotherDatabase(string databaseName) =>
        RenameError($"Error: The qualified @oldname references a database ({databaseName}) other than the current database.", 15333);

    /// <summary>
    /// Mimics SQL Server error 15335: <c>sp_rename</c>'s <c>@newname</c> already
    /// exists — <paramref name="kind"/> is the <c>@objtype</c> as passed, or
    /// without one the lower-case kind real inferred (<c>object</c>,
    /// <c>column</c>, <c>index</c>), ungrammatical article and all
    /// ("already in use as a object name"; probed 2026-09-30 against SQL
    /// Server 2025). Severity 11, state 1, from line 738 of <c>sp_rename</c>.
    /// </summary>
    internal static SimulatedSqlException RenameDuplicateName(string newName, string kind) =>
        RenameError($"Error: The new name '{newName}' is already in use as a {kind} name and would cause a duplicate that is not permitted.", 15335);

    /// <summary>
    /// Mimics SQL Server error 15249: an <c>sp_rename</c> <c>@objtype</c>
    /// outside the six it takes, echoed as passed (probed 2026-10-04 against
    /// SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RenameObjectTypeUnrecognized(string objectType) =>
        RenameError($"Error: Explicit @objtype '{objectType}' is unrecognized.", 15249);

    /// <summary>
    /// Mimics SQL Server error 15223: a NULL <c>sp_rename</c> argument —
    /// <c>NewName</c> at state 11, <c>OldName</c> at state 1 (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RenameParameterIsNull(string parameter, byte state) =>
        RenameError($"Error: The input parameter '{parameter}' is not allowed to be null.", 15223, state);

    /// <summary>
    /// Mimics SQL Server error 15224: an <c>sp_rename</c> <c>@newname</c>
    /// sp_validname refuses, at state 15 from line 109, after sp_validname's
    /// own Msg 15004 (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RenameNewNameInvalid(string newName, string procedure)
    {
        var message = $"Error: The value for the @newname parameter contains invalid characters or violates a basic restriction ({newName}).";
        return FollowedBy(ValidNameCannotBeNull(), new(message, new SimulatedError(@class: 11, lineNumber: 109, message, 15224, procedure, server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 15)))
            .PinLine(109, keepStamped: true);
    }

    /// <summary>
    /// Mimics SQL Server error 15253: an <c>sp_rename</c> <c>@objname</c> that
    /// doesn't parse as a name of at most four parts (probed 2026-10-04
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException RenameIdentifierSyntax(string objectName) =>
        RenameError($"Syntax error parsing SQL identifier '{objectName}'.", 15253);

    /// <summary>
    /// Mimics SQL Server error 15004: <c>sp_validname</c> given an empty or
    /// NULL name, from line 17 of its source (probed 2026-10-04 against SQL
    /// Server 2025).
    /// </summary>
    internal static SimulatedSqlException ValidNameCannotBeNull() =>
        new("Name cannot be NULL.", new SimulatedError(@class: 16, lineNumber: 17, "Name cannot be NULL.", 15004, procedure: "sp_validname", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: 1));

    /// <summary>
    /// Mimics SQL Server error 15032: <c>sys.sp_renamedb</c>'s new name taken
    /// by another database (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException DatabaseNameAlreadyExistsForRename(string databaseName) =>
        new($"The database '{databaseName}' already exists. Specify a unique database name.", 15032, 16, 1);

    private static SimulatedSqlException RenameError(string message, int number, byte state = 1) =>
        new(message, new SimulatedError(@class: 11, lineNumber: 0, message, number, procedure: "", server: SimulatedDbConnection.DataSourceName, source: SourceName, state: state));

    /// <summary>
    /// Mimics SQL Server error 1935: an index over a computed column, or a
    /// filtered one, on a table created under the named SET options off
    /// (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ObjectCreatedWithSetOptionsOff(string objectName, string options) =>
        new($"Cannot create index. Object '{objectName}' was created with the following SET options off: '{options}'.", 1935, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1934: a statement under SET options real's
    /// indexed-view / computed-column / filtered-index gate refuses —
    /// <c>ANSI_NULLS</c>, <c>ANSI_PADDING</c>, <c>ANSI_WARNINGS</c>,
    /// <c>CONCAT_NULL_YIELDS_NULL</c> or <c>QUOTED_IDENTIFIER</c> OFF, or
    /// <c>NUMERIC_ROUNDABORT</c> ON. <paramref name="verb"/> names the
    /// statement and <paramref name="options"/> the offending option names,
    /// comma-separated. Probe-confirmed wording, class 16 state 1 (SQL Server
    /// 2025).
    /// </summary>
    internal static SimulatedSqlException IncorrectSetOptions(string verb, string options) =>
        new($"{verb} failed because the following SET options have incorrect settings: '{options}'. Verify that SET options are correct for use with indexed views and/or indexes on computed columns and/or filtered indexes and/or query notifications and/or XML data type methods and/or spatial index operations.", 1934, 16, 1);

    /// <summary>
    /// <see cref="IncorrectSetOptions"/> refusing a write: the statement
    /// compiles again under the changed options, and the failed compile ends
    /// the batch, a caller's going on (probed 2026-10-04 and 2026-12-29
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IncorrectSetOptionsForWrite(string verb, string options) =>
        new($"{verb} failed because the following SET options have incorrect settings: '{options}'. Verify that SET options are correct for use with indexed views and/or indexes on computed columns and/or filtered indexes and/or query notifications and/or XML data type methods and/or spatial index operations.", 1934, 16, 1) { RefusesWrite = true };

    /// <summary>
    /// <see cref="IncorrectSetOptions"/> refusing an XML method or an XML or
    /// JSON index's creation, which behaves as under <c>XACT_ABORT</c>: uncaught it
    /// ends the batch — a procedure's caller's too — and rolls the transaction
    /// back, caught it dooms it (probed 2026-10-16 and, for the JSON index,
    /// 2026-10-20 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException IncorrectSetOptionsForXmlMethod(string verb, string options) =>
        new($"{verb} failed because the following SET options have incorrect settings: '{options}'. Verify that SET options are correct for use with indexed views and/or indexes on computed columns and/or filtered indexes and/or query notifications and/or XML data type methods and/or spatial index operations.", 1934, 16, 1) { AbortsAsUnderXactAbort = true };

    /// <summary>
    /// Mimics SQL Server error 1934's spatial-only wording: <c>CREATE SPATIAL
    /// INDEX</c> names only spatial index operations in its verify clause,
    /// where every other 1934 site lists the full feature set
    /// (probe-confirmed against SQL Server 2025). The verb is still the bare
    /// <c>CREATE INDEX</c>.
    /// </summary>
    internal static SimulatedSqlException IncorrectSetOptionsForSpatialIndex(string options) =>
        new($"CREATE INDEX failed because the following SET options have incorrect settings: '{options}'. Verify that SET options are correct for use with spatial index operations.", 1934, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1935: <c>CREATE INDEX</c> targets a view whose
    /// own creation-time SET-option capture is wrong, which no amount of
    /// fixing the current session repairs — the view has to be recreated.
    /// Distinct from Msg 1934, which reports the <i>session's</i> settings:
    /// real raises 1935 for a view created under <c>QUOTED_IDENTIFIER OFF</c>
    /// even when the indexing session has it ON (probe-confirmed). The name
    /// is unqualified.
    /// </summary>
    internal static SimulatedSqlException CannotCreateIndexObjectCreatedWithOptionsOff(string viewName, string options) =>
        new($"Cannot create index. Object '{viewName}' was created with the following SET options off: '{options}'.", 1935, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 15151's user variant: <c>CREATE SCHEMA …
    /// AUTHORIZATION</c> named a principal the database doesn't carry. Probe-confirmed verbatim — the
    /// wording names the <i>user</i> where the sibling forms name the object
    /// kind they were looking for.
    /// </summary>
    internal static SimulatedSqlException CannotFindUser(string name) =>
        new($"Cannot find the user '{name}', because it does not exist or you do not have permission.", 15151, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 2759 — the trailer real appends to <i>every</i>
    /// failure inside a <c>CREATE SCHEMA</c>, whether the offending error came
    /// from the schema name itself, the AUTHORIZATION principal, or one of the
    /// statement's elements. Probe-confirmed verbatim in all four shapes.
    /// </summary>
    internal static SimulatedSqlException CreateSchemaFailed() =>
        new("CREATE SCHEMA failed due to previous errors.", 2759, 16, 0);

    /// <summary>
    /// Mimics SQL Server error 15138: <c>DROP USER</c> / <c>DROP ROLE</c> of a
    /// principal that owns a schema. Probe-confirmed verbatim — the message
    /// names neither the principal nor the schema.
    /// </summary>
    internal static SimulatedSqlException PrincipalOwnsASchema() =>
        new("The database principal owns a schema in the database, and cannot be dropped.", 15138, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 155's ALTER TABLE wording: an unrecognized
    /// option name inside <c>ALTER TABLE … REBUILD WITH (…)</c>.
    /// Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException UnrecognizedAlterTableOption(string optionName) =>
        new($"'{optionName}' is not a recognized ALTER TABLE option.", 155, 15, 1);

    /// <summary>Mimics SQL Server error 4991: <c>ALTER COLUMN … { ADD | DROP } NOT FOR REPLICATION</c> of a column that isn't an identity.</summary>
    internal static SimulatedSqlException NotForReplicationOnNonIdentityColumn(string columnName, string tableName) =>
        new($"Cannot alter NOT FOR REPLICATION attribute on column '{columnName}' in table '{tableName}' because this column is not an identity column.", 4991, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4925: <c>ALTER TABLE … ALTER COLUMN … ADD
    /// ROWGUIDCOL</c> where the table already carries one, followed by Msg 1750.
    /// Probe-confirmed verbatim, and both states 0 on 2026-09-24.
    /// </summary>
    internal static SimulatedSqlException TableAlreadyHasRowGuidCol(string tableName) =>
        FollowedByConstraintNotCreated(new($"ALTER TABLE ALTER COLUMN ADD ROWGUIDCOL failed because a column already exists in table '{tableName}' with ROWGUIDCOL property.", 4925, 16, 0), state: 0);

    /// <summary>
    /// Mimics SQL Server error 4926: <c>DROP ROWGUIDCOL</c> where no column
    /// carries the property. The message names the table but not the column the
    /// statement asked about — probe-confirmed, so real drops <i>the</i>
    /// ROWGUIDCOL rather than the named column's. Followed by Msg 1750; both
    /// states 0 (probed 2026-09-24).
    /// </summary>
    internal static SimulatedSqlException NoRowGuidColToDrop(string tableName) =>
        FollowedByConstraintNotCreated(new($"ALTER TABLE ALTER COLUMN DROP ROWGUIDCOL failed because a column does not exist in table '{tableName}' with ROWGUIDCOL property.", 4926, 16, 0), state: 0);

    /// <summary>
    /// Mimics SQL Server error 1731: a column real refuses to make sparse. The
    /// message carries the whole rule rather than naming which half was
    /// violated, so nullability, IDENTITY, ROWGUIDCOL and the refused types all
    /// report it identically. Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException CannotCreateSparseColumn(string columnName, string tableName) =>
        new($"Cannot create the sparse column '{columnName}' in the table '{tableName}' because an option or data type specified is not valid. A sparse column must be nullable and cannot have the ROWGUIDCOL, IDENTITY, or FILESTREAM properties. A sparse column cannot be of the following data types: text, ntext, image, geometry, geography, or user-defined type.", 1731, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 1791, then Msg 1750: a sparse column declared
    /// with a DEFAULT (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException SparseColumnWithDefault(string columnName, string tableName) =>
        ConstraintRefusedCompiling(new($"A DEFAULT constraint cannot be created on the column '{columnName}' in the table '{tableName}' because the column is a sparse column or sparse column set. Sparse columns or sparse column sets cannot have a DEFAULT constraint.", 1791, 16, 0));

    /// <summary>
    /// Mimics SQL Server error 11410: a column carrying a DEFAULT can't be made
    /// sparse — a separate refusal from <see cref="CannotCreateSparseColumn"/>,
    /// with its own advice. Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException CannotMakeColumnSparseWithDefault(string columnName, string tableName) =>
        new($"Cannot modify the column '{columnName}' in the table '{tableName}' to a sparse column because the column has a default or rule bound to it. Unbind the rule or default from the column before designating the column as sparse.", 11410, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13592: <c>ALTER TABLE … DROP PERIOD FOR
    /// SYSTEM_TIME</c> while the table is still system-versioned. The period is
    /// what versioning reads, so it can only go once versioning is off.
    /// Probe-confirmed verbatim, naming the table three-part.
    /// </summary>
    internal static SimulatedSqlException CannotDropPeriodWhileVersioned(string qualifiedTableName) =>
        new($"Cannot drop SYSTEM_TIME period from table '{qualifiedTableName}' when SYSTEM_VERSIONING is ON.", 13592, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 13593: <c>DROP PERIOD FOR SYSTEM_TIME</c> on a
    /// table that carries no period — a table that never had one and one whose
    /// period was already dropped report identically. Probe-confirmed verbatim.
    /// </summary>
    internal static SimulatedSqlException PeriodDoesNotExist(string qualifiedTableName) =>
        new($"SYSTEM_TIME period cannot be dropped from table '{qualifiedTableName}', because SYSTEM_TIME period does not exist.", 13593, 16, 1);

    /// <summary>
    /// Mimics SQL Server error 4936: a <c>PERSISTED</c> computed column whose
    /// expression is nondeterministic. Probe-confirmed verbatim at every
    /// declaration site — <c>CREATE TABLE</c>'s inline form, <c>ALTER TABLE …
    /// ADD</c> and <c>ALTER COLUMN … ADD PERSISTED</c> — with the table named
    /// unqualified. It ends the batch and the transaction (probed 2026-12-31
    /// against SQL Server 2025).
    /// </summary>
    internal static SimulatedSqlException ComputedColumnCannotBePersisted(string columnName, string tableName) =>
        new($"Computed column '{columnName}' in table '{tableName}' cannot be persisted because the column is non-deterministic.", 4936, 16, 1) { AbortsAsUnderXactAbort = true };
}
