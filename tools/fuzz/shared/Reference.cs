using System.Runtime.CompilerServices;
using Microsoft.Data.SqlClient;

/// <summary>The real SQL Server a fuzzer asks beside the simulator.</summary>
public static class Reference
{
    /// <summary>
    /// The connection string <c>SLT_SERVER</c> gives, to a database of the
    /// calling program's own, <c>zz_fuzz_&lt;its name&gt;</c>, which is made
    /// where it is missing and stays, so that a finding can be looked at; drop
    /// it when done.
    /// </summary>
    public static string Database([CallerFilePath] string program = "")
    {
        var database = "zz_fuzz_" + Path.GetFileNameWithoutExtension(program).Replace('-', '_');
        var server = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable("SLT_SERVER")
            ?? throw new InvalidOperationException("Set SLT_SERVER to the reference server's connection string (see tools/fuzz/README.md)."))
        {
            InitialCatalog = "",
            Pooling = false,
        };
        using var connection = new SqlConnection(server.ConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = $"if db_id('{database}') is null create database {database}";
        _ = command.ExecuteNonQuery();
        server.InitialCatalog = database;
        return server.ConnectionString;
    }
}
