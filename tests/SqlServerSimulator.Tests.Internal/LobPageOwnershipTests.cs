using SqlServerSimulator.Storage;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Every page of a heap's off-row values belongs to one chain, of a row, of a
/// version kept for snapshots or waiting to be used again, or is free: with two
/// owners a row shows another's value, and with none the page is lost.
/// </summary>
[TestClass]
public sealed class LobPageOwnershipTests
{
    private const string Big = "replicate(cast('x' as varchar(max)), 20000)";

    /// <summary>What is wrong with the ownership of <paramref name="table"/>'s off-row pages, or null.</summary>
    internal static string? Fault(HeapTable table)
    {
        var heap = table.Heap;
        var owners = new string?[heap.LobPages.Count];
        var faults = new List<string>();
        foreach (var (page, slot, bytes) in heap.EnumerateRowsWithAddress())
            ClaimRow(bytes, $"row ({page}, {slot})");
        foreach (var (address, chain) in heap.RowVersions)
        {
            for (var version = chain.Head; version is not null; version = version.Next)
                ClaimRow(version.Payload, $"a version of {address}");
        }
        foreach (var page in heap.LobSet.Free)
            _ = Claim(page, "the free list");
        foreach (var (head, _, _) in heap.LobSet.Retired)
            ClaimChain(head, "a retired chain");
        if (owners.Count(static owner => owner is null) is not 0 and var lost)
            faults.Add($"{lost} of {owners.Length} pages lost");
        return faults.Count == 0 ? null : string.Join("; ", faults.Take(5));

        void ClaimRow(byte[] bytes, string owner)
        {
            var heads = new List<int>();
            if (heap.ReclaimColumns is { } columns)
                RowDecoder.CollectLobHeads(columns, bytes, heads);
            foreach (var head in heads)
                ClaimChain(head, owner);
        }

        void ClaimChain(int head, string owner)
        {
            for (var page = head; page >= 0; page = heap.LobPages[page].NextPageIndex)
            {
                if (!Claim(page, owner))
                    return;
            }
        }

        bool Claim(int page, string owner)
        {
            if (page < owners.Length && owners[page] is null)
            {
                owners[page] = owner;
                return true;
            }
            faults.Add($"page {page} of {owners.Length}: {(page < owners.Length ? owners[page] : "none")} and {owner}");
            return false;
        }
    }

    [TestMethod]
    [DataRow("insert t values (1, {big}); delete t")]
    [DataRow("begin tran; insert t values (1, {big}); update t set v = {big} + 'y'; commit; delete t")]
    [DataRow("insert t values (1, {big}); begin tran; update t set v = {big} + 'y'; update t set v = {big} + 'z'; commit; delete t")]
    [DataRow("insert t values (1, {big}); begin tran; update t set v = {big} + 'y'; delete t; commit")]
    [DataRow("insert t values (1, {big}); begin tran; update t set v = {big} + 'y'; save tran p; update t set v = {big} + 'z'; rollback tran p; update t set v = {big} + 'w'; commit; delete t")]
    [DataRow("insert t values (1, {big}); begin tran; update t set v = {big} + 'y'; update t set v = {big} + 'z'; rollback; delete t")]
    [DataRow("declare @i int = 0; while @i < 2 begin merge t using (values (1)) s (id) on t.id = s.id when matched then update set v = {big} + 'y' when not matched then insert values (1, {big}); set @i += 1; end; delete t")]
    [DataRow("begin tran; merge t using (values (1)) s (id) on t.id = s.id when not matched then insert values (1, {big}); merge t using (values (1)) s (id) on t.id = s.id when matched then update set v = {big} + 'y'; commit; delete t")]
    [DataRow("insert touched values (1, {big}); update touched set v = {big} + 'y'; delete touched")]
    [DataRow("insert parent values (1); begin tran; insert child values (1, 1, {big}); update child set v = {big} + 'y'; delete parent; commit; delete child")]
    [DataRow("insert parts values (1, {big}), (20, {big}); truncate table parts with (partitions (1)); truncate table parts with (partitions (2))")]
    [DataRow("insert parts values (1, {big}); alter table parts switch partition 1 to aside; delete aside")]
    [DataRow("insert parts values (1, {big}), (20, {big}); begin tran; update parts set v = {big} + 'y' where id = 20; alter table parts switch partition 1 to aside; commit; delete aside; delete parts")]
    [DataRow("insert parts values (1, {big}), (20, {big}); begin tran; update parts set v = {big} + 'y'; alter table parts switch partition 1 to aside; rollback; delete parts")]
    [DataRow("begin try insert wide (id, v, a, b) values (1, {big}, replicate('a', 5000), replicate('b', 5000)) end try begin catch end catch")]
    [DataRow("insert other.dbo.t values (1, {big}); update other.dbo.t set v = {big} + 'y'; delete other.dbo.t")]
    [DataRow("insert t values (1, {big}); begin tran; truncate table t; insert t values (2, {big}); rollback; delete t")]
    public void NoPageIsLostOrShared(string batch)
    {
        foreach (var versions in new[] { "off", "on" })
        {
            var simulation = new Simulation();
            using var connection = simulation.CreateDbConnection();
            connection.Open();
            foreach (var setup in new[]
            {
                "create database other",
                $"alter database current set read_committed_snapshot {versions}; alter database other set read_committed_snapshot {versions}",
                "create table t (id int not null primary key, v varchar(max)); create table other.dbo.t (id int not null primary key, v varchar(max))",
                "create table touched (id int not null primary key, v varchar(max))",
                "create trigger again on touched after insert, update as if trigger_nestlevel() < 2 update touched set v = v + 't'",
                "create table parent (id int not null primary key); create table child (id int not null primary key, pid int null references parent (id) on delete set null, v varchar(max))",
                "create partition function pf (int) as range right for values (10); create partition scheme ps as partition pf all to ([primary])",
                "create table parts (id int not null, v varchar(max)) on ps (id); create table aside (id int not null check (id < 10), v varchar(max))",
                "create table wide (id int not null primary key, v varchar(max), a char(5000), b char(5000) null)",
            })
            {
                try
                {
                    Run(connection, setup);
                }
                catch (SimulatedSqlException refused) when (refused.Number == 1701)
                {
                    // Real makes no such table, whose rows could never fit.
                    Run(connection, "create table wide (id int not null primary key, v varchar(max), a varchar(5000), b varchar(5000))");
                }
            }
            for (var time = 0; time < 4; time++)
            {
                Run(connection, batch.Replace("{big}", Big, StringComparison.Ordinal));
                foreach (var database in new[] { "simulated", "other" })
                {
                    foreach (var (name, table) in simulation.Databases[database].Schemas[Database.DefaultSchemaName].HeapTables)
                        IsNull(Fault(table), $"{name}, versions {versions}, time {time}");
                }
            }
        }
    }

    /// <summary>A row whose write waits on another session's key range, and gives up, leaves nothing behind.</summary>
    [TestMethod]
    [DataRow("insert t values (5, {big})")]
    [DataRow("update t set id = 5, v = {big} where id = 20")]
    [DataRow("merge t using (values (5)) s (id) on t.id = s.id when not matched then insert values (5, {big});")]
    [DataRow("merge t using (values (20)) s (id) on t.id = s.id when matched then update set v = {big}, w = 5;")]
    public void ARowNeverWritten_LeavesNoPages(string statement)
    {
        var simulation = new Simulation();
        using var reader = simulation.CreateDbConnection();
        reader.Open();
        using var writer = simulation.CreateDbConnection();
        writer.Open();
        Run(reader, "create table t (id int not null primary key, v varchar(max), w int not null default 100, index iw (w))");
        Run(reader, "insert t (id, v) values (1, 'a'), (10, 'b'), (20, 'c')");
        Run(reader, "begin tran; declare @n int; select @n = count(*) from t with (serializable) where id between 1 and 10; select @n = count(*) from t with (serializable, index(iw)) where w between 1 and 10");
        Run(writer, "set lock_timeout 0");
        var text = statement.Replace("values (5, {big})", "(id, v) values (5, {big})", StringComparison.Ordinal).Replace("{big}", Big, StringComparison.Ordinal);
        for (var time = 0; time < 3; time++)
        {
            AreEqual(1222, Throws<SimulatedSqlException>(() => Run(writer, text)).Number);
            IsNull(Fault(writer.CurrentDatabase.Schemas[Database.DefaultSchemaName].HeapTables["t"]));
        }
    }

    private static void Run(SimulatedDbConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        _ = command.ExecuteNonQuery();
    }
}
