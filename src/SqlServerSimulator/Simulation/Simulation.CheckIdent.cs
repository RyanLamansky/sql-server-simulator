using System.Globalization;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// <c>DBCC CHECKIDENT ( table [, NORESEED | RESEED [, value]] ) [WITH NO_INFOMSGS]</c>. Probed 2026-09-24 against SQL Server 2025:
    /// <list type="bullet">
    /// <item>The bare and <c>NORESEED</c> forms report the current identity
    /// value and the identity column's maximum (its minimum for a negative
    /// increment) as the class-0 Msg 7998, and the bare and value-less
    /// <c>RESEED</c> forms then raise the identity to that maximum when it has
    /// fallen behind.</item>
    /// <item><c>RESEED, value</c> reports the value it replaces (Msg 7989) and
    /// sets it — see <see cref="IdentityState.Reseed"/> for the next row's
    /// value — or, past the column type's range, follows the report with
    /// Msg 2560.</item>
    /// <item>Msg 2528 closes every successful run; <c>WITH NO_INFOMSGS</c>
    /// silences the informational messages but not an error.</item>
    /// </list>
    /// </summary>
    private static List<SimulatedStatementOutcome> RunDbccCheckIdent(BatchContext batch, DbccInvocation dbcc)
    {
        dbcc.AllowOptions(DbccOptions.NoInfoMessages);
        dbcc.RequireArgumentCount(1, 3);
        // Each argument's type is checked, in order, before what any says
        // (probed 2027-01-01 against SQL Server 2025).
        var writtenName = dbcc.StringArgument(batch, 0) is { Length: > 0 } named ? named : throw SimulatedSqlException.DbccParameterIsIncorrect(1);
        var action = dbcc.Arguments.Count > 1 ? dbcc.StringArgument(batch, 1) ?? throw SimulatedSqlException.DbccParameterIsIncorrect(2) : "RESEED";
        Int128? newValue = null;
        if (dbcc.Arguments.Count == 3)
        {
            var given = dbcc.Arguments[2].Evaluate(batch);
            newValue = !given.IsNull && given.Type != SqlType.Bit && (SqlType.IsIntegerCategory(given.Type) || given.Type is DecimalSqlType)
                ? IdentityState.FromSqlValue(given)
                : throw SimulatedSqlException.DbccParameterIsIncorrect(3);
        }
        var reseed = BuiltInToken.Equals(action, "RESEED");
        if (!reseed && !BuiltInToken.Equals(action, "NORESEED"))
            throw SimulatedSqlException.DbccParameterIsIncorrect(2, 6);
        if (!reseed && newValue is not null)
            throw SimulatedSqlException.DbccParameterIsIncorrect(3, 5);
        var informational = !dbcc.Has(DbccOptions.NoInfoMessages);

        // It names a temporary table in tempdb alone: another database's
        // prefix finds nothing (probed 2026-10-16 against SQL Server 2025:
        // 'tempdb..#t' finds it, 'master..#t' is Msg 2501).
        var tableName = Parser.Expressions.ObjectId.TryParseObjectName(writtenName, out var parsed) ? parsed : default;
        if (tableName.Count >= 3 && (BatchContext.IsLocalTempName(tableName.Leaf) || BatchContext.IsGlobalTempName(tableName.Leaf))
            && tableName[tableName.Count - 3] is { Length: > 0 } prefix && !BuiltInToken.Equals(prefix, TempdbDatabaseName))
        {
            tableName = default;
        }

        if (tableName.Count == 0 || !batch.TryResolveTable(tableName, out var table))
        {
            // A view or another object by the name is Msg 5239 (probed
            // 2026-10-04 against SQL Server 2025).
            if (tableName.Count > 0 && batch.TryResolveSchema(tableName, out var schema) && schema.TryFindInSharedNamespace(tableName.Leaf, out var other))
                throw SimulatedSqlException.DbccObjectTypeNotSupported(other.ObjectId, other.Name);
            throw SimulatedSqlException.CannotFindTableOrObject(writtenName);
        }
        // It takes the table's control — ownership, db_owner or db_ddladmin —
        // ALTER not sufficing, else Msg 2557 state 5 (probed 2026-10-04).
        var database = batch.DatabaseFor(table);
        if (!table.IsTableVariable && table.Name is not ['#', ..] && !PermissionEnforcement.HasObjectControl(batch, database, table.ObjectId, table.SchemaId))
            throw SimulatedSqlException.DbccObjectPermissionDenied(batch.Connection.Security.Effective.DatabasePrincipalName, "CHECKIDENT", table.Name, 5);
        var ordinal = Array.FindIndex(table.Columns, column => column.Identity is not null);
        if (ordinal < 0)
            throw SimulatedSqlException.NoIdentityColumn(table.Name);
        var column = table.Columns[ordinal];
        var identity = column.Identity!;
        // One that would only report is refused too (probed 2026-12-29 against
        // SQL Server 2025).
        RejectWriteInDoomedTransaction(batch.Connection);

        var reported = identity.Reported;
        if (newValue is { } value)
        {
            if (informational)
                batch.AppendInfoError(@class: 0, state: 3, number: 7989, message: $"Checking identity information: current identity value '{Render(reported)}'.");
            if (!IdentityState.Fits(value, column.Type))
                throw SimulatedSqlException.DbccParameterIsIncorrect(3, 14);
            Reseed(value);
        }
        else
        {
            var extreme = ColumnExtreme(table, ordinal, highest: identity.Increment >= 0);
            if (informational)
                batch.AppendInfoError(@class: 0, state: 3, number: 7998, message: $"Checking identity information: current identity value '{Render(reported)}', current column value '{Render(extreme)}'.");
            if (reseed && extreme is { } bound && (reported is not { } current || (identity.Increment >= 0 ? current < bound : current > bound)))
                Reseed(bound);
        }

        return DbccCompleted(batch, dbcc, []);

        void Reseed(Int128 value)
        {
            batch.Connection.CurrentTransaction?.UndoLog.RecordIdentityReseed(identity, identity.ReseedSnapshot());
            identity.Reseed(value);
        }

        static string Render(Int128? value) => value?.ToString(CultureInfo.InvariantCulture) ?? "NULL";
    }

    /// <summary>The identity column's largest (or smallest) stored value, or null over no rows.</summary>
    private static Int128? ColumnExtreme(HeapTable table, int ordinal, bool highest)
    {
        Int128? extreme = null;
        var storageOrdinal = table.StorageOrdinals[ordinal];
        foreach (var row in table.Heap.EnumerateRows())
        {
            var value = RowDecoder.DecodeColumn(table.StoredColumns, row, storageOrdinal, table.Heap);
            if (value.IsNull)
                continue;
            var number = IdentityState.FromSqlValue(value);
            if (extreme is not { } current || (highest ? number > current : number < current))
                extreme = number;
        }
        return extreme;
    }
}
