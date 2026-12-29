using System.Collections.Concurrent;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;

namespace SqlServerSimulator;

partial class Simulation
{
    /// <summary>
    /// Logs, in the session's open transaction, how to reverse a DDL change to
    /// a permanent object, so a <c>ROLLBACK</c> — or a savepoint rollback past
    /// it — undoes the DDL as SQL Server does (probed 2026-09-25: a rolled-back
    /// <c>CREATE TABLE</c>, view, procedure, <c>ALTER TABLE … ADD</c> or
    /// <c>CREATE INDEX</c> leaves no trace, and a rolled-back <c>DROP TABLE</c>
    /// restores the table with its rows). Outside a transaction the statement
    /// commits as it runs, so there is nothing to log unless a DDL trigger
    /// may veto it (<see cref="LogsDdlUndo"/>). <paramref name="logLength"/> is
    /// about what real logs for the change, 0 for the engine's own bookkeeping
    /// of another (<see cref="UndoLog.LogLength"/>): from 800 bytes for a column
    /// added or dropped, whose rows it leaves as they are, to 1,850 for a table
    /// made and 3,200 for one dropped (measured 2026-12-29 against SQL Server
    /// 2025, on a table of two columns).
    /// </summary>
    internal static void RecordDdlUndo(BatchContext batch, Action undo, int logLength = 1400)
    {
        if (batch.Connection.CurrentTransaction is { } transaction)
            transaction.UndoLog.RecordSchemaChange(batch.Connection.Simulation, undo, logLength);
        else if (LogsDdlUndo(batch))
            (batch.CurrentStatement.AutocommitDdlUndo ??= []).Add(undo);
    }

    /// <summary>
    /// Whether a DDL change <paramref name="batch"/> makes is logged for undo:
    /// inside a transaction, or outside one while a database or server DDL
    /// trigger exists that could roll it back
    /// (<see cref="Parser.StatementContext.AutocommitDdlUndo"/>) or the
    /// statement asked for it (<see cref="DdlUndoMark"/>).
    /// </summary>
    private static bool LogsDdlUndo(BatchContext batch) =>
        batch.Connection.CurrentTransaction is not null || batch.CurrentStatement.AutocommitDdlUndo is not null
        || (!batch.IsSkipping && (!batch.CurrentDatabase.DdlTriggers.IsEmptyLockFree() || batch.Connection.Simulation.ServerTriggers.All.Length != 0));

    internal static void RecordDdlUndo(ParserContext context, Action undo, int logLength = 1400) => RecordDdlUndo(context.Batch, undo, logLength);

    /// <summary>
    /// Where a statement made of several changes began, to undo those made so
    /// far when a later one fails, inside a transaction or not.
    /// </summary>
    private readonly struct DdlUndoMark(BatchContext batch)
    {
        private readonly UndoLog? log = batch.Connection.CurrentTransaction?.UndoLog;
        private readonly int position = batch.Connection.CurrentTransaction?.UndoLog.Position ?? (batch.CurrentStatement.AutocommitDdlUndo ??= []).Count;

        public void Undo()
        {
            if (this.log is { } transactionLog)
            {
                transactionLog.RollbackTo(this.position);
                return;
            }
            var changes = batch.CurrentStatement.AutocommitDdlUndo!;
            for (var i = changes.Count - 1; i >= this.position; i--)
                changes[i]();
            changes.RemoveRange(this.position, changes.Count - this.position);
        }
    }

    /// <summary>
    /// <see cref="RecordDdlUndo(BatchContext, Action, int)"/> for a catalog slot the statement stored or
    /// removed: the undo puts <paramref name="previous"/> back under
    /// <paramref name="name"/>, or empties the slot when there was none.
    /// </summary>
    internal static void RecordSlotUndo<T>(ParserContext context, ConcurrentDictionary<string, T> owner, string name, T? previous)
        where T : class =>
        RecordDdlUndo(context, () => Store(owner, name, previous));

    /// <summary>
    /// <see cref="RecordDdlUndo(BatchContext, Action, int)"/> for a statement about to change
    /// <paramref name="table"/> in place — the <c>ALTER TABLE</c> family, index
    /// DDL, a column or index rename — capturing it whole first. A table
    /// variable is left alone, since its changes never roll back. The change
    /// also keeps an older snapshot out of the table
    /// (<see cref="VersionStore.NoteDefinitionChange"/>).
    /// </summary>
    internal static void RecordTableDdlUndo(BatchContext batch, HeapTable table, bool redefines = true)
    {
        VersionStore.NoteDefinitionChange(batch, table, redefines);
        if (!LogsDdlUndo(batch) || table.IsTableVariable)
            return;
        var snapshot = new HeapTableSnapshot(table, table.OwningDatabase ?? batch.CurrentDatabase);
        RecordDdlUndo(batch, snapshot.Restore);
    }

    internal static void RecordTableDdlUndo(ParserContext context, HeapTable table, bool redefines = true) => RecordTableDdlUndo(context.Batch, table, redefines);

    /// <summary>
    /// Changes <paramref name="list"/>, one of the lists of principals'
    /// permissions and memberships several sessions change at once, as
    /// <paramref name="edit"/> says (<see cref="CopyOnWriteList{T}.Edit"/>),
    /// and logs how to take back that change alone (probed 2026-09-25), leaving
    /// what other sessions changed meanwhile beside it, which the statement's
    /// locks let be only what has no bearing on it (<see cref="SecurityLock"/>).
    /// </summary>
    internal static void EditLogged<T>(BatchContext batch, CopyOnWriteList<T> list, Action<List<T>> edit)
    {
        var edited = list.Edit(edit);
        RecordDdlUndo(batch, () => list.TakeBack(edited));
    }

    /// <summary>
    /// Stores <paramref name="entry"/> under <paramref name="key"/>, or removes
    /// what is there for null, logging how to put back what was.
    /// </summary>
    internal static void StoreLogged<TKey, T>(BatchContext batch, ConcurrentDictionary<TKey, T> entries, TKey key, T? entry)
        where TKey : notnull
        where T : class
    {
        _ = entries.TryGetValue(key, out var previous);
        Store(entries, key, entry);
        RecordDdlUndo(batch, () => Store(entries, key, previous));
    }

    private static void Store<TKey, T>(ConcurrentDictionary<TKey, T> entries, TKey key, T? entry)
        where TKey : notnull
        where T : class
    {
        if (entry is null)
            _ = entries.TryRemove(key, out _);
        else
            entries[key] = entry;
    }

    /// <summary>
    /// Logs the name, default schema, password and login of
    /// <paramref name="principal"/>, which a statement is about to change in
    /// place.
    /// </summary>
    internal static void RecordPrincipalUndo(BatchContext batch, Database database, DatabasePrincipal principal)
    {
        var (name, schemaName, passwordHash) = (principal.Name, principal.DefaultSchemaName, principal.PasswordHash);
        var (loginName, loginId, loginSid) = (principal.LoginName, principal.LoginPrincipalId, principal.LoginSid);
        RecordDdlUndo(batch, () =>
        {
            if (principal.Name != name)
            {
                _ = database.Principals.TryRemove(principal.Name, out _);
                principal.Name = name;
                database.Principals[name] = principal;
            }
            (principal.DefaultSchemaName, principal.PasswordHash) = (schemaName, passwordHash);
            (principal.LoginName, principal.LoginPrincipalId, principal.LoginSid) = (loginName, loginId, loginSid);
        });
    }
}
