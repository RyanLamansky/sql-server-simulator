using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// T-SQL cursors: DECLARE … CURSOR / OPEN / FETCH / CLOSE / DEALLOCATE,
/// the STATIC / KEYSET / DYNAMIC sensitivity model, scroll fetches,
/// <c>@@FETCH_STATUS</c> / <c>@@CURSOR_ROWS</c> / <c>CURSOR_STATUS</c>, and
/// positioned <c>WHERE CURRENT OF</c> DML. Behavior probed against SQL Server
/// 2025. A cursor is session-scoped, so each lifecycle runs as one batch
/// string on a single connection.
/// </summary>
[TestClass]
public sealed class CursorTests
{
    private const string Seed =
        "create table t (id int primary key, name varchar(20)); " +
        "insert t values (1,'a'),(2,'b'),(3,'c');";

    [TestMethod]
    public void ForwardLoop_AccumulatesAllRowsInOrder()
        => AreEqual("1:a;2:b;3:c;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;
            while @@fetch_status = 0
            begin
              set @log = @log + convert(varchar, @id) + ':' + @name + ';';
              fetch next from c into @id, @name;
            end
            close c; deallocate c;
            select @log
            """));

    [TestMethod]
    public void FetchPastEnd_FetchStatusIsMinusOne()
        => AreEqual(-1, ExecuteScalar<int>(Seed + """
            declare @id int, @name varchar(20);
            declare c cursor for select id, name from t;
            open c;
            while @@fetch_status = 0 fetch next from c into @id, @name;
            select @@fetch_status
            """));

    [TestMethod]
    public void FetchPastEnd_VariablesRetainLastFetchedValue()
        => AreEqual(3, ExecuteScalar<int>(Seed + """
            declare @id int, @name varchar(20);
            declare c cursor for select id, name from t order by id;
            open c;
            while @@fetch_status = 0 fetch next from c into @id, @name;
            select @id
            """));

    [TestMethod]
    public void CursorRows_Static_ReturnsRowCount()
        => AreEqual(3, ExecuteScalar<int>(Seed + """
            declare c cursor static for select id from t;
            open c;
            select @@cursor_rows
            """));

    [TestMethod]
    public void CursorRows_Dynamic_ReturnsMinusOne()
        => AreEqual(-1, ExecuteScalar<int>(Seed + """
            declare c cursor dynamic for select id from t;
            open c;
            select @@cursor_rows
            """));

    [TestMethod]
    public void OpenUndeclaredCursor_RaisesMsg16916()
        => new Simulation().AssertSqlError("open nope", 16916,
            "A cursor with the name 'nope' does not exist.");

    [TestMethod]
    public void DuplicateDeclare_RaisesMsg16915()
        => new Simulation().AssertSqlError(Seed + """
            declare dup cursor for select id from t;
            declare dup cursor for select id from t;
            """, 16915, "A cursor with the name 'dup' already exists.");

    [TestMethod]
    public void OpenAlreadyOpen_RaisesMsg16905()
        => new Simulation().AssertSqlError(Seed + """
            declare c cursor for select id from t;
            open c; open c;
            """, 16905, "The cursor is already open.");

    [TestMethod]
    public void CloseNotOpen_RaisesMsg16917()
        => new Simulation().AssertSqlError(Seed + """
            declare c cursor for select id from t;
            close c;
            """, 16917, "Cursor is not open.");

    [TestMethod]
    public void FetchNotOpen_RaisesMsg16917()
        => new Simulation().AssertSqlError(Seed + """
            declare @v int;
            declare c cursor for select id from t;
            fetch next from c into @v;
            """, 16917, "Cursor is not open.");

    [TestMethod]
    public void FetchIntoColumnCountMismatch_RaisesMsg16924()
        => new Simulation().AssertSqlError(Seed + """
            declare @only int;
            declare c cursor for select id, name from t;
            open c;
            fetch next from c into @only;
            """, 16924, "Cursorfetch: The number of variables declared in the INTO list must match that of selected columns.");

    [TestMethod]
    public void DeallocateUndeclared_RaisesMsg16916()
        => new Simulation().AssertSqlError("deallocate nope", 16916,
            "A cursor with the name 'nope' does not exist.");

    [TestMethod]
    public void ScrollFetch_AllDirections()
        => AreEqual("3|1|2|1|3", ExecuteScalar(Seed + """
            declare @s int, @log varchar(50) = '';
            declare c cursor scroll for select id from t order by id;
            open c;
            fetch last from c into @s;        set @log = convert(varchar,@s);
            fetch first from c into @s;       set @log = @log + '|' + convert(varchar,@s);
            fetch absolute 2 from c into @s;  set @log = @log + '|' + convert(varchar,@s);
            fetch prior from c into @s;       set @log = @log + '|' + convert(varchar,@s);
            fetch relative 2 from c into @s;  set @log = @log + '|' + convert(varchar,@s);
            close c; deallocate c;
            select @log
            """));

    [TestMethod]
    public void ScrollFetchOnForwardOnlyCursor_RaisesMsg16925()
        => new Simulation().AssertSqlError(Seed + """
            declare @v int;
            declare c cursor forward_only for select id from t;
            open c;
            fetch absolute 2 from c into @v;
            """, 16925, "The fetch type Absolute cannot be used with dynamic cursors.");

    [TestMethod]
    public void StaticCursor_ImmuneToColumnChangeMidLoop()
        => AreEqual("a;b;c;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor static for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;
            update t set name = 'CHANGED' where id = 2;
            while @@fetch_status = 0
            begin
              set @log = @log + @name + ';';
              fetch next from c into @id, @name;
            end
            select @log
            """));

    [TestMethod]
    public void DynamicCursor_SeesColumnChangeMidLoop()
        => AreEqual("a;CHANGED;c;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor dynamic for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;
            update t set name = 'CHANGED' where id = 2;
            while @@fetch_status = 0
            begin
              set @log = @log + @name + ';';
              fetch next from c into @id, @name;
            end
            select @log
            """));

    [TestMethod]
    public void DynamicCursor_SkipsRowDeletedAhead()
        => AreEqual("1;3;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor dynamic for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;
            delete t where id = 2;
            while @@fetch_status = 0
            begin
              set @log = @log + convert(varchar,@id) + ';';
              fetch next from c into @id, @name;
            end
            select @log
            """));

    [TestMethod]
    public void DynamicCursor_SeesRowInsertedAhead()
        => AreEqual("1;2;3;9;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor dynamic for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;
            insert t values (9, 'i');
            while @@fetch_status = 0
            begin
              set @log = @log + convert(varchar,@id) + ';';
              fetch next from c into @id, @name;
            end
            select @log
            """));

    [TestMethod]
    public void KeysetCursor_SeesColumnChangeButNotInsert()
        => AreEqual("a;K2;c;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor keyset for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;
            update t set name = 'K2' where id = 2;
            insert t values (9, 'i');
            while @@fetch_status = 0
            begin
              set @log = @log + @name + ';';
              fetch next from c into @id, @name;
            end
            select @log
            """));

    [TestMethod]
    public void KeysetCursor_DeletedMember_FetchStatusMinusTwo()
        => AreEqual(-2, ExecuteScalar<int>(Seed + """
            declare @id int, @name varchar(20);
            declare c cursor keyset for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;   -- id 1
            delete t where id = 2;
            fetch next from c into @id, @name;   -- keyset member 2, now deleted
            select @@fetch_status
            """));

    [TestMethod]
    public void CursorStatus_OpenReturnsOne()
        => AreEqual((short)1, ExecuteScalar<short>(Seed + """
            declare c cursor for select id from t;
            open c;
            select cursor_status('global', 'c')
            """));

    [TestMethod]
    public void CursorStatus_NonexistentReturnsMinusThree()
        => AreEqual((short)-3, ExecuteScalar<short>("select cursor_status('local', 'ghost')"));

    [TestMethod]
    public void WhereCurrentOf_UpdatesPositionedRow()
        => AreEqual("POS", new Simulation().ExecuteScalar(Seed + """
            declare @id int;
            declare c cursor for select id from t order by id;
            open c;
            fetch next from c into @id;        -- on id 1
            fetch next from c into @id;        -- on id 2
            update t set name = 'POS' where current of c;
            close c; deallocate c;
            select name from t where id = 2
            """));

    [TestMethod]
    public void WhereCurrentOf_DeletesPositionedRow()
        => AreEqual(0, ExecuteScalar<int>(Seed + """
            declare @id int;
            declare c cursor for select id from t order by id;
            open c;
            fetch next from c into @id;        -- on id 1
            delete from t where current of c;
            close c; deallocate c;
            select count(*) from t where id = 1
            """));

    [TestMethod]
    public void WhereCurrentOf_ReadOnlyStaticCursor_RaisesMsg16929()
        => new Simulation().AssertSqlError(Seed + """
            declare @id int;
            declare c cursor static for select id from t order by id;
            open c;
            fetch next from c into @id;
            update t set name = 'x' where current of c;
            """, 16929, "The cursor is READ ONLY.");

    [TestMethod]
    public void WhereCurrentOf_BeforeAnyFetch_RaisesMsg16931()
        => new Simulation().AssertSqlError(Seed + """
            declare c cursor for select id from t order by id;
            open c;
            update t set name = 'x' where current of c;
            """, 16931, "There are no rows in the current fetch buffer.");

    [TestMethod]
    public void DeallocateWhileOpen_IsAllowed()
        => AreEqual((short)-3, ExecuteScalar<short>(Seed + """
            declare c cursor for select id from t;
            open c;
            deallocate c;
            select cursor_status('local', 'c')
            """));

    [TestMethod]
    public void NonUpdatableQuery_ForcedToStaticEvenWhenDynamicRequested()
        => AreEqual(1, ExecuteScalar<int>(Seed + """
            declare c cursor dynamic for select count(*) from t;
            open c;
            select @@cursor_rows
            """));

    /// <summary>
    /// Cursor variables are modeled — see CursorBreadthTests for the full
    /// lifecycle. A bare DECLARE registers an unallocated slot.
    /// </summary>
    [TestMethod]
    public void CursorVariable_DeclareRegistersUnallocatedSlot()
        => AreEqual((short)-2, ExecuteScalar<short>("declare @c cursor; select cursor_status('variable','@c')"));

    [TestMethod]
    public void JoinCursor_ForwardLoopOverMultipleSources()
        => AreEqual("x-p;x-r;y-q;", new Simulation().ExecuteScalar("""
            create table a (id int primary key, name varchar(20));
            create table b (id int primary key, a_id int, tag varchar(20));
            insert a values (1,'x'),(2,'y');
            insert b values (10,1,'p'),(11,2,'q'),(12,1,'r');
            declare @name varchar(20), @tag varchar(20), @log varchar(200) = '';
            declare c cursor for
              select a.name, b.tag from a join b on b.a_id = a.id order by a.name, b.tag;
            open c;
            fetch next from c into @name, @tag;
            while @@fetch_status = 0
            begin
              set @log = @log + @name + '-' + @tag + ';';
              fetch next from c into @name, @tag;
            end
            close c; deallocate c;
            select @log
            """));

    [TestMethod]
    public void ReopenAfterClose_RestartsFromFirstRow()
        => AreEqual(1, ExecuteScalar<int>(Seed + """
            declare @id int;
            declare c cursor for select id from t order by id;
            open c; fetch next from c into @id; fetch next from c into @id;  -- on id 2
            close c;
            open c; fetch next from c into @id;                              -- back to id 1
            select @id
            """));

    [TestMethod]
    public void NestedCursors_InnerLoopsPerOuterRow()
        => AreEqual("1/10;1/12;2/11;", new Simulation().ExecuteScalar("""
            create table a (id int primary key);
            create table b (id int primary key, a_id int);
            insert a values (1),(2);
            insert b values (10,1),(11,2),(12,1);
            declare @ai int, @bi int, @log varchar(200) = '';
            declare outer_c cursor for select id from a order by id;
            open outer_c; fetch next from outer_c into @ai;
            while @@fetch_status = 0
            begin
              declare inner_c cursor for select id from b where a_id = @ai order by id;
              open inner_c; fetch next from inner_c into @bi;
              while @@fetch_status = 0
              begin
                set @log = @log + convert(varchar,@ai) + '/' + convert(varchar,@bi) + ';';
                fetch next from inner_c into @bi;
              end
              close inner_c; deallocate inner_c;
              fetch next from outer_c into @ai;
            end
            close outer_c; deallocate outer_c;
            select @log
            """));

    [TestMethod]
    public void CursorOverTempTable_ForwardLoop()
        => AreEqual("a;b;", new Simulation().ExecuteScalar("""
            create table #tmp (id int primary key, v varchar(10));
            insert #tmp values (1,'a'),(2,'b');
            declare @id int, @v varchar(10), @log varchar(100) = '';
            declare c cursor for select id, v from #tmp order by id;
            open c; fetch next from c into @id, @v;
            while @@fetch_status = 0
            begin
              set @log = @log + @v + ';';
              fetch next from c into @id, @v;
            end
            close c; deallocate c;
            select @log
            """));

    [TestMethod]
    public void CursorOverUnion_ForcedStaticWithCount()
        => AreEqual(4, ExecuteScalar<int>(Seed + """
            declare c cursor for select id from t union select 99;
            open c;
            select @@cursor_rows
            """));

    [TestMethod]
    public void KeysetCursor_KeyColumnChanged_FetchStatusMinusTwo()
        => AreEqual(-2, ExecuteScalar<int>(Seed + """
            declare @id int, @name varchar(20);
            declare c cursor keyset for select id, name from t order by id;
            open c;
            fetch next from c into @id, @name;     -- id 1
            update t set id = 99 where id = 2;     -- key of not-yet-fetched member changes
            fetch next from c into @id, @name;     -- keyset member 2 no longer found
            select @@fetch_status
            """));

    [TestMethod]
    public void DerivedTableCursor_ForwardLoop()
        => AreEqual("2;4;6;", new Simulation().ExecuteScalar(Seed + """
            declare @d int, @log varchar(200) = '';
            declare c cursor for
              select doubled from (select id * 2 as doubled from t) s order by doubled;
            open c;
            fetch next from c into @d;
            while @@fetch_status = 0
            begin
              set @log = @log + convert(varchar, @d) + ';';
              fetch next from c into @d;
            end
            select @log
            """));

    [TestMethod]
    public void FetchAbsoluteZero_PositionsBeforeFirst()
        => AreEqual(-1, ExecuteScalar<int>(Seed + """
            declare @id int;
            declare c cursor scroll for select id from t order by id;
            open c;
            fetch absolute 0 from c into @id;
            select @@fetch_status
            """));

    [TestMethod]
    public void FetchAbsoluteNegative_CountsFromEnd()
        => AreEqual(3, ExecuteScalar<int>(Seed + """
            declare @id int;
            declare c cursor scroll for select id from t order by id;
            open c;
            fetch absolute -1 from c into @id;
            select @id
            """));

    [TestMethod]
    public void FetchAbsolute_VariableOffset()
        => AreEqual(2, ExecuteScalar<int>(Seed + """
            declare @id int, @n int = 2;
            declare c cursor scroll for select id from t order by id;
            open c;
            fetch absolute @n from c into @id;
            select @id
            """));

    [TestMethod]
    public void OrderByDesc_LoopDescends()
        => AreEqual("3;2;1;", new Simulation().ExecuteScalar(Seed + """
            declare @id int, @log varchar(100) = '';
            declare c cursor for select id from t order by id desc;
            open c; fetch next from c into @id;
            while @@fetch_status = 0
            begin
              set @log = @log + convert(varchar,@id) + ';';
              fetch next from c into @id;
            end
            select @log
            """));

    [TestMethod]
    public void CursorInProcedureBody_LoopsOverRows()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, name varchar(20)); insert t values (1,'a'),(2,'b'),(3,'c')",
            """
            create procedure cproc as
            begin
              declare @id int, @log varchar(100) = '';
              declare c cursor for select id from t order by id;
              open c; fetch next from c into @id;
              while @@fetch_status = 0
              begin
                set @log = @log + convert(varchar,@id) + ';';
                fetch next from c into @id;
              end
              close c; deallocate c;
              select @log;
            end
            """);
        AreEqual("1;2;3;", sim.ExecuteScalar("exec cproc"));
    }

    [TestMethod]
    public void CursorOverView_ForwardLoopReturnsCorrectRows()
    {
        // A view source isn't a direct single base table, so the cursor is
        // forced to STATIC (see MultiSourceCursor_ForcedStatic_KnownDivergence) —
        // but the rowset is still correct. The view excludes id 2.
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (id int primary key, name varchar(20)); insert t values (1,'a'),(2,'b'),(3,'c')",
            "create view v as select id, name from t where id <> 2");
        AreEqual("a;c;", sim.ExecuteScalar("""
            declare @id int, @name varchar(20), @log varchar(100) = '';
            declare c cursor for select id, name from v order by id;
            open c; fetch next from c into @id, @name;
            while @@fetch_status = 0
            begin
              set @log = @log + @name + ';';
              fetch next from c into @id, @name;
            end
            close c; deallocate c;
            select @log
            """));
    }

    private const string NoKeySeed =
        "create table h (id int not null, name varchar(20) not null); " +
        "insert h values (1,'a'),(2,'b'),(3,'c');";

    /// <summary>
    /// A clustered index and no key constraint: the table carries the row
    /// locator KEYSET needs, so the cursor stays KEYSET, while
    /// <c>CursorUniqueKeyOrdinals</c> finds no PK / UNIQUE and membership falls
    /// back to the row's stable <c>(page, slot)</c> address. That pairing is
    /// what the address-identity tests below exercise.
    /// </summary>
    private const string ClusteredNoConstraintSeed =
        "create table h (id int not null, name varchar(20) not null); " +
        "create clustered index ix_h on h (id); " +
        "insert h values (1,'a'),(2,'b'),(3,'c');";

    /// <summary>
    /// A keyless heap has nothing for a keyset to key on, so real converts the
    /// cursor to a read-only snapshot: membership <em>and</em> values freeze at
    /// OPEN, so a mid-loop UPDATE doesn't show through.
    /// </summary>
    [TestMethod]
    public void KeysetCursor_NoUniqueKeyHeap_ConvertsToFrozenSnapshot()
        => AreEqual("a;b;c;", new Simulation().ExecuteScalar(NoKeySeed + """
            declare @id int, @name varchar(20), @log varchar(200) = '';
            declare c cursor keyset for select id, name from h order by id;
            open c; fetch next from c into @id, @name;
            update h set name = 'NEW' where id = 2;        -- invisible to the snapshot
            while @@fetch_status = 0
            begin
              set @log = @log + @name + ';';
              fetch next from c into @id, @name;
            end
            close c; deallocate c;
            select @log
            """));

    /// <summary>The converted cursor is read-only, so positioned DML — UPDATE
    /// or DELETE — is Msg 16929.</summary>
    [TestMethod]
    [DataRow("update h set name = 'POS' where current of c")]
    [DataRow("delete h where current of c")]
    public void WhereCurrentOf_NoUniqueKeyHeap_IsReadOnly(string positioned)
        => AssertSqlError(NoKeySeed + $"""
            declare @id int;
            declare c cursor for select id from h order by id;
            open c;
            fetch next from c into @id;        -- id 1
            fetch next from c into @id;        -- id 2 (positioned)
            {positioned};
            select 1
            """, 16929, "The cursor is READ ONLY.");

    [TestMethod]
    public void WhereCurrentOf_AddressIdentityKeyset_UpdatesPositionedRow()
        => AreEqual("POS", new Simulation().ExecuteScalar(ClusteredNoConstraintSeed + """
            declare @id int;
            declare c cursor keyset for select id from h order by id;
            open c;
            fetch next from c into @id;        -- id 1
            fetch next from c into @id;        -- id 2 (positioned)
            update h set name = 'POS' where current of c;
            close c; deallocate c;
            select name from h where id = 2
            """));

    [TestMethod]
    public void WhereCurrentOf_AddressIdentityKeyset_DeletesPositionedRow()
        => AreEqual(2, ExecuteScalar<int>(ClusteredNoConstraintSeed + """
            declare @id int;
            declare c cursor keyset for select id from h order by id;
            open c;
            fetch next from c into @id;
            fetch next from c into @id;
            delete h where current of c;
            close c; deallocate c;
            select count(*) from h
            """));

    /// <summary>
    /// Force the UPDATE to forward (new name longer than old) — the cursor
    /// must still find the row by its stable address on re-fetch.
    /// </summary>
    [TestMethod]
    public void ForwardedUpdate_PreservesRowAddressForCursorRefetch()
        => AreEqual("AAA", new Simulation().ExecuteScalar(ClusteredNoConstraintSeed + """
            declare @id int, @name varchar(20);
            declare c cursor keyset for select id, name from h order by id;
            open c;
            fetch next from c into @id, @name;        -- id 1
            update h set name = replicate('A', 20) where id = 1;   -- grows the row → forward
            update h set name = 'AAA' where id = 1;               -- second update on the same (now-forwarded) row
            fetch first from c into @id, @name;
            select @name
            """));

    [TestMethod]
    public void FetchWithoutInto_YieldsSingleRowResultSet()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, name varchar(20)); insert t values (1,'a'),(2,'b')");
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("declare c cursor for select id, name from t order by id; open c").ExecuteNonQuery();
        using var reader = conn.CreateCommand("fetch next from c").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        AreEqual("a", reader.GetString(1));
        IsFalse(reader.Read());
    }

    /// <summary>
    /// Naming a sensitivity implies SCROLL — probe-confirmed for DYNAMIC as
    /// well as STATIC / KEYSET, so <c>DECLARE c CURSOR DYNAMIC</c> scrolls
    /// backwards without the SCROLL keyword.
    /// </summary>
    [TestMethod]
    [DataRow("dynamic")]
    [DataRow("static")]
    [DataRow("keyset")]
    [DataRow("scroll dynamic")]
    public void NamedSensitivity_ScrollsWithoutTheScrollKeyword(string declaration)
        => AreEqual(1, new Simulation().ExecuteScalar($"""
            create table t (id int primary key);
            insert t values (1), (2), (3);
            declare c cursor {declaration} for select id from t order by id;
            open c;
            declare @i int;
            fetch next from c into @i;
            fetch next from c into @i;
            fetch prior from c into @i;
            select @i;
            close c;
            deallocate c;
            """));

    /// <summary>
    /// A dynamic cursor walks FIRST / LAST / PRIOR / RELATIVE over the live
    /// set. RELATIVE is legal here — only ABSOLUTE isn't, since there is no
    /// stable ordinal to position by. Probe-confirmed.
    /// </summary>
    [TestMethod]
    [DataRow("fetch last from c into @i", 4)]
    [DataRow("fetch first from c into @i", 1)]
    [DataRow("fetch relative 2 from c into @i", 3)]
    [DataRow("fetch relative -1 from c into @i", 1)]
    [DataRow("fetch relative 0 from c into @i", 1)]
    public void DynamicCursor_SupportsEveryDirectionButAbsolute(string fetch, int expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"""
            create table t (id int primary key);
            insert t values (1), (2), (3), (4);
            declare c cursor dynamic for select id from t order by id;
            open c;
            declare @i int;
            fetch next from c into @i;
            {fetch};
            select @i;
            close c;
            deallocate c;
            """));

    /// <summary>
    /// Walking past the start leaves the cursor before the first row with
    /// <c>@@FETCH_STATUS</c> -1, and a following NEXT returns to the first row.
    /// Probe-confirmed.
    /// </summary>
    [TestMethod]
    public void DynamicCursor_PriorPastStart_ReportsNoRowThenResumes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key);
            insert t values (1), (2), (3);
            """);
        AreEqual("1/-1", sim.ExecuteScalar("""
            declare c cursor dynamic for select id from t order by id;
            open c;
            declare @i int;
            fetch next from c into @i;
            fetch prior from c into @i;
            select cast(@i as varchar(9)) + '/' + cast(@@fetch_status as varchar(4));
            close c;
            deallocate c;
            """));
    }

    /// <summary>
    /// A cursor that names no sensitivity is forward-only, and a scrolling
    /// direction there raises Msg 16911 — whose wording differs from the
    /// dynamic-cursor Msg 16925 in both prefix and casing. ABSOLUTE is checked
    /// first, so it reports 16925 even on a forward-only cursor. All
    /// probe-confirmed verbatim.
    /// </summary>
    [TestMethod]
    [DataRow("", "prior", 16911, "fetch: The fetch type prior cannot be used with forward only cursors.")]
    [DataRow("", "last", 16911, "fetch: The fetch type last cannot be used with forward only cursors.")]
    [DataRow("", "relative 2", 16911, "fetch: The fetch type relative cannot be used with forward only cursors.")]
    [DataRow("forward_only dynamic", "first", 16911, "fetch: The fetch type first cannot be used with forward only cursors.")]
    [DataRow("", "absolute 2", 16925, "The fetch type Absolute cannot be used with dynamic cursors.")]
    [DataRow("dynamic", "absolute 2", 16925, "The fetch type Absolute cannot be used with dynamic cursors.")]
    public void NonScrollableFetch_RaisesTheDirectionsOwnError(string declaration, string fetch, int error, string message)
        => new Simulation().AssertSqlError($"""
            create table t (id int primary key);
            insert t values (1), (2), (3);
            declare c cursor {declaration} for select id from t order by id;
            open c;
            declare @i int;
            fetch {fetch} from c into @i;
            """, error, message);

    [TestMethod]
    [DataRow("select 1\nopen nope", 1)]
    [DataRow("select 1\n\nfetch next from nope", 1)]
    [DataRow("select 1\nclose nope", 2)]
    [DataRow("select 1\ndeallocate nope", 2)]
    [DataRow("open nope", 0)]
    [DataRow("declare @i int\nopen nope", 0)]
    [DataRow("declare @i int = 1\nopen nope", 1)]
    [DataRow("print 1\nbegin\nopen nope\nend", 1)]
    [DataRow("print 1\nwhile 1 = 1 begin\nopen nope\nbreak\nend", 2)]
    [DataRow("declare @x cursor\nselect 1\n\nopen @x", 2)]
    public void UndeclaredCursor_Msg16916_Line(string batch, int line)
        // OPEN and FETCH report the line of the statement that ran before
        // them — 0 when none did, a bare BEGIN and a DECLARE initializing
        // nothing not counting — and CLOSE and DEALLOCATE their own (probed
        // 2026-09-29 against SQL Server 2025).
        => AreEqual(line, new Simulation().AssertSqlError(batch, batch.Contains("@x", StringComparison.Ordinal) ? 16950 : 16916).LineNumber);

    /// <summary>After a failed statement, an OPEN or FETCH missing its cursor
    /// reports its own line (probed 2026-09-29 against SQL Server 2025).</summary>
    [TestMethod]
    public void UndeclaredCursor_AfterAFailedStatement_ReportsItsOwnLine()
    {
        var ex = new Simulation().AssertSqlError("select 1\nopen nope\n\n\nopen nope2", 16916);
        AreEqual(1, ex.Errors[0].LineNumber);
        AreEqual(5, ex.Errors[1].LineNumber);
    }
    // ---- probed 2026-10-02 against SQL Server 2025 ----

    private static Simulation FourRows()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, v varchar(10)); insert t values (1, 'a'), (2, 'b'), (3, 'c'), (4, 'd')");
        return sim;
    }

    [TestMethod]
    public void RefusedFetch_ReadsFetchStatusMinusOne()
    {
        var sim = FourRows();
        _ = sim.ExecuteNonQuery("create table r (s int)");
        _ = sim.AssertSqlError("declare c cursor for select id from t; open c; fetch next from c; fetch prior from c; insert r select @@fetch_status", 16911);
        AreEqual(-1, sim.ExecuteScalar("select s from r"));
    }

    [TestMethod]
    public void CursorRows_ReadsZeroOnceClosedOrDeallocated()
        => AreEqual("4|0|0", FourRows().ExecuteScalar("""
            declare @a int, @b int;
            declare c cursor static for select id from t;
            open c; set @a = @@cursor_rows;
            close c; set @b = @@cursor_rows;
            deallocate c;
            select concat(@a, '|', @b, '|', @@cursor_rows)
            """));

    [TestMethod]
    public void CursorVariableAssignedAsAScalar_Msg16949()
        => new Simulation().AssertSqlError("declare @c cursor; select @c = 1", 16949,
            "The variable '@c' is a cursor variable, but it is used in a place where a cursor variable is not valid.");

    [TestMethod]
    public void CursorDefaultLocalOption_MakesAnUnscopedCursorLocal()
    {
        var sim = FourRows();
        _ = sim.ExecuteNonQuery("alter database current set cursor_default local");
        using var connection = sim.CreateOpenConnection();
        _ = connection.CreateCommand("declare c cursor for select id from t; open c").ExecuteNonQuery();
        AreEqual((short)-3, connection.CreateCommand("select cursor_status('global', 'c')").ExecuteScalar());
    }

    [TestMethod]
    public void IntoInTheCursorsQuery_Msg154()
        => new Simulation().AssertSqlError("declare c cursor for select 1 a into #z", 154,
            "an INTO clause is not allowed in a cursor declaration.");

    [TestMethod]
    public void FetchDirectionWithoutFrom_Msg102()
        => new Simulation().ValidateSyntaxError("declare c cursor for select 1 a; open c; fetch next c", "next");

    [TestMethod]
    [DataRow("")]
    [DataRow("static")]
    [DataRow("keyset")]
    [DataRow("dynamic")]
    [DataRow("fast_forward")]
    public void QueryVariables_ReadTheirValueAtDeclare(string options)
        => AreEqual(3, FourRows().ExecuteScalar($"""
            declare @m int = 2;
            declare c cursor {options} for select id from t where id > @m order by id;
            set @m = 0;
            open c;
            declare @id int;
            fetch next from c into @id;
            select @id
            """));

    [TestMethod]
    [DataRow("declare c cursor for select id, v from t; open c; update t set v = 'x' where current of c", 16931)]
    [DataRow("declare c cursor for select id, v from t for update of v; open c; fetch next from c; update t set id = 9 where current of c", 16932)]
    public void FailedPositionedWrite_IsFollowedByMsg3621(string commandText, int number)
    {
        var ex = FourRows().AssertSqlError(commandText, number);
        AreEqual(3621, ex.Errors[1].Number);
    }

    /// <summary>
    /// A table redefined while a cursor over it is open — a column added or
    /// dropped, an index created — fails the cursor's next fetch with Msg
    /// 16943, unless the cursor is STATIC, whose rows were copied when it
    /// opened (probed 2026-10-03 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("keyset", "alter table acc add c int null", true)]
    [DataRow("dynamic", "alter table acc add c int null", true)]
    [DataRow("fast_forward", "alter table acc add c int null", true)]
    [DataRow("keyset", "create index ix_bal on acc (bal)", true)]
    [DataRow("static", "alter table acc add c int null", false)]
    public void Fetch_AfterTheTableIsRedefined(string kind, string ddl, bool refused)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int primary key, bal int not null); insert acc values (1, 100), (2, 100), (3, 100)");
        using var cursorSession = sim.CreateOpenConnection();
        _ = cursorSession.CreateCommand($"declare c cursor global {kind} for select id, bal from acc; open c; fetch next from c").ExecuteScalar();
        _ = sim.ExecuteNonQuery(ddl);

        if (refused)
            AreEqual(16943, Throws<SimulatedSqlException>(() => cursorSession.CreateCommand("fetch next from c").ExecuteScalar()).Number);
        else
            AreEqual(2, cursorSession.CreateCommand("fetch next from c").ExecuteScalar());
    }

    /// <summary>
    /// A table redefined or dropped between DECLARE and OPEN fails the OPEN
    /// with Msg 16943, a STATIC cursor's too, and one truncated, or whose
    /// change was rolled back, opens it on the rows there are (probed
    /// 2026-12-28 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table acc add c int null", null)]
    [DataRow("create index ix_bal on acc (bal)", null)]
    [DataRow("exec sp_rename 'acc.bal', 'balance', 'column'", null)]
    [DataRow("drop table acc", null)]
    [DataRow("drop table acc; create table acc (id int primary key, bal int not null); insert acc values (7, 100)", null)]
    [DataRow("truncate table acc; insert acc values (7, 100)", 7)]
    [DataRow("begin tran; alter table acc add c int null; rollback", 1)]
    [DataRow("begin tran; drop table acc; rollback", 1)]
    [DataRow("update statistics acc", 1)]
    public void Open_AfterTheTableIsRedefined(string change, int? first)
    {
        foreach (var kind in new[] { "static", "keyset", "dynamic", "fast_forward" })
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery("create table acc (id int primary key, bal int not null); insert acc values (1, 100), (2, 100), (3, 100)");
            using var session = sim.CreateOpenConnection();
            _ = session.CreateCommand($"declare c cursor global {kind} for select id from acc").ExecuteNonQuery();
            _ = session.CreateCommand(change).ExecuteNonQuery();
            using var open = session.CreateCommand("open c");
            if (first is null)
            {
                AreEqual(16943, Throws<SimulatedSqlException>(() => open.ExecuteNonQuery()).Number, kind);
                AreEqual(kind == "static" ? 16917 : 16943, Throws<SimulatedSqlException>(() => session.CreateCommand("fetch next from c").ExecuteScalar()).Number, kind);
                continue;
            }
            _ = open.ExecuteNonQuery();
            AreEqual(first, session.CreateCommand("fetch next from c").ExecuteScalar(), kind);
        }
    }

    /// <summary>
    /// A statement that fails, or finds nothing to change, leaves the table's
    /// cursors to open and fetch, whoever ran it (probed 2026-12-28 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("alter table acc add constraint ck check (bal > 1000)")]
    [DataRow("alter table acc drop constraint nope")]
    [DataRow("alter table acc add w int not null")]
    [DataRow("create unique index u on acc (bal)")]
    [DataRow("alter index nope on acc rebuild")]
    [DataRow("alter index ix on acc reorganize")]
    [DataRow("alter table acc enable trigger all")]
    [DataRow("alter table acc nocheck constraint all")]
    [DataRow("begin tran; begin try alter table acc add constraint ck check (bal > 1000) end try begin catch end catch; commit")]
    public void Cursor_AfterAChangeThatDidntHappen(string statement)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int primary key, bal int not null); insert acc values (1, 100), (2, 100), (3, 100); create index ix on acc (bal)");
        foreach (var kind in new[] { "static", "keyset", "dynamic" })
        {
            using var session = sim.CreateOpenConnection();
            AreEqual(1, session.CreateCommand($"declare c cursor global {kind} for select id from acc; open c; fetch next from c").ExecuteScalar());
            try
            {
                _ = sim.ExecuteNonQuery(statement);
            }
            catch (SimulatedSqlException)
            {
            }
            AreEqual(2, session.CreateCommand("fetch next from c").ExecuteScalar(), kind);
            AreEqual(1, session.CreateCommand("close c; open c; fetch next from c").ExecuteScalar(), kind);
        }
    }

    /// <summary>A view or function altered since the DECLARE fails the OPEN with Msg 16943, wherever the query names it.</summary>
    [TestMethod]
    [DataRow("select id from v", "alter view v as select id + 10 as id from acc")]
    [DataRow("select id from acc where exists (select 1 from v)", "alter view v as select id + 10 as id from acc")]
    [DataRow("select id from f()", "alter function f() returns table as return select id + 10 as id from acc")]
    [DataRow("select id from v", "drop view v")]
    [DataRow("select id from v", "exec sp_rename 'v', 'w'")]
    [DataRow("select id from acc", "drop table nope, acc")]
    [DataRow("select id from acc", "create index ix on acc (id); drop index ix on acc, nope on acc")]
    [DataRow("select id from acc", "exec('create trigger tr on acc for insert as return'); drop trigger tr, nope")]
    [DataRow("select id from v", "alter table acc add w int null")]
    public void Open_AfterWhatItReadsThroughIsAltered(string query, string change)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table acc (id int primary key); insert acc values (1), (2)");
        _ = sim.ExecuteNonQuery("create view v as select id from acc");
        _ = sim.ExecuteNonQuery("create function f() returns table as return select id from acc");
        using var session = sim.CreateOpenConnection();
        _ = session.CreateCommand($"declare c cursor global static for {query}").ExecuteNonQuery();
        // One of a DROP's list goes though another is missing.
        if (change.Contains("nope"))
            AreEqual(3701, Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery(change)).Number);
        else
            _ = sim.ExecuteNonQuery(change);
        AreEqual(16943, Throws<SimulatedSqlException>(() => session.CreateCommand("open c").ExecuteNonQuery()).Number);
    }

    /// <summary>
    /// A direction without <c>FROM</c>: a cursor name after it is Msg 102 at
    /// the direction, a count or a variable after a plain one Msg 153 naming
    /// it as written, a string or anything after <c>ABSOLUTE n</c> Msg 102 at
    /// that token (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("fetch next c", 102, "Incorrect syntax near 'next'.")]
    [DataRow("fetch NEXT 1 rows only", 153, "Invalid usage of the option NEXT in the FETCH statement.")]
    [DataRow("fetch prior 1", 153, "Invalid usage of the option prior in the FETCH statement.")]
    [DataRow("declare @c cursor; fetch first @c", 153, "Invalid usage of the option first in the FETCH statement.")]
    [DataRow("fetch last 'x'", 102, "Incorrect syntax near 'x'.")]
    [DataRow("fetch absolute 1 c", 102, "Incorrect syntax near 'c'.")]
    public void Fetch_DirectionWithoutFrom_RefusesAsRealDoes(string batch, int number, string message)
        => new Simulation().AssertSqlError(batch, number, message);

    /// <summary>
    /// A local cursor and a cursor variable go with the frame that made them,
    /// whichever kind it is and however it ends, and one passed out stays
    /// (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("exec('declare c cursor local for select 1; open c; declare @v cursor; set @v = cursor for select 2; open @v')", 0)]
    [DataRow("exec sp_executesql N'declare c cursor local for select 1; open c'", 0)]
    [DataRow("exec p", 0)]
    [DataRow("begin try exec e end try begin catch end catch", 0)]
    [DataRow("declare @f int = dbo.f()", 0)]
    [DataRow("declare @f int; select @f = i from dbo.m()", 0)]
    [DataRow("insert t values (1)", 0)]
    [DataRow("exec('declare g cursor global for select 1; open g')", 1)]
    [DataRow("declare @x cursor; exec sp_executesql N'set @c = cursor for select 7; open @c', N'@c cursor output', @x output", 1)]
    public void FrameCursors_GoWithTheirFrame(string sql, int left)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table t (i int)",
            "create trigger tr on t after insert as declare c cursor local for select i from inserted; open c",
            "create procedure p as declare c cursor local for select 1; open c; exec('declare d cursor local for select 1; open d')",
            "create procedure e as declare c cursor local for select 1; open c; throw 50000, 'x', 1",
            "create function f() returns int as begin declare @i int; declare c cursor for select 42; open c; fetch next from c into @i; return @i end",
            "create function m() returns @r table (i int) as begin declare c cursor for select 42; open c; insert @r values (1); return end");
        AreEqual(left, sim.ExecuteScalar(sql + "; select count(*) from sys.dm_exec_cursors(@@spid)"));
    }

    /// <summary>A function's cursor is LOCAL, so GLOBAL contradicts it (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    public void GlobalCursorInAFunction_Msg1048()
        => _ = new Simulation().AssertSqlError("create function f() returns int as begin declare c cursor global for select 42; return 1 end", 1048);

    /// <summary>A cursor variable goes into a cursor parameter with the cursor it holds, a procedure's or a dynamic batch's (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("exec p @x, 5")]
    [DataRow("exec q @x, 5")]
    [DataRow("exec sp_executesql N'declare @i int; open @c; fetch next from @c into @i; select @i + @n', N'@c cursor, @n int', @x, 5")]
    [DataRow("exec sp_executesql N'declare @i int; open @c; fetch next from @c into @i; select @i + @n', N'@n int, @c cursor output', @c = @x, @n = 5")]
    public void CursorParameter_TakesTheCursorPassed(string sql)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create procedure p @c cursor varying output, @n int as declare @i int; open @c; fetch next from @c into @i; select @i + @n",
            "create procedure q @c cursor varying output, @n int as exec p @c, @n");
        AreEqual(41, sim.ExecuteScalar("declare @x cursor; set @x = cursor for select 36; " + sql));
    }

    /// <summary>The dynamic cursor idiom: <c>sp_executesql</c> hands back the cursor its batch opened.</summary>
    [TestMethod]
    public void SpExecuteSql_ReturnsACursor()
    {
        AreEqual(7, new Simulation().ExecuteScalar("declare @x cursor, @i int; exec sp_executesql N'set @c = cursor for select @n; open @c', N'@n int, @c cursor output', 7, @x output; fetch next from @x into @i; select @i"));
        AreEqual((short)-2, new Simulation().ExecuteScalar("declare @x cursor; exec sp_executesql N'set @c = cursor for select 7', N'@c cursor output', @x output; select cursor_status('variable', '@x')"));
    }

    /// <summary>What can't be a cursor parameter's argument, or a cursor's parameter (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("exec p", 201)]
    [DataRow("exec p default", 201)]
    [DataRow("exec p null", 206)]
    [DataRow("exec p 5", 206)]
    [DataRow("declare @i int; exec p @i", 206)]
    [DataRow("declare @x cursor; exec n @x", 206)]
    [DataRow("declare @x cursor; set @x = cursor for select 1; exec p @x output", 16951)]
    [DataRow("exec sp_executesql N'select 1', N'@c cursor'", 8178)]
    [DataRow("exec sp_executesql N'select 1', N'@c cursor', 5", 206)]
    [DataRow("exec sp_executesql N'select 1', N'@c cursor varying output', null", 10725)]
    [DataRow("declare @x cursor; exec sp_executesql N'select 1', N'@c int', @x", 206)]
    [DataRow("declare @x cursor; set @x = cursor for select 1; exec sp_executesql N'select 1', N'@c cursor output', @x output", 16951)]
    public void CursorArguments_Refused(string sql, int number)
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p @c cursor varying output as select 1", "create procedure n @i int as select 1");
        _ = sim.AssertSqlError(sql, number);
    }

    [TestMethod]
    public void CursorParameter_InTheCatalog()
    {
        var sim = new Simulation();
        sim.ExecuteBatches("create procedure p @c cursor varying output, @i int output as select cursor_status('variable', '@c')");
        AreEqual("@c 1,@i 0", sim.ExecuteScalar("select string_agg(concat(name, ' ', is_cursor_ref), ',') within group (order by parameter_id) from sys.parameters where object_id = object_id('p')"));
        AreEqual((short)-3, sim.ExecuteScalar("declare @x cursor, @i int; set @x = cursor for select 1; open @x; exec p @x, @i"));
    }

    /// <summary>A cursor procedure hands its cursor to a variable passed <c>OUTPUT</c> alone (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    public void CursorProcedures_LeaveAVariablePassedWithoutOutput()
    {
        AreEqual("-2 1", new Simulation().ExecuteScalar("declare a cursor global for select 1; open a; declare @c cursor, @d cursor; exec sp_describe_cursor @c, N'global', N'a'; exec sp_describe_cursor @d output, N'global', N'a'; select concat(cursor_status('variable', '@c'), ' ', cursor_status('variable', '@d'))"));
        AreEqual(42, new Simulation().ExecuteScalar("declare @c cursor, @i int; set @c = cursor for select 42; open @c; exec sp_cursor_list @c, 3; fetch @c into @i; select @i"));
    }

    /// <summary>A FETCH that fails leaves @@FETCH_STATUS at -1, whatever it failed on, or a loop on it never ends (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("fetch nosuch", 16916)]
    [DataRow("declare @i int, @j int; fetch c into @i, @j", 16924)]
    [DataRow("declare @x xml; fetch c into @x", 16922)]
    [DataRow("declare @t tinyint; fetch c into @t", 220)]
    [DataRow("fetch prior from c", 16911)]
    public void FailedFetch_LeavesTheStatusAtMinusOne(string fetch, int number)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("create table t (a int); insert t values (1), (300), (3); declare c cursor for select a from t; open c; declare @a int; fetch c into @a");
        _ = command.ExecuteNonQuery();
        command.CommandText = "select @@fetch_status";
        AreEqual(0, command.ExecuteScalar());
        using (var failing = connection.CreateCommand(fetch))
            AreEqual(number, Throws<SimulatedSqlException>(() => failing.ExecuteNonQuery()).Number);
        AreEqual(-1, command.ExecuteScalar());
    }

    /// <summary>FETCH INTO judges its whole list before writing any of it, and takes a money value into a string (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("1, 1", "xml", "16922: 7")]
    [DataRow("1, getdate()", "int", "16922: 7")]
    [DataRow("1, 'x'", "varbinary(9)", "16922: 7")]
    [DataRow("1, cast(1 as sql_variant)", "int", "16922: 7")]
    [DataRow("1, 300", "tinyint", "220: 1")]
    [DataRow("1, cast(1.5 as money)", "varchar(9)", "0: 1")]
    [DataRow("1, 1", "datetime", "0: 1")]
    public void FetchInto_ConvertsAsAnAssignment(string columns, string type, string expected)
    {
        var simulation = new Simulation();
        AreEqual(expected, simulation.ExecuteScalar($"""
            declare @error int = 0, @a int = 7, @v {type};
            declare c cursor local for select {columns};
            open c;
            begin try fetch c into @a, @v end try begin catch set @error = error_number() end catch;
            select concat(@error, ': ', @a)
            """));
    }
}
