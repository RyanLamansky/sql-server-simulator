using System.Transactions;
using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// A second connection in one <see cref="TransactionScope"/>, for which
/// SqlClient asks the server where its transaction coordinator is.
/// </summary>
[TestClass]
public sealed class DistributedTransactionTests
{
    public TestContext TestContext { get; set; } = null!;

    /// <summary>What .NET says of the platform reaches the application, as it does against real.</summary>
    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task SecondConnection_FindsNoCoordinatorOnThisPlatform()
    {
        await using var listener = await new Simulation().ListenLocalAsync(0, this.TestContext.CancellationToken);
        using var scope = new TransactionScope(TransactionScopeAsyncFlowOption.Enabled);
        await using var first = await Wire.OpenAsync(listener, this.TestContext.CancellationToken);
        _ = await ThrowsAsync<PlatformNotSupportedException>(() => Wire.OpenAsync(listener, this.TestContext.CancellationToken));
    }
}
