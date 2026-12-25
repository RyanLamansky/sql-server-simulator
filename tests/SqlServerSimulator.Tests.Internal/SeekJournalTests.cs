using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>What a heap's seek journal keeps, and for whom.</summary>
[TestClass]
public sealed class SeekJournalTests
{
    private static long Write(Heap heap, int rows, int length)
    {
        var before = heap.JournaledGeneration();
        for (var i = 0; i < rows; i++)
            _ = heap.Insert(new byte[length]);
        return before;
    }

    [TestMethod]
    public void KeepsAFewHundredWrites_ByItself()
    {
        var heap = new Heap();
        IsNotNull(heap.SnapshotSeekJournalSince(Write(heap, 500, 100), out _));
        IsNull(heap.SnapshotSeekJournalSince(Write(heap, 5000, 100), out _));
    }

    [TestMethod]
    public void KeepsManyMore_ForARead_UntilItLetsGo()
    {
        var heap = new Heap();
        heap.KeepSeekJournal();
        var before = Write(heap, 50_000, 100);
        HasCount(50_000, heap.SnapshotSeekJournalSince(before, out _)!);
        heap.LetGoOfSeekJournal();
        _ = Write(heap, 1, 100);
        IsNull(heap.SnapshotSeekJournalSince(before, out _));
    }

    /// <summary>A read that has ended leaves nothing kept for it, though nobody writes the table again.</summary>
    [TestMethod]
    public void WindowEnded_TrimsAtOnce()
    {
        var heap = new Heap();
        heap.KeepSeekJournal();
        var asked = false;
        heap.KeepSeekJournalAWhile(ref asked);
        var before = Write(heap, 5000, 100);
        heap.LetGoOfSeekJournal();
        IsNotNull(heap.SnapshotSeekJournalSince(before, out _));
        heap.EndSeekJournalWindow();
        IsNull(heap.SnapshotSeekJournalSince(before, out _));
    }

    /// <summary>One read's end leaves alone what another that asked beside it goes on by.</summary>
    [TestMethod]
    public void WindowEnded_StaysForAnotherReadThatAsked()
    {
        var heap = new Heap();
        heap.KeepSeekJournal();
        var (first, second) = (false, false);
        heap.KeepSeekJournalAWhile(ref first);
        heap.KeepSeekJournalAWhile(ref second);
        var before = Write(heap, 5000, 100);
        heap.LetGoOfSeekJournal();
        heap.EndSeekJournalWindow();
        IsNotNull(heap.SnapshotSeekJournalSince(before, out _));
        heap.EndSeekJournalWindow();
        IsNull(heap.SnapshotSeekJournalSince(before, out _));
    }

    /// <summary>What a read has kept for it is bounded by the bytes of the rows written, not by how many.</summary>
    [TestMethod]
    public void KeepsNoMoreThanItsBytes_ForARead()
    {
        var heap = new Heap();
        heap.KeepSeekJournal();
        var before = Write(heap, 2000, 7000);
        IsNotNull(heap.SnapshotSeekJournalSince(before, out _));
        // Rewritten over and over, a small table stays as small as it is.
        var (page, slot) = heap.Insert(new byte[7000]);
        for (var i = 0; i < 4000; i++)
            heap.UpdateAt(page, slot, new byte[7000]);
        IsNull(heap.SnapshotSeekJournalSince(before, out _));
        heap.LetGoOfSeekJournal();
    }
}
