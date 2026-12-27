using System.Data;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// An infinity or a NaN, which no <c>float</c> or <c>real</c> holds: real
/// refuses the request that brings one, whatever its text, numbering the
/// parameter by its place in it (probed 2026-12-27 against SQL Server 2025
/// through SqlClient).
/// </summary>
[TestClass]
public sealed class NonFiniteParameterTests
{
    private static SimulatedSqlException Refused(string text, CommandType type, params (string Name, object Value)[] parameters)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create type rows as table (i int, f float, r real)", "create procedure p @a int, @f float as select @f", "create procedure q @t rows readonly as select count(*) from @t");
        using var connection = simulation.CreateOpenConnection();
        using var command = connection.CreateCommand(text);
        command.CommandType = type;
        foreach (var (name, value) in parameters)
        {
            var parameter = (SimulatedDbParameter)command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            if (value is DataTable)
                parameter.TypeName = "rows";
            _ = command.Parameters.Add(parameter);
        }
        return Throws<SimulatedSqlException>(command.ExecuteScalar);
    }

    [TestMethod]
    [DataRow(double.PositiveInfinity)]
    [DataRow(double.NegativeInfinity)]
    [DataRow(double.NaN)]
    public void ParameterOfAText(double value)
    {
        var refused = Refused("selec nothing", CommandType.Text, ("@a", 1), ("f", value));
        AreEqual(8023, refused.Number);
        AreEqual("The incoming tabular data stream (TDS) remote procedure call (RPC) protocol stream is incorrect. Parameter 4 (\"@f\"): The supplied value is not a valid instance of data type float. Check the source data for invalid values. An example of an invalid value is data of numeric type with scale greater than precision.", refused.Message);
    }

    [TestMethod]
    public void ParameterOfAProcedure()
        => Contains("Parameter 2 (\"@f\"): The supplied value is not a valid instance of data type float.", Refused("p", CommandType.StoredProcedure, ("@a", 1), ("@f", double.NaN)).Message);

    [TestMethod]
    public void RealParameter()
        => Contains("Parameter 3 (\"@f\"): The supplied value is not a valid instance of data type real.", Refused("select @f", CommandType.Text, ("@f", float.NaN)).Message);

    [TestMethod]
    [DataRow("select count(*) from @t", CommandType.Text, 2)]
    [DataRow("q", CommandType.StoredProcedure, 3)]
    public void RowOfATable(string text, CommandType type, int errors)
    {
        using var rows = new DataTable();
        _ = rows.Columns.Add("i", typeof(int));
        _ = rows.Columns.Add("f", typeof(double));
        _ = rows.Columns.Add("r", typeof(float));
        _ = rows.Rows.Add(1, 1.0, 1f);
        _ = rows.Rows.Add(2, 1.0, float.PositiveInfinity);
        var refused = Refused(text, type, ("@t", rows));
        AreEqual(8043, refused.Number);
        Contains("Table-valued parameter 1 (\"\"), row 2, column 3: The supplied value is not a valid instance of data type real.", refused.Errors[0].Message);
        HasCount(errors, refused.Errors);
    }

    [TestMethod]
    [DataRow("on")]
    [DataRow("off")]
    public void EndsTheTransaction_WhateverXactAbortSays(string option)
    {
        using var connection = new Simulation().CreateOpenConnection();
        _ = connection.CreateCommand($"set xact_abort {option}; begin tran").ExecuteNonQuery();
        _ = Throws<SimulatedSqlException>(() => connection.CreateCommand("select @f", ("@f", double.NaN)).ExecuteScalar());
        AreEqual("0 8023", connection.CreateCommand("select concat(@@trancount, ' ', @@error)").ExecuteScalar());
    }

    [TestMethod]
    [DataRow(double.MaxValue)]
    [DataRow(double.Epsilon)]
    public void FiniteExtremes_Pass(double value)
    {
        using var connection = new Simulation().CreateOpenConnection();
        AreEqual(value, connection.CreateCommand("select @f", ("@f", value)).ExecuteScalar());
    }
}
