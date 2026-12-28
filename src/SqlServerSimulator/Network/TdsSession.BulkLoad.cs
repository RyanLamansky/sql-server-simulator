namespace SqlServerSimulator.Network;

internal sealed partial class TdsSession
{
    /// <summary>
    /// True when a SQL batch is SqlClient's <c>INSERT BULK …</c> statement,
    /// which opens bulk-load mode rather than executing as ordinary SQL.
    /// </summary>
    private static bool IsBulkInsertBatch(string text)
    {
        var span = text.AsSpan().TrimStart();
        if (!span.StartsWith("insert", StringComparison.OrdinalIgnoreCase))
            return false;
        var rest = span["insert".Length..];
        if (rest.Length == 0 || !Parser.Tokenizer.IsBlank(rest[0]))
            return false;
        rest = rest.TrimStart();
        return rest.StartsWith("bulk", StringComparison.OrdinalIgnoreCase)
            && (rest.Length == 4 || !char.IsLetterOrDigit(rest[4]));
    }

    /// <summary>
    /// Runs the load <paramref name="bulk"/> announced over the rows of a
    /// <c>BulkLoadBCP</c> packet (type 7), its statement run again with them as
    /// any other is, or, any other request having come in their place, with
    /// Msg 4022, the request itself going unread, or, for a transaction-manager
    /// request, the session's end with Msg 4014 (probed 2026-12-26 against SQL
    /// Server 2025). A packet no load awaits is a protocol error that ends the
    /// session.
    /// </summary>
    private async ValueTask ExecuteBulkLoadAsync(TdsMessage message, BulkLoadWait bulk, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        if (bulk.Announced is not { } text)
        {
            // Real answers a bulk-load packet nothing awaits with a bare DONE
            // carrying the error bit, then drops the connection (probed
            // 2026-10-07 against SQL Server 2025).
            writer.WriteDone(Tds.DoneError, 0);
            await this.connection!.CloseAsync().ConfigureAwait(true);
            return;
        }
        bulk.Announced = null;
        if (message.PacketType == Tds.PacketTransactionManager)
        {
            var fatal = SimulatedSqlException.NetworkInputFatal();
            fatal.ResolveDiagnostics(1, 0, "");
            WriteErrors(writer, fatal);
            this.connection!.CurrentTransaction?.EndRollback();
            this.WriteTransactionEnvChanges(writer);
            WriteErrors(writer, SimulatedSqlException.SessionKilled());
            writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError | Tds.DoneServerError, 0, StatementDoneKind.Batch);
            await this.connection.CloseAsync().ConfigureAwait(true);
            return;
        }
        await this.ExecuteBatchTextAsync(text, writer, cancellationToken, new BulkLoadRequest(plan => message.PacketType == Tds.PacketBulkLoad
            ? TdsBulkLoadReader.ReadRows(message.Payload, plan, this.connection!, this.columnEncryption)
            : throw SimulatedSqlException.BulkTextDataNotSent())).ConfigureAwait(true);
    }

    /// <summary>
    /// Gives the batch a <c>WRITETEXT BULK</c> or <c>UPDATETEXT BULK</c>
    /// suspended the message that followed it, for the session to run it on
    /// with, unless that message ends it, as real does (probed
    /// 2026-10-07 against SQL Server 2025 with a raw TDS client): a bulk-load
    /// packet's 4-byte length and bytes are the statement's data — cut short,
    /// Msg 4002 — and any other request is not, which is Msg 4022, the
    /// request itself going unread and the batch's remaining output answering
    /// it. An attention ends the batch where it waits, with Msg 3621 and a
    /// DONE carrying both the attention and the error bit; a
    /// transaction-manager request ends the session, with Msg 4014, the
    /// transaction's rollback, Msg 3621 and Msg 596 — inside a <c>TRY</c>,
    /// Msg 3621 ahead of the rollback and the statement's DONE closing it.
    /// </summary>
    /// <returns>Whether the session goes on.</returns>
    private async ValueTask<bool> TakeBulkTextDataAsync(SimulatedBulkTextRequest parked, TdsMessage message, TdsTokenWriter writer, CancellationToken cancellationToken)
    {
        var connection = this.connection!;
        var terminated = SimulatedSqlException.AttentionStatementTerminatedMessage(connection);
        switch (message.PacketType)
        {
            case Tds.PacketAttention:
                connection.AbandonParkedBulkText();
                writer.WriteErrorOrInfo(Tds.TokenInfo, terminated.Number, terminated.State, terminated.Class, terminated.Message, ServerName, terminated.Procedure, terminated.LineNumber);
                writer.WriteDoneToken(Tds.TokenDone, Tds.DoneAttention | Tds.DoneError, 0, StatementDoneKind.Batch);
                await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                return true;
            case Tds.PacketBulkLoad:
                var payload = message.Payload;
                if (payload.Length >= sizeof(uint)
                    && System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(payload) is var length
                    && length <= (uint)(payload.Length - sizeof(uint)))
                {
                    parked.Data = payload.AsSpan(sizeof(uint), (int)length).ToArray();
                }
                else
                {
                    parked.StreamEndedEarly = true;
                }
                break;
            case Tds.PacketTransactionManager:
                // Inside a TRY the statement closes with its own DONE once the
                // session is doomed, ahead of the rollback; with nothing to roll
                // back that DONE closes the response (probed 2026-10-07 against
                // SQL Server 2025).
                connection.AbandonParkedBulkText();
                var fatal = SimulatedSqlException.NetworkInputFatal();
                fatal.ResolveDiagnostics(1, 0, "");
                WriteErrors(writer, fatal);
                var rolledBack = connection.CurrentTransaction is not null;
                connection.CurrentTransaction?.EndRollback();
                if (parked.InTry)
                {
                    writer.WriteErrorOrInfo(Tds.TokenInfo, terminated.Number, terminated.State, terminated.Class, terminated.Message, ServerName, terminated.Procedure, terminated.LineNumber);
                    if (rolledBack)
                    {
                        writer.WriteDoneToken(Tds.TokenDone, Tds.DoneMore | Tds.DoneError, 0, parked.StatementKind);
                        this.WriteTransactionEnvChanges(writer);
                    }
                    WriteErrors(writer, SimulatedSqlException.SessionKilled());
                    writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError | Tds.DoneServerError, 0, rolledBack ? StatementDoneKind.Batch : parked.StatementKind);
                }
                else
                {
                    this.WriteTransactionEnvChanges(writer);
                    writer.WriteErrorOrInfo(Tds.TokenInfo, terminated.Number, terminated.State, terminated.Class, terminated.Message, ServerName, terminated.Procedure, terminated.LineNumber);
                    WriteErrors(writer, SimulatedSqlException.SessionKilled());
                    writer.WriteDoneToken(Tds.TokenDone, Tds.DoneError | Tds.DoneServerError, 0, StatementDoneKind.Batch);
                }
                await writer.FlushAsync(final: true, cancellationToken).ConfigureAwait(true);
                await connection.CloseAsync().ConfigureAwait(true);
                return false;
            default:
                break;
        }

        this.resumedScopes = parked.OpenScopes;
        return true;
    }
}

/// <summary>The bulk load a client has announced and not yet sent the rows of: the text of its <c>INSERT BULK</c>.</summary>
internal sealed class BulkLoadWait
{
    public string? Announced;
}
