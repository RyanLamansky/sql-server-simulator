using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Conversions refused for the length of what they are given, and errors that
/// end the batch and the transaction. Every expectation probed 2026-12-30
/// against SQL Server 2025.
/// </summary>
[TestClass]
public sealed class LongTextConversionTests
{
    /// <summary>A max string or binary of more than 8,000 bytes, its trailing blanks or zeros aside, converts to no number, date, bit, guid or rowversion, under TRY_CAST either.</summary>
    [TestMethod]
    [DataRow("replicate(cast('1' as varchar(max)), 8001)", "cast({0} as int)", 8152)]
    [DataRow("replicate(cast(N'1' as nvarchar(max)), 4001)", "cast({0} as date)", 8152)]
    [DataRow("replicate(cast(N'1' as nvarchar(max)), 4001)", "try_cast({0} as money)", 8152)]
    [DataRow("replicate(cast(N'1' as nvarchar(max)), 4001)", "try_parse({0} as int)", 8152)]
    [DataRow("replicate(cast(N'1' as nvarchar(max)), 4001)", "isdate({0})", 8152)]
    [DataRow("replicate(cast(N'1' as nvarchar(max)), 4001)", "isnumeric({0})", 0)]
    [DataRow("replicate(cast(' ' as varchar(max)), 9000) + '5'", "cast({0} as int)", 8152)]
    [DataRow("'5' + replicate(cast(' ' as varchar(max)), 9000)", "cast({0} as int)", 5)]
    [DataRow("cast(replicate(cast('1' as varchar(max)), 8001) as varbinary(max))", "cast({0} as bigint)", 8152)]
    [DataRow("0x05 + cast(replicate(cast(char(0) as varchar(max)), 8001) as varbinary(max))", "cast({0} as int)", 0)]
    [DataRow("cast(replicate(cast('1' as varchar(max)), 8001) as varbinary(max))", "datalength(cast({0} as rowversion))", 8)]
    [DataRow("replicate(cast('1' as varchar(max)), 8001)", "cast({0} as rowversion)", 8152)]
    [DataRow("replicate(cast('1' as varchar(max)), 8000)", "cast({0} as int)", 248)]
    [DataRow("replicate(cast('1' as varchar(max)), 8001)", "len(cast({0} as varchar(9000)))", 131)]
    [DataRow("replicate(cast('1' as varchar(max)), 8001)", "datalength(cast({0} as varbinary(10)))", 10)]
    public void AMaxValueTooLongForItsType(string value, string expression, int expected)
    {
        var query = $"declare @p {(value.Contains("varbinary", StringComparison.Ordinal) ? "varbinary" : value.Contains("N'", StringComparison.Ordinal) ? "nvarchar" : "varchar")}(max) = {value}; select {string.Format(System.Globalization.CultureInfo.InvariantCulture, expression, "@p")}";
        if (expected is 8152 or 248 or 131)
            AreEqual(expected, Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar(query)).Number);
        else
            AreEqual(expected, new Simulation().ExecuteScalar(query));
    }

    [TestMethod]
    [DataRow("int")]
    [DataRow("bit")]
    [DataRow("date")]
    public void AJsonString_TooLongForItsColumn(string type)
        => AreEqual(8152, Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar($$"""
            declare @j nvarchar(max) = N'[{"a":"' + replicate(cast('1' as nvarchar(max)), 5000) + N'"}]';
            select a from openjson(@j) with (a {{type}})
            """)).Number);

    /// <summary>Digits are read one by one, so one too many overflows whatever follows it.</summary>
    [TestMethod]
    [DataRow("99999999999x", "int", 248)]
    [DataRow("2147483648x", "int", 248)]
    [DataRow("2147483647x", "int", 245)]
    [DataRow("99999999999 5", "smallint", 244)]
    [DataRow("99999x", "smallint", 245)]
    [DataRow("9223372036854775808x", "bigint", 8115)]
    [DataRow("9223372036854775807x", "bigint", 8114)]
    [DataRow("99999999999x", "bit", 245)]
    public void TooManyDigits_OverflowBeforeTheyFail(string text, string type, int expected)
        => AreEqual(expected, Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar($"select cast('{text}' as {type})")).Number);

    /// <summary>An error quoting a long value is cut to 2,047 characters, the last three of them periods.</summary>
    [TestMethod]
    public void AnErrorsText_IsCut()
    {
        var message = Throws<SimulatedSqlException>(() => new Simulation().ExecuteScalar("declare @p varchar(8000) = replicate('x', 8000); select cast(@p as int)")).Message;
        AreEqual(2047, message.Length);
        EndsWith("xx...", message);
    }

    [TestMethod]
    [DataRow("select cast(0x010203040506 as datetime)", 210)]
    [DataRow("select convert(varchar(20), getdate(), 9999)", 281)]
    [DataRow("set transaction isolation level snapshot; select a from t", 3952)]
    [DataRow("set transaction isolation level snapshot; update t set a = 1", 3952)]
    public void AnErrorThatEndsTheTransaction(string statement, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (a int); insert t values (1)");
        using var connection = sim.CreateOpenConnection();
        AreEqual(number, Throws<SimulatedSqlException>(() => connection.CreateCommand($"begin tran; {statement}; create table went_on (a int)").ExecuteNonQuery()).Number);
        AreEqual("0|0", connection.CreateCommand("set transaction isolation level read committed; select concat(@@trancount, '|', (select count(*) from sys.tables where name = 'went_on'))").ExecuteScalar());
        // A SELECT that fails on its row has sent its columns first.
        using var reader = connection.CreateCommand($"begin tran; begin try {statement} end try begin catch select concat(error_number(), '|', xact_state()) end catch; rollback").ExecuteReader();
        while (!reader.Read())
            IsTrue(reader.NextResult());
        AreEqual($"{number}|-1", reader.GetValue(0));
    }

    /// <summary>A snapshot session's read under a hint that names another level reads no snapshot.</summary>
    [TestMethod]
    [DataRow("readcommitted")]
    [DataRow("nolock")]
    public void AHintedRead_NeedsNoSnapshot(string hint)
        => AreEqual(1, new Simulation().ExecuteScalar($"create table t (a int); insert t values (1); set transaction isolation level snapshot; select a from t with ({hint})"));

    [TestMethod]
    public void DropSynonym_TakesAList()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create synonym s1 for a; create synonym s2 for a; create synonym s3 for a; create synonym s4 for a");
        _ = sim.ExecuteNonQuery("drop synonym s1, dbo.s2");
        AreEqual(3701, Throws<SimulatedSqlException>(() => sim.ExecuteNonQuery("drop synonym s1, s3")).Number);
        _ = sim.ExecuteNonQuery("drop synonym if exists s1, s4");
        AreEqual(0, sim.ExecuteScalar("select count(*) from sys.synonyms"));
    }

    /// <summary>An identity is one still, in a view and in a table SELECT INTO makes, where no other source reads a table.</summary>
    [TestMethod]
    [DataRow("p cross apply (select 1 one) c", true, true)]
    [DataRow("p cross apply (values (1), (2)) c(x)", true, true)]
    [DataRow("p cross apply string_split('a,b', ',') c", true, true)]
    [DataRow("p cross join (select 1 one) c", true, true)]
    [DataRow("(values (1)) c(x) cross join p", true, true)]
    [DataRow("p left join (select 1 one) c on c.one = p.a", true, true)]
    [DataRow("p cross apply constant(p.a) c", false, true)]
    [DataRow("p cross apply reading(p.a) c", false, false)]
    [DataRow("p cross apply filled(p.a) c", false, false)]
    [DataRow("p cross apply (select b from q where qid = p.id) c", false, false)]
    [DataRow("p cross apply (select max(b) m from q) c", false, false)]
    [DataRow("p join q on q.qid = p.id", false, false)]
    public void AnIdentityBesideAnotherSource(string from, bool inView, bool inTable)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            "create table p (id int identity(10, 5) not null primary key, a int); create table q (qid int primary key, b int)",
            "create function constant (@x int) returns table as return select @x + 1 y",
            "create function reading (@x int) returns table as return select b from q where qid = @x",
            "create function filled (@x int) returns @r table (y int) as begin insert @r values (1); return end",
            $"create view v as select p.id from {from}",
            $"select p.id into t from {from}");
        AreEqual($"{(inView ? 1 : 0)}{(inTable ? 1 : 0)}", sim.ExecuteScalar("select concat(columnproperty(object_id('v'), 'id', 'IsIdentity'), columnproperty(object_id('t'), 'id', 'IsIdentity'))"));
    }

    [TestMethod]
    [DataRow("select id, a {0} from p except select k, x from u", true)]
    [DataRow("select id, a {0} from p intersect select k, x from u", true)]
    [DataRow("select id, a {0} from p union select k, x from u", false)]
    [DataRow("select k as id, x {0} from u except select id, a from p", false)]
    [DataRow("select id, id as again {0} from p", false)]
    [DataRow("select id, a {0} from h", true)]
    [DataRow("select id, a {0} from h for system_time all", false)]
    [DataRow("select id, a {0} from h for system_time as of '2024-01-01'", false)]
    public void AnIdentityThroughASetOperationOrHistory(string query, bool kept)
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table p (id int identity(10, 5) not null primary key, a int);
            create table u (k int not null, x int);
            create table h (id int identity not null primary key, a int, s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time (s, e)) with (system_versioning = on)
            """,
            "create view v as " + query.Replace("{0} ", "", StringComparison.Ordinal),
            query.Replace("{0}", "into t", StringComparison.Ordinal));
        AreEqual(kept ? "11" : "00", sim.ExecuteScalar("select concat(columnproperty(object_id('v'), 'id', 'IsIdentity'), columnproperty(object_id('t'), 'id', 'IsIdentity'))"));
    }
}
