using System.Diagnostics;

namespace SqlServerSimulator;

/// <summary>
/// One command execution's cancellation: the token its waits hold, its
/// <c>CommandTimeout</c> and when that runs out, and who cancelled it. Each
/// execution has its own, so that commands of one connection that overlap,
/// between one another's statements or on threads of their own, are cancelled
/// and time out apart.
/// </summary>
/// <remarks>
/// A finite <c>CommandTimeout</c> arms the same source the engine polls, so a
/// timeout aborts through exactly the path a <c>Cancel()</c> or a TDS attention
/// does. Whoever cancels otherwise sets <see cref="CancelledByUser"/>, so an
/// unflagged cancellation is the timer's.
/// </remarks>
internal sealed class ExecutionScope : CancellationTokenSource
{
    /// <summary>
    /// What a connection holds while its occupant's scope is parked with the
    /// occupant: never cancelled, and never disposed by the one replacing it.
    /// </summary>
    public static readonly ExecutionScope Parked = new(timeout: null);

    private readonly TimeSpan? timeout;

    /// <summary>
    /// When the <c>CommandTimeout</c> runs out, as a <see cref="Stopwatch"/>
    /// timestamp, 0 while none is armed or it is paused. The timer behind
    /// <c>CancelAfter</c> fires on the thread pool, which a loaded host can run
    /// late, so a wait reaching the deadline settles it here instead
    /// (<see cref="RemainingBeforeDeadline"/>, <see cref="CancelIfPastDeadline"/>).
    /// </summary>
    private long deadline;

    /// <summary>Whether a caller's cancel or a client's attention (Msg 0) ended the execution, rather than its <c>CommandTimeout</c> (Msg -2).</summary>
    public volatile bool CancelledByUser;

    /// <summary>Set once the scope's command is over and another has taken its place: its token can't be waited on any more.</summary>
    public volatile bool Disposed;

    public ExecutionScope(TimeSpan? timeout)
    {
        this.timeout = timeout;
        if (timeout is not { } span)
            return;
        this.CancelAfter(span);
        this.deadline = DeadlineAfter(span);
    }

    protected override void Dispose(bool disposing)
    {
        this.Disposed = true;
        base.Dispose(disposing);
    }

    private static long DeadlineAfter(TimeSpan timeout) =>
        Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);

    /// <summary>
    /// Cancels the execution, from any thread. One that has finished, its scope
    /// disposed, has nothing left to cancel.
    /// </summary>
    public void CancelByUser()
    {
        if (ReferenceEquals(this, Parked))
            return;
        this.CancelledByUser = true;
        this.TryCancel();
    }

    private void TryCancel()
    {
        try
        {
            this.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    /// <summary>How long the <c>CommandTimeout</c> has left, null while none runs.</summary>
    public TimeSpan? RemainingBeforeDeadline()
    {
        var deadline = Volatile.Read(ref this.deadline);
        if (deadline == 0)
            return null;
        var left = deadline - Stopwatch.GetTimestamp();
        return left <= 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)left / Stopwatch.Frequency);
    }

    /// <summary>Cancels the execution as its timer would once the <c>CommandTimeout</c> has run out.</summary>
    public void CancelIfPastDeadline()
    {
        if (Volatile.Read(ref this.deadline) is var deadline and not 0 && Stopwatch.GetTimestamp() >= deadline)
            this.TryCancel();
    }

    /// <summary>
    /// Stops the <c>CommandTimeout</c> while a statement waits on its client to
    /// read the rows it sent (see <see cref="ResultStream"/>): SqlClient counts
    /// only the time a call spends waiting on the server, never the client's own
    /// time between reads.
    /// </summary>
    public void PauseTimeout()
    {
        if (this.timeout is null)
            return;
        Volatile.Write(ref this.deadline, 0);
        this.Rearm(Timeout.InfiniteTimeSpan);
    }

    /// <summary>
    /// Arms the <c>CommandTimeout</c> <see cref="PauseTimeout"/> stopped again,
    /// in full, as the client asks for more rows: each SqlClient call has the
    /// whole timeout to itself.
    /// </summary>
    public void ResumeTimeout()
    {
        if (this.timeout is not { } timeout || this.IsCancellationRequested)
            return;
        Volatile.Write(ref this.deadline, DeadlineAfter(timeout));
        this.Rearm(timeout);
    }

    private void Rearm(TimeSpan delay)
    {
        try
        {
            this.CancelAfter(delay);
        }
        catch (ObjectDisposedException)
        {
        }
    }
}
