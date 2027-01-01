using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The API server cursor procedures — <c>sp_cursoropen</c>, <c>sp_cursorfetch</c>,
/// <c>sp_cursor</c>, <c>sp_cursoroption</c>, <c>sp_cursorclose</c> and the
/// prepared family — written as <c>EXEC</c> text, probed 2026-10-16 against
/// SQL Server 2025.
/// </summary>
[TestClass]
public sealed class ApiCursorProcedureTests
{
    /// <summary>Every result set <paramref name="sql"/> returns, each as its column names then its rows, joined.</summary>
    private static List<string> ResultSets(DbConnection connection, string sql)
    {
        var sets = new List<string>();
        using var reader = connection.CreateCommand(sql).ExecuteReader();
        do
        {
            var rows = new List<string> { string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(reader.GetName)) };
            while (reader.Read())
                rows.Add(string.Join('|', Enumerable.Range(0, reader.FieldCount).Select(i => reader.GetValue(i).ToInvariantString())));
            sets.Add(string.Join(';', rows));
        }
        while (reader.NextResult());
        return sets;
    }

    private static DbConnection Seeded()
    {
        var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t (id int primary key, v int); insert t values (1, 10), (2, 20), (3, 30)").ExecuteNonQuery();
        return connection;
    }

    [TestMethod]
    public void Open_AnnouncesColumns_ThenFetchesByHandle()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new[]
        {
            "id|v|ROWSTAT",
            "r|c|s|cc|rc|n;0|3|1|1|3|0",
            "id|v|ROWSTAT;1|10|1;2|20|1",
            "r|n|fs;0|2|0",
            "id|v|ROWSTAT;3|30|1",
            "id|v|ROWSTAT",
            "r|n|fs;0|0|-1",
            "r|n;0|1",
        }, ResultSets(connection, """
            declare @c int, @s int = 1, @cc int = 1, @rc int, @r int;
            exec @r = sp_cursoropen @c output, N'select * from t', @s output, @cc output, @rc output;
            select @r r, @c - 180150000 c, @s s, @cc cc, @rc rc, @@rowcount n;
            exec @r = sp_cursorfetch @c, 2, 0, 2;
            select @r r, @@rowcount n, @@fetch_status fs;
            exec sp_cursorfetch @c;
            exec @r = sp_cursorfetch @c, 2, 0, 2;
            select @r r, @@rowcount n, @@fetch_status fs;
            exec @r = sp_cursorclose @c;
            select @r r, @@rowcount n;
            """));
    }

    [TestMethod]
    public void Fetch_InfoReportsTheBufferStart_AndRelativeCountsFromIt()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new[]
        {
            "id|v|ROWSTAT",
            "id|v|ROWSTAT;2|20|1;3|30|1",
            "id|v|ROWSTAT;1|10|1;2|20|1",
            "rn|nr;1|3",
        }, ResultSets(connection, """
            declare @c int, @rn int, @nr int;
            exec sp_cursoropen @c output, N'select * from t', 8, 1;
            exec sp_cursorfetch @c, 16, 2, 2;
            exec sp_cursorfetch @c, 32, -1, 2;
            exec sp_cursorfetch @c, 256, @rn output, @nr output;
            select @rn rn, @nr nr;
            """));
    }

    [TestMethod]
    public void FailedOpen_ReportsTheStatementsError_AndTheBatchGoesOn()
    {
        using var connection = new Simulation().CreateOpenConnection();
        var error = Throws<SimulatedSqlException>(() => ResultSets(connection, """
            declare @c int = 5, @r int, @s int = 1, @cc int = 1, @rc int = 9;
            exec @r = sp_cursoropen @c output, N'select * from nosuch', @s output, @cc output, @rc output;
            select @r r, @c c, @s s, @cc cc, @rc rc;
            """));
        AreEqual((208, 16945, "sp_cursoropen"), (error.Errors[0].Number, error.Errors[1].Number, error.Errors[1].Procedure));
        CollectionAssert.AreEqual(new[] { "r|c|s|cc|rc;208|0|1|1|0" }, ResultSets(connection, """
            declare @c int = 5, @r int, @s int = 1, @cc int = 1, @rc int = 9;
            begin try
                exec @r = sp_cursoropen @c output, N'select * from nosuch', @s output, @cc output, @rc output;
            end try
            begin catch
            end catch
            select @r r, @c c, @s s, @cc cc, @rc rc;
            """));
    }

    [TestMethod]
    public void BadHandle_IsMsg16909_InHexadecimal_ReturningOne()
    {
        var error = new Simulation().AssertSqlError("declare @r int; exec @r = sp_cursorclose 12345", 16909).Errors[0];
        AreEqual(("sp_cursorclose: The cursor identifier value provided (3039) is not valid.", "sp_cursorclose", 1), (error.Message, error.Procedure, error.LineNumber));
    }

    [TestMethod]
    [DataRow("declare @c int; exec sp_cursoropen @c, N'select 1'", 16902, (byte)16)]
    [DataRow("declare @c int; exec sp_cursoropen @c output", 16903, (byte)29)]
    [DataRow("declare @c int; exec sp_cursoropen @c output, N''", 16902, (byte)18)]
    [DataRow("declare @c int; exec sp_cursoropen @c output, N'select 1', 0x10", 16902, (byte)20)]
    [DataRow("declare @c int; exec sp_cursoropen @c output, N'select 1', 3", 16902, (byte)24)]
    [DataRow("declare @c int; exec sp_cursoropen @c output, N'select 1', 1, 0", 16902, (byte)26)]
    [DataRow("declare @c int; exec sp_cursoropen @c output, N'select 1; select 2'", 16938, (byte)1)]
    [DataRow("exec sp_cursorfetch", 16903, (byte)1)]
    [DataRow("exec sp_cursorfetch null", 16902, (byte)1)]
    [DataRow("exec sp_cursorfetch 1, 3", 16902, (byte)4)]
    [DataRow("exec sp_cursorfetch 1, 2, 0, -1", 16902, (byte)7)]
    [DataRow("declare @n int; exec sp_cursorfetch 1, 256, 0, @n output", 16902, (byte)5)]
    [DataRow("exec sp_cursoroption 1, 1", 16903, (byte)4)]
    [DataRow("exec sp_cursor 1", 16903, (byte)6)]
    [DataRow("exec sp_cursor 1, 99, 1, N't'", 16902, (byte)33)]
    [DataRow("declare @p int; exec sp_cursorprepare @p output, null, N'select 1', 2", 214, (byte)3)]
    [DataRow("declare @p int, @c int; exec sp_cursorprepexec @p output, @c output, N'@x int', N'select @x', 1, 1, null, 5", 16902, (byte)50)]
    public void Arguments_AreCheckedAsRealChecksThem(string sql, int number, byte state)
    {
        var error = new Simulation().AssertSqlError(sql, number);
        AreEqual(state, error.Errors[0].State);
    }

    /// <summary>
    /// What an open cursor refuses: a SETPOSITION given a table or values
    /// (Msg 16914), a value written without its column's name (16936), and a
    /// TEXTPTR_ONLY or TEXTDATA column that isn't text, ntext or image (16926)
    /// (probed 2026-10-20).
    /// </summary>
    [TestMethod]
    [DataRow("exec sp_cursor @c, 32, 1, N't', 5", 16914, (byte)2)]
    [DataRow("exec sp_cursor @c, 4, 1, N't', 5", 16936, (byte)1)]
    [DataRow("exec sp_cursoroption @c, 1, 2", 16926, (byte)1)]
    [DataRow("exec sp_cursoroption @c, 3, 9", 16926, (byte)1)]
    public void OpenCursor_RefusesAsRealRefuses(string sql, int number, byte state)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key, v int, tx text); insert t values (1, 10, 'a')");
        var error = simulation.AssertSqlError("declare @c int; exec sp_cursoropen @c output, N'select id, v, tx from t', 1, 4; exec sp_cursorfetch @c, 2, 1, 1; " + sql, number);
        AreEqual(state, error.Errors[0].State);
        _ = simulation.ExecuteNonQuery("declare @c int; exec sp_cursoropen @c output, N'select id, v, tx from t', 1, 4; exec sp_cursoroption @c, 1, 3; exec sp_cursoroption @c, 3, 0");
    }

    [TestMethod]
    public void Prepared_OpensByHandle_FromTheirOwnNumbering()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new[]
        {
            "id|v|ROWSTAT",
            "p|s|cc;1073741825|2|1",
            "id|v|ROWSTAT",
            "id|v|ROWSTAT;3|30|1",
            "id|v|ROWSTAT",
            "id|v|ROWSTAT;2|20|1;3|30|1",
            "r;0",
        }, ResultSets(connection, """
            declare @p int, @c int, @s int = 2, @cc int = 1, @r int;
            exec sp_cursorprepare @p output, N'@x int', N'select * from t where id >= @x', 1, @s output, @cc output;
            select @p p, @s s, @cc cc;
            exec sp_cursorexecute @p, @c output, 1, 1, null, @x = 3;
            exec sp_cursorfetch @c, 2, 0, 5;
            exec sp_cursorclose @c;
            exec sp_cursorprepexec @p output, @c output, N'@x int', N'select * from t where id >= @x', 4097, 1, null, 2;
            exec sp_cursorfetch @c, 2, 0, 5;
            exec @r = sp_unprepare @p;
            select @r r;
            """));
        var missing = Throws<SimulatedSqlException>(() => connection.CreateCommand("declare @c int; exec sp_cursorexecute 1073741826, @c output").ExecuteNonQuery());
        AreEqual(((byte)4, "sp_cursorexecute"), (missing.Errors[0].State, missing.Errors[0].Procedure));
    }

    [TestMethod]
    public void Positioned_UpdateDeleteInsert_ThroughTheFetchBuffer()
    {
        using var connection = Seeded();
        var empty = Throws<SimulatedSqlException>(() => ResultSets(connection, "declare @c int; exec sp_cursoropen @c output, N'select * from t', 1, 4; exec sp_cursor @c, 1, 1, N't', @v = 99"));
        AreEqual((16931, 3621), (empty.Errors[0].Number, empty.Errors[1].Number));
        _ = ResultSets(connection, """
            declare @c int;
            exec sp_cursoropen @c output, N'select * from t', 1, 4;
            exec sp_cursorfetch @c, 2, 0, 2;
            exec sp_cursor @c, 1, 1, N't', @v = 99;
            exec sp_cursor @c, 2, 2, N'';
            exec sp_cursor @c, 4, 0, N't', @id = 7, @v = 70;
            exec sp_cursorclose @c;
            """);
        CollectionAssert.AreEqual(new[] { "id|v;1|99;3|30;7|70" }, ResultSets(connection, "select * from t order by id"));
        var readOnly = Throws<SimulatedSqlException>(() => ResultSets(connection, "declare @c int; exec sp_cursoropen @c output, N'select * from t', 8, 1; exec sp_cursorfetch @c, 2, 0, 1; exec sp_cursor @c, 2, 1, N't'"));
        AreEqual((16929, (byte)2), (readOnly.Errors[0].Number, readOnly.Errors[0].State));
    }

    /// <summary>
    /// A positioned UPDATE reports the row it found, then what it wrote, and
    /// one that fails reports the found row ahead of its error, which ends the
    /// call as a write: Msg 3621 follows it, or a TRY catching it gets its
    /// count of 0 (probed 2026-10-20; the wire tests hold each DONE).
    /// </summary>
    [TestMethod]
    public void Positioned_WriteCounts_AndAFailedWrite()
    {
        using var connection = Seeded();
        _ = connection.CreateCommand("alter table t add check (v < 100)").ExecuteNonQuery();
        const string open = "declare @c int; exec sp_cursoropen @c output, N'select * from t', 1, 4; exec sp_cursorfetch @c, 2, 1, 1;";
        AreEqual(-1, connection.CreateCommand(open).ExecuteNonQuery());
        AreEqual(2, connection.CreateCommand(open + "exec sp_cursor @c, 1, 1, N't', @v = 50").ExecuteNonQuery());
        AreEqual(1, connection.CreateCommand(open + "begin try exec sp_cursor @c, 1, 1, N't', @v = 500 end try begin catch end catch").ExecuteNonQuery());
        var failed = Throws<SimulatedSqlException>(() => connection.CreateCommand(open + "exec sp_cursor @c, 1, 1, N't', @v = 500").ExecuteNonQuery());
        AreEqual((547, 3621), (failed.Errors[0].Number, failed.Errors[^1].Number));
        var duplicate = Throws<SimulatedSqlException>(() => connection.CreateCommand(open + "exec sp_cursor @c, 4, 0, N't', @id = 2, @v = 1").ExecuteNonQuery());
        AreEqual((2627, 3621), (duplicate.Errors[0].Number, duplicate.Errors[^1].Number));
    }

    [TestMethod]
    public void CursorName_ReachesTheCursorFromTSql()
    {
        using var connection = Seeded();
        CollectionAssert.AreEqual(new[] { "id|v|ROWSTAT", "cs;1", "id|v|ROWSTAT;1|10|1" }, ResultSets(connection, """
            declare @c int;
            exec sp_cursoropen @c output, N'select * from t', 1, 1;
            exec sp_cursoroption @c, 2, N'named';
            select cursor_status('global', 'named') cs;
            fetch next from named;
            """));
    }

    /// <summary>
    /// A fetch's buffer goes where ODBC puts a rowset, whichever the cursor's
    /// kind: each fetch is its direction, its row number where it takes one and
    /// its row count, answering its rows, its first row's position as the
    /// information fetch tells it, and a star for the return code 2 of a block
    /// moved up to the first row; Q is PREV_NOADJUST, which JDBC's driver steps
    /// back with, and S the refresh (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow(8, 10, "L*3 P*3 P*3 P*3 P*3 N*3 N*3", "8,9,10/8 5,6,7/5 2,3,4/2 1,2,3/1* -/0 1,2,3/1 4,5,6/4")]
    [DataRow(1, 10, "L*3 P*3 P*3 P*3 P*3 N*3 N*3", "8,9,10/8 5,6,7/5 2,3,4/2 1,2,3/1* -/0 1,2,3/1 4,5,6/4")]
    [DataRow(2, 10, "L*3 P*3 P*3 P*3 P*3 N*3 N*3", "8,9,10/-1 5,6,7/-1 2,3,4/-1 1,2,3/-1* -/0 1,2,3/-1 4,5,6/-1")]
    [DataRow(8, 10, "N*4 N*4 N*4 N*4 P*4", "1,2,3,4/1 5,6,7,8/5 9,10/9 -/-1 7,8,9,10/7")]
    [DataRow(8, 10, "N*4 N*4 N*4 P*3", "1,2,3,4/1 5,6,7,8/5 9,10/9 6,7,8/6")]
    [DataRow(2, 10, "N*4 N*4 N*4 P*3", "1,2,3,4/-1 5,6,7,8/-1 9,10/-1 6,7,8/-1")]
    [DataRow(8, 10, "F*4 P*2 N*2", "1,2,3,4/1 -/0 1,2/1")]
    [DataRow(8, 10, "L*20 P*3", "1,2,3,4,5,6,7,8,9,10/1 -/0")]
    [DataRow(8, 10, "A5*3 R1*3 R0*2 R-2*3 R-9*3 N*2", "5,6,7/5 6,7,8/6 6,7/6 4,5,6/4 -/0 1,2/1")]
    [DataRow(8, 10, "A3*3 R-3*3 R-1*3", "3,4,5/3 1,2,3/1* -/0")]
    [DataRow(8, 10, "A-2*3 A-10*3 A-11*3 A-11*20 A11*3 A0*3", "9,10/9 1,2,3/1 -/0 1,2,3,4,5,6,7,8,9,10/1* -/-1 -/0")]
    [DataRow(8, 10, "L*3 N*3 R-2*2 R-1*1", "8,9,10/8 -/-1 9,10/9 8/8")]
    [DataRow(8, 10, "L*0 N*1 F*0 N*1", "-/-1 -/-1 -/0 1/1")]
    [DataRow(8, 10, "L*3 Q*3 Q*3 Q*3 Q*3 N*3", "8,9,10/8 5,6,7/5 2,3,4/2 1/1 -/0 1,2,3/1")]
    [DataRow(2, 10, "A3*1 L*3 Q*8 Q*3", "!16925/0 8,9,10/-1 1,2,3,4,5,6,7/-1* -/0")]
    [DataRow(8, 10, "L*2 N*2 Q*3 S*1 N*1", "9,10/9 -/-1 8,9,10/8 8,9,10/8 -/-1")]
    [DataRow(4, 10, "N*3 F*2 R1*2 P*1", "1,2,3/-1 1,2/-1 2,3/-1 !16911/-1")]
    [DataRow(2, 10, "N*2 A3*1 S*1", "1,2/-1 !16925/-1 1,2/-1")]
    [DataRow(8, 0, "F*3 P*3 A-2*3 L*3 F*0", "-/-1 -/0 -/-1* -/-1 -/0")]
    [DataRow(2, 0, "F*3 P*3 N*3 L*3", "-/-1 -/0 -/-1 -/-1")]
    public void Fetch_PutsItsBlockWhereARowsetGoes(int scroll, int rows, string fetches, string expected)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery($"create table t (id int primary key); insert t select value from generate_series(1, {Math.Max(rows, 1)}) where value <= {rows}");
        using var connection = simulation.CreateOpenConnection();
        var handle = connection.CreateCommand($"declare @c int, @s int = {scroll}, @cc int = 1, @n int; exec sp_cursoropen @c output, N'select id from t order by id', @s output, @cc output, @n output; select @c");
        using (var reader = handle.ExecuteReader())
        {
            _ = reader.NextResult();
            _ = reader.Read();
            handle.CommandText = reader.GetInt32(0).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        var answers = new List<string>();
        foreach (var fetch in fetches.Split(' '))
        {
            var star = fetch.IndexOf('*', StringComparison.Ordinal);
            var type = fetch[0] switch { 'F' => 1, 'N' => 2, 'P' => 4, 'L' => 8, 'A' => 16, 'S' => 128, 'Q' => 512, _ => 32 };
            var (ids, code) = (new List<string>(), "");
            try
            {
                using var reader = connection.CreateCommand($"declare @r int; exec @r = sp_cursorfetch {handle.CommandText}, {type}, {(star > 1 ? fetch[1..star] : "0")}, {fetch[(star + 1)..]}; select case @r when 2 then '*' else '' end").ExecuteReader();
                while (reader.Read())
                    ids.Add(reader.GetInt32(0).ToString(System.Globalization.CultureInfo.InvariantCulture));
                _ = reader.NextResult();
                _ = reader.Read();
                code = reader.GetString(0);
            }
            catch (SimulatedSqlException refused)
            {
                ids.Add("!" + refused.Number.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
            var at = connection.CreateCommand($"declare @row int, @n int; exec sp_cursorfetch {handle.CommandText}, 256, @row output, @n output; select concat('/', @row)").ExecuteScalar();
            answers.Add((ids.Count == 0 ? "-" : string.Join(',', ids)) + at + code);
        }
        AreEqual(expected, string.Join(' ', answers));
    }

    /// <summary>The information fetch tells the cursor's own row count, whatever the session opened since, and a fetch of no rows is a mistake but for the two ends.</summary>
    [TestMethod]
    public void Information_IsTheCursorsOwn()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("""
            create table t (id int primary key); insert t values (1), (2), (3); create table told (n int, r int);
            declare @c int, @d int, @s int = 8, @cc int = 1, @n int, @row int, @r int;
            exec sp_cursoropen @c output, N'select id from t', @s output, @cc output, @n output;
            exec sp_cursoropen @d output, N'select id from t where id = 1', @s output, @cc output, @n output;
            exec sp_cursorfetch @c, 256, @row output, @n output;
            exec @r = sp_cursorfetch @c, 2, 0, 1;
            insert told values (@n, @r)
            """);
        AreEqual("3 0", simulation.ExecuteScalar("select concat(n, ' ', r) from told"));
        _ = simulation.AssertSqlError("declare @c int, @s int = 8, @cc int = 1, @n int; exec sp_cursoropen @c output, N'select id from t', @s output, @cc output, @n output; exec sp_cursorfetch @c, 2, 0, 0", 16902);
    }

    /// <summary>
    /// A dynamic or keyset cursor reads its buffer's rows again where they
    /// stood, one that is gone as a row of zeroes and NULLs, and goes on from
    /// the last of them (probed 2027-01-01 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow(2, "delete t where id = 2", "1,0,3", "4,5,6")]
    [DataRow(1, "delete t where id = 2", "1,0,3", "4,5,6")]
    [DataRow(2, "delete t where id <= 3", "0,0,0", "4,5,6")]
    [DataRow(2, "insert t values (0, 0)", "1,2,3", "4,5,6")]
    [DataRow(2, "update t set id = 20 where id = 2", "1,0,3", "4,5,6")]
    public void Refresh_ReadsTheBuffersRowsWhereTheyStood(int scroll, string change, string refreshed, string next)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand("create table t (id int primary key, v int); insert t select value, value * 10 from generate_series(1, 10)").ExecuteNonQuery();
        _ = connection.CreateCommand($"declare @c int; exec sp_cursoropen @c output, N'select id, v from t', {scroll}, 4; exec sp_set_session_context 'c', @c").ExecuteNonQuery();
        var handle = connection.CreateCommand("select cast(session_context(N'c') as int)").ExecuteScalar();
        string Fetch(int type)
        {
            using var reader = connection.CreateCommand($"exec sp_cursorfetch {handle}, {type}, 0, 3").ExecuteReader();
            var ids = new List<int>();
            while (reader.Read())
                ids.Add(reader.GetInt32(0));
            return string.Join(',', ids);
        }
        AreEqual("1,2,3", Fetch(2));
        _ = connection.CreateCommand(change).ExecuteNonQuery();
        AreEqual(refreshed, Fetch(128));
        // JDBC's driver writes with SETPOSITION beside the UPDATE, and a row that is gone takes none.
        AreEqual(0, connection.CreateCommand($"declare @r int; exec @r = sp_cursor {handle}, 33, 2, N't', @v = 7; select @r").ExecuteScalar());
        AreEqual(refreshed[2] == '0' ? 0 : 1, connection.CreateCommand("select count(*) from t where v = 7").ExecuteScalar());
        AreEqual(next, Fetch(2));
    }

    [TestMethod]
    [DataRow(34, 0)]
    [DataRow(66, 0)]
    [DataRow(97, 0)]
    [DataRow(36, 16902)]
    [DataRow(64, 16902)]
    [DataRow(3, 16902)]
    [DataRow(68, 16904)]
    [DataRow(72, 16904)]
    public void Operation_TakesSetPositionAndAbsoluteBesideOthers(int operation, int error)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table t (id int primary key, v int); insert t values (1, 1), (2, 2)");
        var sql = $"declare @c int; exec sp_cursoropen @c output, N'select id, v from t', 2, 4; exec sp_cursorfetch @c, 2, 0, 2; exec sp_cursor @c, {operation}, 1, N't'{((operation & 1) != 0 ? ", @v = 7" : "")}";
        if (error == 0)
            _ = simulation.ExecuteNonQuery(sql);
        else
            _ = simulation.AssertSqlError(sql, error);
        AreEqual(error == 0 ? 1 : 2, simulation.ExecuteScalar("select count(*) from t where v < 7"));
    }
}
