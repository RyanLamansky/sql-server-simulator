using static Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace SqlServerSimulator;

/// <summary>
/// Names are equal where the database's collation has them so, which under an
/// accent-insensitive one crosses accents, under a Turkish one tells
/// <c>I</c> from <c>i</c>, and under a language's own letters goes by those
/// (probed 2026-12-31 against SQL Server 2025).
/// </summary>
[TestClass]
public sealed class DatabaseCollationNameTests
{
    private static Simulation Seeded(string collation)
    {
        var simulation = new Simulation();
        simulation.ExecuteBatches(
            $"create database d collate {collation}",
            "use d; create table Employés (id int primary key, [prénom] nvarchar(20), Isim int); insert Employés values (1, N'x', 5)");
        return simulation;
    }

    [TestMethod]
    [DataRow("select prenom from Employes")]
    [DataRow("select PRÉNOM from EMPLOYÉS e where e.prenom = 'x'")]
    [DataRow("select [prènom] from (select [prénom] from Employés) q")]
    [DataRow("select q.nom from (select [prénom] as [nôm] from Employés) q order by [nöm]")]
    [DataRow("with [été] as (select [prénom] from Employés) select ete.prenom from ete")]
    [DataRow("select prenom from Employes [é] where e.id = 1")]
    [DataRow("update Employes set prenom = 'y'; select [prénom] from Employés", "y")]
    [DataRow("alter table Employes drop column prenom; select name from sys.columns where object_id = object_id('Employes') and column_id = 3", "Isim")]
    public void AnAccentInsensitiveDatabase_CrossesAccents(string sql, string expected = "x") =>
        AreEqual(expected, Seeded("French_CI_AI").ExecuteScalar($"use d; {sql}"));

    [TestMethod]
    public void AnAccentSensitiveDatabase_DoesNot()
    {
        _ = Seeded("French_CI_AS").AssertSqlError("use d; select prenom from Employés", 207);
        AreEqual(1, new Simulation().ExecuteScalar("create table #t ([Größe] int); insert #t values (1); select [Grösse] from #t"), "ß is ss under every one");
    }

    [TestMethod]
    [DataRow("select ID from Employés", "ID")]
    [DataRow("select isim from Employés", "isim")]
    [DataRow("select x.ID from (select id from Employés) x", "ID")]
    public void ATurkishDatabase_TellsTheTwoIsApart(string sql, string name) =>
        Seeded("Turkish_CI_AS").AssertSqlError($"use d; {sql}", 207, $"Invalid column name '{name}'.");

    [TestMethod]
    [DataRow("Turkish_CI_AS", "create table u (I int, i int); insert u values (0, 1); select i from u")]
    [DataRow("Turkish_CI_AS", "declare @id int = 1; select @ID")]
    [DataRow("German_PhoneBook_CI_AS", "select [Mueller] from (select 1 as [Müller]) q")]
    [DataRow("Hungarian_CI_AS", "select [ssz] from (select 1 as [szsz]) q")]
    public void ALanguagesLetters_DecideItsNames(string collation, string sql) =>
        AreEqual(1, Seeded(collation).ExecuteScalar($"use d; {sql}"));

    [TestMethod]
    public void AVariablesName_CrossesALigature_NotAnAccent()
    {
        AreEqual(5, new Simulation().ExecuteScalar("declare @straße int = 5; select @strasse"));
        _ = Seeded("French_CI_AI").AssertSqlError("use d; declare @é int = 5; select @e", 137);
    }
}
