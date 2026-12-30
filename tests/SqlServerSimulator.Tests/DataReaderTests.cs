using System.Data.Common;
using System.Data.SqlTypes;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

[TestClass]
public sealed class DataReaderTests
{
    private static DbDataReader OpenReader(string sql) => new Simulation().ExecuteReader(sql);

    /// <summary>
    /// The peek-and-buffer <c>HasRows</c> shape is written twice — once per
    /// cursor kind — and an ordinary SELECT only ever reaches the byte-encoded
    /// one. A result set built from already-projected values (the catalog
    /// procedures, the <c>sp_help</c> family) takes the other, so it needs its
    /// own pass through peek-before-read, read-after-peek and the sticky bit.
    /// </summary>
    [TestMethod]
    public void HasRows_OnAValueProjectedResultSet_PeeksAndStaysSticky()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.t (id int)");
        using var reader = sim.ExecuteReader("exec sp_helpdb");
        IsTrue(reader.HasRows);
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        IsTrue(reader.HasRows);
        while (reader.Read())
        {
        }

        IsTrue(reader.HasRows);
    }

    [TestMethod]
    public void HasRows_OnAnEmptyValueProjectedResultSet_IsFalse()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table dbo.t (id int)");
        using var reader = sim.ExecuteReader("exec sp_helptrigger 'dbo.t'");
        IsFalse(reader.HasRows);
        IsFalse(reader.Read());
        IsFalse(reader.HasRows);
    }

    [TestMethod]
    public void HasRows_TrueBeforeAndAfterRead_StickyOnceObserved()
    {
        using var reader = OpenReader("select 1 union all select 2");
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        IsTrue(reader.HasRows);
        IsFalse(reader.Read());
        IsTrue(reader.HasRows);
    }

    [TestMethod]
    public void HasRows_FalseForEmptyResult()
    {
        using var reader = OpenReader("select 1 where 1 = 0");
        IsFalse(reader.HasRows);
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void HasRows_PeekDoesNotConsumeFirstRow()
    {
        using var reader = OpenReader("select 42");
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        AreEqual(42, reader.GetInt32(0));
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void HasRows_AcrossNextResult_BothResultsHaveRows()
    {
        using var reader = OpenReader("select 1; select 2");
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        IsTrue(reader.NextResult());
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        IsFalse(reader.NextResult());
    }

    [TestMethod]
    public void HasRows_AcrossNextResult_MixedEmptyAndNonEmpty()
    {
        using var reader = OpenReader("select 1; select 2 where 1 = 0; select 3");
        IsTrue(reader.HasRows);
        IsTrue(reader.NextResult());
        IsFalse(reader.HasRows);
        IsFalse(reader.Read());
        IsTrue(reader.NextResult());
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        AreEqual(3, reader.GetInt32(0));
    }

    [TestMethod]
    public void IsClosed_FalseInitially_TrueAfterDispose()
    {
        var reader = OpenReader("select 1");
        IsFalse(reader.IsClosed);
        reader.Dispose();
        IsTrue(reader.IsClosed);
    }

    [TestMethod]
    public void Depth_AlwaysZero()
    {
        using var reader = OpenReader("select 1");
        AreEqual(0, reader.Depth);
        IsTrue(reader.Read());
        AreEqual(0, reader.Depth);
    }

    [TestMethod]
    public void GetByte_ReturnsTinyIntValue()
    {
        using var reader = OpenReader("select cast(200 as tinyint)");
        IsTrue(reader.Read());
        AreEqual((byte)200, reader.GetByte(0));
    }

    [TestMethod]
    public void GetInt64_ReturnsBigIntValue()
    {
        using var reader = OpenReader("select cast(9000000000 as bigint)");
        IsTrue(reader.Read());
        AreEqual(9_000_000_000L, reader.GetInt64(0));
    }

    [TestMethod]
    public void GetByte_NullRaisesSqlNullValueException()
    {
        using var reader = OpenReader("select cast(null as tinyint)");
        IsTrue(reader.Read());
        _ = ThrowsExactly<SqlNullValueException>(() => reader.GetByte(0));
    }

    [TestMethod]
    public void GetValues_FillsArrayUpToFieldCount()
    {
        using var reader = OpenReader("select 1, 'two', cast(3.5 as decimal(5,1))");
        IsTrue(reader.Read());
        var values = new object[5];
        AreEqual(3, reader.GetValues(values));
        AreEqual(1, values[0]);
        AreEqual("two", values[1]);
        AreEqual(3.5m, values[2]);
        IsNull(values[3]);
        IsNull(values[4]);
    }

    [TestMethod]
    public void GetValues_TruncatesToShorterBuffer()
    {
        using var reader = OpenReader("select 1, 'two', 3");
        IsTrue(reader.Read());
        var values = new object[2];
        AreEqual(2, reader.GetValues(values));
        AreEqual(1, values[0]);
        AreEqual("two", values[1]);
    }

    [TestMethod]
    public void GetValues_NullArgRaises()
        => ThrowsExactly<ArgumentNullException>(() =>
        {
            using var reader = OpenReader("select 1");
            _ = reader.Read();
            _ = reader.GetValues(null!);
        });

    [TestMethod]
    public void GetEnumerator_IteratesRows()
    {
        using var reader = OpenReader("select 1 union all select 2 union all select 3");
        var values = new List<int>();
        foreach (DbDataRecord record in reader)
            values.Add(record.GetInt32(0));
        CollectionAssert.AreEqual(new[] { 1, 2, 3 }, values);
    }

    [TestMethod]
    [DataRow("cast(1 as int)", "int")]
    [DataRow("cast(1 as bigint)", "bigint")]
    [DataRow("cast(1 as smallint)", "smallint")]
    [DataRow("cast(1 as tinyint)", "tinyint")]
    [DataRow("cast(1 as bit)", "bit")]
    [DataRow("cast(1 as decimal(18,2))", "decimal")]
    [DataRow("cast(1.5 as float)", "float")]
    [DataRow("cast(1.5 as real)", "real")]
    [DataRow("cast(1 as money)", "money")]
    [DataRow("cast(1 as smallmoney)", "smallmoney")]
    [DataRow("cast('abc' as varchar(10))", "varchar")]
    [DataRow("cast('abc' as nvarchar(10))", "nvarchar")]
    [DataRow("cast('abc' as char(5))", "char")]
    [DataRow("cast('abc' as nchar(5))", "nchar")]
    [DataRow("cast(0x1234 as varbinary(10))", "varbinary")]
    [DataRow("cast(0x1234 as binary(4))", "binary")]
    [DataRow("cast('2024-01-01' as date)", "date")]
    [DataRow("cast('2024-01-01 12:00' as datetime)", "datetime")]
    [DataRow("cast('2024-01-01 12:00' as smalldatetime)", "smalldatetime")]
    [DataRow("cast('2024-01-01 12:00' as datetime2(3))", "datetime2")]
    [DataRow("cast('12:00' as time(3))", "time")]
    [DataRow("cast('2024-01-01T12:00:00+00:00' as datetimeoffset(3))", "datetimeoffset")]
    [DataRow("cast('00000000-0000-0000-0000-000000000000' as uniqueidentifier)", "uniqueidentifier")]
    public void GetDataTypeName_ReturnsBareSqlServerName(string expression, string expected)
    {
        using var reader = OpenReader($"select {expression}");
        AreEqual(expected, reader.GetDataTypeName(0));
    }

    [TestMethod]
    [DataRow("cast(1 as int)", typeof(int))]
    [DataRow("cast(1 as bigint)", typeof(long))]
    [DataRow("cast(1 as smallint)", typeof(short))]
    [DataRow("cast(1 as tinyint)", typeof(byte))]
    [DataRow("cast(1 as bit)", typeof(bool))]
    [DataRow("cast(1 as decimal(18,2))", typeof(decimal))]
    [DataRow("cast(1.5 as float)", typeof(double))]
    [DataRow("cast(1.5 as real)", typeof(float))]
    [DataRow("cast(1 as money)", typeof(decimal))]
    [DataRow("cast('abc' as varchar(10))", typeof(string))]
    [DataRow("cast('abc' as nvarchar(10))", typeof(string))]
    [DataRow("cast(0x1234 as varbinary(10))", typeof(byte[]))]
    [DataRow("cast('2024-01-01' as date)", typeof(DateTime))]
    [DataRow("cast('2024-01-01 12:00' as datetime)", typeof(DateTime))]
    [DataRow("cast('2024-01-01 12:00' as datetime2(3))", typeof(DateTime))]
    [DataRow("cast('12:00' as time(3))", typeof(TimeSpan))]
    [DataRow("cast('2024-01-01T12:00:00+00:00' as datetimeoffset(3))", typeof(DateTimeOffset))]
    [DataRow("cast('00000000-0000-0000-0000-000000000000' as uniqueidentifier)", typeof(Guid))]
    [DataRow("cast(1 as smallmoney)", typeof(decimal))]
    [DataRow("cast('2024-01-01' as smalldatetime)", typeof(DateTime))]
    [DataRow("cast('abc' as char(5))", typeof(string))]
    [DataRow("cast('abc' as nchar(5))", typeof(string))]
    [DataRow("cast(0x1234 as binary(4))", typeof(byte[]))]
    [DataRow("cast('<a/>' as xml)", typeof(string))]
    [DataRow("cast('[1]' as json)", typeof(string))]
    [DataRow("cast('[1, 2]' as vector(2))", typeof(string))]
    [DataRow("cast('/1/' as hierarchyid)", typeof(byte[]))]
    [DataRow("geography::Point(1, 2, 4326)", typeof(string))]
    [DataRow("geometry::Point(1, 2, 0)", typeof(string))]
    public void GetFieldType_ReturnsClrType(string expression, Type expected)
    {
        using var reader = OpenReader($"select {expression}");
        AreEqual(expected, reader.GetFieldType(0));
        IsTrue(reader.Read());
        AreEqual(expected, reader.GetValue(0).GetType());
    }

    [TestMethod]
    [DataRow("text", "text", typeof(string))]
    [DataRow("ntext", "ntext", typeof(string))]
    [DataRow("image", "image", typeof(byte[]))]
    public void LobTypes_FieldTypeAndDataTypeName_ViaColumnRoundTrip(string columnType, string expectedSqlName, Type expectedClr)
    {
        // text / ntext / image can't appear as a CAST target; reach their
        // type-metadata paths by declaring a column and reading it back.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create table t (id int, c {columnType})");
        _ = sim.ExecuteNonQuery("insert t (id) values (1)");
        using var reader = sim.ExecuteReader("select c from t");
        AreEqual(expectedSqlName, reader.GetDataTypeName(0));
        AreEqual(expectedClr, reader.GetFieldType(0));
    }

    [TestMethod]
    public void RowVersion_FieldTypeAndDataTypeName_ViaColumnRoundTrip()
    {
        // rowversion stores 8 bytes, surfaces under the legacy "timestamp" name.
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int, rv rowversion)");
        _ = sim.ExecuteNonQuery("insert t (id) values (1)");
        using var reader = sim.ExecuteReader("select rv from t");
        AreEqual("timestamp", reader.GetDataTypeName(0));
        AreEqual(typeof(byte[]), reader.GetFieldType(0));
    }

    /// <summary>
    /// <c>sysname</c> is an alias for <c>nvarchar(128)</c> and TDS carries the
    /// base type, so a SqlClient consumer never sees the alias name: real
    /// answers <c>nvarchar</c> for a <c>sysname</c> column, for every scalar in
    /// the <c>TYPE_NAME</c> / <c>SCHEMA_NAME</c> / <c>DB_NAME</c> /
    /// <c>USER_NAME</c> family, for <c>CURRENT_USER</c> and its siblings, and
    /// for <c>CAST(… AS sysname)</c> (probed over SqlClient 7.0.2, 2026-08-05,
    /// across <c>GetDataTypeName</c> and <c>GetSchemaTable</c>).
    /// </summary>
    [TestMethod]
    public void SysName_FieldTypeAndDataTypeName_ViaSystemTable()
    {
        // sysname can't be declared in user CREATE TABLE; the systypes
        // catalog table exposes it via the "name" column.
        using var reader = new Simulation().ExecuteReader("select name from systypes");
        AreEqual("nvarchar", reader.GetDataTypeName(0));
        AreEqual(typeof(string), reader.GetFieldType(0));
    }

    /// <summary>
    /// The rest of the <c>sysname</c>-producing surface reports the same
    /// <c>nvarchar</c>, and a <c>sysname</c> operand carries the national
    /// family into a concatenation the way an <c>nvarchar</c> does (real types
    /// <c>TYPE_NAME(56) + ''</c> as <c>nvarchar(129)</c>).
    /// </summary>
    [TestMethod]
    public void SysNameProducersAllReportNvarchar()
    {
        using var reader = new Simulation().ExecuteReader(
            "select type_name(56) as a, schema_name(1) as b, db_name() as c, user_name() as d,"
            + " current_user as e, cast('x' as sysname) as f, type_name(56) + '' as g");
        for (var i = 0; i < reader.FieldCount; i++)
            AreEqual("nvarchar", reader.GetDataTypeName(i));
    }

    /// <summary>
    /// A <c>decimal</c>-family column reports <c>decimal</c> whatever its
    /// origin. The server does distinguish <c>numeric</c> from <c>decimal</c>
    /// and the simulator carries that onto the wire, but SqlClient maps both
    /// TDS tokens to <see cref="System.Data.SqlDbType.Decimal"/> and answers
    /// <c>decimal</c> for both — so an in-process consumer must see the same
    /// (probed over SqlClient 7.0.2, 2026-08-05). The name split itself is
    /// pinned in <c>Tests.Internal/DecimalTypeNameTests</c>.
    /// </summary>
    [TestMethod]
    public void DecimalFamily_AlwaysReportsDecimal_MatchingSqlClient()
    {
        using var reader = new Simulation().ExecuteReader(
            "select 1.0 as a, 1.0 + 2.0 as b, cast(1.0 as numeric(9,2)) as c, cast(1.0 as decimal(9,2)) as d,"
            + " convert(numeric(9,2), 1.0) as e");
        for (var i = 0; i < reader.FieldCount; i++)
            AreEqual("decimal", reader.GetDataTypeName(i));
    }

    [TestMethod]
    public void GetOrdinal_CaseSensitiveThenCaseInsensitive()
    {
        using var reader = OpenReader("select 1 as Alpha, 2 as alpha, 3 as Beta");
        // Exact-case match wins even when a lowercase sibling exists.
        AreEqual(0, reader.GetOrdinal("Alpha"));
        AreEqual(1, reader.GetOrdinal("alpha"));
        // Case-insensitive only matches when no exact match exists.
        AreEqual(2, reader.GetOrdinal("BETA"));
    }

    [TestMethod]
    public void GetOrdinal_UnknownColumnRaises()
        => ThrowsExactly<IndexOutOfRangeException>(() =>
        {
            using var reader = OpenReader("select 1 as a");
            _ = reader.GetOrdinal("missing");
        });

    [TestMethod]
    public void IndexerByName_ReturnsValue()
    {
        using var reader = OpenReader("select 1 as a, 'two' as b");
        IsTrue(reader.Read());
        AreEqual(1, reader["a"]);
        AreEqual("two", reader["b"]);
    }

    [TestMethod]
    public void GetBytes_NullBufferReturnsLength()
    {
        using var reader = OpenReader("select cast(0x0102030405 as varbinary(10))");
        IsTrue(reader.Read());
        AreEqual(5L, reader.GetBytes(0, 0, null, 0, 0));
    }

    [TestMethod]
    public void GetBytes_FullReadCopiesAllBytes()
    {
        using var reader = OpenReader("select cast(0x0102030405 as varbinary(10))");
        IsTrue(reader.Read());
        var buffer = new byte[5];
        AreEqual(5L, reader.GetBytes(0, 0, buffer, 0, 5));
        CollectionAssert.AreEqual(new byte[] { 0x01, 0x02, 0x03, 0x04, 0x05 }, buffer);
    }

    [TestMethod]
    public void GetBytes_PartialReadFromOffset()
    {
        using var reader = OpenReader("select cast(0x0102030405 as varbinary(10))");
        IsTrue(reader.Read());
        var buffer = new byte[3];
        AreEqual(3L, reader.GetBytes(0, 2, buffer, 0, 3));
        CollectionAssert.AreEqual(new byte[] { 0x03, 0x04, 0x05 }, buffer);
    }

    [TestMethod]
    public void GetBytes_OffsetPastEndReturnsZero()
    {
        using var reader = OpenReader("select cast(0x0102 as varbinary(10))");
        IsTrue(reader.Read());
        var buffer = new byte[3];
        AreEqual(0L, reader.GetBytes(0, 5, buffer, 0, 3));
    }

    [TestMethod]
    public void GetChars_NullBufferReturnsLength()
    {
        using var reader = OpenReader("select cast('abcde' as varchar(10))");
        IsTrue(reader.Read());
        AreEqual(5L, reader.GetChars(0, 0, null, 0, 0));
    }

    [TestMethod]
    public void GetChars_PartialReadFromOffset()
    {
        using var reader = OpenReader("select cast('abcde' as nvarchar(10))");
        IsTrue(reader.Read());
        var buffer = new char[3];
        AreEqual(3L, reader.GetChars(0, 2, buffer, 0, 3));
        CollectionAssert.AreEqual(new[] { 'c', 'd', 'e' }, buffer);
    }

    [TestMethod]
    public void GetChar_IsNotSupported()
    {
        using var reader = OpenReader("select cast('a' as char(1))");
        IsTrue(reader.Read());
        _ = ThrowsExactly<NotSupportedException>(() => reader.GetChar(0));
    }

    [TestMethod]
    public void GetFloat_ReadsRealColumn()
    {
        using var reader = OpenReader("select cast(3.5 as real)");
        IsTrue(reader.Read());
        AreEqual(3.5f, reader.GetFloat(0));
    }

    [TestMethod]
    public void GetFloat_OnNull_ThrowsSqlNullValueException()
    {
        using var reader = OpenReader("select cast(null as real)");
        IsTrue(reader.Read());
        _ = Throws<SqlNullValueException>(() => reader.GetFloat(0));
    }

    [TestMethod]
    public void GetBytes_NullColumn_ThrowsSqlNullValueException()
    {
        using var reader = OpenReader("select cast(null as varbinary(8))");
        IsTrue(reader.Read());
        _ = Throws<SqlNullValueException>(() => reader.GetBytes(0, 0, new byte[4], 0, 4));
    }

    [TestMethod]
    public void GetBytes_NegativeDataOffset_ThrowsArgumentOutOfRange()
    {
        using var reader = OpenReader("select cast(0x010203 as varbinary(8))");
        IsTrue(reader.Read());
        _ = Throws<ArgumentOutOfRangeException>(() => reader.GetBytes(0, -1, new byte[4], 0, 4));
    }

    [TestMethod]
    public void GetBytes_DataOffsetAtEnd_ReturnsZero()
    {
        using var reader = OpenReader("select cast(0x010203 as varbinary(8))");
        IsTrue(reader.Read());
        AreEqual(0L, reader.GetBytes(0, 3, new byte[4], 0, 4));
    }

    [TestMethod]
    public void GetBytes_ZeroLength_ReturnsZero()
    {
        using var reader = OpenReader("select cast(0x010203 as varbinary(8))");
        IsTrue(reader.Read());
        AreEqual(0L, reader.GetBytes(0, 0, new byte[4], 0, 0));
    }

    [TestMethod]
    public void GetChars_NullColumn_ThrowsSqlNullValueException()
    {
        using var reader = OpenReader("select cast(null as nvarchar(8))");
        IsTrue(reader.Read());
        _ = Throws<SqlNullValueException>(() => reader.GetChars(0, 0, new char[4], 0, 4));
    }

    [TestMethod]
    public void GetChars_NegativeDataOffset_ThrowsArgumentOutOfRange()
    {
        using var reader = OpenReader("select cast(N'abc' as nvarchar(8))");
        IsTrue(reader.Read());
        _ = Throws<ArgumentOutOfRangeException>(() => reader.GetChars(0, -1, new char[4], 0, 4));
    }

    [TestMethod]
    public void GetChars_DataOffsetAtEnd_ReturnsZero()
    {
        using var reader = OpenReader("select cast(N'abc' as nvarchar(8))");
        IsTrue(reader.Read());
        AreEqual(0L, reader.GetChars(0, 3, new char[4], 0, 4));
    }

    [TestMethod]
    public void GetChars_ZeroLength_ReturnsZero()
    {
        using var reader = OpenReader("select cast(N'abc' as nvarchar(8))");
        IsTrue(reader.Read());
        AreEqual(0L, reader.GetChars(0, 0, new char[4], 0, 0));
    }

    [TestMethod]
    public void GetDateTime_NonDateColumn_ThrowsInvalidCast()
    {
        using var reader = OpenReader("select 42");
        IsTrue(reader.Read());
        _ = Throws<InvalidCastException>(() => reader.GetDateTime(0));
    }

    [TestMethod]
    public void GetName_OutOfRange_ThrowsIndexOutOfRange()
    {
        // Range check is by ordinal, independent of whether Read has been
        // called.
        using var reader = OpenReader("select 1 as x");
        _ = Throws<IndexOutOfRangeException>(() => reader.GetName(5));
    }

    [TestMethod]
    public void BeforeFirstRead_OrdinalAccess_ThrowsInvalidOperation()
    {
        // Before any Read(), the underlying cursor is the EmptyCursor
        // sentinel; ordinal access throws.
        using var reader = OpenReader("select 42 as v");
        _ = Throws<InvalidOperationException>(() => _ = reader.GetValue(0));
    }

    /// <summary>
    /// <c>HasRows</c> peeks one row ahead without consuming it, stays true once
    /// rows have been seen, and is false for an empty result — matching
    /// SqlClient's contract.
    /// </summary>
    [TestMethod]
    public void HasRows_PeeksWithoutConsuming()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int); insert t values (1), (2)");
        using var reader = sim.ExecuteReader("select id from t order by id");
        IsTrue(reader.HasRows);
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        AreEqual(1, reader.GetInt32(0));
        IsTrue(reader.HasRows);
        IsTrue(reader.Read());
        AreEqual(2, reader.GetInt32(0));
        IsFalse(reader.Read());
        IsTrue(reader.HasRows);
    }

    /// <inheritdoc cref="HasRows_PeeksWithoutConsuming"/>
    [TestMethod]
    public void HasRows_EmptyResult_IsFalse()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create table t (id int)");
        using var reader = sim.ExecuteReader("select id from t");
        IsFalse(reader.HasRows);
        IsFalse(reader.Read());
    }

    [TestMethod]
    public void XmlColumn_ReadsAsSqlClientsSqlXmlText()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = """select cast('<a  b="1"/><!-- c -->' as xml), cast(cast('<a/>' as xml) as nvarchar(max))""";
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual("<a b=\"1\" /><!-- c -->", reader.GetString(0));
        AreEqual("<a b=\"1\" /><!-- c -->", reader.GetValue(0));
        AreEqual("<a/>", reader.GetString(1));
        AreEqual("<a />", simulation.ExecuteScalar("select cast('<a/>' as xml)"));
    }

    /// <summary>
    /// A closed reader refuses what it can no longer answer as SqlClient's
    /// does, naming the member it was asked for (probed 2026-10-09 with
    /// SqlClient 7.0.2), while <c>IsClosed</c> and <c>RecordsAffected</c>
    /// still answer.
    /// </summary>
    [TestMethod]
    public void ClosedReader_RefusesWhatItCanNoLongerAnswer()
    {
        var sim = new Simulation();
        using var reader = sim.ExecuteReader("select value from generate_series(1, 5000); select 1");
        IsTrue(reader.Read());
        reader.Close();
        AreEqual("Invalid attempt to call Read when reader is closed.", Throws<InvalidOperationException>(() => reader.Read()).Message);
        AreEqual("Invalid attempt to call NextResult when reader is closed.", Throws<InvalidOperationException>(() => reader.NextResult()).Message);
        AreEqual("Invalid attempt to call FieldCount when reader is closed.", Throws<InvalidOperationException>(() => reader.FieldCount).Message);
        AreEqual("Invalid attempt to call HasRows when reader is closed.", Throws<InvalidOperationException>(() => reader.HasRows).Message);
        AreEqual("Invalid attempt to call Depth when reader is closed.", Throws<InvalidOperationException>(() => reader.Depth).Message);
        AreEqual("Invalid attempt to call CheckDataIsReady when reader is closed.", Throws<InvalidOperationException>(() => reader.GetValue(0)).Message);
        AreEqual("Invalid attempt to call MetaData when reader is closed.", Throws<InvalidOperationException>(() => reader.GetName(0)).Message);
        IsTrue(reader.IsClosed);
        AreEqual(-1, reader.RecordsAffected);
    }

    /// <summary>
    /// With another session holding a lock, the rows are produced ahead of the
    /// reader on a thread of their own, which a reader moving on or closing
    /// part way waits out before it runs the statement on.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReaderLeavingRowsBehind_WaitsOutTheirProduction(bool movesOn)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            "create table held (id int); insert held values (1)",
            "create table t (id int primary key, s char(400) not null); insert t select value, 'x' from generate_series(1, 400)");
        using var writer = simulation.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update held set id = 2").ExecuteNonQuery();
        using var connection = simulation.CreateOpenConnection();
        for (var round = 0; round < 300; round++)
        {
            using (var reader = connection.CreateCommand("select id, s from t; select 7").ExecuteReader())
            {
                Assert.IsTrue(reader.Read());
                if (movesOn)
                {
                    Assert.IsTrue(reader.NextResult());
                    Assert.IsTrue(reader.Read());
                    Assert.AreEqual(7, reader.GetInt32(0));
                }
            }
            Assert.AreEqual(400, connection.CreateCommand("select count(*) from t").ExecuteScalar());
        }
    }

    /// <summary>A statement the reader leaves behind, waiting on another session's row, counts toward the command's timeout as it does being read.</summary>
    [TestMethod]
    public void ReaderLeavingABlockedStatement_TimesOut()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create table t (id int primary key, s char(4000) not null); insert t select value, 'x' from generate_series(1, 100)");
        using var writer = simulation.CreateOpenConnection();
        _ = writer.CreateCommand("begin tran; update t set s = 'y' where id = 60").ExecuteNonQuery();
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand("select id, s from t; select 7");
        command.CommandTimeout = 1;
        using var reader = command.ExecuteReader();
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(-2, Assert.Throws<SimulatedSqlException>(() => reader.NextResult()).Number);
    }

    /// <summary>A long value read in small parts is written out once for them all, and anew for the next row, column and result.</summary>
    [TestMethod]
    [Timeout(20000)]
    public void GetCharsAndGetBytes_ReadLongValuesInParts()
    {
        using var reader = new Simulation().ExecuteReader("""
            create table t (id int, x xml, g geometry); declare @long nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 1000000);
            insert t values (1, '<a>' + @long + '</a>', geometry::Point(1, 2, 0)), (2, '<b/>', geometry::Point(3, 4, 0));
            select x, x, g from t order by id; select cast('<c/>' as xml)
            """);
        IsTrue(reader.Read());
        AreEqual("<a>" + new string('x', 1000000) + "</a>", InParts(0));
        AreEqual(1000007, reader.GetChars(1, 0, null, 0, 0));
        AreEqual("POINT (1 2)", InParts(2));
        var first = new byte[22];
        AreEqual(22, reader.GetBytes(2, 0, first, 0, 100));
        IsTrue(reader.Read());
        AreEqual("<b />", InParts(0));
        AreEqual("POINT (3 4)", InParts(2));
        var second = new byte[22];
        AreEqual(22, reader.GetBytes(2, 0, second, 0, 100));
        CollectionAssert.AreNotEqual(first, second);
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        AreEqual("<c />", InParts(0));

        string InParts(int ordinal)
        {
            var text = new System.Text.StringBuilder();
            var part = new char[100];
            for (long at = 0; reader.GetChars(ordinal, at, part, 0, part.Length) is > 0 and var read; at += read)
                _ = text.Append(part, 0, (int)read);
            return text.ToString();
        }
    }

    private const string FilledTables = "create table t (id int primary key, n int check (n < 100)); insert t values (1, 10), (2, 20), (3, 30); ";

    /// <summary>A sorted result set ends what an error ahead of the first result gathers, though the batch runs on (compared 2026-12-29 with SqlClient 8.0.0).</summary>
    [TestMethod]
    [DataRow("raiserror('a', 16, 1); select id from t; raiserror('b', 16, 1)", 2)]
    [DataRow("raiserror('a', 16, 1); select id from t order by id; raiserror('b', 16, 1)", 1)]
    [DataRow("raiserror('a', 16, 1); print 'p'; select id from t order by n; raiserror('b', 16, 1); print 'q'", 2)]
    [DataRow("raiserror('a', 16, 1); select id from t; raiserror('b', 16, 1); select id from t order by n; print 'q'", 2)]
    public void ErrorAheadOfTheFirstResult_GathersUpToASortedOne(string batch, int errors)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand(FilledTables);
        _ = command.ExecuteNonQuery();
        command.CommandText = batch + "; insert t values (4, 4)";
        HasCount(errors, ThrowsExactly<SimulatedSqlException>(command.ExecuteReader).Errors);
        command.CommandText = "select count(*) from t";
        AreEqual(4, command.ExecuteScalar());
        command.CommandText = batch;
        HasCount(errors, ThrowsExactly<SimulatedSqlException>(command.ExecuteScalar).Errors);
    }

    /// <summary>A result set's own count, and the bare counts behind it, join once Read says there are no more rows (compared 2026-12-29 with SqlClient 8.0.0).</summary>
    [TestMethod]
    [DataRow("delete t output deleted.id where id = 1", -1, 1, 1)]
    [DataRow("delete t output deleted.id where id = 1; update t set n = 1; select 5", -1, 3, 3)]
    [DataRow("update t set n = 1; select 5; update t set n = 2; print 'x'; update t set n = 3", 3, 6, 9)]
    [DataRow("select 5; exec ('update t set n = 1'); update t set n = 2", -1, 3, 6)]
    public void RecordsAffected_JoinsWithTheEndOfTheRows(string batch, int opened, int read, int closed)
    {
        using var reader = new Simulation().ExecuteReader("set nocount on; " + FilledTables + "set nocount off; " + batch);
        AreEqual(opened, reader.RecordsAffected);
        IsTrue(reader.Read());
        AreEqual(opened, reader.RecordsAffected);
        IsFalse(reader.Read());
        AreEqual(read, reader.RecordsAffected);
        reader.Close();
        AreEqual(closed, reader.RecordsAffected);
    }

    /// <summary>The reader still answers for the columns it had once an error is thrown (compared 2026-12-29 with SqlClient 8.0.0).</summary>
    [TestMethod]
    public void Error_LeavesTheColumns()
    {
        using var reader = new Simulation().ExecuteReader(FilledTables + "select 1 a, 2 b; raiserror('x', 16, 1); select id, 1 / (id - 2) from t; select 3 c");
        IsTrue(reader.Read());
        _ = ThrowsExactly<SimulatedSqlException>(() => reader.NextResult());
        AreEqual(2, reader.FieldCount);
        AreEqual("b", reader.GetName(1));
        IsFalse(reader.HasRows);
        IsFalse(reader.Read());
        IsTrue(reader.NextResult());
        IsTrue(reader.Read());
        _ = ThrowsExactly<SimulatedSqlException>(() => reader.Read());
        AreEqual(2, reader.FieldCount);
        IsTrue(reader.HasRows);
        _ = ThrowsExactly<InvalidOperationException>(() => reader.GetValue(0));
        IsFalse(reader.Read());
        IsTrue(reader.NextResult());
        AreEqual("c", reader.GetName(0));
        IsFalse(reader.NextResult());
        AreEqual(0, reader.FieldCount);
    }

    /// <summary>A write that fails with its OUTPUT rows still unsent has opened its reader, and ExecuteScalar throws its error alone (compared 2026-12-29 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("insert t output inserted.id values (1, 1)")]
    [DataRow("update t set n = 200 output inserted.id from t join (values (1), (2)) v (id) on v.id = t.id")]
    [DataRow("set xact_abort on; update t set n = 200 output inserted.id from t join (values (1), (2)) v (id) on v.id = t.id")]
    [DataRow("merge t using (values (1)) v (id) on v.id = t.id when matched then update set n = 200 output inserted.id;")]
    public void FailedOutput_OpensItsReader(string batch)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand(FilledTables);
        _ = command.ExecuteNonQuery();
        command.CommandText = batch;
        using (var reader = command.ExecuteReader())
        {
            AreEqual("id", reader.GetName(0));
            _ = ThrowsExactly<SimulatedSqlException>(() => reader.Read());
        }
        HasCount(1, ThrowsExactly<SimulatedSqlException>(command.ExecuteScalar).Errors);
    }

    /// <summary>
    /// What the calls behind a result's last row find, in the letters below:
    /// each Read takes every count up to a message, an error or a call's end,
    /// and one message or error if it comes first (compared 2026-12-30 with
    /// SqlClient 8.0.0).
    /// </summary>
    [TestMethod]
    [DataRow("select 1 a; print 'a'; print 'b'; update t set n = 1; print 'c'", "RRRRRRN", "+ - [a]- [b]- [c]- - -", 3)]
    [DataRow("select 1 a; raiserror('a', 16, 1); raiserror('b', 16, 1); update t set n = 1", "RRRRRRN", "+ - !a - !b - -", 3)]
    [DataRow("select 1 a; raiserror('a', 16, 1); update t set n = 1; select 2 b", "NRNR", "!a - + +", 3)]
    [DataRow("exec p; update t set n = 1", "RRRNR", "+ - - - -", 3)]
    public void ReadPastTheEnd_TakesWhatFollows(string batch, string calls, string expected, int affected)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(FilledTables, "create procedure p as select 1 a return 5");
        using var connection = simulation.CreateDbConnection();
        connection.Open();
        var log = string.Empty;
        connection.InfoMessage += (_, e) => log += $"[{e.Message}]";
        using var reader = connection.CreateCommand(batch).ExecuteReader();
        foreach (var call in calls)
        {
            log += log.Length == 0 ? string.Empty : " ";
            try
            {
                var found = call == 'R' ? reader.Read() : reader.NextResult();
                log += found ? "+" : "-";
            }
            catch (SimulatedSqlException error)
            {
                log += "!" + error.Message;
            }
        }
        AreEqual(expected, log);
        AreEqual(affected, reader.RecordsAffected);
    }

    /// <summary>A procedure's writes after an error a NextResult threw wait for the next call to be counted (compared 2026-12-30 with SqlClient 8.0.0).</summary>
    [TestMethod]
    public void RecordsAffected_PastAnErrorInACall()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(FilledTables, "create procedure p as update t set n = 1 select 1 a raiserror('a', 16, 1) return 5");
        using var connection = simulation.CreateOpenConnection();
        using var reader = connection.CreateCommand("exec p; delete t where id = 1").ExecuteReader();
        _ = ThrowsExactly<SimulatedSqlException>(() => reader.NextResult());
        IsFalse(reader.Read());
        AreEqual(3, reader.RecordsAffected);
        IsFalse(reader.NextResult());
        AreEqual(4, reader.RecordsAffected);
    }

    /// <summary>
    /// A Cancel that finds the response sent whole stops nothing, and the call
    /// that reads its end throws (compared 2026-12-30 with SqlClient 8.0.0).
    /// </summary>
    [TestMethod]
    [DataRow("RCRRNRRR", "+ + + + + ! -")]
    [DataRow("CNRRNR", "+ + ! - -")]
    [DataRow("CNNR", "+ ! -")]
    [DataRow("RNRRCRNR", "+ + + - - - -")]
    public void Cancel_BehindTheResponse(string calls, string expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select a from (values (1), (2), (3)) t (a); select 7 b");
        var log = new List<string>();
        using (var reader = command.ExecuteReader())
        {
            foreach (var call in calls)
            {
                if (call == 'C')
                {
                    command.Cancel();
                    continue;
                }
                try
                {
                    log.Add((call == 'R' ? reader.Read() : reader.NextResult()) ? "+" : "-");
                }
                catch (SimulatedSqlException error)
                {
                    AreEqual("Operation cancelled by user.", error.Message);
                    log.Add("!");
                }
            }
        }
        AreEqual(expected, string.Join(' ', log));
        AreEqual(5, connection.CreateCommand("select 5").ExecuteScalar());
    }

    /// <summary>A parameterized command's return status is ahead of its end, so the call that throws a late Cancel is NextResult, and the reader keeps its columns (compared 2026-12-30 with SqlClient 8.0.0).</summary>
    [TestMethod]
    public void Cancel_BehindAParameterizedResponse()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select 1 a", ("p", 1));
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        command.Cancel();
        IsFalse(reader.Read());
        AreEqual("Operation cancelled by user.", ThrowsExactly<SimulatedSqlException>(() => reader.NextResult()).Message);
        AreEqual("a", reader.GetName(0));
        IsFalse(reader.Read());
        IsFalse(reader.NextResult());
        AreEqual(0, reader.FieldCount);
    }

    /// <summary>A command with parameters runs under sp_executesql, whose end drops the temporary tables it made (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create table #t (a int); insert #t values (@p)")]
    [DataRow("select @p a into #t")]
    public void ParameterizedCommand_DropsItsTempTables(string batch)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand(batch, ("p", 1)).ExecuteNonQuery();
        AreEqual(208, ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand("select count(*) from #t").ExecuteScalar()).Number);
        _ = connection.CreateCommand("create table #t (a int)").ExecuteNonQuery();
        _ = connection.CreateCommand("insert #t values (@p)", ("p", 1)).ExecuteNonQuery();
        AreEqual(1, connection.CreateCommand("select count(*) from #t").ExecuteScalar());
    }

    /// <summary>A command with parameters is the statement of an sp_executesql, which shows in more than its answers (compared 2026-12-30 with SqlClient 8.0.0).</summary>
    [TestMethod]
    [DataRow("select @@nestlevel", 2)]
    [DataRow("exec nested", 3)]
    [DataRow("exec ('select @@nestlevel')", 3)]
    public void ParameterizedCommand_NestsAsExecutesql(string batch, int level)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create procedure nested as select @@nestlevel");
        using var connection = simulation.CreateOpenConnection();
        AreEqual(level, connection.CreateCommand(batch, ("p", 1)).ExecuteScalar());
        AreEqual(0, connection.CreateCommand("select @@nestlevel").ExecuteScalar());
    }

    /// <summary>A module's CREATE behind a parameter list is a syntax error, as is every other statement that must be its batch's first (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("create view v as select 1 a", "view")]
    [DataRow("CREATE PROC q as select 1", "PROC")]
    [DataRow("alter procedure p as select 1", "procedure")]
    [DataRow("create schema s", "schema")]
    [DataRow("create default d as 1", "default")]
    public void ModuleBehindParameters_IsASyntaxError(string statement, string near)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery("create procedure p as select 2");
        using var connection = simulation.CreateOpenConnection();
        var error = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand(statement, ("x", 1)).ExecuteNonQuery());
        AreEqual((156, $"Incorrect syntax near the keyword '{near}'."), (error.Number, error.Message));
        AreEqual(156, ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand($"exec sp_executesql N'{statement}', N'@x int', 1").ExecuteNonQuery()).Number);
        _ = connection.CreateCommand($"exec sp_executesql N'{statement}'").ExecuteNonQuery();
    }

    /// <summary>What a parameterized command sets as it parses, and the language it sets, end with it, and a transaction it dooms is Msg 266 first (compared 2026-12-30 with SQL Server 2025).</summary>
    [TestMethod]
    public void ParameterizedCommand_LeavesTheSessionAsItWas()
    {
        using var connection = new Simulation().CreateDbConnection();
        connection.Open();
        var messages = 0;
        connection.InfoMessage += (_, _) => messages++;
        AreEqual("x", connection.CreateCommand("set quoted_identifier off; set language French; select \"x\"", ("p", 1)).ExecuteScalar());
        AreEqual(0, messages);
        AreEqual("1 us_english", connection.CreateCommand("select concat(cast(sessionproperty('QUOTED_IDENTIFIER') as int), ' ', @@language)").ExecuteScalar());
        var doomed = ThrowsExactly<SimulatedSqlException>(() => connection.CreateCommand("begin tran; begin try select cast('x' as int) end try begin catch end catch", ("p", 1)).ExecuteNonQuery());
        AreEqual("266 3998", string.Join(' ', doomed.Errors.Cast<SimulatedError>().Select(static error => error.Number)));
    }

    /// <summary>The rows a DBCC command returns count in RecordsAffected (compared 2026-12-30 with SqlClient 8.0.0).</summary>
    [TestMethod]
    public void RecordsAffected_CountsDbccRows()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("dbcc inputbuffer(@@spid)");
        AreEqual(1, command.ExecuteNonQuery());
        using var reader = command.ExecuteReader();
        AreEqual(-1, reader.RecordsAffected);
        reader.Close();
        AreEqual(1, reader.RecordsAffected);
    }
}
