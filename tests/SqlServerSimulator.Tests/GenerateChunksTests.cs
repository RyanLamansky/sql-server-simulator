using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// <c>AI_GENERATE_CHUNKS</c>, a text cut into pieces of a size; every
/// expectation probed 2026-12-31 against SQL Server 2025 CU11.
/// </summary>
[TestClass]
public sealed class GenerateChunksTests
{
    private static string Rows(string sql) => (string)new Simulation().ExecuteScalar($"select isnull(string_agg(concat(chunk, '|', chunk_order, '|', chunk_offset, '|', chunk_length), ';') within group (order by chunk_order), '') from ai_generate_chunks({sql})")!;

    [TestMethod]
    [DataRow("source = 'The quick brown fox jumps', chunk_type = fixed, chunk_size = 10", "The quick |1|1|10;brown fox |2|11|10;jumps|3|21|5")]
    [DataRow("source = N'The quick brown fox jumps', chunk_type = FIXED, chunk_size = 10, overlap = 20", "The quick |1|1|10;k brown fo|2|9|10;fox jumps|3|17|9")]
    [DataRow("source = 'abcdefghij', chunk_type = fixed, chunk_size = 5, overlap = 50", "abcde|1|1|5;defgh|2|4|5;ghij|3|7|4")]
    [DataRow("source = 'abcdefghij', chunk_type = fixed, chunk_size = 3, overlap = 34", "abc|1|1|3;cde|2|3|3;efg|3|5|3;ghi|4|7|3;ij|5|9|2")]
    [DataRow("source = 'abc', chunk_type = fixed, chunk_size = 2, overlap = null, enable_chunk_set_id = null", "ab|1|1|2;c|2|3|1")]
    [DataRow("source = 'ab ', chunk_type = fixed, chunk_size = 2", "ab|1|1|2; |2|3|1")]
    [DataRow("source = cast('ab' as char(9)), chunk_type = fixed, chunk_size = 2", "ab|1|1|2")]
    [DataRow("source = N'a😀b😀c' collate Latin1_General_100_CI_AS_SC, chunk_type = fixed, chunk_size = 2", "a😀|1|1|2;b😀|2|3|2;c|3|5|1")]
    [DataRow("source = '', chunk_type = fixed, chunk_size = 2", "")]
    [DataRow("source = null, chunk_type = fixed, chunk_size = 2", "")]
    public void Pieces(string arguments, string expected) => AreEqual(expected, Rows(arguments));

    [TestMethod]
    public void SetIds_NumberTheSourcesAnApplyHandsOver() =>
        AreEqual("1:1,1:1,3:2,5:4", new Simulation().ExecuteScalar("""
            select string_agg(concat(t.i, ':', c.chunk_set_id), ',') within group (order by t.i, c.chunk_order)
            from (values (1, 'abc'), (2, null), (3, 'cd'), (4, ''), (5, 'ef')) t(i, v)
            cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 2, enable_chunk_set_id = 1) c
            """));

    [TestMethod]
    public void Columns_AreOfTheSourcesLength()
    {
        using var reader = new Simulation().ExecuteReader("select * from ai_generate_chunks(source = N'abc', chunk_type = fixed, chunk_size = 2, overlap = 0, enable_chunk_set_id = 1)");
        AreEqual("chunk nvarchar,chunk_order bigint,chunk_offset bigint,chunk_length int,chunk_set_id bigint",
            string.Join(',', Enumerable.Range(0, reader.FieldCount).Select(i => $"{reader.GetName(i)} {reader.GetDataTypeName(i)}")));
        AreEqual(3, reader.GetSchemaTable()!.Rows[0]["ColumnSize"]);
    }

    [TestMethod]
    [DataRow("source = 'abc', chunk_type = fixed, chunk_size = 0", 43202)]
    [DataRow("source = 'abc', chunk_type = fixed, chunk_size = 2, overlap = 51", 43201)]
    [DataRow("source = 'abc', chunk_type = fixed, chunk_size = null", 8116)]
    [DataRow("source = 123, chunk_type = fixed, chunk_size = 2", 8116)]
    [DataRow("source = 'abc', chunk_type = fixed, chunk_size = '2'", 8116)]
    [DataRow("source = 'abc', chunk_type = fixed, chunk_size = 2, enable_chunk_set_id = 2", 4199)]
    [DataRow("source = 'abc', chunk_type = sentence, chunk_size = 2", 102)]
    [DataRow("source = 'abc', chunk_size = 2, chunk_type = fixed", 102)]
    [DataRow("'abc', fixed, 2", 102)]
    public void Refusals(string arguments, int number) => _ = new Simulation().AssertSqlError($"select * from ai_generate_chunks({arguments})", number);
}
