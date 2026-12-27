using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Internal-only: a write's second look at the key ranges other sessions lock
/// (<see cref="KeyGapTest"/>) answers for a lock taken between its test and
/// its write, a gap a few instructions wide that no public call can stop in.
/// </summary>
[TestClass]
public sealed class KeyGapTestTests
{
    private readonly Simulation simulation = new();

    private SimulatedDbConnection Open(string sql)
    {
        var connection = this.simulation.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
        return connection;
    }

    // A session about to write t, whose keys are 10, 20 and 30.
    private (SimulatedDbConnection Writer, HeapTable Table, KeyLockGroup Group) Writer()
    {
        var writer = this.Open("create table t (k int primary key, v int index v); insert t values (10, 1), (20, 2), (30, 3)");
        var table = writer.CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"];
        return (writer, table, KeyLockGroup.RowGroupOf(table)!);
    }

    private SimulatedDbConnection FencingReader(string where) =>
        this.Open($"set transaction isolation level serializable; begin tran; declare @n int; select @n = count(*) from t where {where}");

    private bool StillOpen(KeyGapTest? test, HeapTable table, SimulatedDbConnection writer)
    {
        using var latch = table.Heap.EnterLatch();
        return KeyGapTest.StillOpen(test, table, this.simulation.LockManager, writer.LockOwner);
    }

    private static KeyGapTest Tested(HeapTable table, KeyLockGroup group, int? next)
    {
        static SqlValueKey Key(int value) => new([SqlValue.FromInt32(value)]);
        var test = new KeyGapTest(table);
        test.Note(group);
        test.NoteLanding(group, Key((next ?? 40) - 1), next is { } above ? Key(above) : null);
        return test;
    }

    [TestMethod]
    public void NoLocksThenOrSince_Open()
    {
        var (writer, table, _) = this.Writer();
        IsTrue(this.StillOpen(null, table, writer));
    }

    [TestMethod]
    public void ReaderLockedAKeySinceNoneWasHeld_Refused()
    {
        var (writer, table, _) = this.Writer();
        using var reader = this.FencingReader("k between 15 and 25");
        IsFalse(this.StillOpen(null, table, writer));
    }

    [TestMethod]
    public void ReaderLockedTheGapSinceItWasTested_Refused()
    {
        var (writer, table, group) = this.Writer();
        var below20 = Tested(table, group, 20);
        var below10 = Tested(table, group, 10);
        var pastTheLast = Tested(table, group, null);
        using var reader = this.FencingReader("k between 15 and 25");
        IsFalse(this.StillOpen(below20, table, writer));
        IsTrue(this.StillOpen(below10, table, writer));
        IsTrue(this.StillOpen(pastTheLast, table, writer));
    }

    [TestMethod]
    public void WritersOwnRangeLock_Open()
    {
        var (_, table, group) = this.Writer();
        using var reader = this.FencingReader("k between 15 and 25");
        IsTrue(this.StillOpen(Tested(table, group, 20), table, reader));
    }

    [TestMethod]
    public void ReaderLockedAnotherIndexSince_Refused()
    {
        var (writer, table, group) = this.Writer();
        using var fenced = this.FencingReader("k = 25");
        var test = Tested(table, group, 10);
        IsTrue(this.StillOpen(test, table, writer));
        using var reader = this.FencingReader("v > 2");
        IsFalse(this.StillOpen(test, table, writer));
    }

    [TestMethod]
    [DataRow("insert t values (40, 4)", true)]
    [DataRow("update t set v = 9 where k = 30", true)]
    [DataRow("insert t values (19, 4)", false)]
    [DataRow("delete t where k = 20", false)]
    [DataRow("update t set k = 15 where k = 20", false)]
    [DataRow("insert t values (12, 4)", true)]
    public void TableWrittenSince_RefusedOnlyWhereTheKeyLands(string write, bool open)
    {
        // A key lock none of the writes meets, so that there is one to test.
        var (writer, table, group) = this.Writer();
        using var fenced = this.FencingReader("k = 10");
        var test = Tested(table, group, 20);
        using var other = this.Open($"set lock_timeout 0; {write}");
        AreEqual(open, this.StillOpen(test, table, writer));
    }

    /// <summary>
    /// A range locked before the test, above a key nobody locks, covers the gap
    /// below that key once it is deleted, without a lock granted since.
    /// </summary>
    [TestMethod]
    public void RangeHeldSinceBeforeComesToCoverTheGap_Refused()
    {
        var (writer, table, group) = this.Writer();
        using var fenced = this.FencingReader("k between 21 and 29");
        var test = Tested(table, group, 20);
        IsTrue(this.StillOpen(test, table, writer));
        using var delete = this.Open("delete t where k = 20");
        IsFalse(this.StillOpen(test, table, writer));
    }

    [TestMethod]
    public void ReaderLockedTheNewKeyItselfSince_Refused()
    {
        var (writer, table, group) = this.Writer();
        using var delete = this.Open("delete t where k = 20");
        var test = Tested(table, group, 30);
        using var reader = this.Open("begin tran");
        this.simulation.LockManager.Acquire(group.GetOrCreate(new SqlValueKey([SqlValue.FromInt32(29)])), LockMode.Shared, reader.LockOwner, 0);
        IsFalse(this.StillOpen(test, table, writer));
    }

    [TestMethod]
    public void ReaderLockedAKeyTheRowLeavesSince_Refused()
    {
        var (writer, table, _) = this.Writer();
        using var fenced = this.FencingReader("k = 25");
        var index = KeyLockGroup.For(table, table.Indexes.Items[0])!;
        var test = new KeyGapTest(table);
        foreach (var (_, group) in table.KeyLockGroups)
            test.Note(group);
        test.NoteLeaving(index, new SqlValueKey([SqlValue.FromInt32(3), SqlValue.FromInt32(30)]));
        IsTrue(this.StillOpen(test, table, writer));
        using var reader = this.FencingReader("v = 2");
        IsFalse(this.StillOpen(test, table, writer));
    }

    [TestMethod]
    public void RefusedWrites_LeaveTheRowsAsTheyWere()
    {
        var (_, table, _) = this.Writer();
        var heap = table.Heap;
        var generation = heap.MutationGeneration;
        var image = heap.ReadSlotBytes(0, 0)!;
        AreEqual(Heap.Refused, heap.Insert(image, undoLog: null, 0, static _ => false, static (_, _) => Fail("Placed though refused.")));
        AreEqual(Heap.RowWrite.Refused, heap.TryUpdateAt(0, 0, image, undoLog: null, reclaimSuperseded: false, 0, static _ => false, guard: null, storedValues: null));
        IsFalse(heap.TryDeleteAt(0, 0, undoLog: null, reclaimSuperseded: false, 0, static _ => false));
        AreEqual(generation, heap.MutationGeneration);
        AreEqual(3, heap.RowCount);
    }
}
