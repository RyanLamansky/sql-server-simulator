using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Assemblies that reference others the database holds (probed 2026-12-28
/// against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class ClrAssemblyReferenceTests
{
    private const string Version = "[assembly: System.Reflection.AssemblyVersion(\"1.0.0.0\")] ";

    private static readonly byte[] Lowest = ClrFrameworkFixture.Compile("lowest", Version + "public class Lowest { public static int Twice(int x) { return x * 2; } }");

    private static readonly byte[] LowestAgain = ClrFrameworkFixture.Compile("lowest", "[assembly: System.Reflection.AssemblyVersion(\"2.0.0.0\")] public class Lowest { public static int Twice(int x) { return x * 20; } }");

    private static readonly byte[] Middle = ClrFrameworkFixture.Compile("middle", Version + "public class Middle { public static int Four(int x) { return Lowest.Twice(Lowest.Twice(x)); } }", Lowest);

    private static readonly byte[] Top = ClrFrameworkFixture.Compile("top", Version + "public class Top { public static int Five(int x) { return Middle.Four(x) + Lowest.Twice(1); } }", Lowest, Middle);

    private const string References = """
        select string_agg(concat(a.name, '>', b.name), ' ') within group (order by a.name, b.name)
        from sys.assembly_references r join sys.assemblies a on a.assembly_id = r.assembly_id join sys.assemblies b on b.assembly_id = r.referenced_assembly_id
        """;

    private static string Create(string name, byte[] image) => $"create assembly {name} from {ClrAssemblyFixture.HexLiteral(image)}";

    /// <summary>All three, the lowest under a name of its own, with functions of the other two.</summary>
    private static Simulation Seeded()
    {
        var simulation = ClrAssemblyFixture.TrustingSimulation();
        simulation.ExecuteBatches(
            Create("alias", Lowest), Create("middle", Middle), Create("top_one", Top),
            "create function four(@x int) returns int as external name middle.Middle.Four",
            "create function five(@x int) returns int as external name top_one.[Top].Five");
        return simulation;
    }

    [TestMethod]
    public void Reference_IsFoundByIdentity_UnderAnyName()
    {
        var simulation = ClrAssemblyFixture.TrustingSimulation();
        AreEqual("Assembly 'lowest, version=0.0.0.0, culture=neutral, publickeytoken=null.' was not found in the SQL catalog.", simulation.AssertSqlError(Create("middle", Middle), 6503).Message);

        simulation = Seeded();
        AreEqual("12 14", simulation.ExecuteScalar("select concat(dbo.four(3), ' ', dbo.five(3))"));
        AreEqual("middle>alias top_one>alias top_one>middle", simulation.ExecuteScalar(References));
    }

    /// <summary>An unsigned assembly's version is no part of its identity, so another one is the same assembly again, and serves its references.</summary>
    [TestMethod]
    public void AnotherVersion_IsTheSameAssembly()
    {
        var simulation = Seeded();
        AreEqual(
            "Two versions of assembly 'lowest, version=0.0.0.0, culture=neutral, publickeytoken=null, processorarchitecture=msil' cannot coexist in database 'simulated'. Keep one version and drop the other.",
            simulation.AssertSqlError(Create("again", LowestAgain), 10326).Message);

        simulation = ClrAssemblyFixture.TrustingSimulation();
        simulation.ExecuteBatches(Create("again", LowestAgain), Create("middle", Middle), "create function four(@x int) returns int as external name middle.Middle.Four");
        AreEqual(1200, simulation.ExecuteScalar("select dbo.four(3)"));
    }

    /// <summary>A statement drops an assembly only along with every one that references it, in whatever order it names them; a routine's binding is reported first, and <c>WITH NO DEPENDENTS</c> waives neither.</summary>
    [TestMethod]
    public void Drop_IsRefusedWhileReferenced()
    {
        var simulation = Seeded();
        AreEqual("DROP ASSEMBLY failed because the specified assemblies are referenced by assembly 'middle'.", simulation.AssertSqlError("drop assembly alias", 6589).Message);
        _ = simulation.AssertSqlError("drop assembly alias with no dependents", 6589);
        AreEqual("DROP ASSEMBLY failed because 'middle' is referenced by object 'four'.", simulation.AssertSqlError("drop assembly middle with no dependents", 6590).Message);
        _ = simulation.ExecuteNonQuery("drop function four; drop function five");
        AreEqual("DROP ASSEMBLY failed because the specified assemblies are referenced by assembly 'top_one'.", simulation.AssertSqlError("drop assembly middle, alias", 6589).Message);
        AreEqual("middle>alias top_one>alias top_one>middle", simulation.ExecuteScalar("begin tran; drop assembly top_one, middle; rollback; " + References));
        AreEqual(0, simulation.ExecuteScalar("drop assembly alias, middle, top_one; select count(*) from sys.assembly_references"));
    }
}
