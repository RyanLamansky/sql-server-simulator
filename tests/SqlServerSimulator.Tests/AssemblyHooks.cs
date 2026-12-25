namespace SqlServerSimulator;

[TestClass]
public static class AssemblyHooks
{
    /// <summary>
    /// Triggers JIT compilation of the most common path among all tests, improving
    /// the accuracy of their timings. Also functions as a sanity check against the
    /// simulator being completely broken.
    /// Pins <see cref="HostileCulture"/> first.
    /// </summary>
    /// <remarks>
    /// Many tests block a pool thread for as long as a lock, a <c>WAITFOR</c> or
    /// a <c>CommandTimeout</c> lasts. The pool starts one thread per core and
    /// adds others a few a second, so a dozen of them at once left every test
    /// needing a thread waiting seconds for it, on a deadline it then missed;
    /// from this floor on a thread is there when asked for.
    /// </remarks>
    [AssemblyInitialize]
    public static void HotPath(TestContext _)
    {
        HostileCulture.Pin();
        ThreadPool.GetMinThreads(out var workers, out var completionPorts);
        Assert.IsTrue(ThreadPool.SetMinThreads(Math.Max(workers, 256), completionPorts));
        if (System.Diagnostics.Debugger.IsAttached)
            return;

        Assert.AreEqual(1, new Simulation().ExecuteScalar<int>("select 1"));

        // The SQLCLR fixture compiles once through Roslyn, which every CLR
        // routine test would otherwise queue behind.
        GC.KeepAlive(ClrFrameworkFixture.CreateAssembly);
    }
}
