using System.Globalization;
using SqlServerSimulator.Parser;
using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The rows open transactions have taken away, found by an index of their keys
/// (<see cref="SupersededKeys"/>), against a walk of them all.
/// </summary>
[TestClass]
public sealed class SupersededKeysTests
{
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    public void AnIndex_FindsWhatAWalkDoes(int seed)
    {
        var random = new Random(seed);
        var simulation = new Simulation();
        using var reader = simulation.CreateDbConnection();
        reader.Open();
        var writers = Enumerable.Range(0, 3).Select(_ => simulation.CreateDbConnection()).ToArray();
        Run(reader, "create table t (id int not null primary key, v int null, s varchar(20) not null, index ix (v), index iu (s, v)); alter table t set (lock_escalation = disable); insert t select value, value % 50, concat('Text', value % 40) from generate_series(1, 6000)");
        var table = reader.CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"];
        table.SupersededKeys.BuildsAtOnce = true;
        for (var i = 0; i < writers.Length; i++)
        {
            writers[i].Open();
            Run(writers[i], "begin tran");
        }
        var indexed = 0;
        for (var step = 0; step < 120; step++)
        {
            // Each writer has the ids of one remainder to itself, and passes over the others', so that none waits.
            var who = random.Next(writers.Length);
            var from = random.Next(6000);
            var where = $"id % 3 = {who} and id between {from} and {from + random.Next(1, random.Next(8) == 0 ? 3000 : 60)}";
            Run(writers[who], random.Next(9) switch
            {
                0 or 1 => $"delete t with (readpast) where {where}",
                2 => $"update t with (readpast) set v = {random.Next(50)} where {where}",
                3 => $"update t with (readpast) set v = null where {where}",
                4 => $"update t with (readpast) set s = 'TEXT{random.Next(40)}' where {where}",
                5 => $"update t with (readpast) set id = id + 9000 where {where}",
                6 => "save tran p",
                7 => "if exists (select * from sys.dm_tran_active_transactions) begin try rollback tran p end try begin catch end catch; if @@trancount = 0 begin tran",
                _ => random.Next(3) switch { 0 => "commit; begin tran", 1 => "rollback; begin tran", _ => "save tran p" },
            });
            foreach (var asked in new[] { reader, writers[random.Next(writers.Length)] })
                indexed += Compare(table, asked.LockOwner, random);
        }
        IsGreaterThan(0, indexed);
        foreach (var writer in writers)
            Run(writer, "rollback");
        IsEmpty(table.SupersededRows(reader.LockOwner).ToArray());
        IsEmpty(table.SupersededKeyImages);
    }

    /// <summary>
    /// A bound transaction whose first session leaves goes on under another
    /// owner, whom an index built before then finds its rows by.
    /// </summary>
    [TestMethod]
    public void AnIndex_FollowsABoundTransactionsOwner()
    {
        var simulation = new Simulation();
        using var reader = simulation.CreateDbConnection();
        reader.Open();
        Run(reader, "create table t (id int not null primary key); insert t select value from generate_series(1, 20)");
        var table = reader.CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"];
        table.SupersededKeys.BuildsAtOnce = true;
        var first = simulation.CreateDbConnection();
        first.Open();
        Run(first, "begin tran; delete t where id <= 5");
        using var token = first.CreateCommand();
        token.CommandText = "declare @token varchar(255); exec sp_getbindtoken @token output; select @token";
        using var member = simulation.CreateDbConnection();
        member.Open();
        Run(member, $"exec sp_bindsession '{token.ExecuteScalar()}'");
        var id = table.StoredColumns[0].Type;
        var sought = new SoughtKeys([0], [id], new SqlValueKey([SqlValue.FromInt32(3)]));
        HasCount(1, table.SupersededRows(reader.LockOwner, sought));
        first.Close();
        HasCount(1, table.SupersededRows(reader.LockOwner, sought));
        Run(reader, "set lock_timeout 0");
        AreEqual(1222, Throws<SimulatedSqlException>(() => Run(reader, "insert t values (3)")).Number);
        Run(member, "rollback");
        IsEmpty(table.SupersededRows(reader.LockOwner, sought));
        AreEqual(2627, Throws<SimulatedSqlException>(() => Run(reader, "insert t values (3)")).Number);
    }

    // How many rows were found for the keys tried.
    private static int Compare(HeapTable table, SessionToken session, Random random)
    {
        var (id, v, s) = (table.StoredColumns[0].Type, table.StoredColumns[1].Type, table.StoredColumns[2].Type);
        SqlValue Int() => SqlValue.FromInt32(random.Next(50));
        SqlValue Text() => SqlValue.FromVarchar(string.Create(CultureInfo.InvariantCulture, $"tExt{random.Next(40)}")).CoerceTo(s);
        SqlValueKey Id() => new([SqlValue.FromInt32(random.Next(9000))]);
        var (low, high) = (random.Next(9000), random.Next(9000));
        SoughtKeys[] tried =
        [
            new([0], [id], Id()), new([0], [id], Id(), Id(), Id()), new([1], [v], new SqlValueKey([Int()])), new([2], [s], new SqlValueKey([Text()])), new([2, 1], [s, v], new SqlValueKey([Text(), Int()])),
            new([0], [id], new SqlValueKey([SqlValue.FromInt32(low)]), true, new SqlValueKey([SqlValue.FromInt32(high)]), false), new([0], [id], Id(), false, null, false), new([1], [v], null, false, new SqlValueKey([Int()]), true),
        ];
        var found = 0;
        foreach (var sought in tried)
        {
            foreach (var own in new[] { false, true })
            {
                var walked = table.SupersededRows(session, own: own).Where(row => Has(table, row.Row, sought)).Select(static row => row.Address).Order().ToArray();
                var looked = table.SupersededRows(session, sought, own).Where(row => Has(table, row.Row, sought)).Select(static row => row.Address).Order().ToArray();
                CollectionAssert.AreEqual(walked, looked);
                found += walked.Length;
            }
        }
        return found;
    }

    private static bool Has(HeapTable table, SupersededRow row, SoughtKeys sought)
    {
        foreach (var image in row)
        {
            if (!HeapSeekCache.TryComputeKey(image, sought.Ordinals, sought.Commons, table.StoredColumns, table.Heap, out var key))
                continue;
            if (sought.Each is { } keys
                ? Array.Exists(keys, key.Equals)
                : (sought.Lower is not { } lower || (HeapSeekCache.CompareKeys(key, lower) is var above && (above > 0 || (above == 0 && sought.LowerInclusive))))
                    && (sought.Upper is not { } upper || (HeapSeekCache.CompareKeys(key, upper) is var below && (below < 0 || (below == 0 && sought.UpperInclusive)))))
            {
                return true;
            }
        }
        return false;
    }

    private static void Run(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
    }
}
