using System.Data;
using System.Data.SqlTypes;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// What a table-valued parameter made of a <see cref="DataTable"/> or a reader
/// sends: each column of its source's type, which the server converts. Every
/// expectation was read off SQL Server 2025 through SqlClient 8.0.0 on
/// 2026-12-30.
/// </summary>
[TestClass]
public sealed class TableValuedParameterSourceTests
{
    private static object? Send(string columnType, Type sourceType, object? value, bool asReader = false, string select = "select v from @t")
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery($"create type tt as table (v {columnType})");
        using var connection = sim.CreateOpenConnection();
        using var command = (SimulatedDbCommand)connection.CreateCommand(select);
        var rows = new DataTable();
        _ = rows.Columns.Add("v", sourceType);
        _ = rows.Rows.Add(value);
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.TypeName, parameter.Value) = ("@t", "tt", asReader ? rows.CreateDataReader() : rows);
        _ = command.Parameters.Add(parameter);
        return command.ExecuteScalar();
    }

    private const string Described = "select concat(cast(sql_variant_property(v, 'BaseType') as varchar(30)), '(', cast(sql_variant_property(v, 'Precision') as int), ',', cast(sql_variant_property(v, 'Scale') as int), ')') from @t";

    [TestMethod]
    public void EachClrType_HasItsOwn()
    {
        foreach (var (value, expected) in new (object, string)[]
        {
            (true, "bit(1,0)"), ((byte)1, "tinyint(3,0)"), ((short)1, "smallint(5,0)"), (1, "int(10,0)"), (1L, "bigint(19,0)"), (1.5f, "real(24,0)"), (1.5, "float(53,0)"),
            (1.25m, "numeric(3,2)"), (Guid.Empty, "uniqueidentifier(0,0)"), (new DateTime(2024, 5, 6), "datetime2(27,7)"), (new DateTimeOffset(2024, 5, 6, 0, 0, 0, TimeSpan.Zero), "datetimeoffset(34,7)"),
            (TimeSpan.Zero, "time(16,7)"), (new DateOnly(2024, 5, 6), "date(10,0)"), (new TimeOnly(1, 2), "time(16,7)"), (new SqlInt32(5), "int(10,0)"), (new SqlMoney(1.5m), "money(19,4)"), (new SqlDecimal(1.25m), "numeric(3,2)"),
        })
        {
            AreEqual(expected, Send("sql_variant", value.GetType(), value, select: Described));
        }
    }

    /// <summary>The server converts as an assignment does, so what a text says is read, and a fraction is dropped rather than rounded.</summary>
    [TestMethod]
    public void TheServerConverts()
    {
        AreEqual(1, Send("int", typeof(double), 1.6));
        AreEqual(new DateTime(2024, 5, 6), Send("date", typeof(string), "2024-05-06"));
        AreEqual(TimeSpan.FromHours(7), Send("time(0)", typeof(string), "07:00"));
        AreEqual("5", Send("varchar(5)", typeof(int), 5));
        IsFalse((bool)Send("bit", typeof(int), 0)!);
        AreEqual(2.00m, Send("decimal(9, 2)", typeof(decimal), 1.999m));
        AreEqual(new Guid("11112222-3333-4444-5555-666677778888"), Send("uniqueidentifier", typeof(string), "11112222-3333-4444-5555-666677778888"));
    }

    [TestMethod]
    [DataRow("decimal(9, 2)", "12345678901", 8115)]
    [DataRow("smallmoney", "300000", 8115)]
    [DataRow("date", "1", 206)]
    public void ADecimalThatDoesntFit_IsRefused(string type, string value, int number)
        => AreEqual(number, Throws<SimulatedSqlException>(() => Send(type, typeof(decimal), decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture))).Number);

    /// <summary>Types that can't be assigned to one another are refused whether a row holds a value or none does.</summary>
    [TestMethod]
    [DataRow("varbinary(4)", "ab", 257)]
    [DataRow("varbinary(4)", null, 257)]
    [DataRow("sql_variant", "ab", 206)]
    [DataRow("int", "x", 245)]
    [DataRow("tinyint", "300", 244)]
    public void ATextThatDoesntConvert_IsRefused(string type, string? value, int number)
        => AreEqual(number, Throws<SimulatedSqlException>(() => Send(type, typeof(string), value)).Number);

    [TestMethod]
    public void ATypeSqlClientHasNoneFor_IsRefusedFirst()
    {
        AreEqual("The type of column 'v' is not supported.  The type is 'Object'", Throws<ArgumentException>(() => Send("int", typeof(object), 5)).Message);
        AreEqual("The type of column 'v' is not supported.  The type is 'UInt32'", Throws<ArgumentException>(() => Send("int", typeof(uint), 5u)).Message);
        AreEqual("The type of column 'v' is not supported.  The type is 'System.UInt32'", Throws<ArgumentException>(() => Send("int", typeof(uint), 5u, asReader: true)).Message);
        AreEqual("Invalid value for this metadata.", Throws<ArgumentException>(() => Send("time", typeof(TimeSpan), TimeSpan.FromHours(25))).Message);
    }

    [TestMethod]
    public void ATableOfNoColumns_IsRefused()
    {
        using var connection = new Simulation().CreateOpenConnection();
        using var command = (SimulatedDbCommand)connection.CreateCommand("select 1 from @t");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.TypeName, parameter.Value) = ("@t", "tt", new DataTable());
        _ = command.Parameters.Add(parameter);
        _ = Throws<ArgumentException>(command.ExecuteScalar);
    }

    /// <summary>A DataTable's own reader says nothing of a decimal's digits, and SqlClient sends it as numeric(18, 0).</summary>
    [TestMethod]
    public void ADecimalOfADataTableReader_LosesItsFraction()
    {
        AreEqual("numeric(18,0)", Send("sql_variant", typeof(decimal), 1.25m, asReader: true, Described));
        AreEqual(1.00m, Send("decimal(9, 2)", typeof(decimal), 1.25m, asReader: true));
        AreEqual(1.25m, Send("decimal(9, 2)", typeof(decimal), 1.25m));
    }

    /// <summary>The simulator's own reader sends each column as it is.</summary>
    [TestMethod]
    public void AReaderOfTheSimulators_KeepsItsTypes()
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery("create type tt as table (v sql_variant, w varchar(max))");
        using var source = sim.CreateOpenConnection();
        using var rows = source.CreateCommand("select cast(1.5 as decimal(9, 3)), cast('ab' as varchar(max))").ExecuteReader();
        using var connection = sim.CreateOpenConnection();
        using var command = (SimulatedDbCommand)connection.CreateCommand(Described[..^" from @t".Length] + " + w from @t");
        var parameter = command.CreateParameter();
        (parameter.ParameterName, parameter.TypeName, parameter.Value) = ("@t", "tt", rows);
        _ = command.Parameters.Add(parameter);
        AreEqual("numeric(9,3)ab", command.ExecuteScalar());
    }
}
