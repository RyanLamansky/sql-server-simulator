namespace SqlServerSimulator;

/// <summary>
/// <see cref="SimulatedDbConnection.PendingMessages"/>: the informational
/// messages a session's statements have raised and no statement has yet
/// placed among its outcomes. Queuing a numbered message is where real raises
/// it, so it fires <c>error_reported</c> there — once, though a wrapper that
/// drains a body's messages hands them back to be queued again.
/// </summary>
internal sealed class PendingMessageQueue(SimulatedDbConnection connection) : Queue<SimulatedError>
{
    /// <summary>
    /// Set while the batch compile walk parses a statement as the run would
    /// (<c>BatchContext.ParsesForRun</c>): a message that parse would send
    /// belongs to the run, so the attempt is declined rather than the message
    /// sent ahead of it.
    /// </summary>
    public bool RefusesMessages;

    public new void Enqueue(SimulatedError message)
    {
        if (this.RefusesMessages)
            throw new Parser.RunParseDeclinedException();
        if (!message.ExtendedEventReported)
        {
            message.ExtendedEventReported = true;
            ExtendedEvents.XeEvents.ErrorReported(connection, message, intercepted: false);
        }
        base.Enqueue(message);
    }

    /// <summary>
    /// Empties the queue ahead of running a body whose outcomes are discarded,
    /// a function's or one read to bind it, so that what the calling statement
    /// queued isn't discarded with them; null when it held nothing.
    /// <see cref="PutBack"/> returns the messages as the body ends.
    /// </summary>
    public SimulatedError[]? SetAside()
    {
        if (this.Count == 0)
            return null;
        SimulatedError[] ahead = [.. this];
        this.Clear();
        return ahead;
    }

    /// <summary>Queues what <see cref="SetAside"/> took again, ahead of anything queued since.</summary>
    public void PutBack(SimulatedError[]? ahead)
    {
        if (ahead is null)
            return;
        SimulatedError[] since = [.. this];
        this.Clear();
        foreach (var message in ahead)
            this.Enqueue(message);
        foreach (var message in since)
            this.Enqueue(message);
    }
}
