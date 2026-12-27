using System.Data;
using System.Data.Common;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

[TestClass]
public class CommandTests
{
    private static DbCommand CreateCommand() => new Simulation().CreateDbConnection().CreateCommand();

    private static DbCommand CreateCommand(string? commandText) => new Simulation().CreateCommand(commandText);

    private static DbConnection CreateOpenConnection() => new Simulation().CreateOpenConnection();

    [TestMethod]
    public void DbConnectionPassThrough()
    {
        using var connection = new Simulation().CreateDbConnection();
        using var command = connection.CreateCommand();
        AreSame(connection, command.Connection);
    }

    [TestMethod]
    public void CreateCommandIsNotNull() => IsNotNull(CreateCommand());

    [TestMethod]
    public void CommandTypeDefaultsText() => AreEqual(System.Data.CommandType.Text, CreateCommand().CommandType);

    [TestMethod]
    public void CreateCommandWithCommandText()
    {
        const string commandText = "select 1";
        using var command = CreateCommand(commandText);
        AreEqual(commandText, command.CommandText);
    }

    [TestMethod]
    public void NullCommandTextConvertedToEmptyString() => AreSame(string.Empty, CreateCommand("").CommandText);

    [TestMethod]
    public void CommandTimeoutRangeCheck()
    {
        using var command = CreateCommand();
        AreEqual(30, command.CommandTimeout);
        var exception = ThrowsExactly<ArgumentException>(() => command.CommandTimeout = -1);
        AreEqual(nameof(command.CommandTimeout), exception.ParamName);

        command.CommandTimeout = 5;
        AreEqual(5, command.CommandTimeout);
    }

    [TestMethod]
    public void DesignTimeVisibleBehavior()
    {
        using var command = CreateCommand();
        IsTrue(command.DesignTimeVisible);
        command.DesignTimeVisible = false;
        IsFalse(command.DesignTimeVisible);
        command.DesignTimeVisible = true;
        IsTrue(command.DesignTimeVisible);
    }

    [TestMethod]
    public void CancelAndPrepareAreNoOps()
    {
        using var connection = CreateOpenConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "select 1";
        command.Cancel();
        command.Prepare();
        AreEqual(1, command.ExecuteScalar());
    }

    [TestMethod]
    public void TransactionPassThrough()
    {
        using var connection = CreateOpenConnection();
        using var transaction = connection.BeginTransaction();
        AreSame(transaction.Connection, connection);
        using var command = connection.CreateCommand();
        IsNull(command.Transaction);

        command.Transaction = transaction;
        AreSame(transaction, command.Transaction);
        command.Transaction = null;
        IsNull(command.Transaction);
    }

    sealed class TestTransaction : DbTransaction
    {
        public override IsolationLevel IsolationLevel => throw new NotImplementedException();
        protected override DbConnection? DbConnection => throw new NotImplementedException();
        public override void Commit() => throw new NotImplementedException();
        public override void Rollback() => throw new NotImplementedException();
    }

    [TestMethod]
    public void TransactionRestrictions()
    {
        var simulation = new Simulation();
        using var connection = simulation.CreateOpenConnection();
        using (var sim1con2 = simulation.CreateOpenConnection())
        {
            using var otherConnectionTransaction = sim1con2.BeginTransaction();

            // Judged as the command runs, as SqlClient does.
            using var doomedCommand = connection.CreateCommand();
            doomedCommand.CommandText = "select 1";
            doomedCommand.Transaction = otherConnectionTransaction;
            AreEqual("The transaction is either not associated with the current connection or has been completed.", Throws<InvalidOperationException>(doomedCommand.ExecuteScalar).Message);
        }

        using var command = connection.CreateCommand();
        _ = Throws<InvalidCastException>(() => command.Transaction = new TestTransaction());
    }

    // SqlClient refuses to run a command on a connection that isn't open,
    // naming the method it was asked through.
    [TestMethod]
    public void Execute_OnAConnectionThatIsNotOpen_IsInvalidOperation()
    {
        using var connection = new Simulation().CreateDbConnection();
        using var command = connection.CreateCommand();
        command.CommandText = "select 1";
        AreEqual("ExecuteReader requires an open and available Connection. The connection's current state is closed.", Throws<InvalidOperationException>(command.ExecuteReader).Message);
        AreEqual("ExecuteNonQuery requires an open and available Connection. The connection's current state is closed.", Throws<InvalidOperationException>(() => command.ExecuteNonQuery()).Message);
        connection.Open();
        AreEqual(1, command.ExecuteScalar());
        connection.Close();
        AreEqual("ExecuteScalar requires an open and available Connection. The connection's current state is closed.", Throws<InvalidOperationException>(command.ExecuteScalar).Message);
    }
}
