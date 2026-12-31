using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>EDIT_DISTANCE</c>, <c>EDIT_DISTANCE_SIMILARITY</c>,
/// <c>JARO_WINKLER_DISTANCE</c> and <c>JARO_WINKLER_SIMILARITY</c>, generally
/// available from SQL Server 2025 CU11 (every value probed there 2026-12-31).
/// </summary>
[TestClass]
public sealed class FuzzyStringMatchTests
{
    [TestMethod]
    [DataRow("ab", "ba", 1, 50, 1.0, 0)]
    [DataRow("ca", "abc", 3, 0, 1.0, 0)]
    [DataRow("A", "a", 0, 100, 0.0, 100)]
    [DataRow("é", "e", 1, 0, 1.0, 0)]
    [DataRow("ß", "ss", 0, 100, 0.0, 100)]
    [DataRow("a ", "a", 0, 100, 0.0, 100)]
    [DataRow("", "abc", 3, 0, 1.0, 0)]
    [DataRow("", "", 0, 100, 0.0, 100)]
    [DataRow("kitten", "sitting", 3, 57, 0.25396825396825395, 75)]
    [DataRow("martha", "marhta", 1, 83, 3.8888888888888862E-2, 96)]
    [DataRow("dixon", "dicksonx", 4, 50, 0.18666666666666676, 81)]
    [DataRow("abcdefgh", "abcdefgi", 1, 88, 5.0000000000000044E-2, 95)]
    [DataRow("a😀", "a😁", 1, 67, 0.17777777777777781, 82)]
    [DataRow("CRATE", "TRACE", 2, 60, 0.26666666666666661, 73)]
    public void Distances(string left, string right, int edits, int editSimilarity, double jaroWinkler, int jaroWinklerSimilarity)
    {
        using var reader = new Simulation().ExecuteReader($"""
            select edit_distance(a, b), edit_distance_similarity(a, b), jaro_winkler_distance(a, b), jaro_winkler_similarity(a, b)
            from (values (N'{left}' collate Latin1_General_100_CI_AS, N'{right}' collate Latin1_General_100_CI_AS)) t(a, b)
            """);
        IsTrue(reader.Read());
        AreEqual(edits, reader.GetInt32(0));
        AreEqual(editSimilarity, reader.GetInt32(1));
        AreEqual(jaroWinkler, reader.GetDouble(2), 1e-14);
        AreEqual(jaroWinklerSimilarity, reader.GetInt32(3));
    }

    /// <summary>The letters counted are the collation's.</summary>
    [TestMethod]
    [DataRow("edit_distance('a' collate Latin1_General_BIN2, 'A')", 1)]
    [DataRow("edit_distance(N'é' collate Latin1_General_CI_AI, N'e')", 0)]
    [DataRow("edit_distance('ch' collate Czech_CI_AS, 'x')", 1)]
    [DataRow("edit_distance(N'a ' collate Latin1_General_100_CI_AI, N'é')", 1)]
    [DataRow("edit_distance(N'e  ' collate Latin1_General_100_CI_AI, N'é')", 0)]
    [DataRow("edit_distance(cast(N'ab' as nchar(9)) collate Latin1_General_100_CI_AI, N'ab')", 0)]
    [DataRow("edit_distance(N'ß' collate Latin1_General_100_CI_AS, N'a')", 2)]
    [DataRow("edit_distance('kitten' collate Latin1_General_CI_AS, 'sitting', 1)", 2)]
    [DataRow("edit_distance('kitten' collate Latin1_General_CI_AS, 'sitting', 3)", 3)]
    [DataRow("edit_distance('kitten' collate Latin1_General_CI_AS, 'sitting', -1)", 3)]
    [DataRow("edit_distance('kitten' collate Latin1_General_CI_AS, 'sitting', 0)", 1)]
    [DataRow("edit_distance('abcdefgh' collate Latin1_General_CI_AS, 'badcfehg', 4)", 4)]
    [DataRow("edit_distance('abcdefgh' collate Latin1_General_CI_AS, 'badcfehg', 3)", 4)]
    [DataRow("jaro_winkler_similarity('acc' collate Latin1_General_BIN2, 'ccabbb')", 67)]
    public void Letters_AreTheCollations(string call, int expected) => AreEqual(expected, new Simulation().ExecuteScalar($"select {call}"));

    [TestMethod]
    public void Null_IsNull_AndTheResultsTypes()
    {
        using var reader = new Simulation().ExecuteReader("select edit_distance(null, 'a'), jaro_winkler_distance('a', null), edit_distance('a' collate Latin1_General_CI_AS, 'b', null)");
        IsTrue(reader.Read());
        IsTrue(reader.IsDBNull(0) && reader.IsDBNull(1) && reader.IsDBNull(2));
        AreEqual("int,float,int", string.Join(',', Enumerable.Range(0, 3).Select(reader.GetDataTypeName)));
    }

    [TestMethod]
    [DataRow("edit_distance('a', 'b')", 9847, "The fuzzy string matching function does not support SQL_* collations. Use a Windows collation instead.")]
    [DataRow("edit_distance('a')", 189, "The edit_distance function requires 2 to 3 arguments.")]
    [DataRow("jaro_winkler_distance('a')", 174, "The jaro_winkler_distance function requires 2 argument(s).")]
    [DataRow("edit_distance(1, 'a')", 8116, "Argument data type int is invalid for argument 1 of edit_distance function.")]
    [DataRow("edit_distance(N'a', 'a')", 8116, "Argument data type varchar is invalid for argument 2 of edit_distance function.")]
    [DataRow("edit_distance('a', 'b', 1.5)", 8116, "Argument data type numeric is invalid for argument 3 of edit_distance function.")]
    [DataRow("jaro_winkler_similarity(cast('a' as varchar(max)), 'b')", 8116, "Argument data type VARCHAR(MAX)/NVARCHAR(MAX) is invalid for argument 1 of jaro_winkler_similarity function.")]
    public void Refusals(string call, int number, string message) => new Simulation().AssertSqlError($"select {call}", number, message);

    /// <summary>One of long strings stops where its command is told to.</summary>
    [TestMethod]
    public void ALongOne_StopsAtTheTimeout()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("""
            select max(edit_distance(replicate(cast('ab' as varchar(8000)), 4000) collate Latin1_General_CI_AS, replicate(cast('cd' as varchar(8000)), 3990 + value % 10)))
            from generate_series(1, 200)
            """);
        command.CommandTimeout = 1;
        var began = System.Diagnostics.Stopwatch.StartNew();
        AreEqual(-2, Throws<SimulatedSqlException>(command.ExecuteScalar).Number);
        IsLessThan(10, began.Elapsed.TotalSeconds);
    }

    /// <summary>A <c>SQL_</c> collation is refused as a row is read, and one with a NULL isn't.</summary>
    [TestMethod]
    public void ASqlCollation_IsRefusedPerRow() =>
        AreEqual(0, new Simulation().ExecuteScalar("create table t (v varchar(9)); insert t values (null); select count(edit_distance(v, v)) from t"));
}
