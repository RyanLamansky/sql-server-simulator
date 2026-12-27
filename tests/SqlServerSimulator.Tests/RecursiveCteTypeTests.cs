using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The columns of a recursive CTE's members: the anchors settle a type among
/// themselves as any <c>UNION ALL</c> does, and a recursive member has to match
/// it, its collation included but not where that comes from, with <c>sysname</c>
/// an <c>nvarchar(128)</c> (probed 2026-12-27 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class RecursiveCteTypeTests
{
    private const string Tables = """
        create table r (id int, a varchar(9) collate Latin1_General_CI_AS, b varchar(9) collate Finnish_Swedish_CI_AS, c varchar(9), n nvarchar(4000), f char(9));
        insert r values (1, 'a', 'b', 'c', N'x', 'f'), (2, 'a2', 'b2', 'c2', N'y', 'f2');
        """;

    [TestMethod]
    [DataRow("select id, c from r where id = 1 union all select i + 1, cast('q' as varchar(9)) from c where i < 3", "c,q,q")]
    [DataRow("select 1, cast('q' as varchar(9)) union all select r.id, r.c from r join c on r.id = c.i + 1", "q,c2")]
    [DataRow("select id, a from r where id = 1 union all select r.id, r.b collate Latin1_General_CI_AS from r join c on r.id = c.i + 1", "a,b2")]
    [DataRow("select id, f from r where id = 1 union all select i + 1, cast('x' as char(9)) from c where i < 2", "f        ,x        ")]
    [DataRow("select 1, cast('x' as sysname) union all select i + 1, cast(N'y' as nvarchar(128)) from c where i < 2", "x,y")]
    [DataRow("select 1, 'abc' union all select 2, 'abcdef' union all select i + 1, 'abcdef' from c where i = 2", "abc,abcdef,abcdef")]
    [DataRow("select id, n from r where id = 1 union all select r.id, coalesce(c.x, N'') || N' > ' || r.n from r join c on r.id = c.i + 1", "x,x > y")]
    [DataRow("select 1, cast('a' as varchar(9)) union all select i + 1, null from c where i < 3", "a")]
    [DataRow("select 1, cast(null as varchar(9)) union all select i + 1, 'x' + cast(null as varchar(8)) from c where i < 3", null)]
    [DataRow("select id, n from r where id = 1 union all select r.id, concat(c.x, N' > ', r.n) from r join c on r.id = c.i + 1", "x,x > y")]
    public void MembersOfOneType(string body, string? expected)
        => AreEqual(expected ?? (object)DBNull.Value, new Simulation().ExecuteScalar($"{Tables} with c (i, x) as ({body}) select string_agg(x, ',') within group (order by i) from c"));

    [TestMethod]
    [DataRow("select 1 union all select cast(2 as bigint) union all select x + 1 from c where x < 4", "1,2,2,3,3,4,4")]
    [DataRow("select 1 union select 1 union all select x + 2 from c where x < 5", "1,3,5")]
    [DataRow("select 1 except select 2 union all select x + 2 from c where x < 5", "1,3,5")]
    [DataRow("select 1 intersect select 1 union all select x + 2 from c where x < 5", "1,3,5")]
    public void AnchorsPromote(string body, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"with c (x) as ({body}) select string_agg(x, ',') within group (order by x) from c"));

    [TestMethod]
    [DataRow("select id, a from r where id = 1 union all select r.id, r.b from r join c on r.id = c.i + 1")]
    [DataRow("select id, a from r where id = 1 union all select i + 1, cast('q' as varchar(9)) from c where i < 3")]
    [DataRow("select 1, cast('q' as varchar(8)) union all select r.id, r.c from r join c on r.id = c.i + 1")]
    [DataRow("select 1, cast('q' as nvarchar(9)) union all select r.id, r.c from r join c on r.id = c.i + 1")]
    [DataRow("select 1, 'abc' union all select i + 1, 'xyzw' from c where i < 4")]
    [DataRow("select 1, 'abc' union all select 2, 'abcd' union all select i + 1, 'abc' from c where i < 4")]
    public void MembersOfTwoTypes_Msg240(string body)
        => new Simulation().AssertSqlError($"{Tables} with c (i, x) as ({body}) select * from c", 240, "Types don't match between the anchor and the recursive part in column \"x\" of recursive query \"c\".");

    [TestMethod]
    [DataRow("select 1 union all select 1 union select x + 2 from c where x < 5")]
    [DataRow("select 1 union all select x + 2 from c where x < 5 union select x + 2 from c where x < 5")]
    [DataRow("select 1 except select x from c")]
    public void RecursiveMemberWithoutUnionAll_Msg252(string body)
        => _ = new Simulation().AssertSqlError($"with c (x) as ({body}) select * from c", 252);

    [TestMethod]
    public void UntypedNullInAMember_TakesTheAnchorsType()
        => AreEqual("3 1.00", new Simulation().ExecuteScalar("with c (i, m, d) as (select 1, $1, getdate() union all select i + 1, null, null from c where i < 3) select concat(count(*), ' ', max(m)) from c"));
}
