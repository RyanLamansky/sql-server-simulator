using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The grammar every parameter list shares, a procedure's, each kind of
/// function's and <c>sp_executesql</c>'s: <c>@name [AS] type [NULL | NOT NULL]
/// [= default]</c> (probed 2026-12-27 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class ParameterGrammarTests
{
    private const string Procedure = "create procedure p {0} as select 1 a";
    private const string Scalar = "create function f({0}) returns int as begin return 1 end";
    private const string Inline = "create function f({0}) returns table as return select 1 a";
    private const string MultiStatement = "create function f({0}) returns @t table (a int) as begin return end";
    private const string Dynamic = "exec sp_executesql N'select 1', N'{0}', 1";

    private static int Run(string statement, string parameters)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create type tt as table (a int)");
        try
        {
            _ = simulation.ExecuteScalar(string.Format(System.Globalization.CultureInfo.InvariantCulture, statement, parameters));
            return 0;
        }
        catch (SimulatedSqlException error)
        {
            return error.Number;
        }
    }

    [TestMethod]
    [DataRow("@p as int", 0)]
    [DataRow("@p as sys.int", 0)]
    [DataRow("@p int null", 0)]
    [DataRow("@p as nvarchar(5) null", 0)]
    [DataRow("@p as numeric(5,2) null = 1.5", 0)]
    [DataRow("@p int not null", 11555)]
    [DataRow("@p int not null = 5", 11555)]
    [DataRow("@p nosuch not null", 2715)]
    [DataRow("@p int = 5 null", 156)]
    [DataRow("@p int null null", 156)]
    [DataRow("@p as as int", 156)]
    public void ScalarParameter(string parameters, int number)
    {
        foreach (var statement in new[] { Procedure, Scalar, Inline, MultiStatement, Dynamic })
            AreEqual(number, Run(statement, parameters), statement);
    }

    [TestMethod]
    [DataRow("@p as tt readonly", 0)]
    [DataRow("@p as dbo.tt readonly", 0)]
    [DataRow("@p tt null readonly", 0)]
    [DataRow("@p tt null", 352)]
    public void TableParameter(string parameters, int number)
    {
        foreach (var statement in new[] { Procedure, Scalar, Inline, MultiStatement })
            AreEqual(number, Run(statement, parameters), statement);
    }

    [TestMethod]
    public void AcceptedParameters_BindAsWritten()
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches("create procedure p @a as int null = 5, @b as nvarchar(3) = 'abc', @c numeric(5,2) null = 1.5 output, @d as cursor varying output as select concat(@a, ' ', @b, ' ', @c)");
        using var connection = simulation.CreateOpenConnection();
        AreEqual("1 xyz 1.50", connection.CreateCommand("declare @c cursor; exec p 1, 'xyzw', @d = @c output").ExecuteScalar());
        AreEqual("5 abc 1.50", connection.CreateCommand("declare @c cursor; exec p @d = @c output").ExecuteScalar());
        AreEqual(6, connection.CreateCommand("exec sp_executesql N'select @p + @q', N'@p as int null, @q AS int = 5', 1").ExecuteScalar());
    }

    /// <summary>Not null is for a natively compiled module's parameters.</summary>
    [TestMethod]
    public void NativelyCompiledProcedure_TakesNotNull() =>
        AreEqual(0, Run("create procedure p {0} with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') select 1 a end", "@p int not null"));
}
