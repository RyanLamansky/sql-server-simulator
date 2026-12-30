using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Keys, inline indexes and foreign key lists a declaration can't have, which
/// real refuses as the batch compiles: nothing ahead of the statement runs and
/// a branch not taken refuses too. Every expectation probed 2026-12-30 against
/// SQL Server 2025.
/// </summary>
[TestClass]
public sealed class DeclaredKeyTests
{
    [TestMethod]
    [DataRow("a int, unique (a, a)", "1909 1750")]
    [DataRow("a int, primary key (a, a)", "1909 1750")]
    [DataRow("a int, index i (a, a)", "1909 1750")]
    [DataRow("a int, index i (a) include (a)", "1909 1750")]
    [DataRow("a int, index i (nosuch)", "1911 1750")]
    [DataRow("a int, index i (a) where nosuch > 1", "207 1750")]
    [DataRow("a int null, primary key (a)", "8111 1750")]
    [DataRow("a int, b as a + 1 primary key", "1711 1750")]
    [DataRow("a varchar(max) primary key", "1919 1750")]
    [DataRow("a xml unique", "1919 1750")]
    [DataRow("a varchar(max), index i (a)", "1919 1750")]
    [DataRow("a int primary key clustered, b int unique clustered", "8112")]
    [DataRow("a int, index i clustered (a), index j clustered (a)", "8112")]
    [DataRow("a int, index i (a), index i (a)", "8168")]
    public void AnUnusableDeclaration_StopsTheBatchFromStarting(string columns, string numbers)
    {
        foreach (var declaration in (string[])[$"if 1 = 0 create table t ({columns})", $"create table ran ({columns})", $"create table #t ({columns})", $"declare @t table ({columns})", $"create type tt as table ({columns})"])
        {
            var sim = new Simulation();
            _ = sim.ExecuteNonQuery("create table ran (a int)");
            var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"insert ran values (1); {declaration}"));
            AreEqual(numbers, string.Join(' ', ex.Errors.Select(static error => error.Number)), declaration);
            AreEqual(0, sim.ExecuteScalar("select count(*) from ran"), declaration);
        }
    }

    [TestMethod]
    [DataRow("a int constraint q check (a > 1), b int constraint q check (b > 1)", "8168")]
    [DataRow("a int, constraint q unique (a), index q (a)", "8168")]
    [DataRow("a int, foreign key (nosuch) references p (id)", "1769 1750")]
    [DataRow("a int, foreign key (a, a) references p (id)", "8136")]
    [DataRow("a int, foreign key (a) references p (id, id)", "8136")]
    [DataRow("a int, foreign key (a, a) references p (id, n)", "8136 8139")]
    [DataRow("a int, b int, foreign key (a, b) references p (id)", "8139")]
    public void AnUnusableConstraint_StopsTheBatchFromStarting(string columns, string numbers)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table p (id int primary key, n int)");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery($"insert p values (1, 1); if 1 = 0 create table t ({columns})"));
        AreEqual(numbers, string.Join(' ', ex.Errors.Select(static error => error.Number)));
        AreEqual(0, sim.ExecuteScalar("select count(*) from p"));
    }

    [TestMethod]
    [DataRow("a int, c as rand(), index i (c)")]
    [DataRow("a int, b int, index i (a) include (nosuch)")]
    [DataRow("a int sparse primary key")]
    [DataRow("a int, b int, foreign key (a, b) references p")]
    public void ARefusalOfTheRun_LeavesABranchNotTakenAlone(string columns)
        => AreEqual(1, new Simulation().ExecuteScalar($"create table p (id int primary key); if 1 = 0 create table t ({columns}); select 1"));

    [TestMethod]
    public void ForeignKeyWithoutAReferencedList_OfAnotherLength_IsMsg1774()
        => new Simulation().AssertSqlError(
            "create table p (id int primary key); create table c (a int, b int, constraint fk foreign key (a, b) references p)",
            1774,
            "The number of columns in the referencing column list for foreign key 'fk' does not match those of the primary key in the referenced table 'p'.");

    [TestMethod]
    [DataRow("alter table t add constraint q unique (a, a)", 1909)]
    [DataRow("alter table t add constraint q foreign key (a, a) references t (id)", 8136)]
    [DataRow("alter table t drop constraint ck, ck", 8168)]
    public void AlterTable_NamingOneTwice_IsRefused(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, a int constraint ck check (a > 0))");
        var ex = Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery(statement));
        AreEqual(number, ex.Errors[0].Number);
        AreEqual(1, sim.ExecuteScalar("select count(*) from sys.check_constraints"));
    }

    [TestMethod]
    [DataRow("create table t (a int, unique (a, a))", 1750)]
    [DataRow("create table t (a int, foreign key (a, a) references p (id, n))", 8136)]
    public void ARefusalInADynamicBatch_IsWhatTheCatchReads(string statement, int number)
        => AreEqual(number, new Simulation().ExecuteScalar(
            $"create table p (id int primary key, n int); begin try exec ('{statement}') end try begin catch select error_number() end catch"));
}
