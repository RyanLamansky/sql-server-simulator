using System.Diagnostics;

namespace SqlServerSimulator.Storage;

#pragma warning disable CA5394 // Random only picks whose turn it is.
#pragma warning disable CA1001 // A semaphore nobody asks for a wait handle has nothing to dispose.

/// <summary>
/// A Debug build's way to run a few sessions one at a time, handing the turn
/// from one to another at the points where what they do can meet — a row read,
/// the heap's latch, a lock asked for or let go — as a seed says, so that a
/// race it finds is found again by the same seed. The engine marks those points
/// through the methods here, whose calls a Release build leaves out; on a
/// thread no schedule runs, each costs a Debug build one thread-static read.
/// </summary>
/// <remarks>
/// A turn is never handed over while the thread holds the heap's latch, or the
/// private lock of the cache that reads the heap: another session would block
/// on it out of the schedule's sight. So what a reader sees of a write half
/// done, which the latch's sequence tells it to read again, isn't covered.
/// A session waiting for a lock is passed over until some lock is let go.
/// </remarks>
internal sealed class RaceSchedule
{
    [ThreadStatic]
    private static Session? current;

    [ThreadStatic]
    private static int keeps;

    private readonly Random random;
    private readonly Session[] sessions;
    private readonly HashSet<int> changes = [];
    private readonly int switchOdds;
    private readonly SemaphoreSlim over = new(0, 1);
    private int steps;
    private ulong trace = 14695981039346656037;
    private bool stalled;

    private sealed class Session(RaceSchedule schedule, Action body)
    {
        public readonly RaceSchedule Schedule = schedule;
        public readonly Action Body = body;
        public readonly SemaphoreSlim Turn = new(0, 1);
        public int Priority;
        public bool Waiting;
        public bool Ended;
        public Exception? Error;
    }

    /// <summary>How a schedule went: the points it passed, a hash of who passed each, and whether it ended with every session left waiting for another.</summary>
    internal readonly struct Outcome(int steps, ulong trace, bool stalled, List<Exception> errors)
    {
        public readonly int Steps = steps;
        public readonly ulong Trace = trace;
        public readonly bool Stalled = stalled;

        /// <summary>What the bodies of a <see cref="Stalled"/> race threw, one of which may be why it did.</summary>
        public readonly List<Exception> Errors = errors;
    }

    private RaceSchedule(int seed, int length, Action[] bodies)
    {
        this.random = new Random(seed);
        this.sessions = Array.ConvertAll(bodies, body => new Session(this, body));
        // Most races want one session stopped at a point for as long as another
        // needs, which priorities changed at a step or two give; the rest want
        // the sessions close together.
        if (this.random.Next(2) == 0)
        {
            foreach (var session in this.sessions)
                session.Priority = this.random.Next();
            for (var left = this.random.Next(1, 4); left > 0; left--)
                _ = this.changes.Add(this.random.Next(1, length));
        }
        else
        {
            this.switchOdds = this.random.Next(4) switch { 0 => 2, 1 => 4, 2 => 12, _ => 40 };
        }
    }

    /// <summary>
    /// Runs <paramref name="bodies"/>, each a session on a thread of its own, one
    /// at a time in the order <paramref name="seed"/> gives, for a race expected
    /// to pass about <paramref name="length"/> points.
    /// </summary>
    /// <exception cref="AggregateException">What the bodies threw.</exception>
    internal static Outcome Run(int seed, int length, params Action[] bodies)
    {
        var schedule = new RaceSchedule(seed, Math.Max(length, 2), bodies);
        foreach (var session in schedule.sessions)
            new Thread(() => schedule.Attend(session)) { IsBackground = true }.Start();
        _ = schedule.Choose(null)!.Turn.Release();
        if (!schedule.over.Wait(TimeSpan.FromSeconds(30)))
            throw new InvalidOperationException($"Seed {seed} never ended: after {schedule.steps} steps {string.Join(", ", schedule.sessions.Select(static (session, i) => $"session {i} {(session.Ended ? "had ended" : session.Waiting ? "waited for a lock" : "had its turn or awaited it")}"))}.");
        var errors = schedule.sessions.Select(static session => session.Error).OfType<Exception>().ToList();
        return errors.Count == 0 || schedule.stalled ? new(schedule.steps, schedule.trace, schedule.stalled, errors) : throw new AggregateException(errors);
    }

    private void Attend(Session session)
    {
        session.Turn.Wait();
        current = session;
        try
        {
            session.Body();
        }
#pragma warning disable CA1031 // Whatever it is, the caller gets it.
        catch (Exception error)
#pragma warning restore CA1031
        {
            session.Error = error;
        }
        current = null;
        session.Ended = true;
        // What it held may be what the others wait for.
        this.EndWaits();
        if (this.Choose(null) is { } next)
            _ = next.Turn.Release();
        else
            _ = this.over.Release();
    }

    // Who goes on from here: `at` itself, or another; null when all have ended.
    private Session? Choose(Session? at)
    {
        this.steps++;
        var ready = new List<Session>(this.sessions.Length);
        foreach (var session in this.sessions)
        {
            if (!session.Ended && !session.Waiting)
                ready.Add(session);
        }
        if (ready.Count == 0)
        {
            if (Array.TrueForAll(this.sessions, static session => session.Ended))
                return null;
            // Each waits for another and no deadlock was seen: they are let go
            // on, one by one, to fail where they wait.
            this.stalled = true;
            this.EndWaits();
            return this.Choose(null);
        }
        Session chosen;
        if (this.switchOdds != 0)
        {
            chosen = at is { Ended: false, Waiting: false } && this.random.Next(this.switchOdds) != 0 ? at : ready[this.random.Next(ready.Count)];
        }
        else
        {
            if (at is not null && this.changes.Contains(this.steps))
                at.Priority = -this.steps;
            chosen = ready.MaxBy(static session => session.Priority)!;
        }
        this.trace = (this.trace ^ (ulong)Array.IndexOf(this.sessions, chosen)) * 1099511628211;
        return chosen;
    }

    private void EndWaits()
    {
        foreach (var session in this.sessions)
            session.Waiting = false;
    }

    private void HandOver(Session from)
    {
        var next = this.Choose(from)!;
        if (ReferenceEquals(next, from))
            return;
        _ = next.Turn.Release();
        from.Turn.Wait();
    }

    /// <summary>A point where another session may take its turn.</summary>
    [Conditional("DEBUG")]
    internal static void Point()
    {
        if (current is { } session && keeps == 0)
            session.Schedule.HandOver(session);
    }

    /// <summary><see cref="Point()"/>, unless the thread is reading <paramref name="heap"/> for a cache whose lock it holds.</summary>
    [Conditional("DEBUG")]
    internal static void Point(Heap heap)
    {
        if (current is { } session && keeps == 0 && !heap.IsLatched && !Parser.HeapSeekCache.IsHeld(heap) && !Parser.ClusteredScan.IsHeld(heap) && !(heap.Owner is { } table && table.RowVersionsGate.IsHeldByCurrentThread))
            session.Schedule.HandOver(session);
    }

    /// <summary>
    /// Has the thread keep its turn till <see cref="LetTurnGo"/>, holding what
    /// another would block on unseen: a heap's latch, or a private lock it reads
    /// a heap under.
    /// </summary>
    [Conditional("DEBUG")]
    internal static void KeepTurn() => keeps++;

    /// <summary>Ends one <see cref="KeepTurn"/>.</summary>
    [Conditional("DEBUG")]
    internal static void LetTurnGo() => keeps--;

    /// <summary>Notes that some lock was let go, which those waiting look at again.</summary>
    [Conditional("DEBUG")]
    internal static void LockReleased() => current?.Schedule.EndWaits();

    /// <summary>
    /// For a session of a schedule, waits on <paramref name="gate"/>, held once,
    /// till its turn comes after some lock was let go, and answers true; false
    /// on any other thread, which waits for itself.
    /// </summary>
    internal static bool Waits(object gate)
    {
        if (current is not { } session)
            return false;
        session.Waiting = true;
        Monitor.Exit(gate);
        session.Schedule.HandOver(session);
        Monitor.Enter(gate);
        return session.Schedule.stalled ? throw new InvalidOperationException("Every session waits for another, and none was chosen to end it.") : true;
    }
}
