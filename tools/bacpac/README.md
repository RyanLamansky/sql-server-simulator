# Bacpac

Whether a real database comes through `Simulation.ImportBacpac` whole.

```
dotnet run -c Release --project tools/bacpac -- WideWorldImporters-Standard.bacpac
SLT_SERVER='Server=localhost;User ID=sa;Password=…;TrustServerCertificate=true' \
dotnet run -c Release --project tools/bacpac -- AdventureWorks2025.bacpac AdventureWorks2025
dotnet run -c Release --project tools/bacpac -- <file> <database> --only Sales.
```

The first prints what the import skipped, by kind and reason, and its warnings; it exits 0 when nothing was skipped.
With the name of the database the file was exported from, on the server in `SLT_SERVER`, it then reads every table and view on both sides and compares the number of rows and, for each column, how many aren't NULL and the sum of a hash of every value, printing the columns that differ.
A view computes on both sides, so views are where a difference in the engine shows rather than one in the import.
It only reads the server, all of each table once.

A change to the import, the row format or a type's storage wants it, over whatever bacpacs there are; two to have:

- **WideWorldImporters**: [`WideWorldImporters-Standard.bacpac`](https://github.com/Microsoft/sql-server-samples/releases/tag/wide-world-importers-v1.0), and `-Full`, with temporal, memory-optimized and columnstore tables.
  `SqlPackage /Action:Import` makes the real database of it.
- **AdventureWorks**: published as a [backup](https://learn.microsoft.com/sql/samples/adventureworks-install-configure), which a server restores and `SqlPackage /Action:Export` turns into a bacpac; it has the `xml`, `geography`, `hierarchyid` and user-defined types.

Neither may be committed: a test needing such a table scripts it.
What the importer reads and how is in [`docs/bacpac-loader.md`](../../docs/bacpac-loader.md).
