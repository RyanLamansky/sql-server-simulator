using System.Data;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The table a command's parameter carries, whatever its .NET shape, as a text
/// command and a procedure take it. Answers probed 2026-12-27 against SQL
/// Server 2025 through SqlClient.
/// </summary>
[TestClass]
public sealed class TableParameterBindingTests
{
    private const string Setup = """
        exec ('create schema other');
        create type ints as table (n int not null primary key);
        create type other.ints as table (n int not null primary key);
        create type pairs as table (n int, s varchar(5));
        create type numbered as table (id int identity(5, 5), v int);
        create type derived as table (a int not null, b as a * 2)
        """;

    private static Simulation Seeded()
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        _ = simulation.ExecuteNonQuery("create proc total @x int = 3, @t ints readonly, @y varchar(9) = 'y' as select concat(@x, @y, (select sum(n) from @t))");
        _ = simulation.ExecuteNonQuery("create proc paired @t pairs readonly as select string_agg(concat(n, s), ' ') from @t");
        _ = simulation.ExecuteNonQuery("create proc number @t numbered readonly as select string_agg(concat(id, ':', v), ' ') from @t");
        _ = simulation.ExecuteNonQuery("create proc derive @t derived readonly as select sum(b) from @t");
        return simulation;
    }

    private static DataTable Rows(params object?[][] rows)
    {
        var table = new DataTable();
        foreach (var value in rows[0])
            _ = table.Columns.Add(null, value?.GetType() ?? typeof(int));
        foreach (var row in rows)
            _ = table.Rows.Add(row);
        return table;
    }

    private static IEnumerable<IDataRecord> Records(params object?[][] rows) => Rows(rows).CreateDataReader().Cast<IDataRecord>();

    private static object? Call(Simulation simulation, string text, params (string Name, object? Value, string? TypeName)[] parameters)
    {
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = text;
        command.CommandType = text.Contains(' ') ? CommandType.Text : CommandType.StoredProcedure;
        foreach (var (name, value, typeName) in parameters)
        {
            var parameter = (SimulatedDbParameter)command.CreateParameter();
            (parameter.ParameterName, parameter.Value) = (name, value);
            if (typeName is not null)
                parameter.TypeName = typeName;
            _ = command.Parameters.Add(parameter);
        }
        return command.ExecuteScalar();
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("ints")]
    [DataRow("dbo.ints")]
    [DataRow("[dbo].[ints]")]
    [DataRow("\"dbo\".\"INTS\"")]
    public void Procedure_KnowsTheTypeOfItsOwnParameter(string? typeName)
    {
        AreEqual("3y6", Call(Seeded(), "total", ("@t", Rows([1], [2], [3]), typeName)));
        AreEqual("9why6", Call(Seeded(), "total", ("@y", "why", null), ("@T", Records([1], [5]), typeName), ("@x", 9, null)));
    }

    [TestMethod]
    public void NoValueButATypeName_IsATableOfNoRows()
    {
        AreEqual("3y", Call(Seeded(), "total", ("@t", null, "ints")));
        AreEqual(0, Call(Seeded(), "select count(*) from @t", ("@t", null, "ints")));
    }

    [TestMethod]
    public void Records_BindByPosition()
    {
        AreEqual("1a 2b", Call(Seeded(), "paired", ("@t", Records([1, "a"], [2, "b"]), null)));
        AreEqual("1a 2b", Call(Seeded(), "select string_agg(concat(n, s), ' ') from @t", ("@t", Records([1, "a"], [2, "b"]), "pairs")));
    }

    /// <summary>What a <c>SqlDataRecord</c> marks as the server's to supply doesn't show through <see cref="IDataRecord"/>, so a column that takes no value is taken for one.</summary>
    [TestMethod]
    public void Records_LeaveWhatTheServerSupplies()
    {
        AreEqual("5:10 10:20", Call(Seeded(), "number", ("@t", Records([null, 10], [null, 20]), null)));
        AreEqual(6, Call(Seeded(), "derive", ("@t", Records([1, null], [2, null]), null)));
    }

    [TestMethod]
    public void WhatSqlClientRefuses_IsRefusedAlike()
    {
        Contains("Table-valued parameters cannot be DBNull", Throws<NotSupportedException>(() => Call(Seeded(), "total", ("@t", DBNull.Value, "ints"))).Message);
        AreEqual("The table type parameter '@t' must have a valid type name.", Throws<ArgumentException>(() => Call(Seeded(), "select count(*) from @t", ("@t", Rows([1]), null))).Message);
        Contains("There are no records in the SqlDataRecord enumeration", Throws<ArgumentException>(() => Call(Seeded(), "total", ("@t", Array.Empty<IDataRecord>(), null))).Message);
    }

    [TestMethod]
    [DataRow("total", "other.ints", 206, "Operand type clash: dbo.ints is incompatible with other.ints")]
    [DataRow("total", "nosuch", 2715, "Column, parameter, or variable #1: Cannot find data type nosuch.")]
    [DataRow("total", "db.dbo.ints", 8047, null)]
    [DataRow("paired", null, 500, "Trying to pass a table-valued parameter with 1 column(s) where the corresponding user-defined table type requires 2 column(s).")]
    [DataRow("select count(*) from @t", "pairs", 500, null)]
    public void WrongTypeOrColumns(string text, string? typeName, int number, string? message)
    {
        var error = Throws<SimulatedSqlException>(() => Call(Seeded(), text, ("@t", Rows([1]), typeName)));
        AreEqual(number, error.Number);
        AreEqual(1, error.LineNumber);
        if (message is not null)
            AreEqual(message, error.Message);
    }

    [TestMethod]
    public void TableForNoParameterOrAScalarOne()
    {
        AreEqual("The procedure \"total\" has no parameter named \"@z\".", Refused(349, "total", ("@z", Rows([1]), null)));
        AreEqual("Operand type clash: table type is incompatible with int", Refused(206, "total", ("@x", Rows([1]), null)));
        AreEqual("Operand type clash: int is incompatible with ints", Refused(206, "total", ("@t", 5, null)));
    }

    private static string Refused(int number, string text, params (string, object?, string?)[] parameters)
    {
        var error = Throws<SimulatedSqlException>(() => Call(Seeded(), text, parameters));
        AreEqual(number, error.Number);
        return error.Message;
    }

    /// <summary>A row or column refused is followed by the parameter's own error where a procedure was called, and by Msg 3621 for a row.</summary>
    [TestMethod]
    [DataRow("total", "ints", new[] { 2627, 8061, 3621 })]
    [DataRow("select count(*) from @t", "ints", new[] { 2627, 3621 })]
    [DataRow("number", "numbered", new[] { 1077, 8061 })]
    [DataRow("derive", "derived", new[] { 271, 8061 })]
    [DataRow("paired", "pairs", new[] { 2628, 8061, 3621 })]
    public void RowOrColumnRefused(string text, string typeName, int[] numbers)
    {
        var rows = typeName switch
        {
            "ints" => Rows([4], [4]),
            "pairs" => Rows([1, "toolong"]),
            _ => Rows([1, 1]),
        };
        var error = Throws<SimulatedSqlException>(() => Call(Seeded(), text, ("@t", rows, typeName)));
        CollectionAssert.AreEqual(numbers, error.Errors.Cast<SimulatedError>().Select(static each => each.Number).ToArray());
    }

    /// <summary>
    /// Another session can drop the type once the command is over, however it
    /// ended: the lock its name took once stayed with the session for good.
    /// </summary>
    [TestMethod]
    [DataRow("select count(*) from @t", "ints", 1)]
    [DataRow("select count(*) from @t", "ints", 2)]
    [DataRow("selec count(*) from @t", "ints", 1)]
    [DataRow("nosuch", "ints", 1)]
    [DataRow("takes", "ints", 1)]
    [DataRow("takes", "pairs", 1)]
    [DataRow("exec sp_executesql N'select count(*) from @p', N'@p ints readonly', @p = @t", "ints", 1)]
    public void NothingHoldsTheTypeAfterwards(string text, string typeName, int copies)
    {
        var simulation = new Simulation();
        _ = simulation.ExecuteNonQuery(Setup);
        _ = simulation.ExecuteNonQuery("create proc takes @x int = 1 as select @x");
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = text;
        command.CommandType = text.Contains(' ') ? CommandType.Text : CommandType.StoredProcedure;
        var parameter = (SimulatedDbParameter)command.CreateParameter();
        (parameter.ParameterName, parameter.Value, parameter.TypeName) = ("@t", Rows([.. Enumerable.Repeat<object?[]>([1], copies)]), typeName);
        _ = command.Parameters.Add(parameter);
        try
        {
            _ = command.ExecuteScalar();
        }
        catch (SimulatedSqlException)
        {
        }
        _ = simulation.ExecuteNonQuery($"set lock_timeout 0; drop type {typeName}");
    }

    [TestMethod]
    [DataRow("pairs", "[pairs]")]
    [DataRow("[dbo].pairs", "[dbo].[pairs]")]
    public void Declaration_SpellsATablesType(string typeName, string declared)
        => AreEqual($"The parameterized query '(@t {declared} READONLY,@x nvarchar(4000))select @x from @t' expects the parameter '@x', which was not supplied.",
            Refused(8178, "select @x from @t", ("@t", Rows([1, "a"]), typeName), ("@x", null, null)));

    /// <summary>Each variable and parameter of a type counts its identity from the seed.</summary>
    [TestMethod]
    public void Identity_StartsAgainForEachTable()
    {
        var simulation = Seeded();
        for (var run = 0; run < 2; run++)
        {
            AreEqual("5 10|5", simulation.ExecuteScalar("declare @t numbered, @u numbered; insert @t (v) values (1), (2); insert @u (v) values (1); select concat((select string_agg(id, ' ') from @t), '|', (select id from @u))"));
            AreEqual("5:1", Call(simulation, "number", ("@t", Records([null, 1]), null)));
        }
    }

    /// <summary>EXEC takes only a table of the parameter's own type.</summary>
    [TestMethod]
    [DataRow("declare @t other.ints", "ints is incompatible with ints")]
    [DataRow("declare @t pairs", "pairs is incompatible with ints")]
    [DataRow("declare @t table (n int not null primary key)", "table is incompatible with ints")]
    [DataRow("declare @t int = 1", "int is incompatible with ints")]
    public void Exec_RefusesATableOfAnotherType(string declaration, string clash)
        => AreEqual($"Operand type clash: {clash}", Seeded().AssertSqlError($"{declaration}; exec total @t = @t", 206).Message);

    [TestMethod]
    public void Exec_NamesAnUntypedNull()
        => Seeded().AssertSqlError("exec total @t = null", 206, "Operand type clash: NULL is incompatible with ints");

    [TestMethod]
    [DataRow("create type num from int; create type rows_ as table (n int)", "create proc #p @x num as select @x", "num")]
    [DataRow("create type num from int; create type rows_ as table (n int)", "create proc #p @x rows_ readonly as select * from @x", "rows_")]
    public void DropType_RefusedForATemporaryProcedures(string types, string procedure, string type)
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand();
        foreach (var text in new[] { types, procedure })
        {
            command.CommandText = text;
            _ = command.ExecuteNonQuery();
        }
        _ = simulation.AssertSqlError($"drop type {type}", 3732);
        command.CommandText = $"drop proc #p; drop type {type}";
        _ = command.ExecuteNonQuery();
    }

    /// <summary>
    /// What a table's refused row leaves the caller's transaction: nothing of
    /// it where a procedure was called or the value is of no <c>float</c>'s,
    /// whatever <c>XACT_ABORT</c> says, and otherwise what an error of the
    /// text's own would (probed 2026-12-27 against SQL Server 2025).
    /// </summary>
    [TestMethod]
    [DataRow("off", "text", false, "2627 3621", "1 2627")]
    [DataRow("on", "text", false, "2627", "0 2627")]
    [DataRow("off", "text", true, "8043 3621", "0 8043")]
    [DataRow("off", "proc", false, "2627 8061 3621", "0 8061")]
    [DataRow("on", "proc", false, "2627 8061", "0 8061")]
    [DataRow("off", "proc", true, "8043 8061 3621", "0 8061")]
    public void RefusedRow_AndTheTransaction(string option, string how, bool notFinite, string errors, string after)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create type measures as table (n int primary key, f float)", "create proc measure @t measures readonly as select count(*) from @t");
        using var connection = simulation.CreateOpenConnection();
        _ = connection.CreateCommand($"set xact_abort {option}; begin tran").ExecuteNonQuery();
        using var command = connection.CreateCommand(how == "proc" ? "measure" : "select count(*) from @t");
        command.CommandType = how == "proc" ? CommandType.StoredProcedure : CommandType.Text;
        var parameter = (SimulatedDbParameter)command.CreateParameter();
        parameter.ParameterName = "@t";
        parameter.TypeName = "measures";
        parameter.Value = Rows([1, 1.0], [notFinite ? 2 : 1, notFinite ? double.NaN : 1.0]);
        _ = command.Parameters.Add(parameter);
        var refused = Throws<SimulatedSqlException>(command.ExecuteScalar);
        AreEqual(errors, string.Join(' ', refused.Errors.Select(static error => error.Number.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        AreEqual(after, connection.CreateCommand("select concat(@@trancount, ' ', @@error)").ExecuteScalar());
    }
}
