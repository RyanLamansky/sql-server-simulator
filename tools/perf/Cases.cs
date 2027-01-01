using System.Data;
using System.Data.Common;

namespace PerfRunner;

/// <summary>What is timed: <paramref name="Play"/> does it once, answering how many statements that was.</summary>
internal sealed record Case(string Name, string What, Func<Session, int> Play);

/// <summary>One worker: how it connects to the server the cases share, how it makes another, and its own draw of keys.</summary>
internal sealed class Session(Func<DbConnection> connect, Func<Func<DbConnection>> another, int worker)
{
    private static long texts;

    public readonly Random Random = new((worker * 7919) + 1);
    public readonly int Worker = worker;
    public readonly Func<Func<DbConnection>> Another = another;

    /// <summary>A connection opened as EF Core opens the one it is given, around each command or transaction.</summary>
    public DbConnection Open()
    {
        var connection = connect();
        connection.Open();
        return connection;
    }

    /// <summary>A number no other statement of the run has.</summary>
    public static long Unique() => Interlocked.Increment(ref texts);
}

internal static class Cases
{
    private const int Customers = 5_000, Products = 500, Orders = 20_000, LinesPerOrder = 4;

    private static readonly string[] LastNames = ["Smith", "Johnson", "Williams", "Brown", "Jones", "Garcia", "Miller", "Davis", "Adams", "Baker", "Zhang", "Li", "Wang", "Kumar", "Nguyen", "Silva"];

    public static readonly Case[] All =
    [
        new("server", "a new server, its first connection, a table, a row and a read of it", static s =>
        {
            using var connection = s.Another()();
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "create table T (Id int primary key, V nvarchar(50)); insert T values (1, N'a'); select Id, V from T";
            _ = Drain(command);
            return 1;
        }),
        new("open", "opening and closing a connection", static s =>
        {
            using var connection = s.Open();
            return 1;
        }),
        new("point", "one row by its key", static s => Read(s, """
            SELECT TOP(1) [p].[Id], [p].[Name], [p].[Number], [p].[Price], [p].[CategoryId]
            FROM [Product] AS [p]
            WHERE [p].[Id] = @__id_0
            """, ("@__id_0", s.Random.Next(1, Products + 1)))),
        new("page", "a filtered, sorted page", static s => Read(s, """
            SELECT [p].[Id], [p].[Name], [p].[Price]
            FROM [Product] AS [p]
            WHERE [p].[Price] > @__price_0
            ORDER BY [p].[Name]
            OFFSET @__p_1 ROWS FETCH NEXT @__p_2 ROWS ONLY
            """, ("@__price_0", (decimal)s.Random.Next(0, 50)), ("@__p_1", s.Random.Next(0, 50)), ("@__p_2", 20))),
        new("include", "an order with its lines, as Include reads it", static s => Read(s, """
            SELECT [o].[Id], [o].[CustomerId], [o].[OrderedAt], [o].[Total], [l].[OrderId], [l].[LineNumber], [l].[ProductId], [l].[Quantity], [l].[Price]
            FROM [OrderHeader] AS [o]
            LEFT JOIN [OrderLine] AS [l] ON [o].[Id] = [l].[OrderId]
            WHERE [o].[Id] = @__id_0
            ORDER BY [o].[Id], [l].[OrderId], [l].[LineNumber]
            """, ("@__id_0", s.Random.Next(1, Orders + 1)))),
        new("count", "a count over a foreign key", static s => Read(s, """
            SELECT COUNT(*)
            FROM [OrderHeader] AS [o]
            WHERE [o].[CustomerId] = @__customerId_0
            """, ("@__customerId_0", s.Random.Next(1, Customers + 1)))),
        new("any", "whether a row exists", static s => Read(s, """
            SELECT CASE
                WHEN EXISTS (
                    SELECT 1
                    FROM [Customer] AS [c]
                    WHERE [c].[LastName] = @__name_0) THEN CAST(1 AS bit)
                ELSE CAST(0 AS bit)
            END
            """, ("@__name_0", LastNames[s.Random.Next(LastNames.Length)]))),
        new("prefix", "the first ten by a prefix", static s => Read(s, """
            SELECT TOP(@__p_1) [c].[Id], [c].[FirstName], [c].[LastName]
            FROM [Customer] AS [c]
            WHERE [c].[LastName] LIKE @__prefix_0_startswith ESCAPE N'\'
            ORDER BY [c].[LastName], [c].[FirstName]
            """, ("@__p_1", 10), ("@__prefix_0_startswith", LastNames[s.Random.Next(LastNames.Length)][..2] + "%"))),
        new("join", "one row over three tables", static s => Read(s, """
            SELECT [o].[Id], [c].[FirstName], [c].[LastName], [t].[Name]
            FROM [OrderHeader] AS [o]
            INNER JOIN [Customer] AS [c] ON [o].[CustomerId] = [c].[Id]
            INNER JOIN [Territory] AS [t] ON [c].[TerritoryId] = [t].[Id]
            WHERE [o].[Id] = @__id_0
            """, ("@__id_0", s.Random.Next(1, Orders + 1)))),
        new("group", "a small table grouped whole", static s => Read(s, """
            SELECT [p].[CategoryId] AS [Key], COUNT(*) AS [Count], AVG([p].[Price]) AS [Average]
            FROM [Product] AS [p]
            GROUP BY [p].[CategoryId]
            """)),
        new("unique", "one row by its key, in a text not seen before", static s => Read(s, $"SELECT TOP(1) [p].[Id], [p].[Name], [p].[Price] FROM [Product] AS [p] WHERE [p].[Id] = {s.Random.Next(1, Products + 1)} -- {Session.Unique()}")),
        new("save", "an insert, an update and a read in a transaction rolled back", static s =>
        {
            using var connection = s.Open();
            using var transaction = connection.BeginTransaction();
            object id;
            using (var insert = Command(connection, """
                SET IMPLICIT_TRANSACTIONS OFF;
                SET NOCOUNT ON;
                INSERT INTO [AuditEntry] ([Amount], [CreatedAt], [Note], [WorkerId])
                OUTPUT INSERTED.[Id]
                VALUES (@p0, @p1, @p2, @p3);
                """, ("@p0", 12.34m), ("@p1", new DateTime(2026, 1, 2, 3, 4, 5)), ("@p2", "note " + s.Random.Next()), ("@p3", s.Worker)))
            {
                insert.Transaction = transaction;
                id = insert.ExecuteScalar()!;
            }
            using (var update = Command(connection, """
                SET IMPLICIT_TRANSACTIONS OFF;
                SET NOCOUNT ON;
                UPDATE [AuditEntry] SET [Amount] = @p0
                OUTPUT 1
                WHERE [Id] = @p1;
                """, ("@p0", 99.5m), ("@p1", id)))
            {
                update.Transaction = transaction;
                _ = Drain(update);
            }
            using (var read = Command(connection, """
                SELECT TOP(1) [a].[Id], [a].[Amount], [a].[CreatedAt], [a].[Note], [a].[WorkerId]
                FROM [AuditEntry] AS [a]
                WHERE [a].[Id] = @__id_0
                """, ("@__id_0", id)))
            {
                read.Transaction = transaction;
                _ = Drain(read);
            }
            transaction.Rollback();
            return 3;
        }),
        new("scan", "a count by a column without an index, in a subquery", static s => Read(s, """
            SELECT (
                SELECT COUNT(*)
                FROM [OrderLine] AS [l]
                WHERE [l].[Quantity] = @__quantity_0) AS [Lines]
            """, ("@__quantity_0", s.Random.Next(1, 7)))),
        new("report", "every line joined to its product and grouped", static s => Read(s, """
            SELECT [p].[CategoryId], SUM([l].[Quantity] * [l].[Price]) AS [Sales]
            FROM [OrderLine] AS [l]
            INNER JOIN [Product] AS [p] ON [l].[ProductId] = [p].[Id]
            GROUP BY [p].[CategoryId]
            ORDER BY [Sales] DESC
            """)),
        new("running", "a running total over every order", static s => Read(s, """
            SELECT MAX([r].[Running])
            FROM (SELECT SUM([o].[Total]) OVER (PARTITION BY [o].[CustomerId] ORDER BY [o].[Id]) AS [Running] FROM [OrderHeader] AS [o]) AS [r]
            """)),
    ];

    /// <summary>The database the cases share, the same rows each time.</summary>
    public static void Fill(Func<DbConnection> connect)
    {
        using var connection = connect();
        connection.Open();
        foreach (var batch in (ReadOnlySpan<string>)[
            "create table Territory (Id int primary key, Name nvarchar(50) not null)",
            "create table Customer (Id int primary key, FirstName nvarchar(50) not null, LastName nvarchar(50) not null, TerritoryId int not null references Territory (Id), index IX_Customer_Name (LastName, FirstName))",
            "create table Product (Id int primary key, Name nvarchar(100) not null, Number nvarchar(25) not null unique, Price decimal(18, 2) not null, CategoryId int not null, index IX_Product_Category (CategoryId))",
            "create table OrderHeader (Id int primary key, CustomerId int not null references Customer (Id), OrderedAt datetime2 not null, Total decimal(18, 2) not null, index IX_Order_Customer (CustomerId))",
            "create table OrderLine (OrderId int not null references OrderHeader (Id), LineNumber int not null, ProductId int not null references Product (Id), Quantity int not null, Price decimal(18, 2) not null, primary key (OrderId, LineNumber), index IX_Line_Product (ProductId))",
            "create table AuditEntry (Id int identity primary key, WorkerId int not null, Note nvarchar(200) not null, Amount decimal(18, 2) not null, CreatedAt datetime2 not null)",
            "insert Territory select value, concat(N'Territory ', value) from generate_series(1, 10)",
            $"insert Customer select value, concat(N'First', value % 97), choose(value % {LastNames.Length} + 1, {string.Join(", ", LastNames.Select(static name => $"N'{name}'"))}), value % 10 + 1 from generate_series(1, {Customers})",
            $"insert Product select value, concat(N'Product ', value * 7919 % 1000), concat(N'P-', value), value % 100 + 0.99, value % 12 from generate_series(1, {Products})",
            $"insert OrderHeader select value, value * 31 % {Customers} + 1, dateadd(hour, value, '2024-01-01'), value % 500 + 0.5 from generate_series(1, {Orders})",
            $"insert OrderLine select o.value, l.value, (o.value * 13 + l.value * 101) % {Products} + 1, l.value + o.value % 3, o.value % 100 + 0.99 from generate_series(1, {Orders}) o cross join generate_series(1, {LinesPerOrder}) l",
            ])
        {
            using var command = connection.CreateCommand();
            command.CommandText = batch;
            _ = command.ExecuteNonQuery();
        }
    }

    private static int Read(Session session, string text, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        using var connection = session.Open();
        using var command = Command(connection, text, parameters);
        _ = Drain(command);
        return 1;
    }

    private static DbCommand Command(DbConnection connection, string text, params ReadOnlySpan<(string Name, object Value)> parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = text;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value;
            if (value is string)
                parameter.Size = 200;
            if (value is DateTime)
                parameter.DbType = DbType.DateTime2;
            _ = command.Parameters.Add(parameter);
        }
        return command;
    }

    private static int Drain(DbCommand command)
    {
        var rows = 0;
        using var reader = command.ExecuteReader();
        do
        {
            while (reader.Read())
            {
                for (var i = 0; i < reader.FieldCount; i++)
                    _ = reader.GetValue(i);
                rows++;
            }
        }
        while (reader.NextResult());
        return rows;
    }
}
