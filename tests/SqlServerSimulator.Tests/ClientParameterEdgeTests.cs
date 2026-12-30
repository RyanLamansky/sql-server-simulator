using System.Data;
using System.Data.Common;
using System.Data.SqlTypes;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a parameter, a reader and a transaction answer at the edges of what
/// SqlClient does with them. Every expectation was run through SqlClient 8.0.0
/// over SQL Server 2025 first, on 2026-12-30.
/// </summary>
[TestClass]
public sealed class ClientParameterEdgeTests
{
    private static DbParameter Add(DbCommand command, object? value, ParameterDirection direction = ParameterDirection.Input, DbType? type = null, int size = 0, string name = "@p")
    {
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.Direction) = (name, direction);
        if (type is { } set)
            parameter.DbType = set;
        parameter.Value = value;
        if (size != 0)
            parameter.Size = size;
        _ = command.Parameters.Add(parameter);
        return parameter;
    }

    /// <summary>A byte's text is taken for one character long, alone among the numbers.</summary>
    [TestMethod]
    [DataRow((byte)200, "2")]
    [DataRow((short)200, "200")]
    [DataRow(200, "200")]
    public void ANumberAsText(object value, string expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select @p");
        _ = Add(command, value, type: DbType.String);
        AreEqual(expected, command.ExecuteScalar());
    }

    /// <summary>An output parameter that has only its value's type comes back in whole seconds.</summary>
    [TestMethod]
    [DataRow(false, "07:08:09")]
    [DataRow(true, "07:08:09.1234567")]
    public void ATimeOutput_KeepsItsFractionOnceTyped(bool typed, string expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("set @p = '07:08:09.1234567'");
        var parameter = Add(command, TimeSpan.Zero, ParameterDirection.Output, typed ? DbType.Time : null);
        _ = command.ExecuteNonQuery();
        AreEqual(TimeSpan.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), parameter.Value);
    }

    /// <summary>What an output parameter was given is converted where its type's width depends on it, and a return value's whatever its type.</summary>
    [TestMethod]
    [DataRow("x", DbType.DateTime2, true)]
    [DataRow(1.5, DbType.Binary, true)]
    [DataRow(1.5, DbType.String, false)]
    [DataRow("x", DbType.Int32, false)]
    [DataRow("x", DbType.DateTime, false)]
    public void AnOutputsOwnValue_IsConverted(object value, DbType type, bool refused)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("set @p = null");
        _ = Add(command, value, ParameterDirection.Output, type);
        if (refused)
            StartsWith("Failed to convert parameter value from a", Throws<Exception>(() => command.ExecuteNonQuery()).Message);
        else
            _ = command.ExecuteNonQuery();
    }

    [TestMethod]
    public void APrecisionPast38_IsRefusedOfADecimal()
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select 1");
        var parameter = Add(command, 1m);
        AreEqual("Precision value '39' is either less than 0 or greater than the maximum allowed precision of 38.", Throws<ArgumentException>(() => parameter.Precision = 39).Message);
        parameter.Value = 1;
        parameter.Precision = 39;
        AreEqual((byte)39, parameter.Precision);
    }

    /// <summary>Asked its type, a parameter holding a character holds a string from then on.</summary>
    [TestMethod]
    public void ACharacter_BecomesAString()
    {
        using var command = new Simulation().CreateOpenConnection().CreateCommand("select 1");
        var parameter = Add(command, 'c');
        AreEqual('c', parameter.Value);
        AreEqual(DbType.String, parameter.DbType);
        AreEqual("c", parameter.Value);
        AreEqual(2, Add(command, new SqlBytes([1, 2]), name: "@b").Size);
        AreEqual(3, Add(command, new SqlChars("abc"), name: "@c").Size);
    }

    [TestMethod]
    [DataRow(4000, 0, "8000 nvarchar")]
    [DataRow(4000, 10, "20 nvarchar")]
    [DataRow(4001, 0, "4001 varchar")]
    [DataRow(8000, 0, "8000 varchar")]
    [DataRow(8001, 0, null)]
    [DataRow(8001, 10, null)]
    public void TextInAVariant(int length, int size, string? expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select concat(datalength(@p), ' ', cast(sql_variant_property(@p, 'BaseType') as varchar(20)))");
        _ = Add(command, new string('x', length), type: DbType.Object, size: size);
        if (expected is null)
            AreEqual("Parameter '@p' exceeds the size limit for the sql_variant datatype.", Throws<InvalidOperationException>(command.ExecuteScalar).Message);
        else
            AreEqual(expected, command.ExecuteScalar());
    }

    /// <summary>A parameter whose type goes to max keeps it, and one that has taken an output has the type of what it holds.</summary>
    [TestMethod]
    public void TheTypeAfterARun()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select 1");
        var parameter = Add(command, "ab", type: DbType.StringFixedLength, size: -1);
        _ = command.ExecuteScalar();
        AreEqual(DbType.String, parameter.DbType);

        foreach (var (value, sql, expected) in new (object, string, DbType)[] { (new DateOnly(2024, 1, 2), "'2024-05-06'", DbType.DateTime), (new SqlBinary([1]), "0x02", DbType.Object), ("a", "'b'", DbType.String), (5, "6", DbType.Int32) })
        {
            using var assigning = connection.CreateCommand("set @p = " + sql);
            var given = Add(assigning, value, ParameterDirection.InputOutput);
            _ = assigning.ExecuteNonQuery();
            AreEqual(expected, given.DbType);
        }
    }

    [TestMethod]
    public void TheReadersValues()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = connection.CreateCommand("select cast(3 as decimal(9, 0)), cast(null as int), cast(cast('2024-05-06' as date) as sql_variant), cast(cast('07:08' as time) as sql_variant), 'x', cast(null as date)");
        using var reader = command.ExecuteReader();
        IsTrue(reader.Read());
        AreEqual((byte)9, ((SqlDecimal)reader.GetProviderSpecificValue(0)).Precision);
        AreEqual(DBNull.Value, reader.GetFieldValue<DBNull>(1));
        AreEqual(new DateOnly(2024, 5, 6), reader.GetFieldValue<DateOnly>(2));
        AreEqual(new TimeOnly(7, 8), reader.GetFieldValue<TimeOnly>(3));
        AreEqual(System.Globalization.CultureInfo.CurrentCulture.LCID, reader.GetFieldValue<SqlString>(4).LCID);
        AreEqual("Unable to cast object of type 'System.DBNull' to type 'System.Data.SqlTypes.SqlInt32'.", Throws<InvalidCastException>(() => reader.GetFieldValue<SqlInt32>(5)).Message);
    }

    [TestMethod]
    [DataRow(0L, 3, 0, 5, "Buffer offset '0' plus the bytes available '5' is greater than the length of the passed in buffer.")]
    [DataRow(0L, 9, 5, 9, "Buffer offset '5' plus the bytes available '5' is greater than the length of the passed in buffer.")]
    [DataRow(0L, 3, 3, 1, "Invalid destination buffer (size of 3) offset: 3 (Parameter 'bufferIndex')")]
    [DataRow(0L, 3, 0, -1, "Data length '-1' is less than 0.")]
    [DataRow(4L, 1, 0, 5, "1")]
    [DataRow(9L, 3, 0, 5, "0")]
    [DataRow(0L, 3, 3, 0, "0")]
    [DataRow(2147483648L, 9, 0, 9, null)]
    public void ReadingInParts_ChecksTheBuffer(long at, int width, int to, int length, string? expected)
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var reader = connection.CreateCommand("select 0x0102030405, 'abcde'").ExecuteReader();
        IsTrue(reader.Read());
        AreEqual(expected ?? "Invalid source buffer (size of 0) offset: 2147483648 (Parameter 'dataIndex')", Answer(() => reader.GetBytes(0, at, new byte[width], to, length)));
        AreEqual(expected ?? "Invalid source buffer (size of 5) offset: 2147483648 (Parameter 'dataIndex')", Answer(() => reader.GetChars(1, at, new char[width], to, length)));

        static string Answer(Func<long> read)
        {
            try
            {
                return read().ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            catch (Exception refused) when (refused is IndexOutOfRangeException or ArgumentOutOfRangeException)
            {
                return refused.Message;
            }
        }
    }

    [TestMethod]
    public void ATransactionsEnd()
    {
        using var connection = new Simulation().CreateOpenConnection();
        var disposed = connection.BeginTransaction();
        disposed.Dispose();
        disposed.Rollback();
        _ = Throws<InvalidOperationException>(disposed.Rollback);

        disposed = connection.BeginTransaction();
        disposed.Dispose();
        _ = Throws<InvalidOperationException>(disposed.Commit);

        _ = connection.CreateCommand("set xact_abort on").ExecuteNonQuery();
        var named = connection.BeginTransaction();
        AreEqual(6401, Throws<SimulatedSqlException>(() => named.Rollback("nosuch")).Number);
        AreEqual(0, connection.CreateCommand("select @@trancount").ExecuteScalar());

        var closed = connection.BeginTransaction();
        connection.Close();
        _ = Throws<InvalidOperationException>(closed.Rollback);
    }

    /// <summary>A connection string that asks for MARS scopes a transaction begun by SQL text to its batch, where one never set doesn't.</summary>
    [TestMethod]
    [DataRow("", true)]
    [DataRow("MultipleActiveResultSets=False", true)]
    [DataRow("MultipleActiveResultSets=True", false)]
    public void ATransactionOfABatch_UnderMars(string connectionString, bool stays)
    {
        using var connection = new Simulation().CreateDbConnection();
        if (connectionString.Length != 0)
            connection.ConnectionString = connectionString;
        connection.Open();
        if (stays)
            _ = connection.CreateCommand("begin tran").ExecuteNonQuery();
        else
            AreEqual(3997, Throws<SimulatedSqlException>(() => connection.CreateCommand("begin tran").ExecuteNonQuery()).Number);
        AreEqual(stays ? 1 : 0, connection.CreateCommand("select @@trancount").ExecuteScalar());
    }

    private static Simulation WithTable()
    {
        var sim = new Simulation();
        sim.ExecuteBatches(
            """
            create table t (id int identity primary key, a int, txt text, r rowversion, c as a + 1);
            create table u (x int not null, y int not null);
            create unique index i1 on u (x);
            create unique index i2 on u (y);
            alter index i1 on u disable;
            insert t (a) values (1), (2)
            """,
            "create synonym s for t",
            "create view v as select t.id, t.a from t join t w on w.id = t.id");
        return sim;
    }

    [TestMethod]
    [DataRow("select a from s", CommandBehavior.KeyInfo, "1/3 t.a ; t.id ro id key ; t.r ro")]
    [DataRow("select a from v", CommandBehavior.KeyInfo, "1/5 t.a ; t.id ro id key ; t.r ro ; t.id ro id key ; t.r ro")]
    [DataRow("select id from v", CommandBehavior.Default, "1/1 .id")]
    [DataRow("select txt from s", CommandBehavior.Default, "1/1 s.txt")]
    [DataRow("select txt, a from dbo.t", CommandBehavior.SchemaOnly, "2/2 t.txt ; .a")]
    [DataRow("select a from t", CommandBehavior.KeyInfo | CommandBehavior.SchemaOnly, "1/3 t.a ; t.id ro id key ; t.r ro")]
    [DataRow("select x, y from u", CommandBehavior.KeyInfo, "2/2 u.x key ; u.y")]
    [DataRow("update t set a = a output inserted.id, deleted.a, inserted.r, inserted.c, 5 as five", CommandBehavior.Default, "5/5 .id ro id ; .a ; .r ro ; .c ro ; .five ro")]
    public void TheSchemaTable(string query, CommandBehavior behavior, string expected)
    {
        using var connection = WithTable().CreateOpenConnection();
        using var reader = connection.CreateCommand(query).ExecuteReader(behavior);
        AreEqual(expected, $"{reader.VisibleFieldCount}/{reader.FieldCount} " + string.Join(" ; ", reader.GetSchemaTable()!.Rows.Cast<DataRow>().Select(static row =>
            $"{row["BaseTableName"]}.{row["ColumnName"]}{((bool)row["IsReadOnly"] ? " ro" : "")}{((bool)row["IsIdentity"] ? " id" : "")}{(row["IsKey"] is true ? " key" : "")}")));
    }

    /// <summary>A described column names its base column only where the query renames it.</summary>
    [TestMethod]
    public void TheColumnSchema()
    {
        using var connection = WithTable().CreateOpenConnection();
        using var reader = connection.CreateCommand("select a, id as other from t").ExecuteReader(CommandBehavior.KeyInfo);
        AreEqual("a=t. ; other=t.id ; r=t.", string.Join(" ; ", reader.GetColumnSchema().Select(static column => $"{column.ColumnName}={column.BaseTableName}.{column.BaseColumnName}")));
    }

    /// <summary>A write only described counts no row, and nothing under a NOCOUNT set before it.</summary>
    [TestMethod]
    public void SchemaOnly_CountsNothingUnderNoCount()
    {
        using var connection = WithTable().CreateOpenConnection();
        foreach (var (option, expected) in new[] { ("off", 0), ("on", -1), ("off", 0) })
        {
            _ = connection.CreateCommand("set nocount " + option).ExecuteNonQuery();
            using var reader = connection.CreateCommand("update t set a = a").ExecuteReader(CommandBehavior.SchemaOnly);
            reader.Close();
            AreEqual(expected, reader.RecordsAffected);
        }
    }
}
