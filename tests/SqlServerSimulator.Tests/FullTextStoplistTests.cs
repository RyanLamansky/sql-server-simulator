using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A database's own full-text stoplists, probed 2027-01-01 against SQL Server
/// 2025 but for the permissions, which follow its documentation.
/// </summary>
[TestClass]
public sealed class FullTextStoplistTests
{
    private static Simulation WithList()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int not null constraint pk primary key, s nvarchar(200), g nvarchar(200)); create fulltext catalog c as default",
            "insert t values (1, N'the quick Foo fox', N'der schnelle Fuchs'), (2, N'foo bar baz', N'foo bar'), (3, N'two words here', N'baz'), (4, N'the and of', N'und')",
            "create fulltext stoplist s1; alter fulltext stoplist s1 add 'Foo' language 1033; alter fulltext stoplist s1 add 'two words' language 'English'; alter fulltext stoplist s1 add 'baz' language German;",
            "create fulltext index on t (s language 1033, g language 1031) key index pk with stoplist = s1");
        return simulation;
    }

    private static string Ids(Simulation simulation, string condition) =>
        (string)simulation.ExecuteScalar($"select isnull(string_agg(id, ',') within group (order by id), '') from t where {condition}")!;

    /// <summary>An index with a stoplist of its own drops that list's words, case aside and each word of an entry, and no other.</summary>
    [TestMethod]
    [DataRow("contains(s, 'foo')", "")]
    [DataRow("contains(s, 'the')", "1,4")]
    [DataRow("contains(s, 'two')", "")]
    [DataRow("contains(s, '\"quick foo fox\"')", "1")]
    [DataRow("contains(g, 'foo')", "2")]
    [DataRow("contains(g, 'baz')", "")]
    [DataRow("contains(g, 'und')", "4")]
    [DataRow("contains(s, 'baz')", "2")]
    [DataRow("freetext(s, 'foo baz')", "2")]
    public void SearchDropsItsWords(string condition, string expected) => AreEqual(expected, Ids(WithList(), condition));

    /// <summary>A change to the list, or to the index's list, reaches the searches that follow, a cached one among them.</summary>
    [TestMethod]
    public void ChangesReachSearches()
    {
        var simulation = WithList();
        AreEqual("", Ids(simulation, "contains(s, 'foo')"));
        AreEqual(5, simulation.ExecuteScalar("select stoplist_id from sys.fulltext_indexes"));
        _ = simulation.ExecuteNonQuery("alter fulltext stoplist s1 drop 'Foo' language 1033;");
        AreEqual("1,2", Ids(simulation, "contains(s, 'foo')"));
        _ = simulation.ExecuteNonQuery("alter fulltext index on t set stoplist = system");
        AreEqual("", Ids(simulation, "contains(s, 'the')"));
        AreEqual("3", Ids(simulation, "contains(s, 'words')"));
        AreEqual(0, simulation.ExecuteScalar("select stoplist_id from sys.fulltext_indexes"));
        _ = simulation.ExecuteNonQuery("drop fulltext stoplist s1;");
    }

    [TestMethod]
    public void CatalogViews()
    {
        var simulation = WithList();
        _ = simulation.ExecuteNonQuery("create fulltext stoplist s2 from s1; create fulltext stoplist s3 from system stoplist;");
        AreEqual("5 s1,6 s2,7 s3", simulation.ExecuteScalar("select string_agg(concat(stoplist_id, ' ', name), ',') within group (order by stoplist_id) from sys.fulltext_stoplists"));
        AreEqual("Foo English 1033,baz German 1031,two words English 1033", simulation.ExecuteScalar("select string_agg(concat(stopword collate Latin1_General_BIN, ' ', language collate Latin1_General_BIN, ' ', language_id), ',') within group (order by stopword) from sys.fulltext_stopwords where stoplist_id = 6"));
        AreEqual(1, simulation.ExecuteScalar("select case when (select count(*) from sys.fulltext_stopwords where stoplist_id = 7) = (select count(*) from sys.fulltext_system_stopwords) then 1 end"));
        _ = simulation.ExecuteNonQuery("alter fulltext stoplist s3 drop all language 1031; alter fulltext stoplist s2 drop all;");
        AreEqual(0, simulation.ExecuteScalar("select count(*) from sys.fulltext_stopwords where stoplist_id = 6 or (stoplist_id = 7 and language_id = 1031)"));
    }

    [TestMethod]
    [DataRow("\"the foo two Words\"", "1033", "5", "Exact Match,Noise Word,Noise Word,Noise Word")]
    [DataRow("\"the foo\"", "1031", "5", "Exact Match,Exact Match")]
    [DataRow("\"the foo\"", "1033", "0", "Noise Word,Exact Match")]
    [DataRow("\"the foo\"", "1033", "null", "Exact Match,Exact Match")]
    public void Parser(string condition, string lcid, string stoplist, string expected) =>
        AreEqual(expected, WithList().ExecuteScalar($"select string_agg(special_term, ',') within group (order by occurrence) from sys.dm_fts_parser('{condition}', {lcid}, {stoplist}, 0)"));

    [TestMethod]
    [DataRow("create fulltext stoplist s9", 10736)]
    [DataRow("create fulltext stoplist s9 select 1", 10736)]
    [DataRow("alter fulltext stoplist s1 drop all", 10736)]
    [DataRow("drop fulltext stoplist s1", 10736)]
    [DataRow("create fulltext stoplist dbo.s9;", 102)]
    [DataRow("create fulltext stoplist [system];", 102)]
    [DataRow("drop fulltext stoplist if exists s1;", 156)]
    [DataRow("alter fulltext stoplist s1 add 'x';", 102)]
    [DataRow("create fulltext stoplist S1;", 30024)]
    [DataRow("create fulltext stoplist s9 from nosuch;", 30023)]
    [DataRow("create fulltext stoplist s9 from nosuchdb.s1;", 2702)]
    [DataRow("create fulltext stoplist s9 authorization nosuch;", 9938)]
    [DataRow("alter fulltext stoplist nosuch drop all;", 30023)]
    [DataRow("alter fulltext stoplist s1 add 'Foo' language 1033;", 30033)]
    [DataRow("alter fulltext stoplist s1 drop 'foo' language 1033;", 30032)]
    [DataRow("alter fulltext stoplist s1 add '' language 1033;", 30043)]
    [DataRow("alter fulltext stoplist s1 add 'x' language 99;", 7696)]
    [DataRow("alter fulltext stoplist s1 add 'x' language '1033';", 7678)]
    [DataRow("drop fulltext stoplist s1;", 30034)]
    [DataRow("drop fulltext stoplist nosuch;", 30023)]
    [DataRow("begin tran; create fulltext stoplist s9;", 574)]
    public void Refusals(string sql, int number) => _ = WithList().AssertSqlError(sql, number);

    /// <summary>A full-text statement's error ends its batch, its caller's too, save for the one of a transaction.</summary>
    [TestMethod]
    [DataRow("drop fulltext stoplist nosuch; insert log values (1)", 0)]
    [DataRow("alter fulltext index on t add (nosuch); insert log values (1)", 0)]
    [DataRow("create fulltext catalog c; insert log values (1)", 0)]
    [DataRow("exec ('drop fulltext catalog nosuch; insert log values (1)'); insert log values (1)", 0)]
    [DataRow("begin tran; create fulltext catalog q; insert log values (1); commit", 1)]
    [DataRow("begin try drop fulltext catalog nosuch end try begin catch insert log values (1) end catch; insert log values (1)", 2)]
    public void ErrorsEndTheBatch(string sql, int rows)
    {
        var simulation = WithList();
        _ = simulation.ExecuteNonQuery("create table log (a int)");
        try
        {
            _ = simulation.ExecuteNonQuery(sql);
        }
        catch (SimulatedSqlException)
        {
        }
        AreEqual(rows, simulation.ExecuteScalar("select count(*) from log"));
    }

    /// <summary>A change takes CONTROL of the list or the database's ALTER ANY FULLTEXT CATALOG, an index REFERENCES, and a list shows to who may use it.</summary>
    [TestMethod]
    public void Permissions()
    {
        var simulation = WithList();
        _ = simulation.ExecuteNonQuery("create user u without login; create fulltext stoplist s2;");
        _ = simulation.AssertSqlError("execute as user = 'u'; create fulltext stoplist s9;", 7666);
        _ = simulation.AssertSqlError("execute as user = 'u'; alter fulltext stoplist s1 drop all;", 30023);
        AreEqual(0, simulation.ExecuteScalar("execute as user = 'u'; select count(*) from sys.fulltext_stoplists"));
        _ = simulation.ExecuteNonQuery("grant control on fulltext stoplist::s1 to u");
        _ = simulation.ExecuteNonQuery("execute as user = 'u'; alter fulltext stoplist s1 add 'q' language 1033;");
        AreEqual("s1", simulation.ExecuteScalar("execute as user = 'u'; select string_agg(name, ',') from sys.fulltext_stoplists"));
        AreEqual("FULLTEXT_STOPLIST CONTROL", simulation.ExecuteScalar("select concat(class_desc, ' ', permission_name) from sys.database_permissions where class = 29 and major_id = 5"));
        _ = simulation.ExecuteNonQuery("alter authorization on fulltext stoplist::s2 to u");
        _ = simulation.AssertSqlError("drop user u", 15138);
        _ = simulation.ExecuteNonQuery("execute as user = 'u'; drop fulltext stoplist s2;");
        _ = simulation.ExecuteNonQuery("drop user u");
    }

    /// <summary>A noise word still reaches its inflected forms, and a word whose forms hold one reports it.</summary>
    [TestMethod]
    [DataRow("freetext(s, 'use')", "1,5")]
    [DataRow("freetext(s, 'they')", "2")]
    [DataRow("freetext(s, 'theirs')", "2")]
    [DataRow("freetext(s, 'where can I use this')", "1,4,5")]
    [DataRow("freetext(s, 'through')", "3")]
    [DataRow("freetext(s, 'the')", "")]
    [DataRow("contains(s, 'use')", "")]
    [DataRow("contains(s, 'formsof(inflectional, using)')", "1,5")]
    [DataRow("contains(s, 'formsof(inflectional, \"use car\")')", "5")]
    public void NoiseWordsInflect(string condition, string expected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table t (id int not null constraint pk primary key, s nvarchar(200)); create fulltext catalog c as default",
            "insert t values (1, N'using tools'), (2, N'theirs alone'), (3, N'thru traffic'), (4, N'mine shaft'), (5, N'the used car'), (6, N'use of it')",
            "create fulltext index on t (s) key index pk");
        AreEqual(expected, Ids(simulation, condition));
    }

    /// <summary>A module is created with a language that is none, and refuses it when it runs, a branch it wouldn't take included.</summary>
    [TestMethod]
    [DataRow("create procedure m as select id from t where contains(s, 'x', language 'nosuch')", "exec m", 7678)]
    [DataRow("create procedure m as if 1 = 0 select id from t where freetext(s, 'x', language 99)", "exec m", 7696)]
    [DataRow("create procedure m as select [key] from containstable(t, s, 'x', language 'nosuch')", "exec m", 7678)]
    [DataRow("create view m as select id from t where contains(s, 'x', language 'nosuch')", "select * from m", 7678)]
    [DataRow("create function m () returns table as return select id from t where contains(s, 'x', language 'nosuch')", "select * from m()", 7678)]
    [DataRow("create function m () returns int as begin return (select count(*) from t where contains(s, 'x', language 'nosuch')) end", "select dbo.m()", 7678)]
    [DataRow("create trigger m on t after insert as select id from t where contains(s, 'x', language 'nosuch')", "insert t (id, s) values (9, 'x')", 7678)]
    [DataRow("create procedure m @l int as select id from t where contains(s, 'x', language @l)", "exec m null", 7696)]
    public void UnknownLanguageInAModule(string create, string run, int number)
    {
        var simulation = WithList();
        simulation.ExecuteBatches(create);
        _ = simulation.AssertSqlError(run, number);
    }

    /// <summary>A language written in the text is refused as the batch compiles and leaves the transaction, where one read as the search runs ends it.</summary>
    [TestMethod]
    [DataRow("select id from t where contains(s, ''x'', language ''nosuch'')", "7678 1")]
    [DataRow("select id from t where contains(s, ''x'', language 99)", "7696 1")]
    [DataRow("declare @l int = 99; select id from t where contains(s, ''x'', language @l)", "7696 -1")]
    [DataRow("select * from sys.dm_fts_parser(''\"x\"'', 99, 0, 0)", "7696 -1")]
    [DataRow("select * from sys.dm_fts_parser(''\"x\"'', 1033, 99, 0)", "30092 -1")]
    [DataRow("select id from t where contains(*, ''x'')", "7625 -1")]
    public void UnknownLanguageAndTheTransaction(string search, string expected)
    {
        var simulation = WithList();
        simulation.ExecuteBatches(
            "create table log (e varchar(20))",
            $"begin tran; begin try exec ('{search}') end try begin catch declare @e varchar(20) = concat(error_number(), ' ', xact_state()); rollback; insert log values (@e) end catch");
        AreEqual(expected, simulation.ExecuteScalar("select e from log"));
    }

    [TestMethod]
    [DataRow("contains(*, 'foo')", 7625)]
    [DataRow("freetext((s, g), 'foo')", 7625)]
    [DataRow("contains(*, 'foo', language 1033)", null)]
    [DataRow("contains(g, 'foo')", null)]
    public void ColumnsOfSeveralLanguages(string condition, int? error)
    {
        var sql = $"select count(*) from t where {condition}";
        if (error is { } number)
            _ = WithList().AssertSqlError(sql, number);
        else
            _ = WithList().ExecuteScalar(sql);
    }
}
