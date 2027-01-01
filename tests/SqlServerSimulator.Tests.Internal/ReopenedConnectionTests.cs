using System.Collections;
using System.Reflection;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A connection closed and opened again begins a session with nothing of the
/// one before. Its session's state is in some hundred and fifty fields, so
/// this looks at them all: a field added without being reset
/// (<c>SimulatedDbConnection.BeginAnotherSession</c>) fails here unless it is
/// one of <see cref="Kept"/>.
/// </summary>
[TestClass]
public sealed class ReopenedConnectionTests
{
    private static readonly string[] Kept =
    [
        // The connection's own, whatever session it has.
        "disposed", "state", "sessionEnded", "connectionString", "allowsOverlappingReaders", "pendingUserId", "pendingPassword", "pendingInitialCatalog", "connectRetryCount",
        "ClientHostName", "ClientApplicationName", "ClientProcessId", "LoginTimeUtc", "FramesEveryStatement", "ScopesTransactionsToBatch", "RunsMars", "MarsPacketBytes", "ReplacedByReset",
        // Counts that only go up, read by how much.
        "commandsInFlight", "requestSequence", "attentionRequest", "WaitedTicks", "VolatileEvaluations", "SubqueryPlanExecutions", "IdentityGenerations", "RowSecurityMarks", "TransactionEventsRecorded",
        // Set by each command as it starts, or by a statement around what it runs, which leaves them as they were.
        "executionTimeout", "executionDeadline", "executionCancelledByUser", "TransactionIdAtExecutionStart", "LastBegunTransactionId", "AttentionEndedWrite", "CancelledUnderXactAbort", "XeModuleRows", "XeCallRows",
        "LockTimeoutBehindAttempt", "OpenTryFrames", "NestingLevel", "ExecutesqlLevels", "ExecutesqlCallerLevels", "InlinedBodyDepth", "NestedTriggersThisRequest", "AtomicBlockDepth", "InsertExecActive", "RunningLogonTriggers", "TriggerNestLevel", "TriggerTransactionEnded",
        "TriggerReplacedTransaction", "LogonUnitCommitted", "TriggerUnitDoomed", "TriggerBodyErrorRaised", "SuppressDdlTriggers", "RefreshesModule", "PinnedUtcNow", "ReplayDefaultSchema", "ReplaysUnbound",
        // Set by the KILL it goes with.
        "recoverable",
        // A linked server's, put to sleep to be replaced.
        "IdleForLinkedServer",
        // The one setting a pooled connection's reset leaves (probed 2026-12-27 against SQL Server 2025).
        "SessionIsolationLevel",
    ];

    [TestMethod]
    public void EveryField_IsAsANewConnections()
    {
        var simulation = new Simulation();
        using var used = simulation.CreateDbConnection();
        used.Open();
        var fields = typeof(SimulatedDbConnection).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.DeclaredOnly);
        var changed = new List<FieldInfo>();
        foreach (var field in fields)
        {
            if (field.IsInitOnly || Array.IndexOf(Kept, field.Name) >= 0 || Another(field.GetValue(used), field.FieldType) is not { } other)
                continue;
            field.SetValue(used, other);
            changed.Add(field);
        }
        IsGreaterThan(40, changed.Count);
        used.Close();
        used.Open();

        using var fresh = simulation.CreateDbConnection();
        fresh.Open();
        var left = fields.Where(field => Array.IndexOf(Kept, field.Name) < 0 && !Alike(field.GetValue(used), field.GetValue(fresh))).Select(static field => field.Name);
        AreEqual("", string.Join(", ", left));
    }

    // Another value than the one given, null for a type this can't make one of.
    private static object? Another(object? value, Type type) => (value, Nullable.GetUnderlyingType(type) ?? type) switch
    {
        (bool held, _) => !held,
        (int held, _) => held + 1,
        (long held, _) => held + 1,
        (ulong held, _) => held + 1,
        (byte held, _) => (byte)(held + 1),
        (Enum held, var of) => Enum.GetValues(of).Cast<object>().First(other => !other.Equals(held)),
        (_, var of) when of == typeof(string) => "another",
        (null, var of) when of == typeof(int) => 7,
        (null, var of) when of == typeof(Int128) => (Int128)7,
        (null, var of) when of == typeof(DateTime) => DateTime.UnixEpoch,
        (null, var of) when of == typeof(TimeSpan) => TimeSpan.FromSeconds(7),
        (null, var of) when of == typeof(byte[]) => new byte[] { 7 },
        _ => null,
    };

    private static bool Alike(object? used, object? fresh) => (used, fresh) switch
    {
        (null, null) => true,
        (null, _) or (_, null) => false,
        (string or ValueType, _) => used.Equals(fresh),
        (ICollection a, ICollection b) => a.Count == b.Count,
        _ => true,
    };
}
