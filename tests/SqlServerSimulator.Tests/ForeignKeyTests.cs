using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for FOREIGN KEY constraints: parse + enforce + cascade.
/// Probe-confirmed wording and behavior against SQL Server 2025 on
/// 2026-05-13. Covers inline + table-level grammar; named + auto-named; the
/// four referential actions (NO ACTION / CASCADE / SET NULL / SET DEFAULT)
/// on ON DELETE and ON UPDATE; NULL-in-FK-column skip; FK references must
/// match PK or UNIQUE (Msg 1776); cascade-cycle rejection at CREATE (Msg 1785);
/// DROP TABLE protection (Msg 3726); the sys.foreign_keys /
/// sys.foreign_key_columns catalog surface; and rollback of cascade effects
/// across statement-atomic and explicit-transaction boundaries.
/// </summary>
[TestClass]
public sealed class ForeignKeyTests
{
    private const string TwoKeys = """
        create table p (v int not null constraint uq unique, id int not null constraint pk primary key);
        create table c (v int constraint fk references p(v));
        alter table p drop constraint pk;
        alter table p add constraint pk primary key (v);
        """;

    private const string BoundTo = "select i.name from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'fk'";

    /// <summary>A foreign key stays bound to the index it was made over, so another over the same column can go (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    public void BoundKey_OutlastsAnotherOverTheSameColumn()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(TwoKeys);
        AreEqual("uq", simulation.ExecuteScalar(BoundTo));
        _ = simulation.AssertSqlError("alter table p drop constraint uq", 3725);
        _ = simulation.ExecuteNonQuery("alter table p drop constraint pk");
        AreEqual("uq", simulation.ExecuteScalar("select unique_constraint_name from information_schema.referential_constraints"));
        _ = simulation.AssertSqlError("insert c values (1)", 547);
    }

    [TestMethod]
    public void BoundKey_SurvivesRollbackAndRestore()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(TwoKeys);
        _ = simulation.ExecuteNonQuery("begin tran; alter table c drop constraint fk; alter table p drop constraint uq; alter table c add constraint fk foreign key (v) references p(v); rollback");
        AreEqual("uq", simulation.ExecuteScalar(BoundTo));
        // Made again, it would take the nonclustered one; bound to the primary key it stays there.
        _ = simulation.ExecuteNonQuery("alter table c drop constraint fk; alter table c add constraint fk foreign key (v) references p");
        AreEqual("pk", simulation.ExecuteScalar(BoundTo));
        _ = simulation.ExecuteNonQuery("backup database simulated to disk = 'bound.bak'; restore database copied from disk = 'bound.bak' with move 'simulated' to 'copied.mdf', move 'simulated_log' to 'copied.ldf'");
        AreEqual("pk", simulation.ExecuteScalar("use copied; " + BoundTo));
    }

    /// <summary>Of several indexes: in the referenced columns' order, nonclustered before clustered, then the lowest id (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create unique clustered index a on p(v); create unique index b on p(v) include (w)", "b")]
    [DataRow("create unique index a on p(v) include (w); create unique index b on p(v)", "a")]
    [DataRow("create unique index a on p(v) where v > 0; create unique clustered index b on p(v)", "b")]
    [DataRow("create unique index a on p(v); alter index a on p disable; create unique index b on p(v)", "b")]
    [DataRow("create unique clustered index a on p(v); alter table p add constraint b primary key nonclustered (v)", "b")]
    public void BoundKey_IsChosenAmongSeveral(string indexes, string bound)
        => AreEqual(bound, new Simulation().ExecuteScalar($"create table p (v int not null, w int); {indexes}; create table c (v int constraint fk references p(v)); {BoundTo}"));

    [TestMethod]
    public void OwnInlineIndex_IsAKey()
        => AreEqual("ux", new Simulation().ExecuteScalar($"create table p (v int not null, parent int constraint fk references p(v), index ux unique (v)); {BoundTo}"));

    /// <summary>A list that adds a key may add what rests on it, in either order (probed 2027-01-01 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("a int, constraint m unique (a), e int constraint fk references p(a)")]
    [DataRow("e int constraint fk references p(a), a int, constraint m unique (a)")]
    [DataRow("a int, e int, constraint fk foreign key (e) references p(a), constraint m unique (a)")]
    [DataRow("a int not null default 1, e int constraint fk references p, constraint m primary key (a)")]
    public void OneList_AddsAKeyAndWhatRestsOnIt(string list)
        => AreEqual("m", new Simulation().ExecuteScalar($"create table p (x int); alter table p add {list}; {BoundTo}"));

    [TestMethod]
    public void OneList_ChecksWhatRestsOnItsKey()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table p (x int); insert p values (1)");
        _ = simulation.AssertSqlError("alter table p add a int not null default 1, e int not null default 2 constraint fk references p(a), constraint m unique (a)", 547);
        AreEqual(0, simulation.ExecuteScalar("select (select count(*) from sys.foreign_keys) + (select count(*) from sys.indexes where name = 'm') + count(*) from sys.columns where object_id = object_id('p') and name <> 'x'"));
    }

    [TestMethod]
    public void DisabledPrimaryKey_Msg1775()
        => _ = new Simulation().AssertSqlError("create table p (v int not null constraint pk primary key nonclustered); alter index pk on p disable; create table c (v int references p)", 1775);

    [TestMethod]
    [DataRow("create unique index ux on p(w) with (drop_existing = on)", 1907)]
    [DataRow("create index ux on p(v) with (drop_existing = on)", 1907)]
    [DataRow("create unique clustered index ux on p(v) with (drop_existing = on)", 1930)]
    [DataRow("drop index ux on p", 3723)]
    public void BoundIndex_StaysThatKey(string statement, int number)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table p (v int not null, w int not null); create unique index ux on p(v); create table c (v int constraint fk references p(v))");
        _ = simulation.AssertSqlError(statement, number);
        _ = simulation.ExecuteNonQuery("create unique index ux on p(v) include (w) with (drop_existing = on)");
        AreEqual("ux", simulation.ExecuteScalar(BoundTo));
    }

    [TestMethod]
    public void Inline_InsertChild_WithoutParent_RaisesMsg547()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert c values (1, 99)
            """, 547);
        Assert.Contains("FOREIGN KEY constraint", ex.Message);
        Assert.Contains("table \"dbo.p\"", ex.Message);
        Assert.Contains("column 'id'", ex.Message);
    }

    [TestMethod]
    public void Inline_InsertChild_WithMatchingParent_Succeeds()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert p values (1);
            insert c values (1, 1);
            select count(*) from c
            """));

    [TestMethod]
    public void TableLevel_Composite_Match_Succeeds()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table p (a int not null, b int not null, primary key (a, b));
            create table c (
                id int not null primary key,
                ra int not null,
                rb int not null,
                foreign key (ra, rb) references p(a, b));
            insert p values (1, 2);
            insert c values (10, 1, 2);
            select count(*) from c
            """));

    [TestMethod]
    public void TableLevel_Composite_Mismatch_RaisesMsg547_WithoutColumnSuffix()
    {
        // Composite FK omits the column phrase (probe-confirmed).
        var ex = new Simulation().AssertSqlError("""
            create table p (a int not null, b int not null, primary key (a, b));
            create table c (id int not null primary key, ra int not null, rb int not null, foreign key (ra, rb) references p(a, b));
            insert p values (1, 2);
            insert c values (10, 9, 9)
            """, 547);
        Assert.DoesNotContain("column '", ex.Message);
    }

    [TestMethod]
    public void UpdateChild_ToMissingParent_RaisesMsg547()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert p values (1);
            insert c values (1, 1);
            update c set p_id = 99
            """, 547);
        Assert.Contains("UPDATE statement conflicted", ex.Message);
    }

    [TestMethod]
    public void DeleteParent_WithChildren_RaisesMsg547_OnReferenceConstraint()
    {
        // Parent-side wording: "REFERENCE constraint" (singular) and the
        // child table / column appear, not the parent.
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert p values (1);
            insert c values (1, 1);
            delete p where id = 1
            """, 547);
        Assert.Contains("REFERENCE constraint", ex.Message);
        Assert.Contains("table \"dbo.c\"", ex.Message);
        Assert.Contains("column 'p_id'", ex.Message);
    }

    [TestMethod]
    public void UpdateParent_KeyColumn_WithChildren_RaisesMsg547()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert p values (1);
            insert c values (1, 1);
            update p set id = 99 where id = 1
            """, 547);
        Assert.Contains("REFERENCE constraint", ex.Message);
    }

    [TestMethod]
    public void DropParent_WhenReferenced_RaisesMsg3726()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            drop table p
            """, 3726);
        Assert.Contains("Could not drop object 'p'", ex.Message);
    }

    /// <summary>
    /// Msg 3726 names the table as the statement wrote it, minus brackets —
    /// so a schema-qualified or bracketed DROP reports the qualified form
    /// where an unqualified one reports the bare name (probe-confirmed against
    /// SQL Server 2025). Reporting the stored leaf matches only the first.
    /// </summary>
    [TestMethod]
    [DataRow("drop table p", "Could not drop object 'p'")]
    [DataRow("drop table dbo.p", "Could not drop object 'dbo.p'")]
    [DataRow("drop table [dbo].[p]", "Could not drop object 'dbo.p'")]
    public void DropParent_WhenReferenced_NamesTheTableAsWritten(string dropStatement, string expected)
        => Assert.Contains(expected, new Simulation().AssertSqlError($"""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            {dropStatement}
            """, 3726).Message);

    [TestMethod]
    public void DropChild_DetachesIncomingRefs_AndAllowsDroppingParent()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            drop table c;
            drop table p;
            select count(*) from sys.tables where name = 'p'
            """));

    [TestMethod]
    public void Null_InFkColumn_SkipsCheck()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int null references p(id));
            insert c values (1, null);
            select count(*) from c
            """));

    /// <summary>
    /// Probe-confirmed: a NULL in any FK column makes the entire FK check
    /// pass for that row (even with a non-NULL on the other side).
    /// </summary>
    [TestMethod]
    public void PartialNull_InCompositeFk_SkipsCheck()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table p (a int not null, b int not null, primary key (a, b));
            create table c (id int not null primary key, ra int null, rb int null, foreign key (ra, rb) references p(a, b));
            insert c values (1, null, 99), (2, 1, null);
            select count(*) from c
            """));

    [TestMethod]
    public void FkReferencingNonKey_RaisesMsg1776()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null, b int not null);
            create table c (id int not null primary key, ra int not null references p(id))
            """, 1776);
        Assert.Contains("no primary or candidate keys", ex.Message);
    }

    /// <summary>
    /// <c>REFERENCES p</c> with no column list takes the parent's PRIMARY KEY
    /// as the referenced list, so the constraint enforces against it and the
    /// catalog stores the resolved column.
    /// </summary>
    [TestMethod]
    public void FkWithoutReferencedColumnList_UsesParentPrimaryKey()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table p (id int not null primary key, code int not null);
            create table c (id int not null primary key, p_id int null references p, note varchar(10));
            insert p values (1, 100);
            insert c values (10, 1, 'x')
            """).ExecuteNonQuery();

        AreEqual("id", connection.CreateCommand("""
            select pc.name
            from sys.foreign_keys fk
            join sys.foreign_key_columns fkc on fkc.constraint_object_id = fk.object_id
            join sys.columns pc on pc.object_id = fkc.referenced_object_id and pc.column_id = fkc.referenced_column_id
            where fk.parent_object_id = object_id('dbo.c')
            """).ExecuteScalar());

        var ex = ThrowsExactly<SimulatedSqlException>(
            () => connection.CreateCommand("insert c values (11, 99, 'y')").ExecuteNonQuery());
        AreEqual(547, ex.Number);
    }

    /// <summary>
    /// The implied list is the primary key alone, so a parent carrying only a
    /// UNIQUE constraint has nothing to imply and real reports Msg 1773 — the
    /// implicit-reference message, naming the object as the statement wrote it
    /// — rather than the explicit-list Msg 1776, and follows it with Msg 1750.
    /// Probed against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void FkWithoutReferencedColumnList_ParentHasNoPrimaryKey_RaisesMsg1773()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null unique);
            create table c (pid int constraint fk_c_p references p)
            """, 1773);
        AreEqual(
            "Foreign key 'fk_c_p' has implicit reference to object 'p' which does not have a primary key defined on it.",
            ex.Errors[0].Message);
        AreEqual(1750, ex.Errors[1].Number);
    }

    /// <summary>
    /// <c>NO ACTION</c> spelled out is the same as omitting the clause: the
    /// catalog reports NO_ACTION and a delete that would orphan a child is
    /// refused.
    /// </summary>
    [TestMethod]
    public void ExplicitNoAction_ParsesAndBehavesAsTheDefault()
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int null,
                constraint fk_c_p foreign key (p_id) references p (id) on delete no action on update no action);
            insert p values (1);
            insert c values (10, 1)
            """).ExecuteNonQuery();

        AreEqual("NO_ACTION|NO_ACTION", connection.CreateCommand(
            "select delete_referential_action_desc + '|' + update_referential_action_desc from sys.foreign_keys where name = 'fk_c_p'")
            .ExecuteScalar());

        var ex = ThrowsExactly<SimulatedSqlException>(
            () => connection.CreateCommand("delete p where id = 1").ExecuteNonQuery());
        AreEqual(547, ex.Number);
    }

    [TestMethod]
    public void FkReferencingUniqueColumn_Succeeds()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table p (id int not null primary key, code int not null unique);
            create table c (id int not null primary key, p_code int not null references p(code));
            insert p values (1, 100);
            insert c values (1, 100);
            select count(*) from c
            """));

    [TestMethod]
    public void OnDeleteCascade_DeletesChildren()
        => AreEqual(1, new Simulation().ExecuteScalar("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id) on delete cascade);
            insert p values (10), (20);
            insert c values (1, 10), (2, 10), (3, 20);
            delete p where id = 10;
            select count(*) from c
            """));

    [TestMethod]
    public void OnDeleteSetNull_NullsChildFkColumn()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int null references p(id) on delete set null);
            insert p values (10), (20);
            insert c values (1, 10), (2, 10), (3, 20);
            delete p where id = 10
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from c where p_id is null"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from c where p_id = 20"));
    }

    [TestMethod]
    public void OnDeleteSetDefault_UsesColumnDefault()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null default 20 references p(id) on delete set default);
            insert p values (10), (20);
            insert c values (1, 10), (2, 10);
            delete p where id = 10;
            select count(*) from c where p_id = 20
            """));

    [TestMethod]
    public void OnUpdateCascade_RewritesChildFkColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id) on update cascade);
            insert p values (1), (2);
            insert c values (10, 1), (20, 1), (30, 2);
            update p set id = 99 where id = 1
            """);
        AreEqual(2, sim.ExecuteScalar("select count(*) from c where p_id = 99"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from c where p_id = 2"));
    }

    [TestMethod]
    public void CascadeChainDelete_PropagatesAcrossMultipleHops()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table a (id int not null primary key);
            create table b (id int not null primary key, a_id int not null references a(id) on delete cascade);
            create table cc (id int not null primary key, b_id int not null references b(id) on delete cascade);
            insert a values (1);
            insert b values (10, 1);
            insert cc values (100, 10);
            delete a where id = 1
            """);
        AreEqual(0, sim.ExecuteScalar("select count(*) from a"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from b"));
        AreEqual(0, sim.ExecuteScalar("select count(*) from cc"));
    }

    [TestMethod]
    public void NamedFk_ProducesUserSuppliedName_InSysObjects()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null constraint fk_c_to_p references p(id))
            """);
        AreEqual("fk_c_to_p", sim.ExecuteScalar("select name from sys.foreign_keys where parent_object_id = object_id('c')"));
        IsFalse((bool)sim.ExecuteScalar("select is_system_named from sys.foreign_keys where parent_object_id = object_id('c')")!);
    }

    [TestMethod]
    public void AutoNamedFk_HasPrefixFK()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id))
            """);
        var name = (string)sim.ExecuteScalar("select name from sys.foreign_keys where parent_object_id = object_id('c')")!;
        IsTrue(name.StartsWith("FK__", StringComparison.Ordinal));
        IsTrue((bool)sim.ExecuteScalar("select is_system_named from sys.foreign_keys where parent_object_id = object_id('c')")!);
    }

    [TestMethod]
    public void SysForeignKeys_HasExpectedShape()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id) on delete cascade)
            """);
        using var reader = sim.ExecuteReader("""
            select type, type_desc, delete_referential_action, delete_referential_action_desc,
                   update_referential_action, update_referential_action_desc
            from sys.foreign_keys where parent_object_id = object_id('c')
            """);
        IsTrue(reader.Read());
        AreEqual("F ", reader.GetString(0));
        AreEqual("FOREIGN_KEY_CONSTRAINT", reader.GetString(1));
        AreEqual((byte)1, reader.GetByte(2));
        AreEqual("CASCADE", reader.GetString(3));
        AreEqual((byte)0, reader.GetByte(4));
        AreEqual("NO_ACTION", reader.GetString(5));
    }

    [TestMethod]
    public void SysForeignKeyColumns_Composite_EmitsOneRowPerPair()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table p (a int not null, b int not null, primary key (a, b));
            create table c (id int not null primary key, ra int not null, rb int not null, foreign key (ra, rb) references p(a, b));
            select count(*) from sys.foreign_key_columns where parent_object_id = object_id('c')
            """));

    [TestMethod]
    public void SysObjects_FkRow_HasTypeFAndF_AsTwoCharCode()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id))
            """);
        AreEqual("F ", sim.ExecuteScalar("select type from sys.objects where type = 'F'"));
        AreEqual("FOREIGN_KEY_CONSTRAINT", sim.ExecuteScalar("select type_desc from sys.objects where type = 'F'"));
    }

    [TestMethod]
    public void CascadeCycle_SelfReference_RaisesMsg1785_AtCreate()
    {
        var ex = new Simulation().AssertSqlError(
            "create table t (id int not null primary key, parent_id int null references t(id) on delete cascade)",
            1785);
        Assert.Contains("may cause cycles or multiple cascade paths", ex.Message);
    }

    [TestMethod]
    public void SelfReference_NoAction_Allowed()
    {
        // Self-referencing FK uses "FOREIGN KEY SAME TABLE" wording (probe-confirmed).
        var ex = new Simulation().AssertSqlError("""
            create table t (id int not null primary key, parent_id int null references t(id));
            insert t values (1, null);
            insert t values (2, 1);
            insert t values (3, 99)
            """, 547);
        Assert.Contains("FOREIGN KEY SAME TABLE", ex.Message);
    }

    [TestMethod]
    public void SelfReference_DeletingAReferencedRow_SaysSameTableReference()
        // The parent side's wording (probed 2026-09-26 against SQL Server 2025).
        => Assert.Contains("conflicted with the SAME TABLE REFERENCE constraint", new Simulation().AssertSqlError("""
            create table t (id int not null primary key, parent_id int null references t(id));
            insert t values (1, null), (2, 1);
            delete t where id = 1
            """, 547).Errors[0].Message);

    [TestMethod]
    public void MultiRowInsert_OneFkViolation_RollsBackPriorRows()
    {
        // Multi-row VALUES with the second row violating FK — statement-atomic
        // rollback drops the first row too.
        var sim = new Simulation();
        _ = sim.AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert p values (1);
            insert c values (1, 1), (2, 99)
            """, 547);
        AreEqual(0, sim.ExecuteScalar("select count(*) from c"));
    }

    [TestMethod]
    public void TableLevelNamedFk_NameRoundTrips()
        => AreEqual("fk_named", new Simulation().ExecuteScalar("""
            create table p (id int not null primary key);
            create table c (
                id int not null primary key,
                p_id int not null,
                constraint fk_named foreign key (p_id) references p(id));
            select name from sys.foreign_keys where parent_object_id = object_id('c')
            """));

    [TestMethod]
    public void MultipleFksOnOneTable_AllRegistered()
        => AreEqual(2, new Simulation().ExecuteScalar("""
            create table a (id int not null primary key);
            create table b (id int not null primary key);
            create table c (id int not null primary key, a_id int not null references a(id), b_id int not null references b(id));
            select count(*) from sys.foreign_keys where parent_object_id = object_id('c')
            """));

    [TestMethod]
    public void FkInsideTableVariable_Msg156()
        => new Simulation().AssertSqlError(
            "declare @t table (id int not null primary key, p_id int not null references something(id))",
            156);

    [TestMethod]
    public void MergeFkViolation_RaisesMerge547()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id));
            insert p values (1);
            insert c values (1, 1);
            merge c as t
            using (values (1, 99)) as s(id, p_id)
            on t.id = s.id
            when matched then update set p_id = s.p_id;
            """, 547);
        Assert.Contains("MERGE statement conflicted", ex.Message);
    }

    // --- Transaction rollback over FK cascades --------------------------
    //
    // Probe-confirmed against SQL Server 2025 (2026-05-13): the entire
    // cascade chain is captured in the active transaction's undo log;
    // a ROLLBACK restores every row touched (parent + every cascaded
    // child / great-grandchild), and SET NULL / SET DEFAULT / ON UPDATE
    // CASCADE all roll back the rewrites symmetrically. Statement-atomic
    // rollback for a NO ACTION leaf restores every row deleted higher in
    // the chain.

    [TestMethod]
    public void RollbackTran_RestoresCascadedDeletes()
    {
        // Three-table cascade chain (a → b → c). DELETE on the root inside
        // a tx empties all three; ROLLBACK restores all three. Single-batch
        // form: cascade + rollback + final count in one ExecuteScalar.
        AreEqual(3, new Simulation().ExecuteScalar("""
            create table a (id int not null primary key);
            create table b (id int not null primary key, a_id int not null references a(id) on delete cascade);
            create table cc (id int not null primary key, b_id int not null references b(id) on delete cascade);
            insert a values (1);
            insert b values (10, 1);
            insert cc values (100, 10);
            begin tran;
            delete a where id = 1;
            rollback;
            select (select count(*) from a) + (select count(*) from b) + (select count(*) from cc)
            """));
    }

    [TestMethod]
    public void RollbackTran_RestoresSetNullCascadeRewrites()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int null references p(id) on delete set null);
            insert p values (10);
            insert c values (1, 10), (2, 10);
            begin tran;
            delete p where id = 10
            """).ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("select count(*) from c where p_id is null").ExecuteScalar());

        // Both the parent row and the child's original p_id values come back.
        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select count(*) from p").ExecuteScalar());
        AreEqual(0, conn.CreateCommand("select count(*) from c where p_id is null").ExecuteScalar());
        AreEqual(2, conn.CreateCommand("select count(*) from c where p_id = 10").ExecuteScalar());
    }

    [TestMethod]
    public void RollbackTran_RestoresSetDefaultCascadeRewrites()
    {
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null default 20 references p(id) on delete set default);
            insert p values (10), (20);
            insert c values (1, 10), (2, 10);
            begin tran;
            delete p where id = 10
            """).ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("select count(*) from c where p_id = 20").ExecuteScalar());

        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("select count(*) from c where p_id = 10").ExecuteScalar());
        AreEqual(2, conn.CreateCommand("select count(*) from p").ExecuteScalar());
    }

    [TestMethod]
    public void RollbackTran_RestoresOnUpdateCascadeRewrites()
    {
        // ON UPDATE CASCADE rewrites every matching child's FK column to the
        // parent's new value. ROLLBACK reverses both the parent UPDATE and
        // the child rewrites.
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, p_id int not null references p(id) on update cascade);
            insert p values (1);
            insert c values (10, 1), (20, 1);
            begin tran;
            update p set id = 99 where id = 1
            """).ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("select count(*) from c where p_id = 99").ExecuteScalar());

        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select count(*) from p where id = 1").ExecuteScalar());
        AreEqual(2, conn.CreateCommand("select count(*) from c where p_id = 1").ExecuteScalar());
        AreEqual(0, conn.CreateCommand("select count(*) from c where p_id = 99").ExecuteScalar());
    }

    [TestMethod]
    public void Savepoint_RollbackToSavepoint_RestoresCascadeChain()
    {
        // SAVE TRAN / ROLLBACK TRAN <name> is the EF SaveChanges idiom — the
        // simulator's per-tx undo log records the savepoint marker and
        // rewinds to it. Cascade effects across the chain land between the
        // savepoint and the rollback target, so they all come back. Outer
        // tx survives the savepoint rollback and commits cleanly.
        AreEqual(2, new Simulation().ExecuteScalar("""
            create table a (id int not null primary key);
            create table b (id int not null primary key, a_id int not null references a(id) on delete cascade);
            insert a values (1);
            insert b values (10, 1);
            begin tran;
            save tran sp1;
            delete a where id = 1;
            rollback tran sp1;
            commit;
            select (select count(*) from a) + (select count(*) from b)
            """));
    }

    [TestMethod]
    public void PartialCascadeBlockedByNoAction_StatementAtomicRollback_LeavesAllRowsIntact()
    {
        // Three-hop cascade chain (a → b → c → block). The leaf FK is
        // NO ACTION; the cascade reaches it after deleting a / b / c and
        // raises Msg 547. Statement-atomic rollback restores every row
        // even though no explicit BEGIN TRAN is active. Probe-confirmed:
        // all four tables back to one row each.
        var sim = new Simulation();
        var ex = sim.AssertSqlError("""
            create table a (id int not null primary key);
            create table b (id int not null primary key, a_id int not null references a(id) on delete cascade);
            create table cc (id int not null primary key, b_id int not null references b(id) on delete cascade);
            create table blk (id int not null primary key, c_id int not null references cc(id));
            insert a values (1);
            insert b values (10, 1);
            insert cc values (100, 10);
            insert blk values (1000, 100);
            delete a where id = 1
            """, 547);
        Assert.Contains("REFERENCE constraint", ex.Message);
        AreEqual(4, sim.ExecuteScalar(
            "select (select count(*) from a) + (select count(*) from b) + (select count(*) from cc) + (select count(*) from blk)"));
    }

    [TestMethod]
    public void PartialCascadeBlockedInsideExplicitTx_StatementRollback_LeavesOuterTxAlive()
    {
        // Inside an explicit BEGIN TRAN, a failed cascade-blocking statement
        // unwinds just that statement's undo entries — the outer tx stays
        // alive and prior writes inside it persist until COMMIT or ROLLBACK.
        var sim = new Simulation();
        using var conn = sim.CreateOpenConnection();
        _ = conn.CreateCommand("""
            create table a (id int not null primary key);
            create table b (id int not null primary key, a_id int not null references a(id) on delete cascade);
            create table blk (id int not null primary key, b_id int not null references b(id));
            insert a values (1), (2);
            insert b values (10, 1), (20, 2);
            insert blk values (1000, 10);
            begin tran;
            delete a where id = 2
            """).ExecuteNonQuery();
        AreEqual(1, conn.CreateCommand("select count(*) from a").ExecuteScalar());

        // This delete cascades a → b but blk's NO ACTION blocks the b row's
        // delete. Statement-atomic rollback restores the cascade-deleted
        // rows; the earlier successful delete inside the same tx persists
        // until ROLLBACK closes the tx.
        var ex = Throws<SimulatedSqlException>(() => conn.CreateCommand("delete a where id = 1").ExecuteNonQuery());
        AreEqual(547, ex.Number);
        AreEqual(1, conn.CreateCommand("select count(*) from a").ExecuteScalar());
        AreEqual(1, conn.CreateCommand("select count(*) from b").ExecuteScalar());
        AreEqual(1, conn.CreateCommand("select @@trancount").ExecuteScalar());

        _ = conn.CreateCommand("rollback").ExecuteNonQuery();
        AreEqual(2, conn.CreateCommand("select count(*) from a").ExecuteScalar());
        AreEqual(2, conn.CreateCommand("select count(*) from b").ExecuteScalar());
    }

    /// <summary>
    /// The referenced column list must match a key's columns <em>in declared
    /// order</em>. Probe-confirmed against SQL Server 2025:
    /// <c>REFERENCES p(y, x)</c> against <c>UNIQUE (x, y)</c> raises Msg 1776,
    /// so the earlier set-equality match accepted an FK real rejects.
    /// </summary>
    [TestMethod]
    public void CompositeForeignKey_ReversedReferencedOrder_Raises1776()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (x int not null, y int not null, constraint uq_p unique (x, y))");

        var ex = sim.AssertSqlError(
            "create table c (a int not null, b int not null, constraint fk_c foreign key (a, b) references p(y, x))",
            1776);
        Assert.AreEqual(
            "There are no primary or candidate keys in the referenced table 'p' that match the referencing column list in the foreign key 'fk_c'.",
            ex.Errors[0].Message);
        Assert.AreEqual(1750, ex.Errors[1].Number);
    }

    /// <summary>Matching order stays accepted — the gate narrows nothing else.</summary>
    [TestMethod]
    public void CompositeForeignKey_MatchingReferencedOrder_Accepted()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (x int not null, y int not null, constraint uq_p unique (x, y))");
        _ = sim.ExecuteNonQuery(
            "create table c (a int not null, b int not null, constraint fk_c foreign key (a, b) references p(x, y))");
    }

    /// <summary>
    /// <c>SET DEFAULT</c> needs something to set: a NOT NULL referencing column
    /// with no DEFAULT leaves the action no value, which real rejects at
    /// declaration with <b>Msg 1762</b> rather than at the first cascading
    /// delete (probe-confirmed — note the constraint name is double-quoted
    /// here where Msg 1776 single-quotes it).
    /// </summary>
    [TestMethod]
    public void ForeignKeySetDefault_NotNullColumnWithoutDefault_Raises1762()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (x int not null constraint pk_p primary key)");

        var ex = sim.AssertSqlError(
            "create table c (a int not null, constraint fk_c foreign key (a) references p(x) on delete set default)",
            1762);
        Assert.AreEqual(
            "Cannot create the foreign key \"fk_c\" with the SET DEFAULT referential action, because one or more referencing not-nullable columns lack a default constraint.",
            ex.Errors[0].Message);
    }

    /// <summary>
    /// A <em>nullable</em> referencing column without a default is accepted —
    /// NULL is the value SET DEFAULT then sets (probe-confirmed), so the gate
    /// keys on nullability rather than on the mere absence of a default.
    /// </summary>
    [TestMethod]
    [DataRow("create table c (a int null, constraint fk_c foreign key (a) references p(x) on delete set default)")]
    [DataRow("create table c (a int not null default (0), constraint fk_c foreign key (a) references p(x) on delete set default)")]
    public void ForeignKeySetDefault_SettableColumn_Accepted(string sql)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (x int not null constraint pk_p primary key)");
        _ = sim.ExecuteNonQuery(sql);
    }

    /// <summary>
    /// A PERSISTED computed column is a legal referencing column in all three
    /// declaration forms (probe-confirmed): the inline column tail with the
    /// optional <c>FOREIGN KEY</c> noise phrase, the table-level list, and
    /// <c>ALTER TABLE … ADD CONSTRAINT</c>.
    /// </summary>
    [TestMethod]
    [DataRow("create table c (id int not null primary key, base int not null, cc as base + 1 persisted foreign key references p(id))")]
    [DataRow("create table c (id int not null primary key, base int not null, cc as base + 1 persisted references p(id))")]
    [DataRow("create table c (id int not null primary key, base int not null, cc as base + 1 persisted, constraint fk_c foreign key (cc) references p(id))")]
    public void ComputedPersisted_ReferencingColumn_EnforcesOnInsert(string createChild)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table p (id int not null primary key); {createChild}; insert p values (2)");
        AreEqual(2, sim.ExecuteScalar("insert c (id, base) values (1, 1); select cc from c"));
        var ex = sim.AssertSqlError("insert c (id, base) values (2, 99)", 547);
        Assert.Contains("FOREIGN KEY constraint", ex.Message);
        Assert.Contains("column 'id'", ex.Message);
    }

    [TestMethod]
    public void ComputedPersisted_ReferencingColumn_AlterTableAddConstraint_Enforces()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int not null, cc as base + 1 persisted);
            insert p values (2);
            alter table c add constraint fk_c foreign key (cc) references p(id)
            """);
        AreEqual(1, sim.ExecuteScalar("insert c (id, base) values (1, 1); select count(*) from c"));
        _ = sim.AssertSqlError("insert c (id, base) values (2, 99)", 547);
    }

    /// <summary>
    /// The computed value is re-checked when the columns it reads change: an
    /// UPDATE that recomputes the FK column to an orphan value raises Msg 547
    /// even though the UPDATE never names the FK column.
    /// </summary>
    [TestMethod]
    public void ComputedPersisted_ReferencingColumn_UpdateOfUnderlyingColumn_Revalidates()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int not null, cc as base + 1 persisted references p(id));
            insert p values (2), (7);
            insert c (id, base) values (1, 1)
            """);
        var ex = sim.AssertSqlError("update c set base = 90", 547);
        Assert.Contains("UPDATE statement conflicted", ex.Message);
        AreEqual(7, sim.ExecuteScalar("update c set base = 6; select cc from c"));
    }

    /// <summary>
    /// Parent-side enforcement reaches the computed child column too: a
    /// NO ACTION parent DELETE raises Msg 547 naming the computed column, and
    /// ON DELETE CASCADE removes the whole child row (the one delete action a
    /// computed referencing column allows, since it never writes the column).
    /// </summary>
    [TestMethod]
    public void ComputedPersisted_ReferencingColumn_ParentDelete_NoActionRaisesAndCascadeRemoves()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int not null, cc as base + 1 persisted references p(id));
            insert p values (5);
            insert c (id, base) values (1, 4)
            """);
        var ex = sim.AssertSqlError("delete p where id = 5", 547);
        Assert.Contains("REFERENCE constraint", ex.Message);
        Assert.Contains("column 'cc'", ex.Message);

        var cascade = new Simulation();
        _ = cascade.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int not null, cc as base + 1 persisted,
                            constraint fk_c foreign key (cc) references p(id) on delete cascade);
            insert p values (5);
            insert c (id, base) values (1, 4);
            delete p where id = 5
            """);
        AreEqual(0, cascade.ExecuteScalar("select count(*) from c"));
    }

    /// <summary>
    /// A non-persisted computed referencing column is rejected — <b>Msg 1764</b>
    /// from the table-level and ALTER forms, which reach constraint resolution,
    /// and <b>Msg 8183</b> from the inline column form, which real rejects at
    /// parse before resolution (probe-confirmed split).
    /// </summary>
    [TestMethod]
    public void ComputedNonPersisted_ReferencingColumn_TableLevel_Raises1764()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int not null, cc as base + 1,
                            constraint fk_c foreign key (cc) references p(id))
            """, 1764);
        AreEqual("Computed Column 'cc' in table 'c' is invalid for use in 'FOREIGN KEY CONSTRAINT' because it is not persisted.", ex.Errors[0].Message);
    }

    [TestMethod]
    public void ComputedNonPersisted_ReferencingColumn_AlterTableAddConstraint_Raises1764()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int not null, cc as base + 1)
            """);
        var ex = sim.AssertSqlError("alter table c add constraint fk_c foreign key (cc) references p(id)", 1764);
        AreEqual("Computed Column 'cc' in table 'c' is invalid for use in 'FOREIGN KEY CONSTRAINT' because it is not persisted.", ex.Errors[0].Message);
    }

    [TestMethod]
    [DataRow("create table c (id int not null primary key, base int not null, cc as base + 1 foreign key references p(id))")]
    [DataRow("create table c (id int not null primary key, base int not null, cc as base + 1 constraint fk_c references p(id))")]
    public void ComputedNonPersisted_ReferencingColumn_Inline_Raises8183(string createChild)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (id int not null primary key)");
        var ex = sim.AssertSqlError(createChild, 8183);
        AreEqual(
            "Only UNIQUE or PRIMARY KEY constraints can be created on computed columns, while CHECK, FOREIGN KEY, and NOT NULL constraints require that computed columns be persisted.",
            ex.Message);
    }

    /// <summary>
    /// Referential actions that would have to <em>write</em> the computed
    /// referencing column are rejected at declaration: <b>Msg 1765</b> for
    /// ON DELETE SET NULL / SET DEFAULT, <b>Msg 1715</b> for every ON UPDATE
    /// action but NO ACTION. Probed precedence puts 1765 ahead of 1715.
    /// </summary>
    [TestMethod]
    [DataRow("on delete set null", 1765, "Only NO ACTION and CASCADE referential delete actions are allowed for referencing computed column 'cc'.")]
    [DataRow("on delete set default", 1765, "Only NO ACTION and CASCADE referential delete actions are allowed for referencing computed column 'cc'.")]
    [DataRow("on delete set null on update cascade", 1765, "Only NO ACTION and CASCADE referential delete actions are allowed for referencing computed column 'cc'.")]
    [DataRow("on update cascade", 1715, "Only NO ACTION referential update action is allowed for referencing computed column 'cc'.")]
    [DataRow("on update set null", 1715, "Only NO ACTION referential update action is allowed for referencing computed column 'cc'.")]
    public void ComputedPersisted_ReferencingColumn_WritingReferentialAction_Rejected(string actions, int expectedNumber, string expectedTail)
    {
        var ex = new Simulation().AssertSqlError($"""
            create table p (id int not null primary key);
            create table c (id int not null primary key, base int null, cc as base + 1 persisted,
                            constraint fk_c foreign key (cc) references p(id) {actions})
            """, expectedNumber);
        AreEqual($"Foreign key 'fk_c' creation failed. {expectedTail}", ex.Message);
    }

    /// <summary>
    /// The referenced (parent) side accepts a PERSISTED computed column when it
    /// carries the PK / UNIQUE the FK needs, and enforces against its stored
    /// value — probe-confirmed, including the Msg 547 naming the computed
    /// column.
    /// </summary>
    [TestMethod]
    public void ComputedPersisted_ReferencedColumn_EnforcesAgainstStoredValue()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key, b int not null, pc as b * 2 persisted unique);
            create table c (id int not null primary key, r int null, constraint fk_c foreign key (r) references p(pc));
            insert p (id, b) values (1, 21)
            """);
        AreEqual(1, sim.ExecuteScalar("insert c values (1, 42); select count(*) from c"));
        var ex = sim.AssertSqlError("insert c values (2, 43)", 547);
        Assert.Contains("column 'pc'", ex.Message);
    }

    /// <summary>
    /// A referenced computed column that isn't persisted is Msg 1784, whichever
    /// form declares the key and whatever holds the column unique — after the
    /// referencing column's own computed-column rules, ahead of a type mismatch
    /// and of <c>SET NULL</c> on a NOT NULL column (probed 2026-12-24 against SQL
    /// Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table c (r int constraint fk_c references p(pc))", 1784)]
    [DataRow("create table c (r int, constraint fk_c foreign key (r) references dbo.p(pc))", 1784)]
    [DataRow("create table c (r int); alter table c with nocheck add constraint fk_c foreign key (r) references p(pc)", 1784)]
    [DataRow("create table c (r varchar(9) constraint fk_c references p(pc))", 1784)]
    [DataRow("create table c (r int not null constraint fk_c references p(pc) on delete set null)", 1784)]
    [DataRow("create table c (b int, r as b + 1, constraint fk_c foreign key (r) references p(pc))", 1764)]
    [DataRow("create table c (b int, r as b + 1 persisted, constraint fk_c foreign key (r) references p(pc) on update cascade)", 1715)]
    [DataRow("create table c (r int constraint fk_c references p(px))", 1776)]
    public void ComputedNonPersisted_ReferencedColumn_Refused(string createChild, int number)
    {
        var ex = new Simulation().AssertSqlError($"create table p (id int not null primary key, b int not null, pc as b * 2 unique, px as b * 3); {createChild}", number);
        if (number == 1784)
            AreEqual("Cannot create the foreign key 'fk_c' because the referenced column 'p.pc' is a non-persisted computed column.", ex.Errors[0].Message);
    }

    /// <summary>
    /// The <c>FOREIGN KEY</c> noise phrase an inline column-level FK may carry
    /// ahead of <c>REFERENCES</c> is accepted on an ordinary column too, named
    /// or not.
    /// </summary>
    [TestMethod]
    [DataRow("create table c (id int not null primary key, r int foreign key references p(id))")]
    [DataRow("create table c (id int not null primary key, r int constraint fk_c foreign key references p(id))")]
    public void InlineForeignKeyNoisePhrase_OnOrdinaryColumn_Accepted(string createChild)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table p (id int not null primary key); {createChild}");
        _ = sim.AssertSqlError("insert c values (1, 99)", 547);
    }

    /// <summary>
    /// A referenced <c>UNIQUE</c> column may be NULL, and the NULL-keyed parent
    /// row is one no child can reference — so deleting it neither rejects nor
    /// cascades, whatever the referential action. Matches SQL Server 2025
    /// (2026-08-02).
    /// </summary>
    [TestMethod]
    [DataRow("")]
    [DataRow("on delete cascade")]
    public void DeleteParentRowWithNullUniqueKey_LeavesChildrenAlone(string action)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"""
            create table p (id int null unique, tag nvarchar(5));
            create table c (cid int not null primary key, pid int null references p(id) {action});
            insert p values (null, 'n'), (1, 'a');
            insert c values (10, 1);
            delete p where tag = 'n'
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from p"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from c where pid = 1"));
    }

    // --- The aliased DELETE form enforces parent-side FKs like the plain one ---
    //
    // `DELETE <alias> FROM …` runs a different execution path from
    // `DELETE FROM t WHERE …`, and that path decides up front whether it needs
    // to decode each row's full old values. Parent-side FK handling reads those
    // decoded rows and does nothing when they're absent — so omitting the
    // incoming-FK term from that decision silently disabled *every* referential
    // action for the aliased form: no Msg 547, no cascade, no SET NULL. It left
    // orphaned children behind rather than failing loudly, which is why these
    // pin the resulting state and not just the error.

    /// <summary>
    /// Every spelling that addresses the same parent row has to refuse it —
    /// the aliased form with and without a join, and joined to a table
    /// variable (the shape an INSTEAD OF trigger body takes against DELETED).
    /// </summary>
    [TestMethod]
    [DataRow("delete from p where id = 1")]
    [DataRow("delete x from p x where x.id = 1")]
    [DataRow("delete x from p x inner join c on c.pid = x.id")]
    [DataRow("declare @d table (id int); insert @d values (1); delete x from @d d inner join p x on x.id = d.id")]
    public void ParentSideForeignKey_IsEnforcedByEveryDeleteForm(string deleteStatement)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, pid int not null references p(id));
            insert p values (1), (2);
            insert c values (10, 1)
            """);
        _ = sim.AssertSqlError(deleteStatement, 547);
        // The refusal has to leave the row in place — an enforcement path that
        // raised after tombstoning would still corrupt the table.
        AreEqual(2, sim.ExecuteScalar("select count(*) from p"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from c"));
    }

    /// <summary>
    /// CASCADE and SET NULL read the same decoded rows the Msg 547 check does,
    /// so the aliased form has to run them too.
    /// </summary>
    [TestMethod]
    public void ReferentialActions_FireThroughTheAliasedDeleteForm()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table cas (id int not null primary key, pid int null references p(id) on delete cascade);
            create table sn (id int not null primary key, pid int null references p(id) on delete set null);
            insert p values (1), (2);
            insert cas values (10, 1), (11, 2);
            insert sn values (20, 1), (21, 2);
            delete x from p x where x.id = 1
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from p"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from cas"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from sn where pid is null"));
    }

    /// <summary>
    /// The UPDATE forms decide the same way, so changing a referenced key
    /// has to refuse through every spelling.
    /// </summary>
    [TestMethod]
    [DataRow("update p set id = 3 where id = 1")]
    [DataRow("update x set id = 3 from p x where x.id = 1")]
    [DataRow("update x set id = 3 from p x inner join c on c.pid = x.id")]
    [DataRow("declare @d table (id int); insert @d values (1); update x set id = 3 from @d d inner join p x on x.id = d.id")]
    public void ParentSideForeignKey_IsEnforcedByEveryUpdateForm(string updateStatement)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table c (id int not null primary key, pid int not null references p(id));
            insert p values (1), (2);
            insert c values (10, 1)
            """);
        _ = sim.AssertSqlError(updateStatement, 547);
        AreEqual(1, sim.ExecuteScalar("select count(*) from p where id = 1"));
    }

    /// <summary>
    /// A referential action's rewrite of the child is judged as an UPDATE of
    /// it: a CHECK refuses naming the parent's statement, and a key refuses a
    /// duplicate the rewrite makes (probed 2026-10-04 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("create table c (id int primary key, pk int references p on update cascade, check (pk > 5)); insert c values (1, 10)",
        "update p set k = 1 where k = 10", 547, "The UPDATE statement conflicted with the CHECK constraint")]
    [DataRow("create table c (id int primary key, pk int references p on delete set null, check (pk is not null)); insert c values (1, 10)",
        "delete p where k = 10", 547, "The DELETE statement conflicted with the CHECK constraint")]
    [DataRow("create table c (id int primary key, pk int unique references p on delete set null); insert c values (1, 10), (2, 20)",
        "delete p", 2627, "Violation of UNIQUE KEY constraint")]
    public void ReferentialAction_JudgesTheRewrittenChildRows(string child, string statement, int number, string message)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (k int primary key); insert p values (10), (20); " + child);
        Assert.Contains(message, sim.AssertSqlError(statement, number).Errors[0].Message);
        AreEqual(2, sim.ExecuteScalar("select count(*) from p"));
    }

    /// <summary>The rewritten child row takes a new rowversion and ROW START, as an UPDATE of it does.</summary>
    [TestMethod]
    public void ReferentialAction_StampsTheRewrittenChildRow()
        => AreEqual("bumped,advanced", new Simulation().ExecuteScalar("""
            create table p (k int primary key);
            create table c (id int primary key, pk int references p on update cascade, rv rowversion,
                s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time (s, e));
            insert p values (10);
            insert c (id, pk) values (1, 10);
            declare @rv binary(8), @s datetime2;
            select @rv = rv, @s = s from c;
            waitfor delay '00:00:00.020';
            update p set k = 7;
            select concat(iif((select rv from c) = @rv, 'same', 'bumped'), ',', iif((select s from c) > @s, 'advanced', 'same'))
            """));

    /// <summary>
    /// ON UPDATE CASCADE and SET NULL fire through the joined UPDATE form.
    /// </summary>
    [TestMethod]
    public void ReferentialActions_FireThroughTheJoinedUpdateForm()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table p (id int not null primary key);
            create table cas (id int not null primary key, pid int null references p(id) on update cascade);
            create table sn (id int not null primary key, pid int null references p(id) on update set null);
            insert p values (1), (2);
            insert cas values (10, 1), (11, 2);
            insert sn values (20, 1), (21, 2);
            update x set id = 3 from p x inner join (select 1 as k) s on s.k = x.id
            """);
        AreEqual(1, sim.ExecuteScalar("select count(*) from cas where pid = 3"));
        AreEqual(1, sim.ExecuteScalar("select count(*) from sn where pid is null"));
    }

    /// <summary>
    /// Msg 547 names the table's own database, not the simulator's default —
    /// the same rule Msg 515 follows.
    /// </summary>
    [TestMethod]
    public void ParentSideForeignKeyViolation_NamesTheTablesOwnDatabase()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create database other",
            """
            use other;
            create table p (id int not null primary key);
            create table c (id int not null primary key, pid int not null references p(id));
            insert p values (1);
            insert c values (10, 1)
            """);
        Assert.Contains("in database \"other\"", sim.AssertSqlError("use other; delete from p where id = 1", 547).Message);
    }

    // --- The Msg 1785 cascade rule: only CASCADE propagates a delete ---
    //
    // An edge *reaches* its child when its action isn't NO_ACTION, but only
    // CASCADE *propagates* — SET NULL and SET DEFAULT write the child row
    // rather than deleting it, so nothing fires from that child in turn. One
    // operation on one root then has to land on each table at most once: a
    // second arrival is "multiple cascade paths", an arrival back at the root
    // is "cycles". Each case below is probed against SQL Server 2025 over its
    // own tables — sharing a set lets an earlier rejection change what the
    // next case is asking. Full table in docs/foreign-keys.md.

    /// <summary>
    /// The SET NULL first hop stops the delete, so C is reached once and the
    /// triangle is accepted.
    /// </summary>
    [TestMethod]
    public void SetNullFirstHop_DoesNotFormASecondCascadePath()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table a (id int not null primary key);
            create table b (id int not null primary key,
                aid int null references a (id) on delete set null);
            create table c (id int not null primary key,
                bid int null references b (id) on delete cascade,
                aid int null references a (id) on delete cascade);
            select count(*) from c
            """));

    [TestMethod]
    public void CascadeFirstHop_FormsASecondCascadePath_RaisesMsg1785()
        => new Simulation().AssertSqlError("""
            create table a (id int not null primary key);
            create table b (id int not null primary key,
                aid int null references a (id) on delete cascade);
            create table c (id int not null primary key,
                bid int null references b (id) on delete cascade,
                aid int null references a (id) on delete cascade)
            """, 1785);

    /// <summary>
    /// A loop of SET NULLs never travels, so real accepts it — the shape a
    /// pair of tables each holding an optional reference to the other takes.
    /// </summary>
    [TestMethod]
    public void SetNullLoop_IsAccepted()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table x (id int not null primary key, yid int null);
            create table y (id int not null primary key,
                xid int null references x (id) on delete set null);
            alter table x add constraint fk_x_y foreign key (yid) references y (id) on delete set null;
            select count(*) from x
            """));

    [TestMethod]
    public void LoopWithOneCascade_RaisesMsg1785()
        => new Simulation().AssertSqlError("""
            create table x (id int not null primary key, yid int null);
            create table y (id int not null primary key,
                xid int null references x (id) on delete cascade);
            alter table x add constraint fk_x_y foreign key (yid) references y (id) on delete set null
            """, 1785);

    [TestMethod]
    public void PlainCascadeChain_IsAccepted()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table a (id int not null primary key);
            create table b (id int not null primary key,
                aid int null references a (id) on delete cascade);
            create table c (id int not null primary key,
                bid int null references b (id) on delete cascade);
            select count(*) from c
            """));

    /// <summary>
    /// Two roots that reach the same sink independently each land on it once.
    /// </summary>
    [TestMethod]
    public void TwoIndependentCascadeParents_AreAccepted()
        => AreEqual(0, new Simulation().ExecuteScalar("""
            create table a (id int not null primary key);
            create table b (id int not null primary key);
            create table c (id int not null primary key,
                aid int null references a (id) on delete cascade,
                bid int null references b (id) on delete cascade);
            select count(*) from c
            """));

    [TestMethod]
    public void SelfReferencingCascade_RaisesMsg1785()
        => new Simulation().AssertSqlError(
            "create table a (id int not null primary key, pid int null references a (id) on delete cascade)",
            1785);

    /// <summary>
    /// A referential action fires the <b>child</b> table's AFTER triggers.
    /// Real treats the cascade as part of the firing statement, so the child's
    /// trigger runs at the statement's own nesting level and all of the
    /// cascade's rows for one table arrive in a single invocation. Probed
    /// against SQL Server 2025.
    /// </summary>
    [TestMethod]
    public void CascadeDelete_FiresTheChildDeleteTrigger()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table tlog (seq int identity(1,1), note varchar(100));
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on delete cascade, a int not null, c as a * 10);
            insert par values (1);
            insert ch (id, pid, a) values (1, 1, 7), (2, 1, 8)
            """,
            """
            create trigger trg_ch on ch after delete as
              insert tlog(note) select concat('rows=', (select count(*) from deleted), ' nest=', TRIGGER_NESTLEVEL())
            """);
        _ = sim.ExecuteNonQuery("delete par where id = 1");
        // One invocation carrying both cascaded rows, at the statement's level.
        AreEqual("rows=2 nest=1", sim.ExecuteScalar("select note from tlog"));
    }

    /// <summary>The `deleted` image carries computed columns, persisted or not.</summary>
    [TestMethod]
    public void CascadeDelete_ChildTriggerSeesComputedColumns()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table tlog (note varchar(100));
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on delete cascade,
                             a int not null, cn as a * 10, cp as a * 100 persisted);
            insert par values (1);
            insert ch (id, pid, a) values (1, 1, 7)
            """,
            "create trigger trg_ch on ch after delete as insert tlog select concat('cn=', cn, ' cp=', cp) from deleted");
        _ = sim.ExecuteNonQuery("delete par where id = 1");
        AreEqual("cn=70 cp=700", sim.ExecuteScalar("select note from tlog"));
    }

    /// <summary>
    /// `ON DELETE SET NULL` and `ON UPDATE CASCADE` are UPDATEs on the child, so
    /// they fire its AFTER UPDATE trigger with both images.
    /// </summary>
    [TestMethod]
    public void SetNullCascade_FiresTheChildUpdateTrigger()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table tlog (note varchar(100));
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on delete set null);
            insert par values (1);
            insert ch values (1, 1)
            """,
            """
            create trigger trg_ch on ch after update as
              insert tlog select concat('old=', isnull(cast(d.pid as varchar(5)), '<N>'), ' new=', isnull(cast(i.pid as varchar(5)), '<N>'))
              from deleted d join inserted i on d.id = i.id
            """);
        _ = sim.ExecuteNonQuery("delete par where id = 1");
        AreEqual("old=1 new=<N>", sim.ExecuteScalar("select note from tlog"));
    }

    [TestMethod]
    public void UpdateCascade_FiresTheChildUpdateTrigger()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table tlog (note varchar(100));
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on update cascade);
            insert par values (5);
            insert ch values (9, 5)
            """,
            "create trigger trg_ch on ch after update as insert tlog select concat('new=', i.pid) from inserted i");
        _ = sim.ExecuteNonQuery("update par set id = 50 where id = 5");
        AreEqual("new=50", sim.ExecuteScalar("select note from tlog"));
    }

    /// <summary>
    /// Deepest-first: a grandchild's trigger fires before its parent's, and the
    /// table the statement named fires last — all at the same nesting level.
    /// </summary>
    [TestMethod]
    public void MultiLevelCascade_FiresDeepestFirst()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table tlog (seq int identity(1,1), note varchar(50));
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on delete cascade);
            create table gc (id int not null primary key, cid int null references ch(id) on delete cascade);
            insert par values (1); insert ch values (1, 1); insert gc values (100, 1)
            """,
            "create trigger trg_gc on gc after delete as insert tlog(note) select 'gc' from deleted",
            "create trigger trg_ch on ch after delete as insert tlog(note) select 'ch' from deleted",
            "create trigger trg_par on par after delete as insert tlog(note) select 'par' from deleted");
        _ = sim.ExecuteNonQuery("delete par where id = 1");
        AreEqual("gc ch par", sim.ExecuteScalar("select string_agg(note, ' ') within group (order by seq) from tlog"));
    }

    /// <summary>
    /// The client's `@@ROWCOUNT` for the statement stays the parent's, even
    /// though the trigger itself sees the cascaded child count.
    /// </summary>
    [TestMethod]
    public void Cascade_LeavesTheStatementRowCountAlone()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table tlog (note varchar(50));
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on delete cascade);
            insert par values (1);
            insert ch values (1, 1), (2, 1), (3, 1)
            """,
            "create trigger trg_ch on ch after delete as insert tlog select concat('rc=', @@ROWCOUNT)");
        AreEqual(1, sim.ExecuteScalar("delete par where id = 1; select @@ROWCOUNT"));
        AreEqual("rc=3", sim.ExecuteScalar("select note from tlog"));
    }

    /// <summary>
    /// A cascade rewrites the child's FK columns, so anything computed from
    /// them moves too — a PERSISTED computed column would otherwise keep its
    /// pre-cascade value on disk.
    /// </summary>
    [TestMethod]
    public void UpdateCascade_RecomputesTheChildsComputedColumns()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on update cascade,
                             cp as isnull(pid, -1) persisted, cn as isnull(pid, -1));
            insert par values (1);
            insert ch (id, pid) values (1, 1);
            update par set id = 9 where id = 1
            """);
        AreEqual("9 9 9", sim.ExecuteScalar("select concat(pid, ' ', cp, ' ', cn) from ch"));
    }

    /// <summary>
    /// A <c>CASCADE</c> and an INSTEAD OF trigger covering the <b>same verb</b>
    /// are mutually exclusive, refused from whichever side arrives second.
    /// The pairing is action-matched and CASCADE-only: <c>SET NULL</c> /
    /// <c>SET DEFAULT</c> never conflict, and an INSTEAD OF DELETE coexists
    /// with <c>ON UPDATE CASCADE</c> (probe-confirmed across the matrix —
    /// Insite.Commerce ships <c>Brand_Instead_Of_Delete</c> beside an
    /// <c>ON DELETE SET NULL</c> foreign key).
    /// </summary>
    [TestMethod]
    [DataRow("on delete set null", "delete")]
    [DataRow("on delete set default", "delete")]
    [DataRow("on update cascade", "delete")]
    [DataRow("on delete cascade", "update")]
    public void NonMatchingCascade_AndInsteadOfTrigger_Coexist(string action, string triggerVerb)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table par (id int not null primary key); "
                + $"create table ch (id int not null primary key, pid int null default null references par(id) {action})",
            $"create trigger trg_ch on ch instead of {triggerVerb} as select 1");
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.triggers where name = 'trg_ch'"));
    }

    [TestMethod]
    public void CascadingForeignKey_AndInsteadOfTrigger_AreMutuallyExclusive()
    {
        var triggerSecond = new Simulation();
        _ = triggerSecond.ExecuteNonQuery("""
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null references par(id) on delete cascade)
            """);
        triggerSecond.AssertSqlError(
            "create trigger trg_ch on ch instead of delete as select 1",
            2113,
            "Cannot create INSTEAD OF DELETE or INSTEAD OF UPDATE TRIGGER 'trg_ch' on table 'dbo.ch'. This is  because the table has a FOREIGN KEY with cascading DELETE or UPDATE.");
        // INSTEAD OF INSERT doesn't collide with a cascading DELETE.
        _ = triggerSecond.ExecuteNonQuery("create trigger trg_ins on ch instead of insert as select 1");

        var fkSecond = new Simulation();
        fkSecond.ExecuteBatches(
            """
            create table par (id int not null primary key);
            create table ch (id int not null primary key, pid int null)
            """,
            "create trigger trg_ch on ch instead of delete as select 1");
        var ex = fkSecond.AssertSqlError(
            "alter table ch add constraint fk_ch foreign key (pid) references par(id) on delete cascade", 1787);
        Assert.Contains("with cascaded DELETE or UPDATE on table 'ch' because the table has an INSTEAD OF DELETE or UPDATE TRIGGER", ex.Message);
    }

    /// <summary>
    /// A key referencing its own table is checked once the statement's rows
    /// are in, so a row may reference itself or a later row (probed
    /// 2026-10-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert t values (1, 1)")]
    [DataRow("insert t values (2, 3), (3, null)")]
    public void SelfReferencingKey_RowsOfTheStatementCount(string insert)
        => AreEqual(1, new Simulation().ExecuteScalar<int>($"create table t (id int primary key, p int references t(id)); {insert}; select 1"));

    [TestMethod]
    public void SelfReferencingKey_MissingRowStillRefuses()
        => _ = new Simulation().AssertSqlError("create table t (id int primary key, p int references t(id)); insert t values (1, 9)", 547);

    /// <summary>A SET DEFAULT whose default names no parent fails the parent's statement (probed 2026-10-01).</summary>
    [TestMethod]
    public void SetDefault_DefaultWithoutParent_RaisesMsg547()
    {
        var ex = new Simulation().AssertSqlError("""
            create table p (id int primary key); insert p values (1);
            create table c (pid int default 0 references p(id) on delete set default); insert c values (1);
            delete p where id = 1
            """, 547);
        StartsWith("The DELETE statement conflicted with the FOREIGN KEY constraint", ex.Errors[0].Message);
    }

    [TestMethod]
    [DataRow("create table p (id int primary key); create table c (pid int not null references p(id) on delete set null)", 1761)]
    [DataRow("create table c (x int references master.dbo.spt_values(number))", 1763)]
    [DataRow("create table #p (id int primary key); create table c (x int references #p(id))", 1766)]
    [DataRow("create table a (id int primary key); create table b (id int primary key, aid int references a(id) on delete cascade); create table c (bid int references b(id) on delete cascade, aid int references a(id) on delete cascade)", 1785)]
    public void ForeignKeyDeclaration_FollowedByMsg1750(string sql, int number)
    {
        var ex = new Simulation().AssertSqlError($"{sql}; select 1", number);
        AreEqual(1750, ex.Errors[1].Number);
    }

    [TestMethod]
    public void ForeignKey_ColumnCountMismatch_RaisesMsg8139()
        => new Simulation().AssertSqlError("create table p (a int, b int, primary key (a, b)); create table c (x int, y int, foreign key (x, y) references p(a))", 8139,
            "Number of referencing columns in foreign key differs from number of referenced columns, table 'c'.");

    /// <summary>
    /// A DROP TABLE list reports the table a key still references and drops
    /// the rest; outside a transaction the batch goes on (probed 2026-10-01
    /// against SQL Server 2025).
    /// </summary>
    [TestMethod]
    public void DropTableList_ReferencedTableRefused_DropsTheRest()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table p (id int primary key); create table c (x int references p(id))");
        var ex = Throws<SimulatedSqlException>(() => simulation.ExecuteNonQuery("drop table p, c; create table later (a int)"));
        AreEqual(3726, ex.Number);
        AreEqual("later,p", (string?)simulation.ExecuteScalar("select string_agg(name, ',') within group (order by name) from sys.tables"));
    }

    [TestMethod]
    public void ForeignKey_RestsOnAnEnabledUnfilteredUniqueIndex_KeysMatchedInOrder()
    {
        // A unique index stands in for a key constraint, DESC keys and
        // INCLUDE columns allowed; a filtered or disabled one doesn't, and the
        // keys must match in declared order (probed 2026-10-02 against SQL
        // Server 2025).
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table p (a int not null, b int not null, c int null, d int not null);
            create unique index ux_ab on p (a, b);
            create unique index ux_c on p (c) where c is not null;
            create unique index ux_d on p (d desc) include (a);
            create unique index ux_bd on p (b, d);
            alter index ux_bd on p disable;
            """,
            "create table c2 (a int, b int, constraint f2 foreign key (a, b) references p (a, b))",
            "create table c4 (d int constraint f4 references p (d))");
        _ = sim.AssertSqlError("create table c1 (a int, b int, constraint f1 foreign key (b, a) references p (b, a))", 1776);
        _ = sim.AssertSqlError("create table c3 (c int constraint f3 references p (c))", 1776);
        _ = sim.AssertSqlError("create table c5 (b int, d int, constraint f5 foreign key (b, d) references p (b, d))", 1776);
        Assert.AreEqual("f2:ux_ab,f4:ux_d", sim.ExecuteScalar(
            "select string_agg(concat(constraint_name, ':', unique_constraint_name), ',') within group (order by constraint_name) from information_schema.referential_constraints"));
        Assert.AreEqual("f2:2,f4:4", sim.ExecuteScalar(
            "select string_agg(concat(name, ':', key_index_id), ',') within group (order by name) from sys.foreign_keys"));

        // The key is enforced, and the index can't be dropped from under it.
        _ = sim.ExecuteNonQuery("insert p values (1, 2, null, 3); insert c2 values (1, 2)");
        _ = sim.AssertSqlError("insert c2 values (1, 3)", 547);
        var drop = sim.AssertSqlError("drop index ux_ab on p", 3723);
        Assert.AreEqual(6, drop.State);
    }

    [TestMethod]
    public void ForeignKey_DisablingTheUniqueIndexItRestsOn_DisablesIt()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table p (d int not null); create unique index ux_d on p (d)",
            "create table c (d int constraint f references p (d))");
        using var connection = sim.CreateOpenConnection();
        var messages = new List<string>();
        ((SimulatedDbConnection)connection).InfoMessage += (_, e) => messages.AddRange(e.Errors.Select(static error => error.Message));
        _ = connection.CreateCommand("alter index ux_d on p disable").ExecuteNonQuery();
        Assert.AreEqual("Warning: Foreign key 'f' on table 'c' referencing table 'p' was disabled as a result of disabling the index 'ux_d'.", string.Join("|", messages));
        Assert.AreEqual("1:1", connection.CreateCommand("select concat(is_disabled, ':', is_not_trusted) from sys.foreign_keys").ExecuteScalar());
    }

    // The check asks what the parent holds once the statement is done (probed 2026-12-26 against SQL Server 2025).
    [TestMethod]
    [DataRow("update p set id = id + 1")]
    [DataRow("update p set id = 5 - id")]
    [DataRow("merge p t using (values (1), (2), (3), (4)) s (id) on t.id = s.id when matched then update set id = 5 - t.id;")]
    [DataRow("merge p t using (values (2), (3)) s (id) on 1 = 0 when not matched then insert values (s.id) when not matched by source then delete;")]
    [DataRow("merge p t using (values (2), (3)) s (id) on 1 = 0 when not matched then insert values (s.id) when not matched by source then delete output $action;")]
    [DataRow("update p set id = id where id = 2")]
    public void NoAction_AdmitsAKeyThatMovesToAnotherRow(string statement)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table p (id int primary key); insert p values (1), (2), (3), (4); create table c (pid int references p (id)); insert c values (2), (null), (3)");
        using (var reader = simulation.ExecuteReader(statement))
        {
            while (reader.Read())
            {
            }
        }
        Assert.AreEqual(2, simulation.ExecuteScalar("select count(*) from c join p on p.id = c.pid"));
        _ = simulation.AssertSqlError("update p set id = id + 10", 547);
        _ = simulation.AssertSqlError("merge p t using (values (3)) s (id) on 1 = 0 when not matched then insert values (s.id) when not matched by source then delete;", 547);
    }

    [TestMethod]
    public void NoAction_OfATableOnItself_AdmitsAShiftOfBothColumns()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key, up int references t (id)); insert t values (1, null), (2, 1), (3, 2); update t set id = id + 1, up = up + 1");
        Assert.AreEqual("2: 3:2 4:3", simulation.ExecuteScalar("select string_agg(concat(id, ':', up), ' ') within group (order by id) from t"));
        _ = simulation.AssertSqlError("update t set id = id + 1", 547);
    }

    /// <summary>
    /// The triggers a cascade sets off fire once all of it is done, the last
    /// table reached first and the written one last, each seeing every table
    /// as the statement leaves it; one a NO ACTION key refuses fires none
    /// (compared 2026-12-29 with SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("delete p where id = 1", "d upd 1: 2 1 1 1,g del 2: 2 1 1 1,c del 2: 2 1 1 1,p del 1: 2 1 1 1")]
    [DataRow("update p set id = id + 10 where id < 3", "d upd 2: 3 3 3 0,c upd 3: 3 3 3 0,p upd 2: 3 3 3 0")]
    [DataRow("merge p t using (values (1, 0), (2, 5)) s (id, k) on t.id = s.id when matched and s.k = 0 then delete when matched then update set id = 50;", "d upd 2: 2 1 1 0,g del 2: 2 1 1 0,c upd 3: 2 1 1 0,c del 3: 2 1 1 0,p upd 2: 2 1 1 0,p del 2: 2 1 1 0")]
    [DataRow("delete p", "")]
    public void CascadeTriggers_FireOnceEveryTableIsWritten(string statement, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table p (id int primary key); create table note (id int identity, n varchar(60))",
            "create table c (id int primary key, pid int references p on delete cascade on update cascade)",
            "create table g (id int primary key, cid int references c on delete cascade)",
            "create table d (id int primary key, pid int references p on delete set null on update set null)",
            "create table k (pid int references p)",
            "insert p values (1), (2), (3); insert c values (10, 1), (11, 1), (20, 2); insert g values (100, 10), (101, 11), (200, 20); insert d values (1, 1), (2, 2); insert k values (3)");
        foreach (var table in (string[])["p", "c", "g", "d"])
        {
            foreach (var (action, name) in new[] { ("delete", "del"), ("update", "upd") })
            {
                _ = simulation.ExecuteNonQuery($"create trigger {name}{table} on {table} after {action} as declare @r int = @@rowcount; insert note select concat('{table} {name} ', @r, ': ', (select count(*) from p), ' ', (select count(*) from c), ' ', (select count(*) from g), ' ', (select count(pid) from d))");
            }
        }
        using var connection = simulation.CreateOpenConnection();
        if (expected.Length == 0)
        {
            _ = simulation.AssertSqlError(statement, 547);
            AreEqual("|3", connection.CreateCommand("select concat((select string_agg(n, ',') from note), '|', (select count(*) from p))").ExecuteScalar());
            // An identity a trigger would have drawn isn't, either.
            AreEqual(1, connection.CreateCommand("insert note values ('x'); select cast(@@identity as int)").ExecuteScalar());
        }
        else
        {
            _ = connection.CreateCommand(statement).ExecuteNonQuery();
            AreEqual(expected, connection.CreateCommand("select string_agg(n, ',') within group (order by id) from note").ExecuteScalar());
        }
    }

    /// <summary>A statement whose OUTPUT goes to the client fires no trigger of a table it cascades to (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("delete p output deleted.id where id = 1", 0)]
    [DataRow("update p set id = 9 output inserted.id where id = 1", 0)]
    [DataRow("merge p t using (select 1 k) s on t.id = s.k when matched then delete output deleted.id;", 0)]
    [DataRow("declare @o table (id int); delete p output deleted.id into @o output deleted.id where id = 1", 0)]
    [DataRow("declare @o table (id int); delete p output deleted.id into @o where id = 1", 1)]
    [DataRow("delete p where id = 1", 1)]
    [DataRow("create table #x (id int); insert #x select id from (delete p output deleted.id where id = 1) d", 1)]
    public void CascadeTriggers_UnderOutput(string statement, int fired)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table p (id int primary key); create table c (pid int references p on delete cascade on update cascade); create table note (i int)",
            "insert p values (1), (2); insert c values (1), (2)",
            "create trigger tr on c after delete, update as insert note values (1)",
            statement);
        AreEqual(fired, simulation.ExecuteScalar("select count(*) from note"));
        AreEqual(0, simulation.ExecuteScalar("select count(*) from c where pid = 1"));
    }
}
