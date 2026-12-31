namespace SqlServerSimulator;

/// <summary>
/// Real parses a batch before binding any of it, so a syntax error later in a
/// statement outranks the Msg 208 for a FROM source that doesn't exist
/// (probed 2026-09-29 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class SyntaxOutranksMissingSourceTests
{
    [TestMethod]
    [DataRow("select 1 from missing_t where", 102, "Incorrect syntax near 'where'.")]
    [DataRow("select 1 from missing_t tablesample (10 percent) where", 102, "Incorrect syntax near 'where'.")]
    [DataRow("select 1 from missing_t x tablesample system (10 percent) repeatable (1) where", 102, "Incorrect syntax near 'where'.")]
    [DataRow("select 1 from t x cross apply dbo.nof(x.a) where", 102, "Incorrect syntax near 'where'.")]
    [DataRow("select x.a from t x outer apply dbo.nof(x.a) f where", 102, "Incorrect syntax near 'where'.")]
    [DataRow("select 1 from missing_t tablesample", 102, "Incorrect syntax near 'tablesample'.")]
    public void ASyntaxErrorPastTheSource_IsReportedInsteadOfTheMissingObject(string sql, int number, string message)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        sim.AssertSqlError(sql, number, message);
    }

    [TestMethod]
    [DataRow("select 1 from missing_t tablesample (10 percent)")]
    [DataRow("select 1 from t x cross apply dbo.nof(x.a) f")]
    public void AWellFormedStatementOverAMissingSource_StillRaisesMsg208(string sql)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int)");
        _ = sim.AssertSqlError(sql, 208);
    }

    /// <summary>
    /// An <c>OUTPUT</c> clause with no item, a parenthesized query where hints
    /// go, and an <c>OUTPUT</c> of a target neither a table nor in the
    /// <c>FROM</c> (probed 2026-12-31 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert missing output select 1, 2", 156)]
    [DataRow("insert missing output default values", 156)]
    [DataRow("delete missing output where 1 = 1", 156)]
    [DataRow("insert missing output , select 1", 102)]
    [DataRow("select 1 from missing (select 1 c)", 156)]
    [DataRow("select 1 from missing a (select 1 c)", 156)]
    [DataRow("select 1 from sys.objects a (select 1 c)", 156)]
    [DataRow("insert missing output inserted.a select 1, 2", 208)]
    [DataRow("update missing set a = 1 output deleted.a from sys.objects", 208)]
    [DataRow("create table t (a int); update t set a = 1 output inserted.a from missing t", 208)]
    [DataRow("create table t (a int); delete t output deleted.a from missing t", 208)]
    public void AnEmptyOutputClauseOrAQueryForHints(string sql, int number) => _ = new Simulation().AssertSqlError(sql, number);
}
