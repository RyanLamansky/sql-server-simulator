using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A variable a statement's rows assign reads as the rows so far left it in the
/// list assigning it, and as the statement began everywhere else. Every
/// expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class AssignedVariableReadTests
{
    private static object? Run(string batch)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int primary key, i int, s varchar(9), k int); insert t values (1, 1, '1', 0), (2, 2, '2', 0), (3, 3, '3', 0), (4, 7, '4', 0), (5, 1, '1', 0);
            create table z (k int)
            """);
        return sim.ExecuteScalar($"declare @v int = 1, @n int = 0; {batch}");
    }

    [TestMethod]
    [DataRow("select @n += 1, @v = i + 1 from t where i > @v", "3 8")]
    [DataRow("select @n += 1, @v = i + 1 from t where i + 0 = @v", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where i = @v + 0", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where @v < 3", "5 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where case when i = @v then 1 else 0 end = 1", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where i between @v and @v + 1", "3 2")]
    [DataRow("select @n += 1, @v = @v + i from t where i <> @v", "3 13")]
    [DataRow("select @n += 1, @v = i + 1 from t where s like cast(@v as varchar(9)) + '%'", "2 2")]
    [DataRow("select @n += 1, @v = t.i + 1 from t join t u on u.i = @v", "10 2")]
    [DataRow("select @n += 1, @v = t.i + 1 from t join t u on u.id = t.id and u.i = @v", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where exists (select 1 from t u where u.i = @v and u.id = t.id)", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where i in (select u.i from t u where u.i = @v)", "2 2")]
    [DataRow("select @n += case when i = @v then 1 else 0 end, @v = i + 1 from t", "3 2")]
    [DataRow("select @v = i + 1, @n += case when i = @v then 1 else 0 end from t", "0 2")]
    [DataRow("select top (@v) @n += 1, @v = i + 1 from t", "1 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where i = @v order by id", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where i = @v or i = 7", "3 2")]
    [DataRow("select @n += 1, @v = x.g from (select i, i + @v g from t) x", "5 2")]
    [DataRow("select @n += 1, @v = x.g from (select i, i + @v g from t) x where x.g < 6", "4 2")]
    [DataRow("update t set @v = i + 1, @n = @n + 1, i = i where i = @v", "2 2")]
    [DataRow("update t set @n = @n + 1, @v = i + 1 where i > @v", "3 8")]
    [DataRow("select @n += 1, @v = i + 1 from t cross apply (select @v w) y where y.w = i", "2 2")]
    [DataRow("select @n += 1, @v = i + 1 from t where id = 1 or i in (@v, 55)", "2 2")]
    [DataRow("select @n += 1, @v = (select count(*) from t u where u.i > @v) from t", "5 3")]
    [DataRow("select @n += (select max(u.i) from t u where u.i > @v), @v = i from t", "35 1")]
    [DataRow("select @v = i, @n += case when exists (select 1 from t u where u.i = @v and u.id = t.id) then 1 else 0 end from t", "2 1")]
    [DataRow("select @v = i + 1, @n += g from (select i, i + @v g from t) x", "19 2")]
    [DataRow("select @v = i + 1, @n += w from t cross apply (select @v w) y", "5 2")]
    [DataRow("select @v = i + 1, @n += w from t cross apply (select @v + t.i w) y", "19 2")]
    [DataRow("select @v = max(i) + @v, @n = count(*) from t having count(*) > @v", "5 8")]
    [DataRow("select @v = i, @n += 1 from t group by i having i > @v", "3 7")]
    [DataRow("select @n += 1, @v += row_number() over (order by id + @v) from t", "5 16")]
    [DataRow("select top 1 @v = i from t where i > @v order by i", "0 2")]
    [DataRow("select @v = i from t where i > @v order by i desc", "0 2")]
    [DataRow("select @v = @v * 2, @n += 1 from t where @v < 5", "5 32")]
    public void InASelect(string statement, string expected) => AreEqual(expected, Run($"{statement}; select concat(@n, ' ', @v)"));

    [TestMethod]
    [DataRow("update t set @v = @v + 1, k = @v, @n = @n + k", "2,3,4,5,6 | 0 6")]
    [DataRow("update t set @v = k = @v + 1, @n = @n + 1", "2,3,4,5,6 | 5 6")]
    [DataRow("update t set k = @v, @v = @v + 1", "2,3,4,5,6 | 0 6")]
    [DataRow("update t set @v = i, k = case when i = @v then 1 else 0 end", "1,1,1,1,1 | 0 1")]
    [DataRow("update t set @v = @v + 1, k = x.g from t join (select id, i + @v g from t) x on x.id = t.id", "2,3,4,8,2 | 0 6")]
    [DataRow("update t set @v = @v + 1, k = (select count(*) from t u where u.i > @v)", "3,3,3,3,3 | 0 6")]
    public void InAnUpdate(string statement, string expected) =>
        AreEqual(expected, Run($"{statement}; select concat((select string_agg(k, ',') within group (order by id) from t), ' | ', @n, ' ', @v)"));

    [TestMethod]
    public void InAnOutput() => AreEqual("3,4,8", Run("update t set @v = @v + 1, k = i output inserted.k + @v into z where i > @v; select string_agg(k, ',') within group (order by k) from z"));

    /// <summary>A MERGE assigns its variables before the columns that read them, whichever is written first.</summary>
    [TestMethod]
    [DataRow("merge t using t s on t.id = s.id when matched and t.i > @v then update set @v = @v + 1, k = @v;", "0,2,3,4,0 | 0 4")]
    [DataRow("merge t using t s on t.id = s.id when matched and t.i >= @v then update set k = @v, @v = t.i + 5;", "6,7,8,12,6 | 0 6")]
    [DataRow("merge t using t s on t.id = s.id when matched then update set k = (select max(@v)), @v = @v + 1;", "1,1,1,1,1 | 0 6")]
    [DataRow("merge t using (select 9 id) s on t.id = s.id when not matched then insert (id, i, k) values (s.id, @v, @v) when not matched by source then update set @v = @v + 1, k = @v;", "2,3,4,5,6,1 | 0 6")]
    public void InAMerge(string statement, string expected) =>
        AreEqual(expected, Run($"{statement} select concat((select string_agg(k, ',') within group (order by id) from t), ' | ', @n, ' ', @v)"));

    [TestMethod]
    [DataRow("select @n += 1, @v = i + 1 from t where x.exist('/a[. = sql:variable(\"@v\")]') = 1", "2 2")]
    [DataRow("select @v = i + 1, @n += x.value('sql:variable(\"@v\")', 'int') from t", "5 2")]
    [DataRow("select @v = i + 1, @n += c.value('.', 'int') from t cross apply x.nodes('/a[. = sql:variable(\"@v\")]') n(c)", "2 2")]
    [DataRow("update t set @v = i + 1, x.modify('replace value of (/a/text())[1] with sql:variable(\"@v\")'); select @n = sum(x.value('(/a)[1]', 'int')) from t", "5 2")]
    public void ByAnXmlMethod(string statement, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, i int, x xml); insert t values (1, 1, '<a>1</a>'), (2, 2, '<a>2</a>'), (3, 3, '<a>3</a>'), (4, 7, '<a>7</a>'), (5, 1, '<a>1</a>')");
        AreEqual(expected, sim.ExecuteScalar($"declare @v int = 1, @n int = 0; {statement}; select concat(@n, ' ', @v)"));
    }

    [TestMethod]
    [DataRow("update w set @v = @v + 1, k = @v", "2,3,4,5,6 | 0 6")]
    [DataRow("update w set @v = @v + 1, k = @v where i > @v", "2,3,4 | 0 4")]
    [DataRow("update w set @v = i, k = case when i = @v then 1 else 0 end, @n += 1", "1,1,1,1,1 | 5 1")]
    public void InAnUpdateATriggerTakes(string statement, string expected)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int primary key, i int, k int); insert t values (1, 1, 0), (2, 2, 0), (3, 3, 0), (4, 7, 0), (5, 1, 0); create table l (k int)");
        _ = sim.ExecuteNonQuery("create view w as select id, i, k from t");
        _ = sim.ExecuteNonQuery("create trigger wt on w instead of update as insert l select k from inserted");
        AreEqual(expected, sim.ExecuteScalar(
            $"declare @v int = 1, @n int = 0; {statement}; select concat((select string_agg(k, ',') within group (order by k) from l), ' | ', @n, ' ', @v)"));
    }

    /// <summary>What runs next reads the variables as the last row left them, an IF or a WHILE's condition included.</summary>
    [TestMethod]
    [DataRow("select @v = i from t where i > @v; select @n = max(i) from t where i <= @v; select concat(@n, ' ', @v)", "7 7")]
    [DataRow("select @v = i from t where i = 7; if @v = 7 set @n = 1; select concat(@n, ' ', @v)", "1 7")]
    [DataRow("while @v < 40 select @v = @v * 2, @n += 1 from t where id = 1; select concat(@n, ' ', @v)", "6 64")]
    [DataRow("select @v = i from t where i = 7; set @n = @v + 1; select concat(@n, ' ', @v)", "8 7")]
    [DataRow("update t set @v = i where i = 7; print @v; declare @w int = @v; select concat(@w, ' ', @v)", "7 7")]
    [DataRow("select @v = i from t where i = 7; exec sp_executesql N'set @x = @x + 1', N'@x int output', @v output; select concat(@n, ' ', @v)", "0 8")]
    public void AfterTheStatement(string batch, string expected) => AreEqual(expected, Run(batch));

    [TestMethod]
    public void AnAppendedString() => AreEqual("1,2,3,7,1,", Run(
        "declare @s varchar(99) = ''; select @s = concat(@s, i, ',') from t where @s not like '%' + cast(i as varchar(9)) + '%'; select @s"));
}
