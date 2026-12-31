using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;
using static SqlServerSimulator.TestHelpers;

namespace SqlServerSimulator;

/// <summary>
/// Behavioral tests for <c>hierarchyid</c>: tree-path storage, the static
/// factories <c>hierarchyid::Parse</c> / <c>hierarchyid::GetRoot</c>, the
/// instance methods <c>.GetLevel</c> / <c>.GetAncestor</c> /
/// <c>.GetDescendant</c> / <c>.IsDescendantOf</c> / <c>.ToString</c>,
/// path comparison via <c>ORDER BY</c>, and Msg 6522 verbatim wording on
/// invalid input.
/// </summary>
/// <remarks>
/// hierarchyid is stored in its canonical OrdPath byte form, so
/// <c>CAST(node AS varbinary)</c> is byte-identical to a real server and
/// <c>ORDER BY</c> is an unsigned <c>memcmp</c>. All surfaces probe-match real
/// SQL Server 2025 (encoding/order re-anchored 2026-07-17).
/// </remarks>
[TestClass]
public sealed class HierarchyIdTests
{
    [TestMethod]
    public void Parse_Root_ProducesEmptyPath()
        => AreEqual("/", ExecuteScalar("select hierarchyid::Parse('/').ToString()"));

    [TestMethod]
    public void GetRoot_ProducesSlashPath()
        => AreEqual("/", ExecuteScalar("select hierarchyid::GetRoot().ToString()"));

    [TestMethod]
    [DataRow("/1/", "/1/")]
    [DataRow("/1/2/", "/1/2/")]
    [DataRow("/1/2/3/", "/1/2/3/")]
    [DataRow("/-1/", "/-1/")]
    [DataRow("/0/", "/0/")]
    [DataRow("/1.1/", "/1.1/")]
    [DataRow("/1/2.5/3/", "/1/2.5/3/")]
    [DataRow("/100/", "/100/")]
    [DataRow("/-200/", "/-200/")]
    public void Parse_ToString_RoundTrip(string input, string expected)
        => AreEqual(expected, ExecuteScalar($"select hierarchyid::Parse('{input}').ToString()"));

    [TestMethod]
    [DataRow("")]
    [DataRow("/1")]
    [DataRow("1/")]
    [DataRow("//")]
    [DataRow("/1//2/")]
    [DataRow("/a/")]
    [DataRow("/ 1/")]
    [DataRow("/1 /")]
    [DataRow("/+1/")]
    [DataRow("/01/")]
    [DataRow("/-0/")]
    public void Parse_BadInput_RaisesMsg6522(string input)
        => new Simulation().AssertSqlError($"select hierarchyid::Parse('{input}').ToString()", 6522);

    [TestMethod]
    [DataRow("/", 0)]
    [DataRow("/1/", 1)]
    [DataRow("/1/2/", 2)]
    [DataRow("/1/2/3/", 3)]
    [DataRow("/1.1/", 1)]
    [DataRow("/1/2.5/3/", 3)]
    public void GetLevel_ReturnsSegmentCount(string path, int expected)
        => AreEqual((short)expected, ExecuteScalar($"select hierarchyid::Parse('{path}').GetLevel()"));

    [TestMethod]
    [DataRow("/1/2/3/", 0, "/1/2/3/")]
    [DataRow("/1/2/3/", 1, "/1/2/")]
    [DataRow("/1/2/3/", 2, "/1/")]
    [DataRow("/1/2/3/", 3, "/")]
    public void GetAncestor_WalksUpThePath(string path, int depth, string expected)
        => AreEqual(expected, ExecuteScalar($"select hierarchyid::Parse('{path}').GetAncestor({depth}).ToString()"));

    [TestMethod]
    public void GetAncestor_BeyondRoot_ReturnsNull()
        => AreEqual(DBNull.Value, ExecuteScalar("select hierarchyid::Parse('/1/2/3/').GetAncestor(4).ToString()"));

    [TestMethod]
    public void GetAncestor_NegativeDepth_RaisesMsg6522()
        => new Simulation().AssertSqlError("select hierarchyid::Parse('/1/').GetAncestor(-1).ToString()", 6522);

    [TestMethod]
    public void GetDescendant_BothNull_ProducesFirstChild()
        => AreEqual("/1/", ExecuteScalar("select hierarchyid::Parse('/').GetDescendant(null, null).ToString()"));

    [TestMethod]
    public void GetDescendant_AboveC1_IncrementsLastLabel()
        => AreEqual("/2/", ExecuteScalar("select hierarchyid::Parse('/').GetDescendant(hierarchyid::Parse('/1/'), null).ToString()"));

    [TestMethod]
    public void GetDescendant_BelowC2_DecrementsLastLabel()
        => AreEqual("/0/", ExecuteScalar("select hierarchyid::Parse('/').GetDescendant(null, hierarchyid::Parse('/1/')).ToString()"));

    [TestMethod]
    public void GetDescendant_GapBetweenC1AndC2_PicksMidpointInteger()
        => AreEqual("/2/", ExecuteScalar("select hierarchyid::Parse('/').GetDescendant(hierarchyid::Parse('/1/'), hierarchyid::Parse('/3/')).ToString()"));

    [TestMethod]
    public void GetDescendant_AdjacentSiblings_ExtendsWithSubOrdinal()
        => AreEqual("/1.1/", ExecuteScalar("select hierarchyid::Parse('/').GetDescendant(hierarchyid::Parse('/1/'), hierarchyid::Parse('/2/')).ToString()"));

    [TestMethod]
    public void GetDescendant_DeeperParent_PreservesSelfPath()
        => AreEqual("/1/3/", ExecuteScalar("select hierarchyid::Parse('/1/').GetDescendant(hierarchyid::Parse('/1/2/'), null).ToString()"));

    [TestMethod]
    public void GetDescendant_C1NotChildOfSelf_RaisesMsg6522()
        => new Simulation().AssertSqlError("select hierarchyid::Parse('/1/').GetDescendant(hierarchyid::Parse('/2/'), null).ToString()", 6522);

    [TestMethod]
    public void GetDescendant_C1GreaterThanC2_RaisesMsg6522()
        => new Simulation().AssertSqlError("select hierarchyid::Parse('/1/').GetDescendant(hierarchyid::Parse('/1/3/'), hierarchyid::Parse('/1/2/')).ToString()", 6522);

    [TestMethod]
    [DataRow("/", "/", true)]
    [DataRow("/1/", "/", true)]
    [DataRow("/1/2/", "/1/", true)]
    [DataRow("/1/2/", "/2/", false)]
    [DataRow("/", "/1/", false)]
    [DataRow("/1/2/3/", "/1/", true)]
    public void IsDescendantOf_FollowsPrefixContainment(string self, string ancestor, bool expected)
        => AreEqual(expected, ExecuteScalar($"select hierarchyid::Parse('{self}').IsDescendantOf(hierarchyid::Parse('{ancestor}'))"));

    [TestMethod]
    public void OrderBy_FollowsLexicographicPathOrder()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (h hierarchyid not null);
            insert t values
                (hierarchyid::Parse('/2/')),
                (hierarchyid::Parse('/1/2/')),
                (hierarchyid::Parse('/1/')),
                (hierarchyid::Parse('/')),
                (hierarchyid::Parse('/1/1/')),
                (hierarchyid::Parse('/-1/')),
                (hierarchyid::Parse('/1/1/1/'))
            """);
        using var conn = sim.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "select h.ToString() from t order by h";
        using var reader = cmd.ExecuteReader();
        var actual = new List<string>();
        while (reader.Read())
            actual.Add(reader.GetString(0));
        var expected = new[] { "/", "/-1/", "/1/", "/1/1/", "/1/1/1/", "/1/2/", "/2/" };
        AreEqual(string.Join(",", expected), string.Join(",", actual));
    }

    // CAST(node AS varbinary) is a zero-copy read of the canonical OrdPath
    // bytes — byte-identical to SQL Server 2025 (probe 2026-07-17).
    [TestMethod]
    [DataRow("/", "")]
    [DataRow("/1/", "58")]
    [DataRow("/79/", "DBF0")]
    [DataRow("/100/", "E02640")]
    [DataRow("/-200/", "1BE044")]
    [DataRow("/1/2.5/3/", "5BA378")]
    [DataRow("/6/1/10/", "957540")]
    public void Cast_HierarchyId_ToVarbinary_IsByteIdentical(string path, string expectedHex)
        => AreEqual(expectedHex, ToHex(ExecuteScalar($"select cast(hierarchyid::Parse('{path}') as varbinary(892))")));

    // The reverse CAST accepts a canonical OrdPath byte string and round-trips.
    [TestMethod]
    [DataRow("0x58", "/1/")]
    [DataRow("0x5BA378", "/1/2.5/3/")]
    [DataRow("0xE02640", "/100/")]
    [DataRow("0x1BE044", "/-200/")]
    public void Cast_Varbinary_ToHierarchyId_RoundTrips(string literal, string expectedPath)
        => AreEqual(expectedPath, ExecuteScalar($"select cast({literal} as hierarchyid).ToString()"));

    // A non-canonical byte string is rejected exactly as SQL Server rejects it
    // (probe 2026-07-17: the .NET-UDR error surfaces as Msg 6522).
    [TestMethod]
    [DataRow("0x59")]
    [DataRow("0x00")]
    [DataRow("0xFFFF")]
    public void Cast_Varbinary_NonCanonical_RaisesMsg6522(string literal)
        => new Simulation().AssertSqlError($"select cast({literal} as hierarchyid).ToString()", 6522);

    // Depth-first order across every modeled dimension: root, negatives,
    // siblings, deep paths, a dotted continuation, and multi-tier ordinals.
    // Expected order probed from SQL Server 2025 (2026-07-17).
    [TestMethod]
    public void OrderBy_SpansTiersAndDottedOrdinals()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (h hierarchyid not null);
            insert t values
                (hierarchyid::Parse('/100/')),
                (hierarchyid::Parse('/1/2.5/')),
                (hierarchyid::Parse('/-1/')),
                (hierarchyid::Parse('/1/3/')),
                (hierarchyid::Parse('/')),
                (hierarchyid::Parse('/1104/')),
                (hierarchyid::Parse('/1/1/1/')),
                (hierarchyid::Parse('/2/')),
                (hierarchyid::Parse('/1/2/')),
                (hierarchyid::Parse('/80/')),
                (hierarchyid::Parse('/-200/')),
                (hierarchyid::Parse('/1/1/')),
                (hierarchyid::Parse('/1/'))
            """);
        using var conn = sim.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "select h.ToString() from t order by h";
        using var reader = cmd.ExecuteReader();
        var actual = new List<string>();
        while (reader.Read())
            actual.Add(reader.GetString(0));
        var expected = new[] { "/", "/-200/", "/-1/", "/1/", "/1/1/", "/1/1/1/", "/1/2/", "/1/2.5/", "/1/3/", "/2/", "/80/", "/100/", "/1104/" };
        AreEqual(string.Join(",", expected), string.Join(",", actual));
    }

    private static string ToHex(object? scalar)
        => scalar is byte[] b ? Convert.ToHexString(b) : throw new AssertFailedException($"expected byte[], got {scalar?.GetType().Name ?? "null"}");

    [TestMethod]
    public void Storage_RoundTripsThroughHeap()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, h hierarchyid not null);
            insert t values (1, hierarchyid::Parse('/1/2/3/')), (2, hierarchyid::Parse('/-1/'))
            """);
        AreEqual("/1/2/3/", sim.ExecuteScalar("select h.ToString() from t where id = 1"));
        AreEqual("/-1/", sim.ExecuteScalar("select h.ToString() from t where id = 2"));
    }

    [TestMethod]
    public void Null_Hierarchyid_RoundTripsAsNull()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (id int not null primary key, h hierarchyid null);
            insert t values (1, null)
            """);
        AreEqual(DBNull.Value, sim.ExecuteScalar("select h from t where id = 1"));
    }

    [TestMethod]
    public void DeclareVariable_AssignParse_ReadGetLevel()
        => AreEqual((short)3, ExecuteScalar("""
            declare @h hierarchyid = hierarchyid::Parse('/1/2/3/');
            select @h.GetLevel()
            """));

    [TestMethod]
    public void Parse_NullArgument_ReturnsNullHierarchyid()
        => AreEqual(DBNull.Value, ExecuteScalar("select hierarchyid::Parse(cast(null as nvarchar(100))).ToString()"));

    [TestMethod]
    public void IsDescendantOf_NullArgument_ReturnsNullBit()
        => AreEqual(DBNull.Value, ExecuteScalar("select hierarchyid::Parse('/1/').IsDescendantOf(cast(null as hierarchyid))"));

    [TestMethod]
    public void SysTypes_ListsHierarchyId()
    {
        var sim = new Simulation();
        AreEqual(240, sim.ExecuteScalar("select cast(system_type_id as int) from sys.types where name = 'hierarchyid'"));
        AreEqual(128, sim.ExecuteScalar("select user_type_id from sys.types where name = 'hierarchyid'"));
    }

    // DATALENGTH measures the OrdPath wire serialization (what a real server
    // stores and DacFx's BCP length prefix records), not the simulator-native
    // segment-array byte form. Probe-confirmed against SQL Server 2025
    // (2026-07-16): DATALENGTH(CAST('/N/' AS hierarchyid)).
    [TestMethod]
    [DataRow("/", 0)]
    [DataRow("/0/", 1)]
    [DataRow("/79/", 2)]
    [DataRow("/1/2/", 2)]
    [DataRow("/1/2.3/", 2)]
    [DataRow("/3/4/7/8/15/16/79/", 7)]
    public void DataLength_HierarchyId_MeasuresOrdPathSerialization(string path, int expected)
        => AreEqual(expected, ExecuteScalar($"select datalength(hierarchyid::Parse('{path}'))"));

    // Every tier boundary, byte-anchored against SQL Server 2025 (2026-08-08):
    // the last ordinal a tier carries and the first the next one does, in both
    // directions, out to real's own domain limits. The two widest tiers span
    // 32 and 48 value bits, which is what puts the domain past int.
    [TestMethod]
    [DataRow("/3/", "78")]
    [DataRow("/4/", "84")]
    [DataRow("/7/", "9C")]
    [DataRow("/8/", "A2")]
    [DataRow("/15/", "BE")]
    [DataRow("/16/", "C110")]
    [DataRow("/79/", "DBF0")]
    [DataRow("/80/", "E00440")]
    [DataRow("/1103/", "EEEFC0")]
    [DataRow("/1104/", "F00088")]
    [DataRow("/5199/", "F7DDF8")]
    [DataRow("/5200/", "F80000000220")]
    [DataRow("/4294972495/", "FBFFFFBF77E0")]
    [DataRow("/4294972496/", "FC00000000000110")]
    [DataRow("/281479271683151/", "FFFFF7FFFFDFBBF0")]
    [DataRow("/-1/", "3F80")]
    [DataRow("/-8/", "3880")]
    [DataRow("/-9/", "2DF8")]
    [DataRow("/-72/", "2088")]
    [DataRow("/-73/", "1BEEFC")]
    [DataRow("/-4168/", "180044")]
    [DataRow("/-4169/", "17FFFFBF77E0")]
    [DataRow("/-4294971464/", "140000000220")]
    [DataRow("/-281479271682120/", "1000000000000110")]
    [DataRow("/1000000/-1000000/5200/", "F8003C9B7222FFF86380C7E00000000880")]
    [DataRow("/100000.200000/", "F80005A4525F0001762E44")]
    [DataRow("/281479271683150.1/", "FFFFF7FFFFDFBBE580")]
    [DataRow("/1.281479271683151/", "67FFFFBFFFFEFDDF80")]
    public void TierBoundaries_AreByteIdentical(string path, string expectedHex)
    {
        AreEqual(expectedHex, ToHex(ExecuteScalar($"select cast(hierarchyid::Parse('{path}') as varbinary(892))")));
        AreEqual(path, ExecuteScalar($"select cast(0x{expectedHex} as hierarchyid).ToString()"));
    }

    // Outside the domain, Parse is Msg 6522 like any other malformed input —
    // real reports its own HierarchyIdException 24001 there.
    [TestMethod]
    [DataRow("/281479271683152/")]
    [DataRow("/-281479271682121/")]
    [DataRow("/9223372036854775808/")]
    // A non-final dotted label encodes as ordinal + 1, so one at the very top
    // of the domain has nowhere to go — while the same value as the segment's
    // *last* label is fine (see the byte-anchored rows above).
    [DataRow("/281479271683151.1/")]
    public void OutOfDomainOrdinal_RaisesMsg6522(string path)
        => new Simulation().AssertSqlError($"select hierarchyid::Parse('{path}').ToString()", 6522);

    // A computed ordinal past the top of the widest tier is real's other 6522
    // form — state 2, naming WriteOrd rather than the parse.
    [TestMethod]
    public void GetDescendant_PastTheDomain_RaisesMsg6522State2()
    {
        var ex = new Simulation().AssertSqlError(
            "select hierarchyid::Parse('/1/').GetDescendant(hierarchyid::Parse('/1/281479271683151/'), null).ToString()", 6522);
        Assert.Contains("24006", ex.Message);
        AreEqual(2, ex.State);
    }

    /// <summary>
    /// A written <c>varchar</c> constant converted to <c>hierarchyid</c> fails
    /// at state 1 where real folds it as the batch compiles — a statement over
    /// a permanent table — and at state 2 elsewhere: a Unicode constant, a
    /// variable, a statement over no table or a temporary one, a subquery's
    /// constant and <c>Parse</c> (probed 2026-10-17 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("insert hh (h) select 'bad'", 1)]
    [DataRow("insert hh values (2, 'bad')", 1)]
    [DataRow("select cast('bad' as hierarchyid) from hh", 1)]
    [DataRow("select convert(hierarchyid, 'bad') from hh", 1)]
    [DataRow("update hh set h = 'bad'", 1)]
    [DataRow("insert hh values (2, N'bad')", 2)]
    [DataRow("select cast(N'bad' as hierarchyid) from hh", 2)]
    [DataRow("select cast('bad' as hierarchyid)", 2)]
    [DataRow("declare @s varchar(10) = 'bad'; insert hh (h) select @s", 2)]
    [DataRow("select hierarchyid::Parse('bad') from hh", 2)]
    [DataRow("select * from hh where 1 = (select count(*) from hh where h = 'bad')", 2)]
    [DataRow("create table #th (h hierarchyid); insert #th values ('bad')", 2)]
    public void StringConversionFailure_FoldedAtCompile_IsState1(string statement, int state)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create table hh (id int, h hierarchyid); insert hh values (1, '/1/')");
        AreEqual(state, simulation.AssertSqlError(statement, 6522).State);
    }

    // Ordering still equals depth-first traversal across the wide tiers, which
    // is the property the prefix-free tier codes exist to preserve.
    [TestMethod]
    public void OrderBy_SpansTheWideTiers()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("""
            create table t (h hierarchyid not null);
            insert t values
                (hierarchyid::Parse('/281479271683151/')),
                (hierarchyid::Parse('/-281479271682120/')),
                (hierarchyid::Parse('/5200/')),
                (hierarchyid::Parse('/5199/')),
                (hierarchyid::Parse('/-4169/')),
                (hierarchyid::Parse('/-4168/')),
                (hierarchyid::Parse('/4294972496/')),
                (hierarchyid::Parse('/4294972495/'))
            """);
        using var conn = sim.CreateOpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "select h.ToString() from t order by h";
        using var reader = cmd.ExecuteReader();
        var actual = new List<string>();
        while (reader.Read())
            actual.Add(reader.GetString(0));
        AreEqual(
            "/-281479271682120/,/-4169/,/-4168/,/5199/,/5200/,/4294972495/,/4294972496/,/281479271683151/",
            string.Join(",", actual));
    }

    private const string Routine = "A .NET Framework error occurred during execution of user-defined routine or aggregate \"hierarchyid\": \r\n";
    private const string HierarchyIdException = "Microsoft.SqlServer.Types.HierarchyIdException";

    /// <summary>
    /// Real's library wording for each refusal, at state 2, through the
    /// repeated exception-type line (probed 2026-09-25 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("select cast('/1/x/' as hierarchyid)", HierarchyIdException, "24001: SqlHierarchyId.Parse failed because the input string '/1/x/' is not a valid string representation of a SqlHierarchyId node.", null)]
    [DataRow("select cast(0xFF as hierarchyid).ToString()", HierarchyIdException, "24000: SqlHierarchyId operation failed because HierarchyId object was constructed from an invalid binary string. ", null)]
    [DataRow("declare @h hierarchyid = '/1/2/'; select @h.GetAncestor(-1)", "System.ArgumentOutOfRangeException", "Specified argument was out of the range of valid values.", "24011: SqlHierarchyId.GetAncestor failed because 'n' was negative.")]
    [DataRow("declare @h hierarchyid = '/1/'; select @h.GetDescendant(null, '/2/')", HierarchyIdException, "24008: SqlHierarchyId.GetDescendant failed because 'child2' must be a child of 'this'.  'child2' was '/2/' and 'this' was '/1/'.", null)]
    [DataRow("declare @h hierarchyid = '/1/'; select @h.GetDescendant('/1/5/', '/1/3/')", HierarchyIdException, "24007: SqlHierarchyId.GetDescendant failed because 'child1' must be less than 'child2'.  'child1' was '/1/5/' and 'child2' was '/1/3/'.", null)]
    [DataRow("declare @h hierarchyid = '/1/'; select @h.GetReparentedValue('/2/', '/3/')", HierarchyIdException, "24009: SqlHierarchyId.GetReparentedValue failed because 'oldRoot' was not an ancestor node of 'this'.  'oldRoot' was '/2/', and 'this' was '/1/'.", null)]
    public void Refusal_UsesTheLibrarysWording(string sql, string exceptionType, string message, string? parameter)
    {
        var ex = new Simulation().AssertSqlError(sql, 6522);
        AreEqual(2, ex.State);
        AreEqual($"{Routine}{exceptionType}: {message}\r\n{(parameter is null ? "" : $"Parameter name: {parameter}\r\n")}{exceptionType}: \r\n.", ex.Errors[0].Message);
    }

    /// <summary>
    /// A CAST from binary stores the bytes unchecked — a comparison reads them
    /// bytewise — and only a method that decodes them refuses.
    /// </summary>
    [TestMethod]
    public void CastFromBinary_DefersValidationToTheMethodThatDecodes()
    {
        var simulation = new Simulation();
        AreEqual("FF", Convert.ToHexString((byte[])simulation.ExecuteScalar("select cast(cast(0xFF as hierarchyid) as varbinary(10))")!));
        AreEqual(1, simulation.ExecuteScalar("select case when cast(0xFF as hierarchyid) > cast(0x58 as hierarchyid) then 1 else 0 end"));
        _ = simulation.AssertSqlError("select cast(0x59 as hierarchyid).GetLevel()", 6522);
    }

    [TestMethod]
    public void GetReparentedValue_ReplacesTheOldRootPrefix()
        => AreEqual("/5/6/2/3/|/|NULL|/9/1/2/3/|/1/2/3/", new Simulation().ExecuteScalar("""
            declare @h hierarchyid = '/1/2/3/';
            select concat_ws('|', @h.GetReparentedValue('/1/', '/5/6/').ToString(), @h.GetReparentedValue('/1/2/3/', '/').ToString(),
                isnull(@h.GetReparentedValue(null, '/').ToString(), 'NULL'), @h.GetReparentedValue('/', '/9/').ToString(),
                @h.GetReparentedValue('/1/2/', '/1/2/').ToString())
            """));

    /// <summary>Method arguments convert as assignments do: a string parses, other types are refused while binding.</summary>
    [TestMethod]
    public void MethodArguments_ConvertAsAssignmentsDo()
    {
        var simulation = new Simulation();
        AreEqual("/1/4/", simulation.ExecuteScalar("declare @h hierarchyid = '/1/'; select @h.GetDescendant('/1/3/', '/1/5/').ToString()"));
        simulation.AssertSqlError("declare @h hierarchyid = '/1/'; select @h.IsDescendantOf(1)", 206, "Operand type clash: int is incompatible with hierarchyid");
        simulation.AssertSqlError("declare @h hierarchyid = '/1/'; select @h.GetAncestor('x')", 245, "Conversion failed when converting the varchar value 'x' to data type int.");
    }

    /// <summary>
    /// The label placed between two siblings, as SQL Server 2025 generates it
    /// (probed 2026-09-25, and matched across 120 random ordered pairs).
    /// </summary>
    [TestMethod]
    [DataRow("/1/", "/1/1/", "/1/2/", "/1/1.1/")]
    [DataRow("/1/", "/1/2/", "/1/4/", "/1/3/")]
    [DataRow("/1/", "/1/2.1/", "/1/3/", "/1/2.2/")]
    [DataRow("/1/", "/1/2/", "/1/2.1/", "/1/2.0/")]
    [DataRow("/1/", "/1/2.1/", "/1/2.2/", "/1/2.1.1/")]
    [DataRow("/1/", "/1/2.1/", "/1/2.3/", "/1/2.2/")]
    [DataRow("/1/", "/1/2.1.3/", "/1/2.2/", "/1/2.1.4/")]
    [DataRow("/1/", "/1/2.1/", "/1/2.1.5/", "/1/2.1.4/")]
    [DataRow("/1/", "/1/2/", "/1/3.1/", "/1/2.1/")]
    [DataRow("/1/", "/1/-1/", "/1/1/", "/1/0/")]
    [DataRow("/", "/1.1/", "/1.2/", "/1.1.1/")]
    public void GetDescendant_BetweenSiblings_MatchesRealsGenerator(string parent, string child1, string child2, string expected)
        => AreEqual(expected, new Simulation().ExecuteScalar($"declare @h hierarchyid = '{parent}'; select @h.GetDescendant('{child1}', '{child2}').ToString()"));

    /// <summary>
    /// The conversion from bytes refuses a trailing zero byte, which no
    /// OrdPath ends in — a variable, a column write and <c>DATALENGTH</c> alike
    /// — where other malformed bytes wait for a method to decode them, and
    /// <c>TRY_CAST</c> answers NULL (probed 2026-10-06 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("declare @h hierarchyid = 0x0000; select 1")]
    [DataRow("select datalength(cast(0x5800 as hierarchyid))")]
    [DataRow("create table t (h hierarchyid); insert t values (0x00)")]
    public void Cast_TrailingZeroByte_Raises24000(string sql)
        => Contains("24000", AssertSqlError(sql, 6522).Message);

    [TestMethod]
    public void Cast_OtherMalformedBytes_WaitForAMethod()
    {
        AreEqual(1, ExecuteScalar("declare @h hierarchyid = 0xFF; select 1"));
        Contains("24000", AssertSqlError("select cast(0xFF as hierarchyid).ToString()", 6522).Message);
        AreEqual(DBNull.Value, ExecuteScalar("select try_cast(0x5800 as hierarchyid)"));
        AreEqual("/1/", ExecuteScalar("select cast(0x58 as hierarchyid).ToString()"));
    }

    [TestMethod]
    [Description("A method's arguments are counted while compiling, so even a skipped branch's wrong count stops the batch (probed 2026-10-07 against SQL Server 2025).")]
    [DataRow("select cast('/1/' as hierarchyid).GetAncestor()", "The GetAncestor function requires 1 argument(s).")]
    [DataRow("select cast('/1/' as hierarchyid).GetAncestor(1, 2)", "The GetAncestor function requires 1 argument(s).")]
    [DataRow("select cast('/1/' as hierarchyid).GetDescendant(null)", "The GetDescendant function requires 2 argument(s).")]
    [DataRow("select cast('/1/' as hierarchyid).IsDescendantOf()", "The IsDescendantOf function requires 1 argument(s).")]
    [DataRow("select cast('/1/' as hierarchyid).GetReparentedValue(null)", "The GetReparentedValue function requires 2 argument(s).")]
    [DataRow("select cast('/1/' as hierarchyid).GetLevel(1)", "The GetLevel function requires 0 argument(s).")]
    [DataRow("select cast('/1/' as hierarchyid).ToString(1)", "The ToString function requires 0 argument(s).")]
    [DataRow("declare @x int = 0; if @x = 1 select cast('/1/' as hierarchyid).GetAncestor(); select 'after'", "The GetAncestor function requires 1 argument(s).")]
    public void MethodArity_Raises174(string sql, string message)
        => new Simulation().AssertSqlError(sql, 174, message);

    [TestMethod]
    [Description("A hierarchyid method name on another receiver: Msg 258 on a type without methods, Msg 4121 on an unqualified column of one, Msg 227 on xml and Msg 6506 on a spatial type (probed 2026-10-07 against SQL Server 2025).")]
    [DataRow("select cast(1 as int).ToString()", 258, "Cannot call methods on int.")]
    [DataRow("declare @s varchar(10) = 'x'; select @s.ToString()", 258, "Cannot call methods on varchar.")]
    [DataRow("select cast(1 as int).GetLevel()", 258, "Cannot call methods on int.")]
    [DataRow("select t.i.ToString() from t", 258, "Cannot call methods on int.")]
    [DataRow("select count(*) from t where i.GetLevel() = 1", 4121, "Cannot find either column \"i\" or the user-defined function or aggregate \"i.GetLevel\", or the name is ambiguous.")]
    [DataRow("declare @x xml = '<a/>'; select @x.ToString()", 227, "\"ToString\" is not a valid function, property, or field.")]
    [DataRow("select x.ToString() from t", 227, "\"ToString\" is not a valid function, property, or field.")]
    [DataRow("select g.GetLevel() from t", 6506, "Could not find method 'GetLevel' for type 'Microsoft.SqlServer.Types.SqlGeography' in assembly 'Microsoft.SqlServer.Types'")]
    public void MethodOnAnotherReceiver(string sql, int number, string message)
        => new Simulation().AssertSqlError("create table t (h hierarchyid, i int, x xml, g geography); " + sql, number, message);

    [TestMethod]
    [Description("Parse takes any argument nvarchar takes implicitly, a binary one read as UTF-16, and refuses xml while compiling (probed 2026-10-07 against SQL Server 2025).")]
    [DataRow("select hierarchyid::Parse(1)", "'1'")]
    [DataRow("select hierarchyid::Parse(0x58)", "'X'")]
    [DataRow("select hierarchyid::Parse(cast('/' as char(3)))", "'/  '")]
    public void Parse_ConvertsItsArgumentToNvarchar(string sql, string quoted)
    {
        var ex = new Simulation().AssertSqlError(sql, 6522);
        Contains($"24001: SqlHierarchyId.Parse failed because the input string {quoted} is not a valid string representation of a SqlHierarchyId node.", ex.Errors[0].Message);
    }

    [TestMethod]
    public void Parse_OfABinaryPath()
        => AreEqual("/1/", new Simulation().ExecuteScalar("select hierarchyid::Parse(0x2F0031002F00).ToString()"));

    [TestMethod]
    public void Parse_OfXml_Raises257()
        => new Simulation().AssertSqlError("select hierarchyid::Parse(cast('<a/>' as xml))", 257, "Implicit conversion from data type xml to nvarchar is not allowed. Use the CONVERT function to run this query.");

    /// <summary>
    /// A schema-qualified call of a user function wins over the type method
    /// sharing its name, whichever type has the method, while a column's or
    /// variable's member still reads as the method (probed 2026-12-24 against
    /// SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("ToString", "dbo.ToString(@h.GetLevel())", "f1")]
    [DataRow("GetLevel", "simulated.dbo.GetLevel(7)", "f7")]
    [DataRow("STArea", "dbo.STArea(2)", "f2")]
    [DataRow("value", "dbo.value(3)", "f3")]
    [DataRow("ToString", "@h.ToString()", "/1/")]
    [DataRow("GetLevel", "(select concat('', dbo.h.GetLevel()) from (values (@h)) dbo(h))", "1")]
    public void UserFunction_NamedAsATypeMethod_IsCalled(string name, string call, string expected)
    {
        var sim = new Simulation();
        sim.ExecuteBatches($"create function dbo.{name}(@a int) returns varchar(9) as begin return concat('f', @a) end");
        AreEqual(expected, sim.ExecuteScalar($"declare @h hierarchyid = '/1/'; select {call}"));
    }

    /// <summary>A system type's static method takes its schema (probed 2026-12-27 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select sys.hierarchyid::GetRoot().ToString()", "/")]
    [DataRow("select sys.geometry::Point(1, 2, 0).STAsText()", "POINT (1 2)")]
    public void StaticMethod_OfASchemaQualifiedType(string sql, string expected)
        => Assert.AreEqual(expected, new Simulation().ExecuteScalar(sql));
}
