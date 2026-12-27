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
