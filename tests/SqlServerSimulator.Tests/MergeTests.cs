using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for <c>MERGE</c>'s WHEN-clause family expansion —
/// <c>WHEN MATCHED THEN UPDATE</c> / <c>DELETE</c>, <c>WHEN NOT MATCHED
/// [BY TARGET] THEN INSERT</c>, <c>WHEN NOT MATCHED BY SOURCE THEN
/// UPDATE</c> / <c>DELETE</c>, source subqueries / set-ops / CTEs,
/// AND-conditioned per-WHEN clause selection, the <c>$action</c>
/// pseudo-column in OUTPUT, the multi-match <c>UPDATE</c> guard (Msg
/// 8672), and the action-kind / ordering grammar checks (Msg 10710 /
/// 10711 / 10714 / 5324). The EF SaveChanges single-clause shape is
/// covered separately by <c>OutputClauseTests</c>. All probed against
/// SQL Server 2025 (2026-05-13).
/// <para>
/// The <c>HashMatch_*</c> group re-asserts those same semantics over an
/// unindexed target, where the match phase hashes the source by the ON's
/// equality keys rather than scanning target × source or seeking the target
/// per source row.
/// </para>
/// </summary>
[TestClass]
public sealed class MergeTests
{
    /// <summary>
    /// An upsert whose source may match a row twice lists its rows by the key,
    /// NULLs first, or the inserts ahead of the rest where no unique key is
    /// equated, and as written where the source is known unique (probed
    /// 2027-01-01 against SQL Server 2025). GORM takes the new ids from it.
    /// </summary>
    [TestMethod]
    [DataRow("id int identity primary key", "(@b, 'b'), (@a, 'a'), (@n, 'x'), (@n, 'y')", "x4 y5 a1 b2")]
    [DataRow("id int identity primary key", "(2, 'b'), (1, 'a'), (null, 'x')", "b2 a1 x4")]
    [DataRow("id int identity primary key", "(2, 'b'), (1, 'a'), (null, 'x'), (null, 'y')", "x4 y5 a1 b2")]
    [DataRow("id int identity", "(@b, 'b'), (@a, 'a'), (@n, 'x'), (@n, 'y')", "x4 y5 a1 b2")]
    public void Upsert_ListsItsRowsInRealsOrder(string key, string values, string expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand($"create table t ({key}, name varchar(5)); insert t values ('p'), ('q'), ('r')").ExecuteNonQuery();
        using var command = connection.CreateCommand($"""
            merge t using (values {values}) as s (id, name) on t.id = s.id
            when matched then update set name = s.name when not matched then insert (name) values (s.name)
            output inserted.name, inserted.id;
            """);
        foreach (var (name, value) in new (string, object)[] { ("@a", 1), ("@b", 2), ("@n", DBNull.Value) })
        {
            var parameter = command.CreateParameter();
            (parameter.ParameterName, parameter.Value, parameter.DbType) = (name, value, System.Data.DbType.Int32);
            _ = command.Parameters.Add(parameter);
        }
        using var reader = command.ExecuteReader();
        var rows = new List<string>();
        while (reader.Read())
            rows.Add($"{reader.GetString(0)}{reader.GetInt32(1)}");
        AreEqual(expected, string.Join(' ', rows));
    }

    /// <summary>
    /// Identity values are drawn in the order of the unique key the ON equates
    /// where the target has a clustered index, the key's column is of the
    /// source's kind of type and no clause deletes, and in the source's order
    /// otherwise (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("k int primary key", "k", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k bigint primary key", "k", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k int unique clustered", "k", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k int primary key nonclustered", "k", "update set v = s.v", "13 8 7 2 30 1")]
    [DataRow("k int unique", "k", "update set v = s.v", "13 8 7 2 30 1")]
    [DataRow("k int unique, z int default 0 index cz clustered", "k", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k int primary key", "c", "update set v = s.v", "13 8 7 2 30 1")]
    [DataRow("k nvarchar(9) primary key", "c", "update set v = s.v", "13 8 7 2 30 1")]
    [DataRow("k decimal(9, 0) primary key", "k", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k int primary key", "m", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k float primary key", "k", "update set v = s.v", "13 8 7 2 30 1")]
    [DataRow("k varchar(9) primary key", "c", "update set v = s.v", "1 13 2 30 7 8")]
    [DataRow("k int primary key", "k", "delete", "13 8 7 2 30 1")]
    [DataRow("k int primary key, j int default 0 index ij", "k", "update set v = s.v", "1 2 7 8 13 30")]
    [DataRow("k int primary key, j int default 0 index ij", "k", "update set v = s.v", "-5 13 8 7 2 30 1", "-5")]
    [DataRow("k int primary key, j int default 0 index ij", "k", "update set v = s.v, j = s.v", "-5 1 2 7 8 13 30", "-5")]
    public void Upsert_DrawsIdentityInRealsOrder(string key, string source, string matched, string expected, string? held = null) =>
        AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table s (k int, v int, c varchar(9), m money); insert s select x, 1, x, x from (values (13), (8), (7), (2), (30), (1)) q(x);
            create table t (r int identity, {key}, v int);
            {(held is null ? "" : $"insert t (k) values ({held});")}
            merge t using s on t.k = s.{source} when matched then {matched} when not matched then insert (k, v) values (s.{source}, s.v);
            select string_agg(cast(k as varchar(9)), ' ') within group (order by r) from t
            """));

    /// <summary>A <c>VALUES</c> source's columns take their types from every row, and one of nothing but NULL takes any (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("values (1, null), (2, '2020-01-02')", "d", "1:~,2:2020-01-02")]
    [DataRow("values (1, null), (2, null)", "d", "1:~,2:~")]
    [DataRow("values (1, null), (2, '<a/>')", "x", "1:~,2:<a/>")]
    [DataRow("values (1, null), (2, 'abc')", "v", "1:~,2:abc")]
    [DataRow("values (1, 1), (2, 2.55)", "v", "1:1.00,2:2.55")]
    [DataRow("values (1, null), (2, 0x01)", "b", "1:~,2:0x01")]
    [DataRow("select 1, null union all select 2, null", "d", "1:~,2:~")]
    public void ValuesSource_UnifiesItsRowsTypes(string source, string column, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (id int primary key, v varchar(20), d date, x xml, b varbinary(9));
            merge t using ({source}) s (id, c) on t.id = s.id when not matched then insert (id, {column}) values (s.id, s.c);
            merge t using ({source}) s (id, c) on t.id = s.id when matched then update set {column} = s.c;
            select string_agg(concat(id, ':', isnull(convert(varchar(20), {column}{(column == "b" ? ", 1" : "")}), '~')), ',') within group (order by id) from t
            """));

    [TestMethod]
    [DataRow("on t.id = s.id and t.v = s.c when matched then delete", "2")]
    [DataRow("on t.id = s.id when matched and s.c is null then update set v = isnull(s.c, 'n')", "2")]
    public void NullColumnOfASource_ComparesWithAnything(string clauses, string count)
        => AreEqual(count, new Simulation().ExecuteScalar($"""
            create table t (id int primary key, v varchar(20));
            insert t values (1, 'a'), (2, 'b');
            merge t using (values (1, null), (2, null)) s (id, c) {clauses};
            select cast(count(*) as varchar(9)) from t
            """));

    [TestMethod]
    public void Matched_Update_NotMatchedByTarget_Insert_Upsert()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100), (2, 200);
            merge t using (values (1, 11), (3, 33)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        using var reader = simulation.ExecuteReader("select id, v from t order by id");
        var rows = new List<(int Id, int V)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        CollectionAssert.AreEqual(new[] { (1, 11), (2, 200), (3, 33) }, rows);
    }

    /// <summary>
    /// A joined table source after <c>USING</c> reads as a joined FROM does,
    /// its join's <c>ON</c> ahead of the merge's own (probed 2026-10-08
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void JoinedSource_MatchesThroughItsJoin()
        => AreEqual("1:100,2:200,3:0", new Simulation().ExecuteScalar("""
            create table a (id int primary key, v int);
            create table b (id int primary key, cid int);
            create table c (id int primary key, w int);
            insert a values (1, 0), (2, 0), (3, 0);
            insert b values (1, 10), (2, 20), (3, 30);
            insert c values (10, 100), (20, 200);
            merge a using b join c on c.id = b.cid on a.id = b.id when matched then update set v = c.w;
            select string_agg(concat(id, ':', v), ',') within group (order by id) from a
            """));

    [TestMethod]
    public void Matched_Delete_RemovesMatchedRows()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100), (2, 200), (3, 300);
            merge t using (values (1), (3)) as s (id) on t.id = s.id
            when matched then delete;
            """);
        using var reader = simulation.ExecuteReader("select id, v from t order by id");
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        CollectionAssert.AreEqual(new[] { (2, 200) }, rows);
    }

    [TestMethod]
    public void NotMatchedBySource_Delete_RemovesUnmatchedTargets()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100), (2, 200), (3, 300);
            merge t using (values (2)) as s (id) on t.id = s.id
            when not matched by source then delete;
            """);
        using var reader = simulation.ExecuteReader("select id from t order by id");
        var ids = new List<int>();
        while (reader.Read())
            ids.Add(reader.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 2 }, ids);
    }

    [TestMethod]
    public void NotMatchedBySource_Update_FlagsUnmatchedTargets()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, status nvarchar(10));
            insert t values (1, 'on'), (2, 'on'), (3, 'on');
            merge t using (values (2)) as s (id) on t.id = s.id
            when not matched by source then update set status = 'off';
            """);
        using var reader = simulation.ExecuteReader("select id, status from t order by id");
        var rows = new List<(int Id, string Status)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetString(1)));
        CollectionAssert.AreEqual(new[] { (1, "off"), (2, "on"), (3, "off") }, rows);
    }

    [TestMethod]
    public void AllFourBranches_TogetherInOneStatement()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100), (2, 200), (3, 300);
            merge t using (values (1, 11), (2, 22), (4, 44)) as s (id, v) on t.id = s.id
            when matched and s.v > 15 then update set v = s.v
            when matched then delete
            when not matched by target then insert (id, v) values (s.id, s.v)
            when not matched by source then update set v = -1;
            """);
        using var reader = simulation.ExecuteReader("select id, v from t order by id");
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        // 1 matches: AND fails (s.v=11 not > 15), falls through to delete → row 1 deleted
        // 2 matches: AND passes (s.v=22 > 15), update → (2, 22)
        // 3 not matched by source → update v = -1 → (3, -1)
        // 4 not matched by target → insert → (4, 44)
        CollectionAssert.AreEqual(new[] { (2, 22), (3, -1), (4, 44) }, rows);
    }

    [TestMethod]
    public void AndSearchCondition_FirstMatchWins()
    {
        // First WHEN clause with AND filters by predicate; second (unconditional) catches the rest.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100), (2, 200);
            merge t using (values (1, 999), (2, 5)) as s (id, v) on t.id = s.id
            when matched and s.v > 500 then delete
            when matched then update set v = s.v;
            """);
        using var reader = simulation.ExecuteReader("select id, v from t order by id");
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        // row 1: AND matched (s.v=999 > 500) → DELETE
        // row 2: AND failed, falls to UPDATE → (2, 5)
        CollectionAssert.AreEqual(new[] { (2, 5) }, rows);
    }

    [TestMethod]
    public void DollarAction_OutputProjectsActionVerb()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100), (2, 200);
            """);
        using var reader = simulation.ExecuteReader("""
            merge t using (values (1, 11), (3, 33)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v)
            when not matched by source then delete
            output $action, isnull(inserted.id, deleted.id);
            """);
        var rows = new List<(string Action, int Id)>();
        while (reader.Read())
            rows.Add((reader.GetString(0), reader.GetInt32(1)));
        rows.Sort((a, b) => a.Id.CompareTo(b.Id));
        CollectionAssert.AreEqual(new[] { ("UPDATE", 1), ("DELETE", 2), ("INSERT", 3) }, rows);
    }

    /// <summary>
    /// OUTPUT follows the source rows, not the action kinds — the order an
    /// upsert's plan gives against SQL Server 2025 (probed 2026-09-26) — with a
    /// NOT MATCHED BY SOURCE delete after them. (Real plans a keyed target
    /// under a BY SOURCE clause as a merge join, which lists in key order.)
    /// </summary>
    [TestMethod]
    [DataRow("create table t (id int primary key, v int)", "", "INSERT 2, UPDATE 1, INSERT 4, DELETE 3")]
    [DataRow("create table t (id int, v int)", "when not matched by source then delete", "INSERT 2, UPDATE 1, INSERT 4, DELETE 3, DELETE 5")]
    public void Output_FollowsTheSourceRows(string create, string bySource, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"{create}; insert t values (1, 10), (3, 30), (5, 50)");
        using var reader = simulation.ExecuteReader($"""
            merge t using (values (2, 20), (1, 11), (4, 40), (3, 31)) s (id, v) on t.id = s.id
            when matched and s.id = 3 then delete
            when matched then update set v = s.v
            when not matched then insert values (s.id, s.v)
            {bySource}
            output $action, isnull(inserted.id, deleted.id);
            """);
        var rows = new List<string>();
        while (reader.Read())
            rows.Add($"{reader.GetString(0)} {reader.GetInt32(1)}");
        AreEqual(expected, string.Join(", ", rows));
    }

    [TestMethod]
    public void DollarAction_TypeIsNVarchar()
    {
        // $action surface is nvarchar — probe-confirmed against SQL Server 2025.
        using var reader = new Simulation().ExecuteReader("""
            create table t (id int);
            merge t using (values (1)) as s (id) on 1 = 0
            when not matched then insert (id) values (s.id)
            output $action as a;
            """);
        Assert.AreEqual("a", reader.GetName(0));
        Assert.AreEqual(typeof(string), reader.GetFieldType(0));
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("INSERT", reader.GetString(0));
    }

    [TestMethod]
    public void MultiMatchUpdate_RaisesMsg8672()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int primary key, v int);
            insert t values (1, 100);
            merge t using (values (1, 10), (1, 20)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v;
            """, 8672);

    [TestMethod]
    public void MultiMatchDelete_DoesNotRaise()
    {
        // Probe-confirmed: a target row matched by multiple source rows raises
        // 8672 only for UPDATE; DELETE silently collapses.
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (1, 100);
            merge t using (values (1, 10), (1, 20)) as s (id, v) on t.id = s.id
            when matched then delete;
            """);
        using var reader = simulation.ExecuteReader("select count(*) from t");
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(0, reader.GetInt32(0));
    }

    [TestMethod]
    public void InsertInWhenMatched_RaisesMsg10711()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when matched then insert (id, v) values (s.id, s.v);
            """, 10711);

    [TestMethod]
    public void InsertInWhenNotMatchedBySource_RaisesMsg10711()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when not matched by source then insert (id, v) values (0, 0);
            """, 10711);

    /// <summary>
    /// A MERGE insert action's value count is measured the way an ordinary
    /// INSERT's is: against a written column list (Msg 110 for a surplus
    /// value, Msg 109 for a missing one), and against the target's own
    /// definition when no list is written (Msg 213). Probed against SQL
    /// Server 2025.
    /// </summary>
    [TestMethod]
    [DataRow("insert (id, v) values (s.id, s.v, 3)", 110)]
    [DataRow("insert (id, v, w) values (s.id, s.v)", 109)]
    [DataRow("insert values (s.id, s.v)", 213)]
    [DataRow("insert values (s.id, s.v, 3, 4)", 213)]
    public void InsertActionWidthMismatch_ReportsTheInsertStatementError(string action, int errorNumber)
        => _ = new Simulation().AssertSqlError($"""
            create table t (id int, v int, w int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when not matched then {action};
            """, errorNumber);

    [TestMethod]
    public void UpdateInWhenNotMatchedByTarget_RaisesMsg10710()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when not matched then update set v = 0;
            """, 10710);

    [TestMethod]
    public void DeleteInWhenNotMatchedByTarget_RaisesMsg10710()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when not matched then delete;
            """, 10710);

    [TestMethod]
    public void MultipleWhenNotMatchedByTarget_RaisesMsg10714()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when not matched then insert (id, v) values (s.id, s.v)
            when not matched and s.v > 5 then insert (id, v) values (s.id, s.v);
            """, 10714);

    [TestMethod]
    public void MatchedAndAfterUnconditional_RaisesMsg5324()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when matched then update set v = 0
            when matched and s.v > 5 then delete;
            """, 5324);

    [TestMethod]
    public void NotMatchedBySourceAndAfterUnconditional_RaisesMsg5324()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            merge t using (values (1, 10)) as s (id, v) on t.id = s.id
            when not matched by source then delete
            when not matched by source and t.id > 0 then update set v = 0;
            """, 5324);

    [TestMethod]
    public void MissingTerminatingSemicolon_RaisesMsg10713()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int)

            merge t using (values (1, 10)) as s (id, v) on 1 = 0
            when not matched then insert (id, v) values (s.id, s.v)
            select 1
            """, 10713);

    /// <summary>
    /// End-of-batch is no terminator either, and the MERGE doesn't run: real
    /// refuses it while compiling (probed 2026-09-26 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void MissingSemicolonAtEndOfBatch_RaisesMsg10713AndWritesNothing()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int)");
        _ = simulation.AssertSqlError("merge t using (values (1)) s (id) on t.id = s.id when not matched then insert values (s.id)", 10713);
        AreEqual(0, simulation.ExecuteScalar("select count(*) from t"));
    }

    [TestMethod]
    public void SourceSubquery_FlowsRowsToWhenClauses()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table src (id int, v int);
            create table t (id int primary key, v int);
            insert src values (1, 99), (2, 22), (3, 5);
            insert t values (1, 100);
            merge t using (select id, v from src where v > 10) as s on t.id = s.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        using var reader = simulation.ExecuteReader("select id, v from t order by id");
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        // src filtered to v>10: (1, 99), (2, 22). 3 doesn't enter.
        // (1, 99) matches existing → UPDATE → (1, 99)
        // (2, 22) doesn't match → INSERT → (2, 22)
        CollectionAssert.AreEqual(new[] { (1, 99), (2, 22) }, rows);
    }

    [TestMethod]
    public void SourceSetOp_UnionAllInUsingClause()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            merge t using (select 1 as id, 10 as v union all select 2, 20) as s on t.id = s.id
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        using var reader = simulation.ExecuteReader("select id, v from t order by id");
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        CollectionAssert.AreEqual(new[] { (1, 10), (2, 20) }, rows);
    }

    [TestMethod]
    public void Triggers_FireOncePerKindInInsertUpdateDeleteOrder()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table trace (seq int identity primary key, action varchar(20), id int);
            insert tgt values (1, 100), (2, 200), (3, 300);
            """);
        // Per-action triggers must be in separate batches because
        // CREATE TRIGGER's body extends to the next statement.
        _ = simulation.ExecuteNonQuery("create trigger t_ins on tgt after insert as insert trace(action, id) select 'INS', id from inserted;");
        _ = simulation.ExecuteNonQuery("create trigger t_upd on tgt after update as insert trace(action, id) select 'UPD', id from inserted;");
        _ = simulation.ExecuteNonQuery("create trigger t_del on tgt after delete as insert trace(action, id) select 'DEL', id from deleted;");

        _ = simulation.ExecuteNonQuery("""
            merge tgt using (values (1, 11), (4, 44)) as s (id, v) on tgt.id = s.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v)
            when not matched by source then delete;
            """);

        using var reader = simulation.ExecuteReader("select seq, action, id from trace order by seq");
        var actions = new List<string>();
        while (reader.Read())
            actions.Add(reader.GetString(1));
        // Probe-confirmed against SQL Server 2025: triggers fire in
        // INSERT → UPDATE → DELETE order, each kind once per MERGE.
        Assert.AreEqual("INS", actions[0]);
        Assert.AreEqual("UPD", actions[1]);
        Assert.AreEqual("DEL", actions[2]);
        Assert.AreEqual("DEL", actions[3]);
    }

    [TestMethod]
    public void AtomicRollback_ConstraintViolationCancelsAllWrites()
    {
        // INSERT failing on PK collision must roll back the other
        // queued inserts as well (single statement atomicity).
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key, v int);
            insert t values (5, 500);
            """);
        try
        {
            _ = simulation.ExecuteNonQuery("""
                merge t using (values (1, 10), (5, 50), (3, 30)) as s (id, v) on 1 = 0
                when not matched by target then insert (id, v) values (s.id, s.v);
                """);
            Assert.Fail("expected PK violation");
        }
        catch (SimulatedSqlException)
        {
            // expected
        }
        using var reader = simulation.ExecuteReader("select count(*) from t");
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(1, reader.GetInt32(0));
    }

    // --------------- USING bare-table source ---------------
    //
    // Probe-confirmed 2026-05-14: `USING tbl [AS] alias` is grammar-equivalent
    // to a FROM-source heap table — works for regular heap tables, views,
    // temp-tables, table-variables, schema-qualified names. Alias is
    // optional (defaults to the table's leaf name on the source side);
    // optional WITH (...) hints sit alias-then-hint (same placement as
    // FROM); column-rename list trailing the alias parses as a hint
    // clause and surfaces Msg 321 with the first column-name as the
    // would-be hint name.

    [TestMethod]
    public void UsingBareTable_WithAlias_Upserts()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert tgt values (1, 10);
            insert src values (1, 100), (2, 200);
            merge into tgt as t
            using src as s on s.id = t.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        using var reader = simulation.ExecuteReader("select id, v from tgt order by id");
        var rows = new List<(int, int)>();
        while (reader.Read())
            rows.Add((reader.GetInt32(0), reader.GetInt32(1)));
        CollectionAssert.AreEqual(new[] { (1, 100), (2, 200) }, rows);
    }

    [TestMethod]
    public void UsingBareTable_NoAs_BareAlias_Works()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert tgt values (1, 10);
            insert src values (1, 999);
            merge into tgt t
            using src s on s.id = t.id
            when matched then update set v = s.v;
            """);
        Assert.AreEqual(999, simulation.ExecuteScalar<int>("select v from tgt where id = 1"));
    }

    [TestMethod]
    public void UsingBareTable_NoAlias_ReferenceByTableName()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert tgt values (1, 10);
            insert src values (1, 100), (2, 200);
            merge into tgt
            using src on src.id = tgt.id
            when matched then update set v = src.v
            when not matched by target then insert (id, v) values (src.id, src.v);
            """);
        Assert.AreEqual(2, simulation.ExecuteScalar<int>("select count(*) from tgt"));
        Assert.AreEqual(100, simulation.ExecuteScalar<int>("select v from tgt where id = 1"));
    }

    [TestMethod]
    public void UsingBareTable_SchemaQualified_Works()
    {
        var simulation = new Simulation();
        _ = simulation.WithSchemas("au").ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table au.src (id int primary key, v int);
            insert au.src values (5, 500);
            merge into tgt as t
            using au.src as s on s.id = t.id
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        Assert.AreEqual(500, simulation.ExecuteScalar<int>("select v from tgt where id = 5"));
    }

    [TestMethod]
    public void UsingBareTable_AliasThenWithHint_AcceptsAsNoop()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert tgt values (1, 10);
            insert src values (1, 100);
            merge into tgt as t
            using src as s with (nolock) on s.id = t.id
            when matched then update set v = s.v;
            """);
        Assert.AreEqual(100, simulation.ExecuteScalar<int>("select v from tgt where id = 1"));
    }

    [TestMethod]
    public void UsingBareTable_LegacyParenHint_AcceptsAsNoop()
    {
        // Mirrors FROM-source behavior: the legacy bare-paren `(NOLOCK)`
        // form after alias is also accepted (probe-confirmed indirectly
        // via the column-rename rejection — the parser routes the
        // trailing `(…)` through ParseOptionalTableHints regardless of
        // whether the first inner token is a hint name).
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert tgt values (1, 10);
            insert src values (1, 100);
            merge into tgt as t
            using src as s (nolock) on s.id = t.id
            when matched then update set v = s.v;
            """);
        Assert.AreEqual(100, simulation.ExecuteScalar<int>("select v from tgt where id = 1"));
    }

    [TestMethod]
    public void UsingBareTable_ColumnRenameList_RaisesMsg321()
        => new Simulation().AssertSqlError("""
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert src values (1, 100);
            merge into tgt as t
            using src as s (x, y) on s.x = t.id
            when matched then update set v = s.y;
            """, 321, "\"x\" is not a recognized table hints option.");

    [TestMethod]
    public void UsingBareTable_TempTable_Works()
    {
        // Temp table source on the same connection.
        Assert.AreEqual(2, new Simulation().ExecuteScalar<int>("""
            create table tgt (id int primary key, v int);
            create table #src (id int, v int);
            insert tgt values (1, 10);
            insert #src values (1, 100), (2, 200);
            merge into tgt as t
            using #src as s on s.id = t.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v);
            select count(*) from tgt;
            """));
    }

    [TestMethod]
    public void UsingBareTable_TableVariable_Works()
    {
        Assert.AreEqual(100, new Simulation().ExecuteScalar<int>("""
            create table tgt (id int primary key, v int);
            insert tgt values (1, 10);
            declare @tv table (id int, v int);
            insert @tv values (1, 100);
            merge into tgt as t
            using @tv as s on s.id = t.id
            when matched then update set v = s.v;
            select v from tgt where id = 1;
            """));
    }

    /// <summary>A table variable may lead a joined <c>USING</c> side (probed 2026-10-25 against SQL Server 2025).</summary>
    [TestMethod]
    public void UsingJoin_LedByATableVariable_Works()
        => Assert.AreEqual(100, new Simulation().ExecuteScalar<int>("""
            create table tgt (id int primary key, v int);
            insert tgt values (1, 10);
            declare @tv table (id int, v int);
            insert @tv values (1, 100);
            merge into tgt as t
            using @tv s join tgt t2 on t2.id = s.id on s.id = t.id
            when matched then update set v = s.v;
            select v from tgt where id = 1;
            """));

    [TestMethod]
    public void UsingBareTable_View_Works()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            """
            create table tgt (id int primary key, v int);
            create table src (id int primary key, v int);
            insert tgt values (1, 10);
            insert src values (1, 100), (2, 200);
            """,
            "create view vsrc as select id, v from src",
            """
            merge into tgt as t
            using vsrc as s on s.id = t.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        Assert.AreEqual(2, simulation.ExecuteScalar<int>("select count(*) from tgt"));
        Assert.AreEqual(100, simulation.ExecuteScalar<int>("select v from tgt where id = 1"));
    }

    [TestMethod]
    public void UsingBareTable_MissingTable_RaisesMsg208()
        => new Simulation().AssertSqlError("""
            create table tgt (id int primary key, v int);
            merge into tgt as t
            using nosuch as s on s.id = t.id
            when matched then update set v = 1;
            """, 208);

    [TestMethod]
    public void UsingBareTable_MissingTableVariable_RaisesMsg1087()
        => new Simulation().AssertSqlError("""
            create table tgt (id int primary key, v int);
            merge into tgt as t
            using @nosuch as s on s.id = t.id
            when matched then update set v = 1;
            """, 1087);

    /// <summary>
    /// A subquery inside the ON predicate correlates to the MERGE's own source
    /// and target, which is what the two-sided outer type resolver exists for.
    /// Probe-confirmed against SQL Server 2025 (2026-07-30).
    /// </summary>
    [TestMethod]
    public void OnPredicate_CorrelatedSubquery_BindsMergeColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(MergeCorrelationSetup);
        _ = sim.ExecuteNonQuery("""
            merge tgt as t using src as s on t.id = s.id and exists (select 1 from lookup u where u.v = s.val)
            when matched then update set t.x = s.val;
            """);
        Assert.AreEqual(100, sim.ExecuteScalar("select x from tgt where id = 1"));
        Assert.AreEqual(20, sim.ExecuteScalar("select x from tgt where id = 2"));
    }

    /// <inheritdoc cref="OnPredicate_CorrelatedSubquery_BindsMergeColumns"/>
    [TestMethod]
    public void WhenClause_CorrelatedSubquery_BindsMergeColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(MergeCorrelationSetup);
        _ = sim.ExecuteNonQuery("""
            merge tgt as t using src as s on t.id = s.id
            when matched and exists (select 1 from lookup u where u.v = s.val) then update set t.x = s.val
            when not matched by target then insert (id, x) values (s.id, s.val);
            """);
        Assert.AreEqual(100, sim.ExecuteScalar("select x from tgt where id = 1"));
        Assert.AreEqual(20, sim.ExecuteScalar("select x from tgt where id = 2"));
        Assert.AreEqual(300, sim.ExecuteScalar("select x from tgt where id = 3"));
    }

    /// <inheritdoc cref="OnPredicate_CorrelatedSubquery_BindsMergeColumns"/>
    [TestMethod]
    public void UpdateSet_ScalarSubquery_BindsMergeColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(MergeCorrelationSetup);
        _ = sim.ExecuteNonQuery("""
            merge tgt as t using src as s on t.id = s.id
            when matched then update set t.x = (select max(u.v) from lookup u where u.v >= s.val);
            """);
        Assert.AreEqual(100, sim.ExecuteScalar("select x from tgt where id = 1"));
        Assert.AreEqual(DBNull.Value, sim.ExecuteScalar("select x from tgt where id = 2"));
    }

    /// <summary>
    /// A subquery whose own projection is an outer MERGE column forces the
    /// column's <i>static</i> type to resolve through the two-sided outer
    /// resolver, where the predicate cases above only need its runtime value.
    /// Probe-confirmed against SQL Server 2025 (2026-07-30) — note real
    /// compiles a batch against the tables that existed before it, so the
    /// setup has to run as its own batch to reproduce.
    /// </summary>
    [TestMethod]
    public void Subquery_ProjectingOuterColumn_ResolvesStaticType()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(MergeCorrelationSetup);
        _ = sim.ExecuteNonQuery("""
            merge tgt as t using src as s on t.id = s.id
            when matched then update set t.x = (select top 1 s.val from lookup u);
            """);
        Assert.AreEqual(100, sim.ExecuteScalar("select x from tgt where id = 1"));
        Assert.AreEqual(200, sim.ExecuteScalar("select x from tgt where id = 2"));
    }

    /// <inheritdoc cref="Subquery_ProjectingOuterColumn_ResolvesStaticType"/>
    [TestMethod]
    public void Subquery_ProjectingOuterTargetColumn_ResolvesStaticType()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(MergeCorrelationSetup);
        _ = sim.ExecuteNonQuery("""
            merge tgt as t using src as s on t.id = (select top 1 s.id from lookup u)
            when matched then update set t.x = (select top 1 val from lookup u);
            """);
        Assert.AreEqual(100, sim.ExecuteScalar("select x from tgt where id = 1"));
        Assert.AreEqual(200, sim.ExecuteScalar("select x from tgt where id = 2"));
    }

    /// <summary>
    /// An unindexed target can't be seeked per source row, so the match phase
    /// hashes the source by the ON's equality keys and probes per target row
    /// instead. Every semantic the target × source scan carried has to survive
    /// that: which rows match, in which source order, and what the NOT MATCHED
    /// branches see. Each test here uses a heap target (no PRIMARY KEY, no
    /// index) so the seek path can't take the statement instead.
    /// </summary>
    [TestMethod]
    public void HashMatch_UnindexedTarget_Upsert()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 100), (2, 200);
            merge t using (values (1, 11), (3, 33)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        AreEqual(3, sim.ExecuteScalar("select count(*) from t"));
        AreEqual(11, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(200, sim.ExecuteScalar("select v from t where id = 2"));
        AreEqual(33, sim.ExecuteScalar("select v from t where id = 3"));
    }

    /// <inheritdoc cref="HashMatch_UnindexedTarget_Upsert"/>
    [TestMethod]
    public void HashMatch_MultiMatchUpdate_RaisesMsg8672()
        => _ = new Simulation().AssertSqlError("""
            create table t (id int, v int);
            insert t values (1, 100);
            merge t using (values (1, 10), (1, 20)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v;
            """, 8672);

    /// <summary>
    /// Msg 8672 fires while the match phase runs, before any mutation is queued
    /// — so the target is untouched and no trigger fired, on the hashed path as
    /// on the scan.
    /// </summary>
    [TestMethod]
    public void HashMatch_MultiMatchUpdate_LeavesNoSideEffects()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int, v int); create table audit (v int); insert t values (1, 100)",
            "create trigger tr on t after update as insert audit select v from inserted");
        _ = sim.AssertSqlError("""
            merge t using (values (1, 10), (1, 20)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v;
            """, 8672);
        AreEqual(100, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from audit"));
    }

    /// <inheritdoc cref="HashMatch_UnindexedTarget_Upsert"/>
    [TestMethod]
    public void HashMatch_MultiMatchDelete_DoesNotRaise()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 100), (2, 200);
            merge t using (values (1, 10), (1, 20)) as s (id, v) on t.id = s.id
            when matched then delete;
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from t"));
        AreEqual(200, sim.ExecuteScalar("select v from t where id = 2"));
    }

    /// <summary>
    /// Several source rows matching one target row are collected in ascending
    /// source order, and the first of them is the one the WHEN clause reads —
    /// the bucket chain has to walk in build order for that to hold. (Real
    /// leaves the pick unspecified for a multi-matched DELETE; the simulator
    /// commits to first-source-wins, and the fast path must not change it.)
    /// </summary>
    [TestMethod]
    public void HashMatch_MultipleMatches_FirstSourceRowDrivesTheClause()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 100);
            merge t using (values (1, 10), (1, 1)) as s (id, v) on t.id = s.id
            when matched and s.v > 5 then delete;
            """);
        AreEqual(0, sim.ExecuteScalar("select count(*) from t"));
    }

    /// <summary>
    /// A NULL key equi-matches nothing (<c>NULL = NULL</c> is UNKNOWN), on
    /// either side: the NULL-keyed target row falls to WHEN NOT MATCHED BY
    /// SOURCE and the NULL-keyed source row to WHEN NOT MATCHED BY TARGET.
    /// </summary>
    [TestMethod]
    public void HashMatch_NullJoinKeys_NeverMatch()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 100), (null, 99);
            merge t using (values (1, 11), (null, 22)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v
            when not matched by target then insert (id, v) values (s.id, s.v)
            when not matched by source then update set v = -1;
            """);
        AreEqual(3, sim.ExecuteScalar("select count(*) from t"));
        AreEqual(11, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where id is null and v = -1"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from t where id is null and v = 22"));
    }

    /// <summary>
    /// The ON's non-equality conjuncts stay a residual filter re-checked per
    /// probed pair, so a candidate the hash produced but the residual rejects is
    /// no match at all — the target row falls to WHEN NOT MATCHED BY SOURCE.
    /// </summary>
    [TestMethod]
    public void HashMatch_ResidualConjunct_FiltersProbedCandidates()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (k int, flag int, v int);
            insert t values (1, 5, 100), (2, 5, 200);
            merge t using (values (1, 1, 11), (2, 9, 22)) as s (k, flag, v) on t.k = s.k and t.flag > s.flag
            when matched then update set v = s.v
            when not matched by source then update set v = -1;
            """);
        AreEqual(11, sim.ExecuteScalar("select v from t where k = 1"));
        AreEqual(-1, sim.ExecuteScalar("select v from t where k = 2"));
    }

    /// <inheritdoc cref="HashMatch_UnindexedTarget_Upsert"/>
    [TestMethod]
    public void HashMatch_CompositeKey_MatchesOnBothColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (a int, b int, v int);
            insert t values (1, 1, 10), (1, 2, 20);
            merge t using (values (1, 2, 99)) as s (a, b, v) on t.a = s.a and t.b = s.b
            when matched then update set v = s.v;
            """);
        AreEqual(10, sim.ExecuteScalar("select v from t where a = 1 and b = 1"));
        AreEqual(99, sim.ExecuteScalar("select v from t where a = 1 and b = 2"));
    }

    /// <summary>
    /// Key values are coerced to the promotion type the <c>=</c> operator itself
    /// would reach before hashing, so a bigint target column and an int source
    /// column land in the same bucket.
    /// </summary>
    [TestMethod]
    public void HashMatch_MixedNumericKeyTypes_Match()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id bigint, v int);
            insert t values (1, 100), (2, 200);
            merge t using (values (2, 22)) as s (id, v) on t.id = s.id
            when matched then update set v = s.v;
            """);
        AreEqual(100, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(22, sim.ExecuteScalar("select v from t where id = 2"));
    }

    /// <summary>
    /// String keys hash under the column's own collation, so a case-insensitive
    /// collation matches the pair its <c>=</c> would — and a <c>char</c> key's
    /// trailing-space padding is folded the same way equality folds it.
    /// </summary>
    [TestMethod]
    public void HashMatch_StringKeys_FollowCollationAndPadding()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (k varchar(10), c char(5), v int);
            insert t values ('abc', 'ab', 1), ('def', 'de', 2);
            merge t using (values ('ABC', 'ab   ', 11)) as s (k, c, v) on t.k = s.k and t.c = s.c
            when matched then update set v = s.v;
            """);
        AreEqual(11, sim.ExecuteScalar("select v from t where k = 'abc'"));
        AreEqual(2, sim.ExecuteScalar("select v from t where k = 'def'"));
    }

    /// <summary>
    /// An unqualified ON operand reads the target first and the source only when
    /// the target has no such column — the same rule the runtime resolver
    /// applies, so the two sides of a hashed key never swap.
    /// </summary>
    [TestMethod]
    public void HashMatch_UnqualifiedOnOperands_ResolveTargetFirst()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 100);
            merge t using (values (1, 11), (2, 22)) as s (sid, sv) on id = sid
            when matched then update set v = sv
            when not matched by target then insert (id, v) values (sid, sv);
            """);
        AreEqual(11, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(22, sim.ExecuteScalar("select v from t where id = 2"));
    }

    /// <summary>
    /// An ON with no <c>target = source</c> conjunct keeps the target × source
    /// scan, which runs the whole predicate per pair.
    /// </summary>
    [TestMethod]
    public void NonEquiOn_KeepsTheScanAndMatchesEveryPair()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 1), (2, 2), (3, 3);
            merge t using (values (2)) as s (id) on t.id < s.id
            when matched then update set v = 0
            when not matched by source then update set v = -1;
            """);
        AreEqual(0, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(-1, sim.ExecuteScalar("select v from t where id = 2"));
        AreEqual(-1, sim.ExecuteScalar("select v from t where id = 3"));
    }

    /// <summary>
    /// An equality between two columns of the <i>same</i> side isn't a key —
    /// it's an ordinary filter, and stays one.
    /// </summary>
    [TestMethod]
    public void OnEqualityWithinOneSide_StaysAFilter()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            insert t values (1, 1), (2, 9);
            merge t using (values (1, 11), (2, 22)) as s (id, v) on t.id = s.id and t.id = t.v
            when matched then update set v = s.v
            when not matched by source then update set v = -1;
            """);
        AreEqual(11, sim.ExecuteScalar("select v from t where id = 1"));
        AreEqual(-1, sim.ExecuteScalar("select v from t where id = 2"));
    }

    /// <summary>
    /// The source materializes once whatever the match strategy, so an empty
    /// source leaves every target row to WHEN NOT MATCHED BY SOURCE and an empty
    /// target leaves every source row to WHEN NOT MATCHED BY TARGET.
    /// </summary>
    [TestMethod]
    public void HashMatch_EmptySides_TakeTheNotMatchedBranches()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int, v int);
            create table empty_src (id int, v int);
            insert t values (1, 1), (2, 2);
            merge t using (select id, v from empty_src) as s on t.id = s.id
            when matched then update set v = 0
            when not matched by source then update set v = -1;
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t where v = -1"));

        _ = sim.ExecuteNonQuery("""
            create table t2 (id int, v int);
            merge t2 using (values (1, 11), (2, 22)) as s (id, v) on t2.id = s.id
            when matched then update set v = 0
            when not matched by target then insert (id, v) values (s.id, s.v);
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from t2"));
        AreEqual(22, sim.ExecuteScalar("select v from t2 where id = 2"));
    }

    private const string MergeCorrelationSetup = """
        create table tgt (id int primary key, x int);
        create table src (id int, val int);
        create table lookup (v int);
        insert tgt values (1, 10), (2, 20);
        insert src values (1, 100), (2, 200), (3, 300);
        insert lookup values (100);
        """;

    /// <summary>
    /// <c>WHEN NOT MATCHED THEN INSERT DEFAULT VALUES</c> fills every column
    /// from its default and identity (probed 2026-09-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void NotMatched_InsertDefaultValues()
        => AreEqual("1|7", new Simulation().ExecuteScalar("""
            create table dv (id int identity primary key, x int default 7);
            merge dv using (values (1)) s(a) on 1 = 0 when not matched then insert default values;
            select concat(id, '|', x) from dv
            """));

    /// <summary>A clause family repeating an action is Msg 10714 (probed 2026-10-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("when matched and s.v = 1 then update set v = 1 when matched then update set v = 2", "An action of type 'WHEN MATCHED' cannot appear more than once in a 'UPDATE' clause of a MERGE statement.")]
    [DataRow("when matched and s.v = 1 then delete when matched then delete", "An action of type 'WHEN MATCHED' cannot appear more than once in a 'DELETE' clause of a MERGE statement.")]
    [DataRow("when not matched by source and t.v = 1 then update set v = 1 when not matched by source then update set v = 2", "An action of type 'WHEN NOT MATCHED BY SOURCE' cannot appear more than once in a 'UPDATE' clause of a MERGE statement.")]
    public void Merge_RepeatedAction_RaisesMsg10714(string clauses, string message)
        => new Simulation().AssertSqlError($"create table t (id int, v int); merge t using (values (1, 0)) s(id, v) on t.id = s.id {clauses};", 10714, message);

    /// <summary>Two unconditional clauses of one family are Msg 5324 alone (probed 2026-10-01).</summary>
    [TestMethod]
    public void Merge_ConditionAfterUnconditional_ReportsMsg5324Alone()
    {
        var ex = new Simulation().AssertSqlError("create table t (id int, v int); merge t using (values (1, 0)) s(id, v) on t.id = s.id when matched then delete when matched then update set v = 1;", 5324);
        AreEqual(1, ex.Errors.Count);
    }

    [TestMethod]
    public void Merge_UnqualifiedNameBothSidesCarry_RaisesMsg209()
        => new Simulation().AssertSqlError("create table t (id int, v int); merge t using (values (1)) s(id) on id = s.id when not matched then insert values (1, 1);", 209, "Ambiguous column name 'id'.");

    [TestMethod]
    public void Merge_AliasHidesTheTargetsName()
        => new Simulation().AssertSqlError("create table t (id int, v int); merge t as x using (values (1, 9)) s(id, v) on t.id = s.id when matched then update set v = s.v;", 4104);

    /// <summary>
    /// A MERGE's own constraint refusals name the MERGE statement, and its
    /// insert's Msg 515 says "UPDATE fails." (probed 2026-10-01 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table t (id int, v int check (v > 0)); merge t using (values (1, -1)) s(id, v) on t.id = s.id when not matched then insert values (s.id, s.v);", "The MERGE statement conflicted with the CHECK constraint")]
    [DataRow("create table t (id int, v int constraint ck check (v > 0)); insert t values (1, 1); merge t using (values (1, -1)) s(id, v) on t.id = s.id when matched then update set v = s.v;", "The MERGE statement conflicted with the CHECK constraint \"ck\"")]
    [DataRow("create table p (id int primary key); create table c (pid int references p(id)); insert p values (1); insert c values (1); merge p using (values (2)) s(id) on p.id = s.id when not matched by source then delete;", "The MERGE statement conflicted with the REFERENCE constraint")]
    [DataRow("create table t (id int, v int not null); merge t using (values (1, null)) s(id, v) on t.id = s.id when not matched then insert values (s.id, s.v);", "column does not allow nulls. UPDATE fails.")]
    public void Merge_ConstraintRefusal_NamesTheMerge(string sql, string fragment)
        => Contains(fragment, Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery(sql)).Errors[0].Message);

    /// <summary>
    /// An insert action's Msg 515 checks the columns it lists last to first —
    /// all of them for DEFAULT VALUES — then the unlisted ones first to last
    /// (probed 2026-10-19 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("default values", "d")]
    [DataRow("(a, b, c, d) values (default, default, default, default)", "d")]
    [DataRow("(c, a) values (null, null)", "c")]
    [DataRow("(a, b, c, d) values (null, 1, null, null)", "d")]
    [DataRow("(b, c) values (1, null)", "c")]
    [DataRow("(c) values (1)", "a")]
    [DataRow("(d, a) values (1, 1)", "c")]
    public void Merge_InsertNullRefusal_NamesRealsColumn(string insert, string column)
        => Contains($"column '{column}'", Throws<SimulatedSqlException>(() => new Simulation().ExecuteNonQuery(
            $"create table t (a int not null, b int null, c int not null, d int not null); merge t using (values (1)) s(x) on 1 = 0 when not matched then insert {insert};")).Errors[0].Message);

    /// <summary>
    /// An insert action's value may be DEFAULT — the column's default, NULL
    /// without one — and its column-list-less form lists a rowversion column,
    /// which takes only DEFAULT or a constant NULL (probed 2026-10-19 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void Merge_InsertDefaultValue_TakesTheColumnsDefault()
        => AreEqual("1:1:7|2:-:7", new Simulation().ExecuteScalar("""
            create table t (id int primary key, v int, w int default 7, rv rowversion);
            merge t using (values (1, 1)) s(id, v) on t.id = s.id when not matched then insert values (s.id, s.v, default, default);
            merge t using (values (2, 1)) s(id, v) on t.id = s.id when not matched then insert (id, v, w, rv) values (s.id, default, default, null);
            select string_agg(concat(id, ':', isnull(cast(v as varchar), '-'), ':', w), '|') within group (order by id) from t
            """));

    [TestMethod]
    [DataRow("insert values (1, 1, 3)", 213)]
    [DataRow("insert values (1, 1, 3, 0x01)", 273)]
    [DataRow("insert (id, v, rv) values (1, 1, 0x01)", 273)]
    [DataRow("insert (id, v) values (default + 1, 1)", 102)]
    public void Merge_InsertValueRefusals(string insert, int number)
        => new Simulation().AssertSqlError($"create table t (id int primary key, v int, w int default 7, rv rowversion); merge t using (values (1)) s(x) on 1 = 0 when not matched then {insert};", number);

    /// <summary>DEFAULT or a constant NULL for an identity column is Msg 339 ahead of Msg 544 (probed 2026-10-19 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("default")]
    [DataRow("null")]
    public void Merge_InsertDefaultIdentity_RaisesMsg339(string value)
        => new Simulation().AssertSqlError($"create table t (id int identity, v int); merge t using (values (1)) s(x) on 1 = 0 when not matched then insert (id, v) values ({value}, 1);", 339);

    /// <summary>
    /// A DML statement nested as a derived table needs an OUTPUT clause (Msg
    /// 10716) and stands only in the FROM of an INSERT's immediate source (Msg
    /// 10729), each refused while the batch parses (probed 2026-10-19 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select * from (merge t using (values (1, 1)) s(id, v) on t.id = s.id when matched then update set v = 0 output $action a) x;", 10729)]
    [DataRow("select * from (delete t output deleted.id) x;", 10729)]
    [DataRow("select * from (insert t values (5, 5)) x;", 10716)]
    [DataRow("select 1 from t where exists (select * from (delete t output deleted.id) x);", 10729)]
    [DataRow("insert h select * from (select * from (delete t output deleted.id, deleted.id i2) y) x;", 10729)]
    [DataRow("select nosuch from t; select * from (update t set v = 1 output inserted.id) x;", 10729)]
    public void NestedDml_OutsideAnInsertSource_IsRefused(string statement, int number)
        => new Simulation().AssertSqlError($"create table t (id int primary key, v int); create table h (a int, id int); {statement}", number);

    /// <summary>Each action's trigger reads the whole MERGE's row count in @@ROWCOUNT, AFTER and INSTEAD OF alike (probed 2026-10-19 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("after")]
    [DataRow("instead of")]
    public void Merge_TriggerRowCount_IsTheStatements(string timing)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int primary key, v int); insert t values (1, 10), (2, 20); create table seen (k varchar(2), rc int)",
            $"create trigger tu on t {timing} update as insert seen values ('U', @@rowcount)",
            $"create trigger ti on t {timing} insert as insert seen values ('I', @@rowcount)");
        _ = simulation.ExecuteNonQuery("merge t using (values (1, 5), (9, 9), (8, 8)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v);");
        AreEqual("I:3|U:3", simulation.ExecuteScalar("select string_agg(concat(k, ':', rc), '|') within group (order by k) from seen"));
    }

    /// <summary>A <c>USING</c> reads a function's call and a catalog view as a <c>FROM</c> does.</summary>
    [TestMethod]
    [DataRow("f(1) d on d.id = t.id", "d.id", "d.v", "1:10 2:21")]
    [DataRow("dbo.f(0) as d on d.id = t.id", "d.id", "d.v", "1:20")]
    [DataRow("m() d on d.id = t.id", "d.id", "d.v", "1:30")]
    [DataRow("f(0) d join s on s.id = d.id on d.id = t.id", "s.id", "s.v", "1:20")]
    [DataRow("openjson('[{\"id\":1,\"v\":7},{\"id\":3,\"v\":9}]') with (id int, v int) d on d.id = t.id", "d.id", "d.v", "1:7 3:9")]
    [DataRow("openjson('[5,6]') d on d.[key] = t.id", "d.[key]", "d.value", "0:5 1:6")]
    [DataRow("string_split('1,4', ',') d on d.value = t.id", "d.value", "80", "1:80 4:80")]
    [DataRow("generate_series(1, 2) as d on d.value = t.id", "d.value", "60", "1:60 2:60")]
    [DataRow("sys.schemas d on d.schema_id = t.id and d.name = 'dbo' and 1 = 1", "d.schema_id + 100", "0", null)]
    [DataRow("s (nolock) on s.id = t.id", "s.id", "s.v", "1:20")]
    public void Source_AnyRowset(string source, string id, string value, string? expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int not null primary key, v int); insert t values (1, 10); create table s (id int not null primary key, v int); insert s values (1, 20)",
            "create function f(@by int) returns table as return (select id + @by id, v + @by v from s)",
            "create function m() returns @r table (id int, v int) as begin insert @r values (1, 30) return end");
        _ = simulation.ExecuteNonQuery($"merge t using {source} when matched then update set v = {value} when not matched and {id} < 100 then insert values ({id}, {value});");
        if (expected is not null)
            AreEqual(expected, simulation.ExecuteScalar("select string_agg(concat(id, ':', v), ' ') within group (order by id) from t"));
    }

    [TestMethod]
    public void UpdateAction_AssignsAVariable()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table zt (id int primary key, v int); insert zt values (1, 10), (2, 20); create table zs (id int, v int); insert zs values (2, 200)");
        AreEqual("200|1", simulation.ExecuteScalar("declare @c int; merge zt t using zs s on t.id = s.id when matched then update set @c = s.v, v = 1; select concat(@c, '|', v) from zt where id = 2"));
        AreEqual(1, simulation.ExecuteScalar("declare @c int; merge zt t using zs s on t.id = s.id when matched then update set @c = t.v; select @c"));
    }

    [TestMethod]
    public void UpdateAction_VariableColumnAssignment_IsRefused()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table zt (id int primary key, v int); create table zs (id int, v int)");
        _ = simulation.AssertSqlError("declare @c int; merge zt t using zs s on t.id = s.id when matched then update set @c = v = 5", 10723);
    }

    /// <summary>
    /// A source row acts on every target row it matches, whatever index the
    /// target's rows are found by, and updating one of them twice is Msg 8672.
    /// </summary>
    [TestMethod]
    [DataRow("")]
    [DataRow(", index ig (g)")]
    [DataRow(", index ig clustered (g)")]
    [DataRow(", primary key (g, k)")]
    [DataRow(", primary key (k), index ig (g) include (v)")]
    public void SourceRowMatchingSeveral_ActsOnEach(string index)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"create table t (k int not null, g int not null, v int not null default 0{index}); insert t (k, g) select value, value % 3 from generate_series(1, 9); create table s (g int not null, w int not null); insert s values (1, 5), (2, 6), (7, 7)");
        AreEqual(4, simulation.ExecuteScalar("merge t using (values (1, 5), (7, 7)) s (g, w) on s.g = t.g when matched then update set v = s.w when not matched then insert values (70, s.g, s.w); select @@rowcount"));
        AreEqual("1:5 2:0 3:0 4:5 5:0 6:0 7:5 8:0 9:0 70:7", simulation.ExecuteScalar("select string_agg(concat(k, ':', v), ' ') within group (order by k) from t"));

        using var connection = simulation.CreateOpenConnection();
        using (var rows = connection.CreateCommand("merge t using s on s.g = t.g and s.g < 7 when matched and t.k > 1 then update set v = t.v + s.w output inserted.k;").ExecuteReader())
        {
            var written = new List<int>();
            while (rows.Read())
                written.Add(rows.GetInt32(0));
            AreEqual("2 4 5 7 8", string.Join(' ', written.Order()));
        }
        AreEqual("1:5 2:6 3:0 4:10 5:6 6:0 7:10 8:6 9:0 70:7", simulation.ExecuteScalar("select string_agg(concat(k, ':', v), ' ') within group (order by k) from t"));
        _ = simulation.AssertSqlError("merge t using (values (1), (1)) s (g) on s.g = t.g when matched then update set v = 1;", 8672);
        _ = simulation.AssertSqlError("merge t using (values (1), (1)) s (g) on s.g = t.g when matched then update set g = t.g + 10;", 8672);
    }

    /// <summary>
    /// Of the source rows matching one target row, each picks a WHEN MATCHED
    /// clause of its own, so a row the first declines is the next one's to act
    /// on; two that act are Msg 8672, unless both delete the row, which goes
    /// once, by the first (probed 2026-12-26 against SQL Server 2025, over the
    /// 3,000 random MERGEs of a comparison too).
    /// </summary>
    [TestMethod]
    [DataRow("when matched and s.n = 2 then update set v = 10 + s.n", "1:12 2:0 9:0")]
    [DataRow("when matched and s.n = 1 then update set v = 10 + s.n", "1:11 2:0 9:0")]
    [DataRow("when matched and t.v = s.n - 1 then update set v = 10 + s.n", "1:11 2:0 9:0")]
    [DataRow("when matched and s.n = 2 then update set v = 12 when not matched by source then update set v = -1", "1:12 2:0 9:-1")]
    [DataRow("when matched and s.n = 2 then delete", "2:0 9:0")]
    [DataRow("when matched then delete", "9:0")]
    [DataRow("when matched then delete when not matched then insert values (s.id, s.n)", "3:7 9:0")]
    [DataRow("when matched and s.n = 99 then delete when not matched then insert values (s.id, s.n)", "1:0 2:0 3:7 9:0")]
    [DataRow("when matched then update set v = 10 + s.n", null)]
    [DataRow("when matched and s.n = 1 then update set v = 11 when matched then delete", null)]
    public void SourceRowsMatchingOne_EachPickAClause(string clauses, string? expected)
    {
        foreach (var key in (string[])["", ", primary key (id)", ", index ix (id)"])
        {
            var simulation = new Simulation();
            _ = simulation.ExecuteNonQuery($"create table t (id int not null, v int not null{key}); insert t values (1, 0), (2, 0), (9, 0); create table s (k int identity primary key, id int, n int); insert s values (1, 1), (1, 2), (2, 5), (3, 7)");
            var merge = $"merge t using s on s.id = t.id {clauses};";
            if (expected is null)
                _ = simulation.AssertSqlError(merge, 8672);
            else
                AreEqual(expected, simulation.ExecuteScalar(merge + " select string_agg(concat(id, ':', v), ' ') within group (order by id) from t"), key);
        }
    }

    /// <summary>What a capped MERGE leaves out raises nothing, and a row deleted is reported for the first source row to match it.</summary>
    [TestMethod]
    public void SourceRowsMatchingOne_UnderATopAndInOutput()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int not null primary key, v int not null); insert t values (1, 0), (2, 0); create table s (k int identity primary key, id int, n int); insert s values (1, 1), (1, 2), (2, 5)");
        AreEqual("1:1 2:0", simulation.ExecuteScalar("merge top (1) t using s on s.id = t.id when matched then update set v = s.n; select string_agg(concat(id, ':', v), ' ') within group (order by id) from t"));
        AreEqual("1:1 2:5", simulation.ExecuteScalar("declare @o table (id int, n int); merge t using s on s.id = t.id when matched then delete output deleted.id, s.n into @o; select string_agg(concat(id, ':', n), ' ') within group (order by id) from @o"));
    }

    /// <summary>A write that changes what the ON reads, a rowversion or by way of a subquery or a function, hides no second match from it.</summary>
    [TestMethod]
    [DataRow("(select rv, n from t cross join (values (1), (2)) x (n)) s on t.rv = s.rv")]
    [DataRow("(values (1), (2)) s (n) on t.g = 7 and exists (select 1 from t x where x.id = t.id and x.v = 0)")]
    [DataRow("(values (1), (2)) s (n) on t.g = 7 and dbo.f(t.id) = 0")]
    public void RowTheWriteHidesFromTheOn_IsStillMatchedTwice(string source)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int not null primary key, g int not null, v int not null, rv rowversion, index ig (g), index ir (rv)); insert t (id, g, v) values (1, 7, 0)",
            "create function f (@id int) returns int as begin return (select v from t where id = @id) end");
        _ = simulation.AssertSqlError($"merge t using {source} when matched then update set v = s.n;", 8672);
    }

    // Probed 2026-12-26 against SQL Server 2025, with and without an OUTPUT the client reads as it comes.
    [TestMethod]
    [DataRow("using (values (6), (5)) s (id) on 1 = 0 when not matched then insert values (s.id, s.id) when not matched by source then delete", "5:5 6:6")]
    [DataRow("using (values (9)) s (id) on t.id = s.id when not matched then insert values (s.id, 7) when not matched by source then delete", "9:7")]
    [DataRow("using (values (5), (9)) s (id) on t.id = s.id when matched then update set u = 7 when not matched then insert values (s.id, 5) when not matched by source then delete", "5:7 9:5")]
    [DataRow("using (values (5), (6)) s (id) on t.id = s.id when matched and s.id = 5 then delete when matched then update set id = 5", "5:7")]
    [DataRow("using (values (9), (6)) s (id) on t.id = s.id when matched then delete when not matched then insert values (s.id, 7)", "5:5 9:7")]
    public void KeyOfARowItDeletes_IsFreeForAnother(string merge, string rows)
    {
        foreach (var keys in new[] { "id int primary key, u int unique", "id int primary key nonclustered, u int, index ux unique clustered (u)", "id int unique, u int, k as (u * 2) unique" })
        {
            foreach (var output in new[] { "", " output $action" })
            {
                var simulation = new Simulation();
                _ = simulation.ExecuteNonQuery($"create table t ({keys}); insert t (id, u) values (6, 7), (5, 5)");
                using (var reader = simulation.ExecuteReader($"merge t {merge.Replace("insert values", "insert (id, u) values", StringComparison.Ordinal)}{output};"))
                {
                    while (reader.Read())
                    {
                    }
                }
                AreEqual(rows, simulation.ExecuteScalar("select string_agg(concat(id, ':', u), ' ') within group (order by id) from t"));
            }
        }
    }

    /// <summary><c>$action</c> reads anywhere in an <c>OUTPUT</c> list's expressions, undelimited (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("'a' + $action", "aDELETE,aINSERT,aUPDATE")]
    [DataRow("case when $action = 'INSERT' then 'i' else lower($action) end", "delete,i,update")]
    [DataRow("iif($ACTION = N'INSERT', 'new', $action)", "DELETE,new,UPDATE")]
    [DataRow("concat($action, coalesce(inserted.id, deleted.id))", "DELETE3,INSERT7,UPDATE1")]
    [DataRow("case $action when 'DELETE' then 'd' end", "d")]
    [DataRow("case when $action like 'I%' and inserted.id > 3 then 'big' else substring($action, 1, 1) end", "big,D,U")]
    public void Action_InsideAnExpression(string item, string expected)
    {
        const string Merge = "merge t using (values (1), (7)) s(id) on t.id = s.id when matched then update set v = 10 when not matched then insert values (s.id, 5) when not matched by source and t.id = 3 then delete";
        const string Table = "create table t (id int primary key, v int); insert t values (1, 1), (2, 2), (3, 3); create table o (a nvarchar(20)); ";
        const string Read = "; select string_agg(a, ',') within group (order by a) from o";
        AreEqual(expected, new Simulation().ExecuteScalar($"{Table}{Merge} output {item} into o{Read}"));
        AreEqual(expected, new Simulation().ExecuteScalar($"{Table}insert o select a from ({Merge} output {item}) x(a){Read}"));
    }

    [TestMethod]
    [DataRow("merge t using (select 1 i) s on t.id = s.i when matched then delete output upper([$action]);")]
    [DataRow("merge t using (select 1 i) s on t.id = s.i when matched and $action = 'x' then delete;")]
    [DataRow("delete t output upper($action)")]
    public void Action_ElsewhereIsAColumnsName(string sql)
        => _ = new Simulation().AssertSqlError("create table t (id int); " + sql, 207);

    /// <summary>
    /// In a NOT MATCHED clause a bare name is the source's, though the target
    /// has a column of that name too (probed 2026-12-28 against SQL Server
    /// 2025); it read the target's, a NULL there being no such row.
    /// </summary>
    [TestMethod]
    [DataRow("using src as s on t.k = s.k when not matched then insert (k, e) values (k, e)", "1:6")]
    [DataRow("using (values (1, 6)) s (k, e) on t.k = s.k when not matched by target then insert values (k, e)", "1:6")]
    [DataRow("using (select k, e + 1 e from src) s on t.k = s.k when matched then update set e = s.e when not matched then insert (k, e) values (k, e)", "1:7")]
    [DataRow("using src as s on t.k = s.k when not matched and e = 6 then insert (k, e) values (e, k)", "6:1")]
    [DataRow("using src as s on t.k = s.k when not matched and e = 7 then insert (k, e) values (k, e)", "")]
    [DataRow("using src as s on t.k = s.k when not matched then insert (k, e) values (k, (select max(x.e) + s.e from src x where x.k = s.k))", "1:12")]
    public void NotMatched_BareNameIsTheSources(string clauses, string expected)
        => Assert.AreEqual(expected, new Simulation().ExecuteBatchesScalar(
            "create table c (k int primary key, e int); create table src (k int, e int); insert src values (1, 6)",
            $"merge c as t {clauses};",
            "select isnull(string_agg(concat(k, ':', e), ','), '') from c"));

    /// <summary>
    /// A target's alias hides its own name, which the source may then go by
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("merge t as u using u as t on t.id = u.id when matched then delete", "3:3")]
    [DataRow("merge t as a using u as t on a.id = t.id when matched then update set v = t.v + 1", "1:11,2:21,3:3")]
    [DataRow("merge t as a using u as t on a.id = t.id when not matched then insert values (t.id, 8)", "1:1,2:2,3:3,4:8")]
    [DataRow("merge t as a using (select id, v from u) as t on a.id = t.id and t.v > 10 when matched and t.v > 15 then update set v = t.v", "1:1,2:20,3:3")]
    [DataRow("merge t as a using u as t on a.id = t.id when not matched by source then delete", "1:1,2:2")]
    [DataRow("merge t as a using u as t on a.id = t.id when matched then update set v = (select max(x.v) from u x where x.id <= t.id)", "1:10,2:20,3:3")]
    [DataRow("merge w as a using u as w on a.id = w.id when matched then update set v = w.v", "1:10,2:20,3:3")]
    public void SourceNamedAsTheTargetsTable_IsTheSource(string merge, string expected)
        => Assert.AreEqual(expected, new Simulation().ExecuteBatchesScalar(
            "create table t (id int primary key, v int); create table u (id int primary key, v int); insert t values (1, 1), (2, 2), (3, 3); insert u values (1, 10), (2, 20), (4, 40)",
            "create view w as select id, v from t",
            merge + ";",
            "select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));

    /// <summary>
    /// A MERGE into a synonym knows its target by the synonym's name, leaving
    /// the table's own to a source (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("merge st using u on st.id = u.id when not matched then insert values (u.id, u.v) when matched then update set v = st.v + u.v;", "1:11,2:20")]
    [DataRow("merge dbo.st using u as t on st.id = t.id when matched then update set st.v = t.v when not matched then insert values (t.id, t.v);", "1:10,2:20")]
    [DataRow("merge st as x using u as st on x.id = st.id when matched then update set v = st.v;", "1:10")]
    public void Merge_IntoASynonym_IsKnownByItsName(string merge, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key, v int); create table u (id int, v int); insert t values (1, 1); insert u values (1, 10), (2, 20)");
        _ = simulation.ExecuteNonQuery("create synonym st for t");
        _ = simulation.ExecuteNonQuery(merge);
        AreEqual(expected, simulation.ExecuteScalar("select string_agg(concat(id, ':', v), ',') within group (order by id) from t"));
    }
}
