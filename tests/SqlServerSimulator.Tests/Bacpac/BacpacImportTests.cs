using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator.Bacpac;

/// <summary>
/// Covers <c>Simulation.ImportBacpac</c>: multiple bacpacs into a single
/// <see cref="Simulation"/>, the <see cref="BacpacImportOptions.DatabaseName"/>
/// override, the <see cref="BacpacImportOptions.MaxDegreeOfParallelism"/>
/// override, and the create-only collision rule.
/// </summary>
[TestClass]
public class BacpacImportTests
{
    [TestMethod]
    public void ImportBacpac_NamedDatabase_LandsInThatName()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1).Row(2))
            .Build();

        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out _, new BacpacImportOptions { DatabaseName = "audit" });

        // No lazy "simulated" seed sneaks in alongside — Simulation's ctor
        // starts Databases empty; the connection only materializes the
        // default seed when there's nothing else to point at.
        IsTrue(SimulationHasDatabase(sim, "audit"));
        IsFalse(SimulationHasDatabase(sim, "simulated"));
        AreEqual(2, sim.ExecuteScalar("SELECT COUNT(*) FROM T"));
    }

    // A bacpac-imported computed column surfaces its ExpressionScript through
    // sys.computed_columns.definition — the loader replays it as ALTER TABLE
    // ADD col AS <script>, and the parser captures the definition text. DacFx's
    // already-parenthesized script is stored without a redundant second pair.
    [TestMethod]
    public void ImportBacpac_ComputedColumn_SurfacesDefinition()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "People", t => t
                .Column("FullName", "nvarchar(50)")
                .Column("PreferredName", "nvarchar(50)")
                .ComputedColumn("SearchName", "(concat([PreferredName],N' ',[FullName]))"))
            .Build();

        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out _, new BacpacImportOptions { DatabaseName = "wwi" });

        AreEqual("(concat([PreferredName],N' ',[FullName]))",
            sim.ExecuteScalar("SELECT definition FROM sys.computed_columns WHERE name = 'SearchName'"));
    }

    // The root DataSchemaModel's DspName carries the database's declared
    // compatibility level (Sql130DatabaseSchemaProvider → 130); the loader
    // applies it so sys.databases.compatibility_level reflects the bacpac
    // rather than the construction-time default (170).
    [TestMethod]
    public void ImportBacpac_AppliesDeclaredCompatibilityLevel()
    {
        using var bacpac = BacpacBuilder.Create()
            .CompatibilityLevel(130)
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1))
            .Build();

        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out _, new BacpacImportOptions { DatabaseName = "audit" });

        AreEqual((byte)130, sim.ExecuteScalar("SELECT compatibility_level FROM sys.databases WHERE name = 'audit'"));
    }

    [TestMethod]
    public void ImportBacpac_DefaultStreamName_AfterDbUse_CollidesWithLazySeed()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1))
            .Build();
        // Opening a connection on a fresh Simulation lazily creates the
        // default "simulated" database. A subsequent ImportBacpac without
        // a name override therefore collides — the user has signaled the
        // default DB is in use.
        var sim = new Simulation();
        using (sim.CreateDbConnection()) { /* trigger lazy seed */ }
        var ex = Throws<InvalidOperationException>(() => sim.ImportBacpac(bacpac, out _));
        Contains("'simulated'", ex.Message);
    }

    [TestMethod]
    public void ImportBacpac_StreamDefaultName_OnFreshSimulation_LandsAsSimulated()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1).Row(2).Row(3))
            .Build();
        // Fresh Simulation has no databases (lazy-seed only fires on first
        // connection). The stream overload's default "simulated" name is
        // therefore free to land cleanly.
        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out _);
        IsTrue(SimulationHasDatabase(sim, "simulated"));
        AreEqual(3, sim.ExecuteScalar("SELECT COUNT(*) FROM T"));
    }

    [TestMethod]
    public void ImportBacpac_MultipleBacpacs_AllLandAsSeparateDatabases()
    {
        using var first = BacpacBuilder.Create()
            .Table("dbo", "Customer", t => t.Column("Id", "int").Row(1).Row(2).Row(3))
            .Build();
        using var second = BacpacBuilder.Create()
            .Table("dbo", "Order_", t => t.Column("Id", "int").Row(10).Row(20))
            .Build();

        var sim = new Simulation();
        sim.ImportBacpac(first, out _, new BacpacImportOptions { DatabaseName = "sales" });
        sim.ImportBacpac(second, out _, new BacpacImportOptions { DatabaseName = "ops" });

        // sys.databases is instance-scoped — both imported names appear.
        // No lazy "simulated" seed: the connection's fallback when no
        // "simulated" is present picks the alphabetically-first existing
        // database ("ops" here) without creating an extra DB.
        IsTrue(SimulationHasDatabase(sim, "sales"));
        IsTrue(SimulationHasDatabase(sim, "ops"));
        IsFalse(SimulationHasDatabase(sim, "simulated"));
        // Six rows: the four always-present system databases (master / tempdb
        // / model / msdb) plus the two imported user databases.
        AreEqual(6, sim.ExecuteScalar("SELECT COUNT(*) FROM sys.databases"));
        // Both imported databases are queryable via cross-database 3-part
        // names (CrossDatabaseTests covers USE + joins + DML rejection in
        // depth; here we just confirm the per-database row count surfaces).
        AreEqual(3, sim.ExecuteScalar("SELECT COUNT(*) FROM sales.dbo.Customer"));
        AreEqual(2, sim.ExecuteScalar("SELECT COUNT(*) FROM ops.dbo.Order_"));
    }

    [TestMethod]
    public void ImportBacpac_NameCollision_Throws()
    {
        using var first = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1))
            .Build();
        using var second = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(2))
            .Build();

        var sim = new Simulation();
        sim.ImportBacpac(first, out _, new BacpacImportOptions { DatabaseName = "x" });
        var ex = Throws<InvalidOperationException>(() =>
            sim.ImportBacpac(second, out _, new BacpacImportOptions { DatabaseName = "x" }));
        Contains("'x'", ex.Message);
        Contains("already exists", ex.Message);
    }

    [TestMethod]
    public void ImportBacpac_PathOverload_DerivesDatabaseNameFromFilename()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1))
            .Build();
        var tempPath = Path.Combine(Path.GetTempPath(), $"bacpac-named-{Guid.NewGuid():N}.bacpac");
        try
        {
            using (var file = File.Create(tempPath))
                bacpac.CopyTo(file);
            var sim = new Simulation();
            sim.ImportBacpac(tempPath, out _);
            // The expected database name matches Path.GetFileNameWithoutExtension(tempPath).
            var expected = Path.GetFileNameWithoutExtension(tempPath);
            IsTrue(SimulationHasDatabase(sim, expected));
            // Default connection on a single-DB simulation falls back to the
            // sole entry, so unqualified table lookup works.
            AreEqual(1, sim.ExecuteScalar("SELECT COUNT(*) FROM T"));
        }
        finally
        {
            if (File.Exists(tempPath))
                File.Delete(tempPath);
        }
    }

    [TestMethod]
    public void ImportBacpac_MaxDegreeOfParallelism_OneStillRoundTrips()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1).Row(2).Row(3).Row(4))
            .Build();

        // Stream overload's default "simulated" name lands cleanly on a
        // fresh Simulation (Databases starts empty). The default connection
        // then routes to it — DOP=1 round-trip without cross-database name
        // routing.
        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out _, new BacpacImportOptions { MaxDegreeOfParallelism = 1 });
        AreEqual(4, sim.ExecuteScalar("SELECT COUNT(*) FROM T"));
    }

    private static BacpacBuilder ParentChildAndLog() => BacpacBuilder.Create()
        .Table("dbo", "Parent", t => t.Column("Id", "int", identity: true).Row(7).PrimaryKey("PK_Parent", "Id"))
        .Table("dbo", "Child", t => t
            .Column("Id", "int").Column("ParentId", "int").Row(1, 7).Row(2, 7)
            .ForeignKey("FK_Child", ["ParentId"], "dbo", "Parent", ["Id"]))
        .Table("log", "Event", t => t.Column("Id", "int").Row(1).Row(2).Row(3))
        .Table("log", "Unused", t => t.Column("Id", "int"))
        .View("dbo", "Events", "CREATE VIEW [dbo].[Events] AS SELECT Id FROM log.Event");

    [TestMethod]
    public void TableDataFilter_LeavesTurnedDownTablesEmptyButPresent()
    {
        using var bacpac = ParentChildAndLog().Build();
        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out var result, new BacpacImportOptions { TableDataFilter = t => t.Schema != "log" });

        AreEqual(0, sim.ExecuteScalar("SELECT COUNT(*) FROM dbo.Events"));
        AreEqual(1, sim.ExecuteScalar("SELECT COUNT(*) FROM Parent"));
        AreEqual(2, sim.ExecuteScalar("SELECT COUNT(*) FROM Child"));
        IsFalse((bool)sim.ExecuteScalar("SELECT is_not_trusted FROM sys.foreign_keys")!);
        IsEmpty(result.Skipped);
        AreEqual(3, result.ElementCounts["_DataFile"]);
        AreEqual(1, result.ElementCounts["_DataFileFiltered"]);
        AreEqual(3, result.ElementCounts["_DataRows"]);
    }

    [TestMethod]
    public void TableDataFilter_SeesEachTableHoldingRowsOnceWithItsSizes()
    {
        using var bacpac = ParentChildAndLog().Build();
        var seen = new List<BacpacTableData>();
        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out var result, new BacpacImportOptions
        {
            TableDataFilter = t =>
            {
                seen.Add(t);
                return false;
            },
        });

        // log.Unused has no rows, so the package holds nothing for it.
        var sizes = seen.OrderBy(t => t.Name, StringComparer.Ordinal).Select(t => (t.Schema, t.Name, t.DataLength));
        CollectionAssert.AreEqual(new[] { ("dbo", "Child", 16L), ("log", "Event", 12L), ("dbo", "Parent", 4L) }, sizes.ToArray());
        IsTrue(seen.TrueForAll(t => t.CompressedLength > 0));
        IsFalse(result.ElementCounts.ContainsKey("_DataRows"));
        AreEqual(0, sim.ExecuteScalar("SELECT COUNT(*) FROM Child"));
        // With no rows on either side, nothing is unchecked.
        IsFalse((bool)sim.ExecuteScalar("SELECT is_not_trusted FROM sys.foreign_keys")!);
    }

    [TestMethod]
    public void TableDataFilter_DistrustsForeignKeysToAnEmptiedTable()
    {
        using var bacpac = ParentChildAndLog().Build();
        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out _, new BacpacImportOptions { TableDataFilter = t => t.Name != "Parent" });

        IsTrue((bool)sim.ExecuteScalar("SELECT is_not_trusted FROM sys.foreign_keys")!);
        IsFalse((bool)sim.ExecuteScalar("SELECT is_disabled FROM sys.foreign_keys")!);
        AreEqual(2, sim.ExecuteScalar("SELECT COUNT(*) FROM Child"));
        AreEqual(1m, sim.ExecuteScalar("INSERT Parent DEFAULT VALUES; SELECT SCOPE_IDENTITY()"));
    }

    [TestMethod]
    public void TableDataFilter_ThatThrows_LeavesNoDatabase()
    {
        using var bacpac = ParentChildAndLog().Build();
        var sim = new Simulation();
        var options = new BacpacImportOptions { DatabaseName = "x", TableDataFilter = _ => throw new TimeoutException("mine") };
        AreEqual("mine", Throws<TimeoutException>(() => sim.ImportBacpac(bacpac, out _, options)).Message);
        IsFalse(SimulationHasDatabase(sim, "x"));
    }

    [TestMethod]
    public void TableDataFilter_RunsUnderTheHostsCulture()
    {
        using var bacpac = ParentChildAndLog().Build();
        var expected = System.Globalization.CultureInfo.CurrentCulture;
        var cultures = new List<System.Globalization.CultureInfo>();
        new Simulation().ImportBacpac(bacpac, out _, new BacpacImportOptions
        {
            TableDataFilter = _ =>
            {
                cultures.Add(System.Globalization.CultureInfo.CurrentCulture);
                return true;
            },
        });
        IsTrue(cultures.TrueForAll(culture => culture.Equals(expected)));
    }

    // DacFx percent-encodes the names in a data folder but not their dots.
    [TestMethod]
    [DataRow("dbo", "Order Details")]
    [DataRow("dbo", "a.b")]
    [DataRow("dbo", "end.")]
    [DataRow("dbo", "pct%20x")]
    [DataRow("dbo", "sl/ash\\b")]
    [DataRow("dbo", "é日")]
    [DataRow("my.sch", "t.u")]
    [DataRow("s p", "t")]
    public void ImportBacpac_TableNamesDacFxEncodes_LoadTheirRows(string schema, string table)
    {
        using var bacpac = BacpacBuilder.Create()
            .Table(schema, table, t => t.Column("Id", "int").Row(1).Row(2))
            .Build();
        var seen = new List<(string, string)>();
        var sim = new Simulation();
        sim.ImportBacpac(bacpac, out var result, new BacpacImportOptions
        {
            TableDataFilter = t =>
            {
                seen.Add((t.Schema, t.Name));
                return true;
            },
        });

        IsEmpty(result.Skipped);
        AreEqual((schema, table), seen.Single());
        AreEqual(2, sim.ExecuteScalar($"SELECT COUNT(*) FROM [{schema}].[{table}]"));
    }

    [TestMethod]
    public void ImportBacpac_TablesDifferingOnlyInCase_KeepTheirOwnRows()
    {
        using var bacpac = BacpacBuilder.Create()
            .Table("dbo", "T", t => t.Column("Id", "int").Row(1))
            .Table("dbo", "t", t => t.Column("Id", "int").Row(2).Row(3))
            .Build();
        var sim = new Simulation { ServerCollationName = "Latin1_General_100_CS_AS" };
        sim.ImportBacpac(bacpac, out var result);

        IsEmpty(result.Skipped);
        AreEqual(1, sim.ExecuteScalar("SELECT COUNT(*) FROM T"));
        AreEqual(2, sim.ExecuteScalar("SELECT COUNT(*) FROM t"));
    }

    [TestMethod]
    public void ImportBacpac_NameCollision_LeavesTheStreamUnread()
    {
        using var bacpac = ParentChildAndLog().Build();
        var sim = new Simulation();
        using (sim.CreateDbConnection()) { /* trigger lazy seed */ }
        _ = Throws<InvalidOperationException>(() => sim.ImportBacpac(bacpac, out _));
        sim.ImportBacpac(bacpac, out _, new BacpacImportOptions { DatabaseName = "second" });
        IsTrue(SimulationHasDatabase(sim, "second"));
    }

    /// <summary>
    /// Probes for a database by issuing a three-part-name lookup against
    /// <c>sys.databases</c>. Public-API-only — <c>Simulation.Databases</c>
    /// is internal so tests can't enumerate it directly.
    /// </summary>
    private static bool SimulationHasDatabase(Simulation sim, string name)
    {
        using var conn = sim.CreateDbConnection();
        conn.Open();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sys.databases WHERE name = @n";
        var p = cmd.CreateParameter();
        p.ParameterName = "@n";
        p.Value = name;
        _ = cmd.Parameters.Add(p);
        return (int)cmd.ExecuteScalar()! == 1;
    }
}
