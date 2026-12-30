using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The parameters of an <c>sp_executesql</c> request take the types its
/// declaration gives them, whatever type a client sends each in — SqlClient
/// sends the declared one, other clients often a wider (probed 2026-12-27
/// against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class DeclaredParameterWireTests
{
    public TestContext TestContext { get; set; } = null!;

    private const string Described =
        "select concat(convert(varchar(60), @p), ' ', convert(varchar(20), sql_variant_property(@p, 'BaseType')), ' ', convert(varchar(9), sql_variant_property(@p, 'MaxLength')))";

    private async Task<string> RunAsync(string declaration, string statement, (string Name, SqlDbType Type, object? Value)[] parameters)
    {
        var simulation = new Simulation();
        await using var listener = await simulation.ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        const string Types = "create type al from nvarchar(3); create xml schema collection x as '<xs:schema xmlns:xs=\"http://www.w3.org/2001/XMLSchema\"><xs:element name=\"a\" type=\"xs:int\"/></xs:schema>'";
        await using (var create = new SqlCommand(Types, connection))
            _ = await create.ExecuteNonQueryAsync(TestContext.CancellationToken);
        await using var command = new SqlCommand("sp_executesql", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@stmt", SqlDbType.NVarChar, -1).Value = statement;
        command.Parameters.Add("@params", SqlDbType.NVarChar, -1).Value = declaration;
        foreach (var (name, type, value) in parameters)
            command.Parameters.Add(name, type).Value = value;
        try
        {
            return Convert.ToString(await command.ExecuteScalarAsync(TestContext.CancellationToken), CultureInfo.InvariantCulture)!;
        }
        catch (SqlException error)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Msg {error.Number}");
        }
    }

    [TestMethod]
    [DataRow("@p decimal(9,4)", SqlDbType.Int, 7, "7.0000 decimal 5")]
    [DataRow("@p nvarchar(3)", SqlDbType.NVarChar, "abcdef", "abc nvarchar 6")]
    [DataRow("@p al", SqlDbType.NVarChar, "abcdef", "abc nvarchar 6")]
    [DataRow("@p char(6)", SqlDbType.VarChar, "abc", "abc    char 6")]
    [DataRow("@P INT", SqlDbType.NVarChar, "12", "12 int 4")]
    [DataRow("@p AS int NULL", SqlDbType.Int, 1, "1 int 4")]
    [DataRow("@p int = 5", SqlDbType.Int, null, "5 int 4")]
    [DataRow("@p int", SqlDbType.NVarChar, "xx", "Msg 8114")]
    [DataRow("@p tinyint", SqlDbType.Int, 300, "Msg 8114")]
    [DataRow("@p date", SqlDbType.Int, 5, "Msg 206")]
    [DataRow("@p int", SqlDbType.Variant, 3, "Msg 257")]
    [DataRow("@p nosuch", SqlDbType.Int, 2, "Msg 2715")]
    [DataRow("@p int not null", SqlDbType.Int, 2, "Msg 11555")]
    [DataRow("@p int,", SqlDbType.Int, 2, "Msg 102")]
    public async Task Parameter_TakesItsDeclaredType(string declaration, SqlDbType type, object? value, string expected) =>
        AreEqual(expected, await this.RunAsync(declaration, Described, [("@p", type, value)]));

    /// <summary>A deprecated large object is refused as an output parameter, and one a declaration names goes back as its successor.</summary>
    [TestMethod]
    [DataRow(SqlDbType.Text)]
    [DataRow(SqlDbType.NText)]
    [DataRow(SqlDbType.Image)]
    public async Task DeprecatedOutputParameter_IsMsg8018(SqlDbType type)
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = new SqlCommand("select 1", connection);
        command.Parameters.Add("@o", type, -1).Direction = ParameterDirection.Output;
        AreEqual(8018, (await ThrowsExactlyAsync<SqlException>(() => command.ExecuteNonQueryAsync(TestContext.CancellationToken))).Number);

        command.CommandText = "sp_executesql";
        command.CommandType = CommandType.StoredProcedure;
        command.Parameters.Clear();
        command.Parameters.Add("@stmt", SqlDbType.NVarChar, -1).Value = "select 1";
        command.Parameters.Add("@params", SqlDbType.NVarChar, -1).Value = $"@o {type} output";
        var output = command.Parameters.Add("@o", type == SqlDbType.Image ? SqlDbType.VarBinary : SqlDbType.NVarChar, -1);
        output.Direction = ParameterDirection.InputOutput;
        output.Value = type == SqlDbType.Image ? new byte[] { 1, 255 } : "abc";
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);
        AreEqual(type == SqlDbType.Image ? "01FF" : "abc", output.Value is byte[] bytes ? Convert.ToHexString(bytes) : output.Value);
    }

    [TestMethod]
    public async Task WideDecimalOutput_ReachesTheClient()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, TestContext.CancellationToken);
        await using var connection = await Wire.OpenAsync(listener, TestContext.CancellationToken);
        await using var command = new SqlCommand("set @o = 12345678901234567890123456789012345678", connection);
        var output = command.Parameters.Add("@o", SqlDbType.Decimal);
        output.Precision = 38;
        output.Direction = ParameterDirection.Output;
        _ = await command.ExecuteNonQueryAsync(TestContext.CancellationToken);
        AreEqual("12345678901234567890123456789012345678", output.SqlValue.ToString());
    }

    /// <summary>
    /// An output is converted to the type the request asks for, which the
    /// declared one has to be assignable to, a NULL's too; one that doesn't
    /// convert once the text has run is Msg 8114 and no output comes back
    /// (probed 2026-12-30 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("varchar(20)", "'12'", SqlDbType.Int, 0, "12 7")]
    [DataRow("int", "300", SqlDbType.VarChar, 5, "300 7")]
    [DataRow("varchar(20)", "'abc'", SqlDbType.Int, 0, "8114/2 L0")]
    [DataRow("int", "300", SqlDbType.TinyInt, 0, "8114/2 L0")]
    [DataRow("uniqueidentifier", "'11112222-3333-4444-5555-666677778888'", SqlDbType.Char, 3, "8114/2 L0")]
    [DataRow("uniqueidentifier", "'11112222-3333-4444-5555-666677778888'", SqlDbType.Decimal, 0, "206/2 L0")]
    [DataRow("sql_variant", "1", SqlDbType.NVarChar, 40, "257/3 L0")]
    [DataRow("datetime2(3)", "null", SqlDbType.Money, 0, "206/2 L0")]
    public async Task Output_ConvertsToWhatIsAskedFor(string declared, string value, SqlDbType asked, int size, string expected)
    {
        var token = TestContext.CancellationToken;
        await using var listener = await new Simulation().ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        await using var command = new SqlCommand("sp_executesql", connection) { CommandType = CommandType.StoredProcedure };
        command.Parameters.Add("@stmt", SqlDbType.NVarChar, -1).Value = $"set @p = {value}; set @q = 7";
        command.Parameters.Add("@params", SqlDbType.NVarChar, -1).Value = $"@p {declared} output, @q int output";
        var output = command.Parameters.Add("@p", asked, size);
        var other = command.Parameters.Add("@q", SqlDbType.Int);
        output.Direction = ParameterDirection.Output;
        (other.Direction, other.Value) = (ParameterDirection.InputOutput, 1);
        string read;
        try
        {
            _ = await command.ExecuteNonQueryAsync(token);
            read = string.Create(CultureInfo.InvariantCulture, $"{output.Value} {other.Value}");
        }
        catch (SqlException error)
        {
            read = string.Create(CultureInfo.InvariantCulture, $"{error.Number}/{error.State} L{error.LineNumber}");
            AreEqual(1, other.Value);
        }
        AreEqual(expected, read);
    }

    /// <summary>
    /// ODBC prepares a statement with its columns described, declaring a long
    /// binary <c>image</c>: the NULLs described with are of no type of the
    /// client's to refuse.
    /// </summary>
    [TestMethod]
    [DataRow("@p int, @b image, @m money, @g uniqueidentifier, @x xml", "select @p p, datalength(@b) b, @m m, @g g, @x x")]
    [DataRow("@p int, @b varbinary(9)", "insert t (a) values (@p)")]
    public async Task PreparedWithItsColumnsDescribed(string declaration, string statement)
    {
        var token = TestContext.CancellationToken;
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create table t (a int)");
        await using var listener = await simulation.ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        await using var command = new SqlCommand("sp_prepare", connection) { CommandType = CommandType.StoredProcedure };
        var handle = command.Parameters.Add("@handle", SqlDbType.Int);
        handle.Direction = ParameterDirection.Output;
        command.Parameters.Add("@params", SqlDbType.NVarChar, -1).Value = declaration;
        command.Parameters.Add("@stmt", SqlDbType.NVarChar, -1).Value = statement;
        command.Parameters.Add("@options", SqlDbType.Int).Value = 1;
        _ = await command.ExecuteNonQueryAsync(token);
        IsGreaterThan(0, (int)handle.Value);
    }

    /// <summary>A prepared command whose text doesn't compile says so after what kept it from it, but not where a statement ran first (probed 2026-12-30 against SQL Server 2025).</summary>
    [TestMethod]
    [DataRow("select nope from t where a = @p", 1, "207 8180")]
    [DataRow("select a from nosuch where a = @p", 1, "208 8180")]
    [DataRow("select a from t where a = @p", null, "8178 8180")]
    [DataRow("select 1; select a from nosuch where a = @p", 1, "208")]
    [DataRow("select cast('x' as int) + @p", 1, "245")]
    public async Task PreparedCommand_ThatDoesntCompile(string text, object? value, string expected)
    {
        var token = TestContext.CancellationToken;
        var simulation = new Simulation();
        Wire.ExecInProc(simulation, "create table t (a int)");
        await using var listener = await simulation.ListenLocalAsync(0, token);
        await using var connection = await Wire.OpenAsync(listener, token);
        await using var command = new SqlCommand(text, connection);
        var parameter = command.Parameters.Add("@p", SqlDbType.Int);
        await command.PrepareAsync(token);
        parameter.Value = value;
        var refused = await ThrowsAsync<SqlException>(async () =>
        {
            await using var reader = await command.ExecuteReaderAsync(token);
            while (await reader.NextResultAsync(token))
            {
            }
        });
        AreEqual(expected, string.Join(' ', refused.Errors.Cast<SqlError>().Select(static error => error.Number)));
        AreEqual(8179, (await ThrowsAsync<SqlException>(() => command.ExecuteScalarAsync(token))).Number);
    }

    [TestMethod]
    public async Task Parameters_AreFoundByName()
    {
        const string Both = "select @p * 10 + @q";
        AreEqual("12", await this.RunAsync("@p int, @q int", Both, [("@q", SqlDbType.Int, 2), ("@p", SqlDbType.Int, 1)]));
        AreEqual("52", await this.RunAsync("@p int = 5, @q int", Both, [("@q", SqlDbType.Int, 2)]));
        AreEqual("Msg 8178", await this.RunAsync("@p int, @q int", Both, [("@q", SqlDbType.Int, 2)]));
        AreEqual("Msg 8144", await this.RunAsync("@p int", "select @p", [("@p", SqlDbType.Int, 1), ("@q", SqlDbType.Int, 2)]));
    }

    [TestMethod]
    public async Task XmlParameter_IsTypedByItsCollection()
    {
        const string Read = "select @p.value('(/a)[1]', 'int') + 1";
        AreEqual("6", await this.RunAsync("@p xml(x)", Read, [("@p", SqlDbType.NVarChar, "<a>5</a>")]));
        AreEqual("Msg 6926", await this.RunAsync("@p xml(x)", Read, [("@p", SqlDbType.NVarChar, "<a>x</a>")]));
    }
}
