using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The run-time errors that end the batch and roll its transaction back whatever
/// XACT_ABORT says, and which a TRY catches with the transaction doomed. Every
/// expectation was read off SQL Server 2025, on 2026-12-30 and 2027-01-01.
/// </summary>
[TestClass]
public sealed class TransactionEndingErrorTests
{
    private const string Setup = """
        create table t (m money, sm smallmoney, l varchar(20), two varchar(20), bad varchar(20), name varchar(20), zero int);
        insert t values (1234.5, 1234.5, '9999999999', '[1,2]', '[1,"a"]', 'nope', 0)
        """;

    [TestMethod]
    [DataRow("cast(m as varchar(2))", 234)]
    [DataRow("cast(sm as varchar(2))", 292)]
    [DataRow("cast(l as smallmoney)", 294)]
    [DataRow("cast(two as vector(3))", 42204)]
    [DataRow("cast(bad as vector(2))", 13670)]
    [DataRow("vector_distance('cosine', cast(two as vector(2)), cast('[1,2,3]' as vector(3)))", 42204)]
    [DataRow("vector_distance(name, cast(two as vector(2)), cast(two as vector(2)))", 42201)]
    [DataRow("vector_norm(cast(two as vector(2)), name)", 42210)]
    [DataRow("string_escape(name, name)", 13622)]
    [DataRow("(select count(*) from generate_series(1, 5, zero))", 4199)]
    public void EndsTheBatchAndTheTransaction(string expression, int number)
    {
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = Setup;
        _ = command.ExecuteNonQuery();
        command.CommandText = $"begin tran; insert t (zero) values (1); select {expression} from t where name is not null; insert t (zero) values (2); commit";
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = "select concat(@@trancount, ' ', count(*)) from t";
        AreEqual("0 1", command.ExecuteScalar());
        command.CommandText = $"begin tran; begin try select {expression} from t end try begin catch rollback; throw end catch";
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = $"begin tran; begin try select {expression} from t end try begin catch select xact_state() end catch; rollback";
        using var reader = command.ExecuteReader();
        do
        {
            if (reader.Read())
                AreEqual((short)-1, reader.GetValue(0));
        }
        while (reader.NextResult());
    }

    /// <summary>Vectors of two sizes are refused only where there are two, and a wrong norm not while a module is created.</summary>
    [TestMethod]
    [DataRow("exec ('create procedure p as select vector_norm(cast(two as vector(2)), ''nope'') from t')", 0)]
    [DataRow("exec ('create view v as select vector_norm(cast(two as vector(2)), ''nope'') n from t')", 0)]
    [DataRow("if 1 = 0 select vector_norm(cast('[1,2]' as vector(2)), 'nope')", 0)]
    [DataRow("select vector_norm(cast('[1,2]' as vector(2)), 'nope')", 42210)]
    [DataRow("if 1 = 0 select vector_distance('cosine', cast(two as vector(2)), cast(two as vector(3))) from t", 0)]
    [DataRow("select vector_distance('cosine', cast(two as vector(2)), cast(two as vector(3))) from t where 1 = 0", 0)]
    public void AVectorFunctionsArguments(string batch, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        if (number == 0)
            _ = sim.ExecuteNonQuery(batch);
        else
            AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => sim.ExecuteNonQuery(batch)).Number);
    }

    private const string Objects = """
        create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, d date); insert t (a, b, s, x) values (1, 1, 'x', '<a>1</a>'), (2, 1, 'y', null);
        create table c (a int references t on delete cascade); create table i (id int identity, a int); create table parted (a int sparse, b int);
        exec ('create view v as select a, b from t'); exec ('create procedure p @a int output as set @a = 300'); exec ('create sequence sq as int minvalue 1 maxvalue 100');
        exec ('create trigger tr on t after insert as select 1 x'); exec ('create partition function pf (int) as range left for values (10)'); exec ('create partition scheme ps as partition pf all to ([primary])')
        """;

    /// <summary>
    /// What real raises as it optimizes a query, and the failures of a
    /// definition, end the batch and its transaction, and a TRY around them
    /// catches them with the transaction doomed.
    /// </summary>
    [TestMethod]
    [DataRow("select * from t where contains(s, 'x')", 7601)]
    [DataRow("select * from t with (forceseek)", 8622)]
    [DataRow("select * from t a join t b on a.b > b.b option (hash join)", 8622)]
    [DataRow("select * from t option (table hint (q, index (1)))", 8723)]
    [DataRow("select lag(a, -1) over (order by a) from t", 8730)]
    [DataRow("select percentile_cont(2) within group (order by a) over () from t", 8727)]
    [DataRow("select string_agg(s, s) from t", 8733)]
    [DataRow("select x.value('/a', 'int') from t", 2389)]
    [DataRow("select x.query('/a[') from t", 2209)]
    [DataRow("select x.query('$z') from t", 2227)]
    [DataRow("update t set x.modify('delete /a[')", 2209)]
    [DataRow("select 1 for xml auto", 6800)]
    [DataRow("select 0x01, 2 for xml raw", 6809)]
    [DataRow("select 1 b, 1 [@a] for xml path", 6852)]
    [DataRow("select 1 tag, null parent, 1 [zz] for xml explicit", 6802)]
    [DataRow("select 1, 2 for json path", 13605)]
    [DataRow("select 1 for json auto", 13600)]
    [DataRow("select a [x.y], a [x] from t for json path", 13601)]
    [DataRow("select cast(x as varchar(2)) from t", 6354)]
    [DataRow("create table nosuch.q (a int)", 2760)]
    [DataRow("select 1 a into nosuch.q", 2760)]
    [DataRow("create view nosuch.q as select 1 a", 2760)]
    [DataRow("create sequence nosuch.q", 2760)]
    [DataRow("create type nosuch.q from int", 2760)]
    [DataRow("create view q as select a + 1 from t", 4511)]
    [DataRow("create view q as select a, a from t", 4506)]
    [DataRow("create view q with schemabinding as select a from t", 4512)]
    [DataRow("alter view nosuch as select 1 a", 208)]
    [DataRow("alter procedure nosuch as select 1", 208)]
    [DataRow("alter trigger nosuch on t after insert as select 1", 208)]
    [DataRow("alter view t as select 1 a", 2010)]
    [DataRow("create trigger q on c instead of delete as select 1", 2113)]
    [DataRow("create sequence q increment by 0", 11700)]
    [DataRow("alter sequence sq restart with 500", 11703)]
    [DataRow("set identity_insert t on", 8106)]
    [DataRow("set identity_insert nosuch on", 1088)]
    [DataRow("set identity_insert v on", 8105)]
    [DataRow("declare @o tinyint; exec p @o output", 8114)]
    [DataRow("declare @n nvarchar(10) = N'p.'; exec @n", 203)]
    [DataRow("drop queue nosuch", 15151)]
    [DataRow("drop message type nosuch", 15151)]
    [DataRow("create partition function q () as range left for values (1)", 7702)]
    [DataRow("create table q (a int sparse, b int) on ps(a)", 1978)]
    [DataRow("create table q (a int sparse) with (data_compression = page)", 11418)]
    [DataRow("create table q (a int primary key) with (system_versioning = on)", 13510)]
    [DataRow("create spatial index si on t (s)", 12002)]
    public void AFailureOfTheOptimizerOrADefinitionEndsTheTransaction(string statement, int number)
        => AreEqual($"{number}: 0 open, {number}: state -1", Outcome(statement));

    /// <summary>What real's parser or binder raises leaves the transaction open and committable.</summary>
    [TestMethod]
    [DataRow("select zz from t", 207)]
    [DataRow("select * from nosuch", 208)]
    [DataRow("select * from t with (index (nosuch))", 308)]
    [DataRow("create synonym nosuch.q for t", 2760)]
    [DataRow("create queue nosuch.q", 15151)]
    [DataRow("create queue dbo.t", 2714)]
    [DataRow("create sequence a.b.c.q", 166)]
    [DataRow("alter queue nosuch with status = on", 15151)]
    [DataRow("alter table t alter column b nosuch", 2715)]
    [DataRow("alter table v add z int", 4909)]
    [DataRow("alter table t add c sysname identity", 2749)]
    [DataRow("create index q on t (b) where b + 1 = 2", 10735)]
    [DataRow("create index q on t (b) where zz = 1", 207)]
    [DataRow("create index q on t (b) where b = 'x'", 10612)]
    [DataRow("create table q (a int, b int) on ps(a, a)", 2703)]
    [DataRow("alter table t add period for system_time (a, b)", 13501)]
    [DataRow("declare @x xml(nosuch)", 6314)]
    public void AFailureOfTheBinderLeavesTheTransaction(string statement, int number)
        => AreEqual($"{number}: 1 open, {number}: state 1", Outcome(statement));

    private static string Outcome(string statement)
    {
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = Objects;
        _ = command.ExecuteNonQuery();
        command.CommandText = "begin tran";
        _ = command.ExecuteNonQuery();
        command.CommandText = statement;
        var uncaught = ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number;
        command.CommandText = "select @@trancount";
        var open = command.ExecuteScalar();
        command.CommandText = $"if @@trancount > 0 rollback; begin tran; declare @e int, @s int; begin try exec (N'{statement.Replace("'", "''", StringComparison.Ordinal)}') end try begin catch select @e = error_number(), @s = xact_state() end catch; rollback; select concat(@e, ': state ', @s)";
        // A statement failing as it runs has sent its columns by then.
        using var reader = command.ExecuteReader();
        object? caught = null;
        do
        {
            while (reader.Read())
                caught = reader.GetValue(0);
        }
        while (reader.NextResult());
        return $"{uncaught}: {open} open, {caught}";
    }
}
