using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <see cref="KeyIndex"/> against a sorted list of the same entries: whatever is
/// added and taken out, and wherever a search lands, both hold the same.
/// </summary>
[TestClass]
public sealed class KeyIndexTests
{
    private static readonly NVarcharSqlType Text = SqlType.NVarchar;

    // The kinds of key, each drawn from few enough values that entries share
    // keys and probes hit them.
    private static SqlValueKey Draw(string kind, Random random) => kind switch
    {
        "int" => new([SqlValue.FromInt32(random.Next(-300, 300))]),
        "bigint" => new([SqlValue.FromInt64(random.Next(8) == 0 ? long.MinValue : random.NextInt64(-5000, 5000))]),
        "float" => new([SqlValue.FromDouble(random.Next(-40, 40) / 8.0)]),
        // Held in a long, or past what one holds.
        "decimal" => new([SqlValue.FromDecimal(DecimalSqlType.Get(38, 2), random.Next(-200, 200) / 100m * (random.Next(3) == 0 ? 1_000_000_000_000_000_000_000m : 1))]),
        "guid" => new([SqlValue.FromGuid(new Guid(random.Next(3), (short)random.Next(3), 0, 0, (byte)random.Next(3), (byte)(random.Next(2) * 255), 0, 0, 0, 0, (byte)random.Next(3)))]),
        "text" => new([Word(random)]),
        "text, int" => new([Word(random), random.Next(6) == 0 ? SqlValue.Null(SqlType.Int32) : SqlValue.FromInt32(random.Next(4))]),
        "int, int" => new([SqlValue.FromInt32(random.Next(12)), random.Next(6) == 0 ? SqlValue.Null(SqlType.Int32) : SqlValue.FromInt32(random.Next(40))]),
        // As an index of its own holds them, a NULL leading its key among them.
        "int desc, int" or "int, int desc" => new([.. Enumerable.Range(0, 2).Select(_ => random.Next(6) == 0 ? SqlValue.Null(SqlType.Int32) : SqlValue.FromInt32(random.Next(20)))]),
        "text desc" => new([random.Next(6) == 0 ? SqlValue.Null(Text) : Word(random)]),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    // Words that begin alike, tie but for their case or accents, end in spaces,
    // and hold characters that weigh last, twice over or past the table.
    private static SqlValue Word(Random random)
    {
        const string Letters = "abAzé 1-æ\u0301中";
        var length = random.Next(7);
        return SqlValue.FromNVarchar(Text, (random.Next(3) == 0 ? "cust" : "") + string.Create(length, random, static (span, random) =>
        {
            foreach (ref var ch in span)
                ch = Letters[random.Next(random.Next(4) == 0 ? Letters.Length : 6)];
        }));
    }

    private static bool[]? DirectionsOf(string kind) => kind switch
    {
        "int desc, int" => [true, false],
        "int, int desc" => [false, true],
        "text desc" => [true],
        _ => null,
    };

    [TestMethod]
    [DataRow("int")]
    [DataRow("bigint")]
    [DataRow("float")]
    [DataRow("decimal")]
    [DataRow("guid")]
    [DataRow("text")]
    [DataRow("text, int")]
    [DataRow("int, int")]
    [DataRow("int desc, int")]
    [DataRow("int, int desc")]
    [DataRow("text desc")]
    public void WhateverIsAddedAndRemoved_HoldsWhatASortedListDoes(string kind)
    {
        var random = new Random(20261226);
        var collation = kind.StartsWith("text", StringComparison.Ordinal) ? Text.Collation : null;
        var directions = DirectionsOf(kind);
        int Compare((SqlValueKey Key, (int Page, int Slot) Address) x, (SqlValueKey Key, (int Page, int Slot) Address) y) =>
            HeapSeekCache.CompareKeys(x.Key, y.Key, directions) is var compared && compared != 0 ? compared : x.Address.CompareTo(y.Address);
        for (var round = 0; round < 12; round++)
        {
            // Begun empty, or with as many as take three levels, in order or not.
            var model = Enumerable.Range(0, round % 3 * 2500).Select(i => (Key: Draw(kind, random), Address: (i / 50, i % 50))).ToList();
            if (round % 2 == 0)
                model.Sort(Compare);
            var index = new KeyIndex(collation, directions);
            foreach (var (key, address) in model)
                index.Add(key, address);
            model.Sort(Compare);
            AssertHolds(model, index);

            // A run that mostly adds, one that mostly takes away till little is left, and one that adds again.
            foreach (var adds in new[] { 70, 5, 60 })
            {
                for (var step = 0; step < 3000; step++)
                {
                    if (model.Count == 0 || random.Next(100) < adds)
                    {
                        var entry = (Key: Draw(kind, random), Address: (random.Next(100), random.Next(50)));
                        index.Add(entry.Key, entry.Address);
                        var at = model.BinarySearch(entry, Comparer<(SqlValueKey, (int, int))>.Create(Compare));
                        if (at < 0)
                            model.Insert(~at, entry);
                    }
                    else
                    {
                        var at = random.Next(model.Count);
                        // Now and then many side by side, so that whole nodes go.
                        for (var many = random.Next(20) == 0 ? 200 : 1; many > 0 && at < model.Count; many--)
                        {
                            index.Remove(model[at].Key, model[at].Address);
                            model.RemoveAt(at);
                        }
                        // One that isn't there changes nothing.
                        index.Remove(Draw(kind, random), (-1, 0));
                    }
                    if (step % 10 == 0)
                        AssertFinds(model, index, kind, random);
                }
                AssertHolds(model, index);
            }
        }
    }

    private static void AssertHolds(List<(SqlValueKey Key, (int Page, int Slot) Address)> model, KeyIndex index)
    {
        AreEqual(model.Count, index.Count);
        AreEqual(model.Count, index.Start.CountTo(index.End));
        List<(int Page, int Slot)> addresses = [];
        List<SqlValueKey> keys = [];
        IsTrue(index.Start.CopyTo(index.End, addresses, keys));
        CollectionAssert.AreEqual(model.ConvertAll(static entry => entry.Address), addresses);
        for (var i = 0; i < keys.Count; i++)
            AreEqual(0, HeapSeekCache.CompareKeys(model[i].Key, keys[i]));
    }

    private static void AssertFinds(List<(SqlValueKey Key, (int Page, int Slot) Address)> model, KeyIndex index, string kind, Random random)
    {
        SqlValueKey Probe() => Draw(kind, random) is var drawn && random.Next(2) == 0 ? drawn.Prefix(1) : drawn;
        var probe = Probe();
        // An address stands among those of one whole key.
        var directions = DirectionsOf(kind);
        (int Page, int Slot)? address = random.Next(3) == 0 && probe.ComponentCount == Draw(kind, random).ComponentCount ? (random.Next(100), random.Next(50)) : null;
        int Rank(SqlValueKey key, (int Page, int Slot)? at, bool past) => model.Count(entry =>
            HeapSeekCache.CompareKeys(entry.Key, key, directions) is var compared && (compared < 0 || (compared == 0
                && (at is not { } named ? past : entry.Address.CompareTo(named) is var order && (order < 0 || (order == 0 && past))))));

        foreach (var past in new[] { false, true })
        {
            var rank = Rank(probe, address, past);
            var place = index.Find(probe, past, address);
            AreEqual(rank, index.Start.CountTo(place));
            AreEqual(rank == model.Count, place.IsEnd);
            AreEqual(rank != 0, index.Start.IsBefore(place, directions));
            if (!place.IsEnd)
            {
                AreEqual(model[rank].Address, place.Address);
                AreEqual(rank + 1, index.Start.CountTo(place.Next));
            }
            if (place.Previous is { } previous)
                AreEqual(model[rank - 1].Address, previous.Address);
            else
                AreEqual(0, rank);
        }

        // Some of the entries between two places, from either end.
        var other = Probe();
        var (from, to) = (Rank(probe, null, past: false), Rank(other, null, past: true));
        var (start, end) = (index.Find(probe, past: false), index.Find(other, past: true));
        AreEqual(from < to, start.IsBefore(end, directions));
        if (from > to)
            return;
        var limit = random.Next(1, 150);
        List<(int Page, int Slot)> addresses = [];
        List<SqlValueKey> keys = [];
        AreEqual(to - from <= limit, start.CopyTo(end, addresses, keys, limit));
        CollectionAssert.AreEqual(model[from..to].Take(limit).Select(static entry => entry.Address).ToList(), addresses);
        HasCount(addresses.Count, keys);
        addresses.Clear();
        AreEqual(to - from <= limit, end.CopyBackTo(start, addresses, keys, limit));
        CollectionAssert.AreEqual(Enumerable.Reverse(model[from..to]).Take(limit).Select(static entry => entry.Address).ToList(), addresses);
        AreEqual(to - from, start.CountTo(end));
        IsGreaterThan(Math.Min(limit, to - from - 1), start.CountTo(end, limit));
    }
}
