using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// The run-time errors that end the batch and roll its transaction back whatever
/// XACT_ABORT says, and which a TRY catches with the transaction doomed. Every
/// expectation was read off SQL Server 2025 on 2026-12-30.
/// </summary>
[TestClass]
public sealed class TransactionEndingErrorTests
{
    private const string Setup = """
        create table t (m money, sm smallmoney, l varchar(20), two varchar(20), bad varchar(20), name varchar(20), zero int);
        insert t values (1234.5, 1234.5, '9999999999', '[1,2]', '[1,"a"]', 'nope', 0)
        """;

    [TestMethod]
    [DataRow("cast(m as varchar(2))", 234)]
    [DataRow("cast(sm as varchar(2))", 292)]
    [DataRow("cast(l as smallmoney)", 294)]
    [DataRow("cast(two as vector(3))", 42204)]
    [DataRow("cast(bad as vector(2))", 13670)]
    [DataRow("vector_distance('cosine', cast(two as vector(2)), cast('[1,2,3]' as vector(3)))", 42204)]
    [DataRow("vector_distance(name, cast(two as vector(2)), cast(two as vector(2)))", 42201)]
    [DataRow("vector_norm(cast(two as vector(2)), name)", 42210)]
    [DataRow("string_escape(name, name)", 13622)]
    [DataRow("(select count(*) from generate_series(1, 5, zero))", 4199)]
    public void EndsTheBatchAndTheTransaction(string expression, int number)
    {
        var sim = new Simulation();
        using var connection = sim.CreateDbConnection();
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = Setup;
        _ = command.ExecuteNonQuery();
        command.CommandText = $"begin tran; insert t (zero) values (1); select {expression} from t where name is not null; insert t (zero) values (2); commit";
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = "select concat(@@trancount, ' ', count(*)) from t";
        AreEqual("0 1", command.ExecuteScalar());
        command.CommandText = $"begin tran; begin try select {expression} from t end try begin catch rollback; throw end catch";
        AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => command.ExecuteNonQuery()).Number);
        command.CommandText = $"begin tran; begin try select {expression} from t end try begin catch select xact_state() end catch; rollback";
        using var reader = command.ExecuteReader();
        do
        {
            if (reader.Read())
                AreEqual((short)-1, reader.GetValue(0));
        }
        while (reader.NextResult());
    }

    /// <summary>Vectors of two sizes are refused only where there are two, and a wrong norm not while a module is created.</summary>
    [TestMethod]
    [DataRow("exec ('create procedure p as select vector_norm(cast(two as vector(2)), ''nope'') from t')", 0)]
    [DataRow("exec ('create view v as select vector_norm(cast(two as vector(2)), ''nope'') n from t')", 0)]
    [DataRow("if 1 = 0 select vector_norm(cast('[1,2]' as vector(2)), 'nope')", 0)]
    [DataRow("select vector_norm(cast('[1,2]' as vector(2)), 'nope')", 42210)]
    [DataRow("if 1 = 0 select vector_distance('cosine', cast(two as vector(2)), cast(two as vector(3))) from t", 0)]
    [DataRow("select vector_distance('cosine', cast(two as vector(2)), cast(two as vector(3))) from t where 1 = 0", 0)]
    public void AVectorFunctionsArguments(string batch, int number)
    {
        var sim = new Simulation();
        _ = sim.ExecuteNonQuery(Setup);
        if (number == 0)
            _ = sim.ExecuteNonQuery(batch);
        else
            AreEqual(number, ThrowsExactly<SimulatedSqlException>(() => sim.ExecuteNonQuery(batch)).Number);
    }
}
