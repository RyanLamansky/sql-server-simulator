-- ## temporal 1 db_current
alter database current set change_tracking = on;
select count(*) from sys.change_tracking_databases where database_id = db_id();
go

-- ## temporal 2 tbl_enable_no_db
create table t (id int primary key);
alter table t enable change_tracking;
go

-- ## temporal 3 context_untracked
create table u (id int);
with change_tracking_context (0x01) insert u values (1);
select * from u;
go

-- ## temporal 4 scalar_current_off
select change_tracking_current_version();
go

-- ## temporal 5 q_all
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Name], case when [c].[PeriodEnd] = '9999-12-31 23:59:59.9999999' then 1 else 0 end [cur]
FROM [Customers] FOR SYSTEM_TIME ALL AS [c]
ORDER BY [c].[Id], [c].[PeriodStart];
go

-- ## temporal 6 q_asof
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [c]
ORDER BY [c].[Id];
go

-- ## temporal 7 q_asof_past
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME AS OF '2000-01-01T00:00:00.0000000Z' AS [c]
ORDER BY [c].[Id];
go

-- ## temporal 8 q_between
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME BETWEEN '2000-01-01T00:00:00.0000000Z' AND '2100-01-01T00:00:00.0000000Z' AS [c]
ORDER BY [c].[Id], [c].[Credit], [c].[Name];
go

-- ## temporal 9 q_fromto
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME FROM '2000-01-01T00:00:00.0000000Z' TO '2100-01-01T00:00:00.0000000Z' AS [c]
ORDER BY [c].[Id], [c].[Credit], [c].[Name];
go

-- ## temporal 10 q_contained
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME CONTAINED IN ('2000-01-01T00:00:00.0000000Z', '2100-01-01T00:00:00.0000000Z') AS [c]
ORDER BY [c].[Id], [c].[Credit], [c].[Name];
go

-- ## temporal 11 q_contained_max
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME CONTAINED IN ('2000-01-01T00:00:00.0000000Z', '9999-12-31T23:59:59.9999999Z') AS [c]
ORDER BY [c].[Id], [c].[Credit], [c].[Name];
go

-- ## temporal 12 q_asof_include
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], [c].[Credit], [c].[Name], [o].[Id], [o].[Amount], [o].[CustomerId]
FROM [Customers] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [c]
LEFT JOIN [Orders] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [o] ON [c].[Id] = [o].[CustomerId]
ORDER BY [c].[Id], [o].[Id];
go

-- ## temporal 13 q_asof_join
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Name], [o].[Amount]
FROM [Customers] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [c]
INNER JOIN [Orders] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [o] ON [c].[Id] = [o].[CustomerId]
ORDER BY [o].[Amount];
go

-- ## temporal 14 q_all_where_period
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
DECLARE @t2 datetime2 = '2100-01-01T00:00:00.0000000Z';

SELECT [c].[Name]
FROM [Customers] FOR SYSTEM_TIME ALL AS [c]
WHERE [c].[PeriodEnd] < @t2
ORDER BY [c].[PeriodStart];
go

-- ## temporal 15 q_all_count
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id] AS [Key], COUNT(*) AS [N]
FROM [Customers] FOR SYSTEM_TIME ALL AS [c]
GROUP BY [c].[Id]
ORDER BY [c].[Id];
go

-- ## temporal 16 q_asof_subq
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [c].[Id], (
    SELECT COUNT(*)
    FROM [Orders] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [o]
    WHERE [c].[Id] = [o].[CustomerId]) AS [Cnt]
FROM [Customers] FOR SYSTEM_TIME AS OF '2100-01-01T00:00:00.0000000Z' AS [c]
WHERE [c].[Name] LIKE N'a%';
go

-- ## temporal 17 q_between_take
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
DECLARE @p int = 1;
DECLARE @p1 int = 2;

SELECT [c].[Id], [c].[Credit], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME BETWEEN '2000-01-01T00:00:00.0000000Z' AND '2100-01-01T00:00:00.0000000Z' AS [c]
ORDER BY [c].[Id], [c].[Credit]
OFFSET @p ROWS FETCH NEXT @p1 ROWS ONLY;
go

-- ## temporal 18 q_all_max
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
DECLARE @p int = 1;

SELECT TOP(@p) [c].[Credit]
FROM [Customers] FOR SYSTEM_TIME ALL AS [c]
WHERE [c].[Id] = 1
ORDER BY [c].[PeriodStart] DESC;
go

-- ## temporal 19 q_orders_all_deleted
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT [o].[Id], [o].[Amount]
FROM [Orders] FOR SYSTEM_TIME ALL AS [o]
WHERE NOT EXISTS (SELECT 1 FROM [Orders] AS [o0] WHERE [o0].[Id] = [o].[Id])
ORDER BY [o].[Id];
go

-- ## temporal 20 q_tracked_select
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
SELECT TOP(1) [c].[Id], [c].[Credit], [c].[Name], case when [c].[PeriodEnd] = '9999-12-31 23:59:59.9999999' then 1 end [e]
FROM [Customers] AS [c]
WHERE [c].[Id] = 1;
go

-- ## temporal 21 q_asof_param
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
DECLARE @__p_0 datetime2 = '2100-01-01T00:00:00.0000000';
SELECT [c].[Id], [c].[Name]
FROM [Customers] FOR SYSTEM_TIME AS OF @__p_0 AS [c]
ORDER BY [c].[Id];
go

-- ## temporal 22 create_catalog
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
select name, temporal_type_desc, schema_name(schema_id) s from sys.tables order by name;
select object_name(object_id) o, name, is_hidden, generated_always_type_desc from sys.columns where object_id in (object_id('Customers'), object_id('hist.OrdersHist')) order by o, column_id;
go

-- ## temporal 23 cascade_delete_temporal
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
go
waitfor delay '00:00:00.050';
DELETE FROM [Customers] WHERE [Id] = 1;
select count(*) from hist.OrdersHist;
select count(*) from CustomersHistory;
go

-- ## temporal 24 update_output_ef
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
go
waitfor delay '00:00:00.050';
declare @o table (e datetime2, s datetime2);
UPDATE [Customers] SET [Credit] = 12.0
OUTPUT INSERTED.[PeriodEnd], INSERTED.[PeriodStart] into @o
WHERE [Id] = 2;
select case when e = '9999-12-31 23:59:59.9999999' then 1 end from @o;
go

-- ## temporal 25 insert_output_ef
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
declare @o table (id int, e datetime2, s datetime2);
INSERT INTO [Customers] ([Credit], [Name])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart] into @o
VALUES (1.0, N'x');
select id, case when e = '9999-12-31 23:59:59.9999999' then 1 end from @o;
go

-- ## temporal 26 insert_output_ef_direct
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
INSERT INTO [Customers] ([Credit], [Name])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd]
VALUES (1.0, N'x');
go

-- ## temporal 27 merge_output_direct
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], i._Position;
go

-- ## temporal 28 delete_ef
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
go
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
DELETE FROM [Orders]
OUTPUT 1
WHERE [Id] = 1;
select count(*) from hist.OrdersHist;
go

-- ## temporal 29 mig_to_temporal
CREATE TABLE [Customers] ([Id] int NOT NULL IDENTITY, [Name] nvarchar(30) NULL, [Credit] decimal(18,2) NOT NULL, CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]));
CREATE TABLE [Orders] ([Id] int NOT NULL IDENTITY, [CustomerId] int NOT NULL, [Amount] decimal(18,2) NOT NULL, CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]), CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE);
INSERT [Customers] ([Name], [Credit]) VALUES (N'a', 1), (N'b', 2);
INSERT [Orders] ([CustomerId], [Amount]) VALUES (1, 1);
EXEC(N'CREATE SCHEMA [hist];');
go
ALTER TABLE [Orders] ADD [ValidFrom] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
go
ALTER TABLE [Orders] ADD [ValidTo] datetime2 NOT NULL DEFAULT '9999-12-31T23:59:59.9999999';
go
ALTER TABLE [Customers] ADD [PeriodEnd] datetime2 NOT NULL DEFAULT '9999-12-31T23:59:59.9999999';
go
ALTER TABLE [Customers] ADD [PeriodStart] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
go
ALTER TABLE [Orders] ADD PERIOD FOR SYSTEM_TIME ([ValidFrom], [ValidTo])
go
ALTER TABLE [Orders] ALTER COLUMN [ValidFrom] ADD HIDDEN
go
ALTER TABLE [Orders] ALTER COLUMN [ValidTo] ADD HIDDEN
go
ALTER TABLE [Customers] ADD PERIOD FOR SYSTEM_TIME ([PeriodStart], [PeriodEnd])
go
ALTER TABLE [Customers] ALTER COLUMN [PeriodStart] ADD HIDDEN
go
ALTER TABLE [Customers] ALTER COLUMN [PeriodEnd] ADD HIDDEN
go
ALTER TABLE [Orders] SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]))
go
DECLARE @historyTableSchema1 nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'ALTER TABLE [Customers] SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema1 + '.[CustomersHistory]))')
go
select name, temporal_type_desc from sys.tables order by name;
select * from Customers order by Id;
select Id, year(PeriodStart) ys, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e from Customers order by Id;
select name, is_hidden, generated_always_type_desc from sys.columns where object_id = object_id('Orders') order by column_id;
select count(*) from sys.default_constraints where parent_object_id = object_id('Customers');
go

-- ## temporal 30 mig_to_temporal_then_dml
CREATE TABLE [Customers] ([Id] int NOT NULL IDENTITY, [Name] nvarchar(30) NULL, [Credit] decimal(18,2) NOT NULL, CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]));
CREATE TABLE [Orders] ([Id] int NOT NULL IDENTITY, [CustomerId] int NOT NULL, [Amount] decimal(18,2) NOT NULL, CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]), CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE);
INSERT [Customers] ([Name], [Credit]) VALUES (N'a', 1), (N'b', 2);
INSERT [Orders] ([CustomerId], [Amount]) VALUES (1, 1);
EXEC(N'CREATE SCHEMA [hist];');
go
ALTER TABLE [Orders] ADD [ValidFrom] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
go
ALTER TABLE [Orders] ADD [ValidTo] datetime2 NOT NULL DEFAULT '9999-12-31T23:59:59.9999999';
go
ALTER TABLE [Customers] ADD [PeriodEnd] datetime2 NOT NULL DEFAULT '9999-12-31T23:59:59.9999999';
go
ALTER TABLE [Customers] ADD [PeriodStart] datetime2 NOT NULL DEFAULT '0001-01-01T00:00:00.0000000';
go
ALTER TABLE [Orders] ADD PERIOD FOR SYSTEM_TIME ([ValidFrom], [ValidTo])
go
ALTER TABLE [Orders] ALTER COLUMN [ValidFrom] ADD HIDDEN
go
ALTER TABLE [Orders] ALTER COLUMN [ValidTo] ADD HIDDEN
go
ALTER TABLE [Customers] ADD PERIOD FOR SYSTEM_TIME ([PeriodStart], [PeriodEnd])
go
ALTER TABLE [Customers] ALTER COLUMN [PeriodStart] ADD HIDDEN
go
ALTER TABLE [Customers] ALTER COLUMN [PeriodEnd] ADD HIDDEN
go
ALTER TABLE [Orders] SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]))
go
DECLARE @historyTableSchema1 nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'ALTER TABLE [Customers] SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema1 + '.[CustomersHistory]))')
go
update Customers set Credit = 5 where Id = 1;
select Id, year(PeriodStart) ys from CustomersHistory;
select count(*) from Customers for system_time all;
select count(*) from Customers for system_time as of '1900-01-01';
go

-- ## temporal 31 mig_to_plain
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
ALTER TABLE [Orders] SET (SYSTEM_VERSIONING = OFF)
go
ALTER TABLE [Orders] DROP PERIOD FOR SYSTEM_TIME
go
DECLARE @var2 nvarchar(max);
SELECT @var2 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'ValidFrom');
IF @var2 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var2 + ';');
ALTER TABLE [Orders] DROP COLUMN [ValidFrom];
go
DECLARE @var3 nvarchar(max);
SELECT @var3 = QUOTENAME([d].[name])
FROM [sys].[default_constraints] [d]
INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id]
WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Orders]') AND [c].[name] = N'ValidTo');
IF @var3 IS NOT NULL EXEC(N'ALTER TABLE [Orders] DROP CONSTRAINT ' + @var3 + ';');
ALTER TABLE [Orders] DROP COLUMN [ValidTo];
go
ALTER TABLE [Customers] SET (SYSTEM_VERSIONING = OFF)
go
ALTER TABLE [Customers] DROP PERIOD FOR SYSTEM_TIME
go
ALTER TABLE [Customers] DROP COLUMN [PeriodEnd];
go
ALTER TABLE [Customers] DROP COLUMN [PeriodStart];
go
DROP TABLE [hist].[OrdersHist];
go
DROP TABLE [CustomersHistory];
go
select name, temporal_type_desc from sys.tables order by name;
select name from sys.columns where object_id = object_id('Customers') order by column_id;
select count(*) from Orders;
go

-- ## temporal 32 mig_drop
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
go
ALTER TABLE [Orders] SET (SYSTEM_VERSIONING = OFF)
go
DROP TABLE [Orders];
go
DROP TABLE [hist].[OrdersHist];
go
ALTER TABLE [Customers] SET (SYSTEM_VERSIONING = OFF)
go
DROP TABLE [Customers];
go
DROP TABLE [CustomersHistory];
go
select count(*) from sys.tables;
go

-- ## temporal 33 mig_addcol
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
ALTER TABLE [Customers] ADD [Score] int NULL;
go
select name from sys.columns where object_id = object_id('CustomersHistory') order by column_id;
update Customers set Score = 1;
select Id, Score from CustomersHistory order by Id, Score;
go

-- ## temporal 34 mig_addcol_notnull
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
ALTER TABLE [Customers] ADD [Score] int NOT NULL DEFAULT 0;
go
select Id, Score from CustomersHistory order by Id;
go

-- ## temporal 35 mig_dropcol
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name]) FROM [sys].[default_constraints] [d] INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id] WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'Credit');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var + ';');
ALTER TABLE [Customers] DROP COLUMN [Credit];
go
select name from sys.columns where object_id = object_id('CustomersHistory') order by column_id;
go

-- ## temporal 36 mig_altercol
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
declare @ins table (Id int, PeriodEnd datetime2, PeriodStart datetime2, _Position int);
SET IMPLICIT_TRANSACTIONS OFF;
SET NOCOUNT ON;
MERGE [Customers] USING (
VALUES (N'alice', 10.0, 0),
(N'bob', 20.0, 1),
(N'carol', 30.0, 2)) AS i ([Name], [Credit], _Position) ON 1=0
WHEN NOT MATCHED THEN
INSERT ([Name], [Credit])
VALUES (i.[Name], i.[Credit])
OUTPUT INSERTED.[Id], INSERTED.[PeriodEnd], INSERTED.[PeriodStart], i._Position INTO @ins;
select Id, case when PeriodEnd = '9999-12-31 23:59:59.9999999' then 1 end e, _Position from @ins order by _Position;
INSERT INTO [Orders] ([Amount], [CustomerId]) VALUES (5.0, 1), (6.0, 1), (7.0, 2);
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Credit] = 11.0 WHERE [Id] = 1;
waitfor delay '00:00:00.050';
DELETE FROM [Orders] WHERE [Id] = 3;
waitfor delay '00:00:00.050';
UPDATE [Customers] SET [Name] = N'al' WHERE [Id] = 1;
go
DECLARE @var nvarchar(max);
SELECT @var = QUOTENAME([d].[name]) FROM [sys].[default_constraints] [d] INNER JOIN [sys].[columns] [c] ON [d].[parent_column_id] = [c].[column_id] AND [d].[parent_object_id] = [c].[object_id] WHERE ([d].[parent_object_id] = OBJECT_ID(N'[Customers]') AND [c].[name] = N'Name');
IF @var IS NOT NULL EXEC(N'ALTER TABLE [Customers] DROP CONSTRAINT ' + @var + ';');
ALTER TABLE [Customers] ALTER COLUMN [Name] nvarchar(60) NULL;
go
select name, max_length from sys.columns where object_id = object_id('CustomersHistory') order by column_id;
go

-- ## temporal 37 mig_rename_table
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
EXEC sp_rename N'[Customers]', N'Clients', 'OBJECT';
go
select name, temporal_type_desc from sys.tables order by name;
go

-- ## temporal 38 mig_rename_history
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
EXEC sp_rename N'[CustomersHistory]', N'CustHist', 'OBJECT';
go
select name, temporal_type_desc, object_name(history_table_id) h from sys.tables order by name;
go

-- ## temporal 39 mig_retention
DECLARE @historyTableSchema nvarchar(max) = QUOTENAME(SCHEMA_NAME())
EXEC(N'CREATE TABLE [Customers] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(30) NULL,
    [Credit] decimal(18,2) NOT NULL,
    [PeriodEnd] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    [PeriodStart] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    CONSTRAINT [PK_Customers] PRIMARY KEY ([Id]),
    PERIOD FOR SYSTEM_TIME([PeriodStart], [PeriodEnd])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = ' + @historyTableSchema + N'.[CustomersHistory]))');
go
IF SCHEMA_ID(N'hist') IS NULL EXEC(N'CREATE SCHEMA [hist];');
go
CREATE TABLE [Orders] (
    [Id] int NOT NULL IDENTITY,
    [CustomerId] int NOT NULL,
    [Amount] decimal(18,2) NOT NULL,
    [ValidFrom] datetime2 GENERATED ALWAYS AS ROW START HIDDEN NOT NULL,
    [ValidTo] datetime2 GENERATED ALWAYS AS ROW END HIDDEN NOT NULL,
    CONSTRAINT [PK_Orders] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Orders_Customers_CustomerId] FOREIGN KEY ([CustomerId]) REFERENCES [Customers] ([Id]) ON DELETE CASCADE,
    PERIOD FOR SYSTEM_TIME([ValidFrom], [ValidTo])
) WITH (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [hist].[OrdersHist]));
go
CREATE INDEX [IX_Orders_CustomerId] ON [Orders] ([CustomerId]);
go
ALTER TABLE [Customers] SET (SYSTEM_VERSIONING = ON (HISTORY_TABLE = [dbo].[CustomersHistory], HISTORY_RETENTION_PERIOD = 6 MONTHS));
select history_retention_period, history_retention_period_unit_desc from sys.tables where name = 'Customers';
go

-- ## temporal 40 type_default_tinyint
create sequence s as tinyint;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 41 type_maxstart_tinyint
create sequence s as tinyint start with 254 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 42 type_minstart_desc_tinyint
create sequence s as tinyint start with 1 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 43 type_cycle_tinyint
create sequence s as tinyint start with 255 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 44 type_cycle_desc_tinyint
create sequence s as tinyint start with 0 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 45 type_overmax_tinyint
create sequence s as tinyint start with 256;
go

-- ## temporal 46 type_overmaxval_tinyint
create sequence s as tinyint maxvalue 256;
go

-- ## temporal 47 type_undermin_tinyint
create sequence s as tinyint minvalue -1;
go

-- ## temporal 48 type_incr_huge_tinyint
create sequence s as tinyint increment by 255;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 49 type_incr_over_tinyint
create sequence s as tinyint increment by 256;
go

-- ## temporal 50 type_incr_neg_huge_tinyint
create sequence s as tinyint increment by 0 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 51 type_range_cache_tinyint
create sequence s as tinyint start with 245;
select next value for s;
go

-- ## temporal 52 type_range_cache5_tinyint
create sequence s as tinyint start with 245 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 53 type_getrange_tinyint
create sequence s as tinyint start with 250 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 54 type_result_type_tinyint
create sequence s as tinyint;
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 55 type_default_smallint
create sequence s as smallint;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 56 type_maxstart_smallint
create sequence s as smallint start with 32766 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 57 type_minstart_desc_smallint
create sequence s as smallint start with -32767 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 58 type_cycle_smallint
create sequence s as smallint start with 32767 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 59 type_cycle_desc_smallint
create sequence s as smallint start with -32768 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 60 type_overmax_smallint
create sequence s as smallint start with 32768;
go

-- ## temporal 61 type_overmaxval_smallint
create sequence s as smallint maxvalue 32768;
go

-- ## temporal 62 type_undermin_smallint
create sequence s as smallint minvalue -32769;
go

-- ## temporal 63 type_incr_huge_smallint
create sequence s as smallint increment by 32767;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 64 type_incr_over_smallint
create sequence s as smallint increment by 32768;
go

-- ## temporal 65 type_incr_neg_huge_smallint
create sequence s as smallint increment by -32768 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 66 type_range_cache_smallint
create sequence s as smallint start with 32757;
select next value for s;
go

-- ## temporal 67 type_range_cache5_smallint
create sequence s as smallint start with 32757 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 68 type_getrange_smallint
create sequence s as smallint start with 32762 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 69 type_result_type_smallint
create sequence s as smallint;
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 70 type_default_int
create sequence s as int;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 71 type_maxstart_int
create sequence s as int start with 2147483646 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 72 type_minstart_desc_int
create sequence s as int start with -2147483647 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 73 type_cycle_int
create sequence s as int start with 2147483647 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 74 type_cycle_desc_int
create sequence s as int start with -2147483648 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 75 type_overmax_int
create sequence s as int start with 2147483648;
go

-- ## temporal 76 type_overmaxval_int
create sequence s as int maxvalue 2147483648;
go

-- ## temporal 77 type_undermin_int
create sequence s as int minvalue -2147483649;
go

-- ## temporal 78 type_incr_huge_int
create sequence s as int increment by 2147483647;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 79 type_incr_over_int
create sequence s as int increment by 2147483648;
go

-- ## temporal 80 type_incr_neg_huge_int
create sequence s as int increment by -2147483648 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 81 type_range_cache_int
create sequence s as int start with 2147483637;
select next value for s;
go

-- ## temporal 82 type_range_cache5_int
create sequence s as int start with 2147483637 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 83 type_getrange_int
create sequence s as int start with 2147483642 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 84 type_result_type_int
create sequence s as int;
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 85 type_default_bigint
create sequence s as bigint;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 86 type_maxstart_bigint
create sequence s as bigint start with 9223372036854775806 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 87 type_minstart_desc_bigint
create sequence s as bigint start with -9223372036854775807 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 88 type_cycle_bigint
create sequence s as bigint start with 9223372036854775807 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 89 type_cycle_desc_bigint
create sequence s as bigint start with -9223372036854775808 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 90 type_overmax_bigint
create sequence s as bigint start with 9223372036854775808;
go

-- ## temporal 91 type_overmaxval_bigint
create sequence s as bigint maxvalue 9223372036854775808;
go

-- ## temporal 92 type_undermin_bigint
create sequence s as bigint minvalue -9223372036854775809;
go

-- ## temporal 93 type_incr_huge_bigint
create sequence s as bigint increment by 9223372036854775807;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 94 type_incr_over_bigint
create sequence s as bigint increment by 9223372036854775808;
go

-- ## temporal 95 type_incr_neg_huge_bigint
create sequence s as bigint increment by -9223372036854775808 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 96 type_range_cache_bigint
create sequence s as bigint start with 9223372036854775797;
select next value for s;
go

-- ## temporal 97 type_range_cache5_bigint
create sequence s as bigint start with 9223372036854775797 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 98 type_getrange_bigint
create sequence s as bigint start with 9223372036854775802 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 99 type_result_type_bigint
create sequence s as bigint;
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 100 type_default_decimal38_0
create sequence s as decimal(38, 0);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 101 type_maxstart_decimal38_0
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999998 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 102 type_minstart_desc_decimal38_0
create sequence s as decimal(38, 0) start with -99999999999999999999999999999999999998 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 103 type_cycle_decimal38_0
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999999 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 104 type_cycle_desc_decimal38_0
create sequence s as decimal(38, 0) start with -99999999999999999999999999999999999999 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 105 type_overmax_decimal38_0
create sequence s as decimal(38, 0) start with 100000000000000000000000000000000000000;
go

-- ## temporal 106 type_overmaxval_decimal38_0
create sequence s as decimal(38, 0) maxvalue 100000000000000000000000000000000000000;
go

-- ## temporal 107 type_undermin_decimal38_0
create sequence s as decimal(38, 0) minvalue -100000000000000000000000000000000000000;
go

-- ## temporal 108 type_incr_huge_decimal38_0
create sequence s as decimal(38, 0) increment by 99999999999999999999999999999999999999;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 109 type_incr_over_decimal38_0
create sequence s as decimal(38, 0) increment by 100000000000000000000000000000000000000;
go

-- ## temporal 110 type_incr_neg_huge_decimal38_0
create sequence s as decimal(38, 0) increment by -99999999999999999999999999999999999999 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 111 type_range_cache_decimal38_0
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999989;
select next value for s;
go

-- ## temporal 112 type_range_cache5_decimal38_0
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999989 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 113 type_getrange_decimal38_0
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999994 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 114 type_result_type_decimal38_0
create sequence s as decimal(38, 0);
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 115 type_default_numeric5_0
create sequence s as numeric(5, 0);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 116 type_maxstart_numeric5_0
create sequence s as numeric(5, 0) start with 99998 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 117 type_minstart_desc_numeric5_0
create sequence s as numeric(5, 0) start with -99998 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 118 type_cycle_numeric5_0
create sequence s as numeric(5, 0) start with 99999 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 119 type_cycle_desc_numeric5_0
create sequence s as numeric(5, 0) start with -99999 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 120 type_overmax_numeric5_0
create sequence s as numeric(5, 0) start with 100000;
go

-- ## temporal 121 type_overmaxval_numeric5_0
create sequence s as numeric(5, 0) maxvalue 100000;
go

-- ## temporal 122 type_undermin_numeric5_0
create sequence s as numeric(5, 0) minvalue -100000;
go

-- ## temporal 123 type_incr_huge_numeric5_0
create sequence s as numeric(5, 0) increment by 99999;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 124 type_incr_over_numeric5_0
create sequence s as numeric(5, 0) increment by 100000;
go

-- ## temporal 125 type_incr_neg_huge_numeric5_0
create sequence s as numeric(5, 0) increment by -99999 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 126 type_range_cache_numeric5_0
create sequence s as numeric(5, 0) start with 99989;
select next value for s;
go

-- ## temporal 127 type_range_cache5_numeric5_0
create sequence s as numeric(5, 0) start with 99989 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 128 type_getrange_numeric5_0
create sequence s as numeric(5, 0) start with 99994 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 129 type_result_type_numeric5_0
create sequence s as numeric(5, 0);
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 130 type_default_decimal1_0
create sequence s as decimal(1, 0);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 131 type_maxstart_decimal1_0
create sequence s as decimal(1, 0) start with 8 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 132 type_minstart_desc_decimal1_0
create sequence s as decimal(1, 0) start with -8 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 133 type_cycle_decimal1_0
create sequence s as decimal(1, 0) start with 9 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 134 type_cycle_desc_decimal1_0
create sequence s as decimal(1, 0) start with -9 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 135 type_overmax_decimal1_0
create sequence s as decimal(1, 0) start with 10;
go

-- ## temporal 136 type_overmaxval_decimal1_0
create sequence s as decimal(1, 0) maxvalue 10;
go

-- ## temporal 137 type_undermin_decimal1_0
create sequence s as decimal(1, 0) minvalue -10;
go

-- ## temporal 138 type_incr_huge_decimal1_0
create sequence s as decimal(1, 0) increment by 9;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 139 type_incr_over_decimal1_0
create sequence s as decimal(1, 0) increment by 10;
go

-- ## temporal 140 type_incr_neg_huge_decimal1_0
create sequence s as decimal(1, 0) increment by -9 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 141 type_range_cache_decimal1_0
create sequence s as decimal(1, 0) start with -1;
select next value for s;
go

-- ## temporal 142 type_range_cache5_decimal1_0
create sequence s as decimal(1, 0) start with -1 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 143 type_getrange_decimal1_0
create sequence s as decimal(1, 0) start with 4 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 144 type_result_type_decimal1_0
create sequence s as decimal(1, 0);
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 145 type_default_decimal18_0
create sequence s as decimal(18, 0);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 146 type_maxstart_decimal18_0
create sequence s as decimal(18, 0) start with 999999999999999998 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 147 type_minstart_desc_decimal18_0
create sequence s as decimal(18, 0) start with -999999999999999998 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 148 type_cycle_decimal18_0
create sequence s as decimal(18, 0) start with 999999999999999999 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 149 type_cycle_desc_decimal18_0
create sequence s as decimal(18, 0) start with -999999999999999999 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 150 type_overmax_decimal18_0
create sequence s as decimal(18, 0) start with 1000000000000000000;
go

-- ## temporal 151 type_overmaxval_decimal18_0
create sequence s as decimal(18, 0) maxvalue 1000000000000000000;
go

-- ## temporal 152 type_undermin_decimal18_0
create sequence s as decimal(18, 0) minvalue -1000000000000000000;
go

-- ## temporal 153 type_incr_huge_decimal18_0
create sequence s as decimal(18, 0) increment by 999999999999999999;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 154 type_incr_over_decimal18_0
create sequence s as decimal(18, 0) increment by 1000000000000000000;
go

-- ## temporal 155 type_incr_neg_huge_decimal18_0
create sequence s as decimal(18, 0) increment by -999999999999999999 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 156 type_range_cache_decimal18_0
create sequence s as decimal(18, 0) start with 999999999999999989;
select next value for s;
go

-- ## temporal 157 type_range_cache5_decimal18_0
create sequence s as decimal(18, 0) start with 999999999999999989 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 158 type_getrange_decimal18_0
create sequence s as decimal(18, 0) start with 999999999999999994 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 159 type_result_type_decimal18_0
create sequence s as decimal(18, 0);
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 160 type_default_numeric19_0
create sequence s as numeric(19, 0);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 161 type_maxstart_numeric19_0
create sequence s as numeric(19, 0) start with 9999999999999999998 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 162 type_minstart_desc_numeric19_0
create sequence s as numeric(19, 0) start with -9999999999999999998 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 163 type_cycle_numeric19_0
create sequence s as numeric(19, 0) start with 9999999999999999999 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 164 type_cycle_desc_numeric19_0
create sequence s as numeric(19, 0) start with -9999999999999999999 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 165 type_overmax_numeric19_0
create sequence s as numeric(19, 0) start with 10000000000000000000;
go

-- ## temporal 166 type_overmaxval_numeric19_0
create sequence s as numeric(19, 0) maxvalue 10000000000000000000;
go

-- ## temporal 167 type_undermin_numeric19_0
create sequence s as numeric(19, 0) minvalue -10000000000000000000;
go

-- ## temporal 168 type_incr_huge_numeric19_0
create sequence s as numeric(19, 0) increment by 9999999999999999999;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 169 type_incr_over_numeric19_0
create sequence s as numeric(19, 0) increment by 10000000000000000000;
go

-- ## temporal 170 type_incr_neg_huge_numeric19_0
create sequence s as numeric(19, 0) increment by -9999999999999999999 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 171 type_range_cache_numeric19_0
create sequence s as numeric(19, 0) start with 9999999999999999989;
select next value for s;
go

-- ## temporal 172 type_range_cache5_numeric19_0
create sequence s as numeric(19, 0) start with 9999999999999999989 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 173 type_getrange_numeric19_0
create sequence s as numeric(19, 0) start with 9999999999999999994 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 174 type_result_type_numeric19_0
create sequence s as numeric(19, 0);
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 175 type_default_decimal29_0
create sequence s as decimal(29, 0);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 176 type_maxstart_decimal29_0
create sequence s as decimal(29, 0) start with 99999999999999999999999999998 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 177 type_minstart_desc_decimal29_0
create sequence s as decimal(29, 0) start with -99999999999999999999999999998 increment by -1 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 178 type_cycle_decimal29_0
create sequence s as decimal(29, 0) start with 99999999999999999999999999999 cycle no cache;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 179 type_cycle_desc_decimal29_0
create sequence s as decimal(29, 0) start with -99999999999999999999999999999 increment by -1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 180 type_overmax_decimal29_0
create sequence s as decimal(29, 0) start with 100000000000000000000000000000;
go

-- ## temporal 181 type_overmaxval_decimal29_0
create sequence s as decimal(29, 0) maxvalue 100000000000000000000000000000;
go

-- ## temporal 182 type_undermin_decimal29_0
create sequence s as decimal(29, 0) minvalue -100000000000000000000000000000;
go

-- ## temporal 183 type_incr_huge_decimal29_0
create sequence s as decimal(29, 0) increment by 99999999999999999999999999999;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 184 type_incr_over_decimal29_0
create sequence s as decimal(29, 0) increment by 100000000000000000000000000000;
go

-- ## temporal 185 type_incr_neg_huge_decimal29_0
create sequence s as decimal(29, 0) increment by -99999999999999999999999999999 cycle;
select next value for s;
select next value for s;
go

-- ## temporal 186 type_range_cache_decimal29_0
create sequence s as decimal(29, 0) start with 99999999999999999999999999989;
select next value for s;
go

-- ## temporal 187 type_range_cache5_decimal29_0
create sequence s as decimal(29, 0) start with 99999999999999999999999999989 cache 5;
select next value for s;
select next value for s;
go

-- ## temporal 188 type_getrange_decimal29_0
create sequence s as decimal(29, 0) start with 99999999999999999999999999994 no cache;
declare @f sql_variant, @l sql_variant, @c int, @inc sql_variant, @mn sql_variant, @mx sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output, @c output, @inc output, @mn output, @mx output;
select @f f, @l l, @c c, @inc i, @mn mn, @mx mx, sql_variant_property(@f, 'BaseType') bt;
exec sp_sequence_get_range 's', 10, @f output;
select @f;
go

-- ## temporal 189 type_result_type_decimal29_0
create sequence s as decimal(29, 0);
select sql_variant_property(next value for s, 'BaseType') bt, sql_variant_property(next value for s, 'Precision') p;
exec sp_describe_first_result_set N'select next value for s';
go

-- ## temporal 190 type_bad_float
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as float;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 191 type_bad_real
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as real;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 192 type_bad_decimal10_2
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as decimal(10, 2);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 193 type_bad_numeric5_1
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as numeric(5, 1);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 194 type_bad_money
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as money;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 195 type_bad_varchar10
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as varchar(10);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 196 type_bad_bit
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as bit;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 197 type_bad_datetime
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as datetime;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 198 type_bad_uniqueidentifier
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as uniqueidentifier;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 199 type_bad_sql_variant
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as sql_variant;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 200 type_bad_myint
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as myint;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 201 type_bad_mydec
create type myint from int;
create type mydec from decimal(10, 0);
go
create sequence s as mydec;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 202 opt00_start_with_5
create sequence s as int start with 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 203 opt01_start_with_5_increment_by_5
create sequence s as int start with 5 increment by 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 204 opt02_increment_by_m1
create sequence s as int increment by -1;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 205 opt03_increment_by_0
create sequence s as int increment by 0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 206 opt04_minvalue_10
create sequence s as int minvalue 10;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 207 opt05_maxvalue_10
create sequence s as int maxvalue 10;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 208 opt06_minvalue_10_maxvalue_5
create sequence s as int minvalue 10 maxvalue 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 209 opt07_minvalue_5_maxvalue_5
create sequence s as int minvalue 5 maxvalue 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 210 opt08_start_with_1_minvalue_5
create sequence s as int start with 1 minvalue 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 211 opt09_start_with_50_maxvalue_10
create sequence s as int start with 50 maxvalue 10;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 212 opt10_no_minvalue_no_maxvalue
create sequence s as int no minvalue no maxvalue;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 213 opt11_cycle
create sequence s as int cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 214 opt12_no_cycle
create sequence s as int no cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 215 opt13_cache
create sequence s as int cache;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 216 opt14_cache_1
create sequence s as int cache 1;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 217 opt15_cache_0
create sequence s as int cache 0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 218 opt16_cache_10
create sequence s as int cache 10;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 219 opt17_no_cache
create sequence s as int no cache;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 220 opt18_cache_m1
create sequence s as int cache -1;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 221 opt19_cache_2147483647
create sequence s as int cache 2147483647;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 222 opt20_cache_2147483648
create sequence s as int cache 2147483648;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 223 opt21_start_with_1_start_with_2
create sequence s as int start with 1 start with 2;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 224 opt22_cycle_no_cycle
create sequence s as int cycle no cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 225 opt23_increment_by_1_increment_by_2
create sequence s as int increment by 1 increment by 2;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 226 opt24_minvalue_1_no_minvalue
create sequence s as int minvalue 1 no minvalue;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 227 opt25_start_with_1_0
create sequence s as int start with 1.0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 228 opt26_start_with_1_5
create sequence s as int start with 1.5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 229 opt27_start_with__5_
create sequence s as int start with '5';
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 230 opt28_start_with_m5
create sequence s as int start with -5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 231 opt29_start_with_p5
create sequence s as int start with +5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 232 opt30_increment_by_3_0
create sequence s as int increment by 3.0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 233 opt31_start_with_0x05
create sequence s as int start with 0x05;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 234 opt32_start_with_null
create sequence s as int start with null;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 235 opt33_start_with__x
create sequence s as int start with @x;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 236 opt34_start_with__5_
create sequence s as int start with (5);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 237 opt35_start_with_1e2
create sequence s as int start with 1e2;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 238 opt36_minvalue_m5_maxvalue_5_cycle_increment_by_3_start_with_4
create sequence s as int minvalue -5 maxvalue 5 cycle increment by 3 start with 4;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 239 opt37_maxvalue_3_cycle
create sequence s as int maxvalue 3 cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 240 opt38_maxvalue_3_no_cycle
create sequence s as int maxvalue 3 no cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 241 opt39_minvalue_m3_increment_by_m1_cycle
create sequence s as int minvalue -3 increment by -1 cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 242 opt40_start_with_2_minvalue_1_maxvalue_3_cycle_cache_2
create sequence s as int start with 2 minvalue 1 maxvalue 3 cycle cache 2;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s a;
select next value for s b;
select next value for s c;
select next value for s d;
select next value for s e;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 243 opt_no_as
create sequence s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 244 opt_as_after
create sequence s start with 1 as int;
go

-- ## temporal 245 opt_comma
create sequence s as int, start with 1;
go

-- ## temporal 246 opt_cache_exact
create sequence s as tinyint start with 200 cache 55;
select next value for s;
go

-- ## temporal 247 opt_cache_exact2
create sequence s as tinyint start with 200 cache 56;
select next value for s;
go

-- ## temporal 248 opt_cache_exact3
create sequence s as tinyint start with 200 cache 57;
select next value for s;
go

-- ## temporal 249 opt_cache_default_near
create sequence s as tinyint start with 205;
select next value for s;
go

-- ## temporal 250 opt_cache_default_near2
create sequence s as tinyint start with 206;
select next value for s;
go

-- ## temporal 251 opt_cache_default_near3
create sequence s as tinyint start with 207;
select next value for s;
go

-- ## temporal 252 opt_cache_desc_near
create sequence s as tinyint start with 49 increment by -1;
select next value for s;
go

-- ## temporal 253 opt_cache_desc_near2
create sequence s as tinyint start with 50 increment by -1;
select next value for s;
go

-- ## temporal 254 opt_cache_incr
create sequence s as int start with 1 increment by 10 maxvalue 400 cache 40;
select next value for s;
go

-- ## temporal 255 opt_cache_incr2
create sequence s as int start with 1 increment by 10 maxvalue 400 cache 41;
select next value for s;
go

-- ## temporal 256 opt_cache_after_restart
create sequence s as tinyint;
select next value for s;
alter sequence s restart with 250;
select next value for s;
go

-- ## temporal 257 opt_cache_second_draw
create sequence s as tinyint start with 100;
select next value for s;
alter sequence s maxvalue 120;
select next value for s;
go

-- ## temporal 258 opt_cache_alter_maxval
create sequence s as tinyint start with 100 no cache;
alter sequence s cache 50 maxvalue 120;
select next value for s;
go

-- ## temporal 259 exhaust
create sequence s as int start with 1 maxvalue 2;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 260 exhaust_nocache
create sequence s as int start with 1 maxvalue 2 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 261 exhaust_restart
create sequence s as int start with 1 maxvalue 2 no cache;
select next value for s;
select next value for s;
select next value for s;
alter sequence s restart;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 262 exhaust_alter_max
create sequence s as int start with 1 maxvalue 2 no cache;
select next value for s;
select next value for s;
select next value for s;
alter sequence s maxvalue 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 263 exhaust_alter_cycle
create sequence s as int start with 1 maxvalue 2 no cache;
select next value for s;
select next value for s;
select next value for s;
alter sequence s cycle;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 264 exhaust_multirow
create sequence s as int start with 1 maxvalue 3 no cache;
create table t (a int);
insert t select next value for s from (values (1), (2), (3), (4)) v(x);
select * from t;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 265 exhaust_desc
create sequence s as int start with 2 increment by -1 minvalue 1 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 266 exhaust_incr_overshoot
create sequence s as int start with 1 increment by 5 maxvalue 8 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 267 cycle_incr_overshoot
create sequence s as int start with 1 increment by 5 minvalue 0 maxvalue 8 cycle no cache;
select next value for s;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 268 cycle_desc_overshoot
create sequence s as int start with 5 increment by -4 minvalue 0 maxvalue 8 cycle no cache;
select next value for s;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 269 cycle_start_not_min
create sequence s as int start with 3 minvalue 1 maxvalue 4 cycle no cache;
select next value for s from generate_series(1, 6) order by value;
go

-- ## temporal 270 alter_restart
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 271 alter_restart_with_100
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with 100;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 272 alter_restart_with_0
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with 0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 273 alter_restart_with__5
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with -5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 274 alter_restart_with_2147483648
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with 2147483648;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 275 alter_increment_by_10
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s increment by 10;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 276 alter_increment_by_0
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s increment by 0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 277 alter_minvalue_50
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s minvalue 50;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 278 alter_maxvalue_5
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s maxvalue 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 279 alter_minvalue_1_maxvalue_1000
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s minvalue 1 maxvalue 1000;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 280 alter_cycle
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 281 alter_no_cycle
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s no cycle;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 282 alter_cache_5
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s cache 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 283 alter_no_cache
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s no cache;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 284 alter_no_minvalue
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s no minvalue;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 285 alter_no_maxvalue
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s no maxvalue;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 286 alter_restart_with_7_increment_by_2
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with 7 increment by 2;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 287 alter_start_with_5
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s start with 5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 288 alter_as_bigint
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s as bigint;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 289 alter_restart_with_1_5
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with 1.5;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 290 alter_restart_with__x_
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart with 'x';
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 291 alter_empty
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s ;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 292 alter_restart_restart
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s restart restart;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 293 alter_maxvalue_0
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s maxvalue 0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 294 alter_minvalue_200
create sequence s as int start with 10 increment by 5 minvalue 0 maxvalue 1000 no cache;
select next value for s;
select next value for s;
alter sequence s minvalue 200;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 295 alter_missing
alter sequence nosuch restart;
go

-- ## temporal 296 alter_table_as_seq
create table s (a int);
alter sequence s restart;
go

-- ## temporal 297 alter_in_tran_rollback
create sequence s as int no cache;
select next value for s;
begin tran;
alter sequence s restart with 100;
rollback;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 298 alter_restart_cur_vs_min
create sequence s as int start with 5 minvalue 1 maxvalue 100 no cache;
select next value for s;
alter sequence s minvalue 10;
select next value for s;
go

-- ## temporal 299 alter_restart_outside
create sequence s as int start with 5 minvalue 1 maxvalue 100 no cache;
alter sequence s restart with 200;
go

-- ## temporal 300 alter_min_above_current
create sequence s as int start with 5 minvalue 1 maxvalue 100 no cache;
select next value for s;
alter sequence s minvalue 50;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 301 alter_max_below_current
create sequence s as int start with 50 minvalue 1 maxvalue 100 no cache;
select next value for s;
alter sequence s maxvalue 20;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 302 alter_max_below_start
create sequence s as int start with 50 minvalue 1 maxvalue 100 no cache;
alter sequence s maxvalue 20;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 303 alter_incr_sign_flip
create sequence s as int start with 50 minvalue 1 maxvalue 100 no cache;
select next value for s;
select next value for s;
alter sequence s increment by -1;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 304 alter_after_lastused_restart_none
create sequence s as int start with 10 no cache;
select next value for s;
alter sequence s increment by 3;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 305 cat_variant_types
create sequence s as smallint;
select sql_variant_property(start_value, 'BaseType') a, sql_variant_property(current_value, 'BaseType') b, sql_variant_property(minimum_value, 'BaseType') c, sql_variant_property(last_used_value, 'BaseType') d from sys.sequences;
select next value for s;
select sql_variant_property(last_used_value, 'BaseType') d from sys.sequences;
go

-- ## temporal 306 cat_objects
create sequence s;
select name, type, type_desc from sys.objects where name = 's';
select objectproperty(object_id('s'), 'IsUserTable') a, object_id('s', 'SO') - object_id('s') b, objectpropertyex(object_id('s'), 'BaseType') c;
go

-- ## temporal 307 cat_info_schema
create sequence s as int start with 3;
select * from information_schema.sequences;
go

-- ## temporal 308 cat_sp_help
create sequence s as int start with 3;
exec sp_help 's';
go

-- ## temporal 309 cat_allcols
select name, type_name(system_type_id) from sys.all_columns where object_id = object_id('sys.sequences') order by column_id;
go

-- ## temporal 310 cat_schema
create schema x;
go
create sequence x.s;
select schema_name(schema_id), name from sys.sequences;
select next value for x.s;
select next value for s;
go

-- ## temporal 311 cat_drop
create sequence s;
drop sequence s;
select count(*) from sys.sequences;
drop sequence s;
drop sequence if exists s;
create sequence a; create sequence b;
drop sequence a, b;
select count(*) from sys.sequences;
go

-- ## temporal 312 cat_drop_in_default
create sequence s;
create table t (a int default next value for s);
drop sequence s;
go

-- ## temporal 313 cat_drop_after_table
create sequence s;
create table t (a int default next value for s);
drop table t;
drop sequence s;
select count(*) from sys.sequences;
go

-- ## temporal 314 cat_name_collision
create table s (a int);
create sequence s;
go

-- ## temporal 315 cat_dup
create sequence s;
create sequence s;
go

-- ## temporal 316 cat_temp_seq
create sequence #s;
go

-- ## temporal 317 cat_create_in_tran_rollback
begin tran;
create sequence s;
select next value for s;
rollback;
select count(*) from sys.sequences;
go

-- ## temporal 318 cat_dependencies
create sequence s;
create table t (a int constraint df default next value for s);
select referenced_entity_name from sys.sql_expression_dependencies where referenced_id = object_id('s');
select object_name(referencing_id) from sys.sql_expression_dependencies where referenced_id = object_id('s');
go

-- ## temporal 319 cat_rename
create sequence s;
select next value for s;
exec sp_rename 's', 's2';
select next value for s2;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 320 cat_3part
create sequence s;
select next value for $(DB).dbo.s;
select next value for master.dbo.s;
go

-- ## temporal 321 cat_synonym
create sequence s;
create synonym sy for dbo.s;
select next value for sy;
go

-- ## temporal 322 cat_view_seq
create sequence s;
go
create view v as select 1 x;
go
select next value for v;
go

-- ## temporal 323 cat_missing
select next value for nosuch;
go

-- ## temporal 324 rollback_no_rewind
create sequence s as int no cache;
begin tran;
select next value for s;
select next value for s;
rollback;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 325 rollback_insert_no_rewind
create sequence s as int no cache;
create table t (a int);
begin tran;
insert t values (next value for s), (next value for s);
rollback;
insert t values (next value for s);
select * from t;
go

-- ## temporal 326 failed_insert_consumes
create sequence s as int no cache;
create table t (a int primary key, b int);
insert t values (1, next value for s);
insert t values (1, next value for s);
insert t values (2, next value for s);
select * from t order by a;
go

-- ## temporal 327 failed_check_consumes
create sequence s as int no cache;
create table t (a int check (a < 3));
insert t values (next value for s);
insert t values (next value for s);
insert t values (next value for s);
insert t values (next value for s);
select * from t;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 328 failed_conversion_consumes
create sequence s as int no cache;
create table t (a tinyint);
insert t values (next value for s * 1000);
select next value for s;
go

-- ## temporal 329 insert_select_order
create sequence s as int no cache;
create table src (k int, x varchar(5));
insert src values (3, 'c'), (1, 'a'), (2, 'b');
create table t (n int, x varchar(5));
insert t select next value for s over (order by k desc), x from src;
select * from t order by n;
go

-- ## temporal 330 insert_select_order_noover
create sequence s as int no cache;
create table src (k int primary key, x varchar(5));
insert src values (3, 'c'), (1, 'a'), (2, 'b');
create table t (n int, x varchar(5));
insert t select next value for s, x from src;
select * from t order by n;
go

-- ## temporal 331 insert_select_orderby
create sequence s as int no cache;
create table src (k int, x varchar(5));
insert src values (3, 'c'), (1, 'a'), (2, 'b');
create table t (n int, x varchar(5));
insert t select next value for s, x from src order by k;
go

-- ## temporal 332 over_orderby_select
create sequence s as int no cache;
create table src (k int, x varchar(5));
insert src values (3, 'c'), (1, 'a'), (2, 'b');
select next value for s over (order by x) n, x from src order by x;
select next value for s over (order by k desc) n, x from src order by n;
go

-- ## temporal 333 over_partition
create sequence s as int no cache;
select next value for s over (partition by x order by x) from (values (1)) v(x);
go

-- ## temporal 334 over_empty
create sequence s as int no cache;
select next value for s over () from (values (1)) v(x);
go

-- ## temporal 335 over_two_same
create sequence s as int no cache;
select next value for s over (order by x) a, next value for s over (order by x) b from (values (1), (2)) v(x) order by a;
go

-- ## temporal 336 over_two_diff
create sequence s as int no cache;
select next value for s over (order by x) a, next value for s over (order by x desc) b from (values (1), (2)) v(x);
go

-- ## temporal 337 over_two_seqs
create sequence s as int no cache;
create sequence s2 as int start with 100 no cache;
select x, next value for s over (order by x) a, next value for s2 over (order by x desc) b from (values (1), (2), (3)) v(x) order by x;
go

-- ## temporal 338 over_with_ties_desc
create sequence s as int no cache;
select x, next value for s over (order by x desc) a from (values (1), (2), (3)) v(x) order by x;
go

-- ## temporal 339 over_orderby_expr
create sequence s as int no cache;
select x, next value for s over (order by -x) a from (values (1), (2), (3)) v(x) order by x;
go

-- ## temporal 340 over_orderby_string_collation
create sequence s as int no cache;
select x, next value for s over (order by x collate Latin1_General_BIN) a from (values ('b'), ('A'), ('a')) v(x) order by a;
go

-- ## temporal 341 over_update
create sequence s as int no cache;
create table t (k int, n int);
insert t values (3, 0), (1, 0), (2, 0);
update t set n = next value for s over (order by k);
go

-- ## temporal 342 over_values
create sequence s as int no cache;
create table t (n int);
insert t values (next value for s over (order by (select 1)));
go

-- ## temporal 343 over_join
create sequence s as int no cache;
select a.x, b.y, next value for s over (order by a.x, b.y) n from (values (2), (1)) a(x) cross join (values ('b'), ('a')) b(y) order by n;
go

-- ## temporal 344 over_where_filter
create sequence s as int no cache;
select x, next value for s over (order by x) from (values (1), (2), (3), (4)) v(x) where x % 2 = 0 order by x;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 345 per_row_same_value
create sequence s as int no cache;
select next value for s a, next value for s b, next value for s + 1 c from (values (1), (2)) v(x);
go

-- ## temporal 346 per_row_two_seqs
create sequence s as int no cache;
create sequence s2 as int no cache;
select next value for s a, next value for s2 b, next value for dbo.s c from (values (1), (2)) v(x);
go

-- ## temporal 347 values_multi
create sequence s as int no cache;
create table t (a int, b int);
insert t values (next value for s, next value for s), (next value for s, 0), (0, next value for s);
select * from t;
go

-- ## temporal 348 default_and_values
create sequence s as int no cache;
create table t (a int default next value for s, b int);
insert t (b) values (next value for s);
insert t (b) values (5);
insert t default values;
select * from t;
go

-- ## temporal 349 default_multi_values
create sequence s as int no cache;
create table t (a int default next value for s, b int);
insert t (b) values (next value for s), (next value for s);
go

-- ## temporal 350 default_multi_values_listed
create sequence s as int no cache;
create table t (a int default next value for s, b int);
insert t (a, b) values (default, next value for s), (default, next value for s);
select * from t;
go

-- ## temporal 351 default_select
create sequence s as int no cache;
create table t (a int default next value for s, b int);
insert t (b) select x from (values (1), (2), (3)) v(x);
select * from t order by a;
go

-- ## temporal 352 default_select_and_ref
create sequence s as int no cache;
create table t (a int default next value for s, b int);
insert t (b) select next value for s from (values (1), (2)) v(x);
select * from t order by a;
go

-- ## temporal 353 default_two_cols
create sequence s as int no cache;
create table t (a int default next value for s, b int default next value for s, c int);
insert t (c) values (1);
insert t (c) select 2;
select * from t;
go

-- ## temporal 354 default_expr
create sequence s as int no cache;
create table t (a int default (next value for s) * 10, c int);
insert t (c) values (1);
insert t (c) values (2), (3);
select * from t;
go

-- ## temporal 355 default_merge
create sequence s as int no cache;
create table t (id int, a int default next value for s);
merge t d using (values (1), (2)) v(id) on d.id = v.id when not matched then insert (id) values (v.id);
select * from t order by id;
go

-- ## temporal 356 default_table_type
create sequence s as int no cache;
create type tt as table (a int default next value for s);
go

-- ## temporal 357 default_tablevar
create sequence s as int no cache;
declare @t table (a int default next value for s, b int);
insert @t (b) values (1);
select * from @t;
go

-- ## temporal 358 default_temp
create sequence s as int no cache;
create table #t (a int default next value for s, b int);
insert #t (b) values (1);
select * from #t;
go

-- ## temporal 359 default_alter_add
create sequence s as int no cache;
create table t (b int);
insert t values (1), (2);
alter table t add a int not null default next value for s;
select * from t order by a;
go

-- ## temporal 360 default_alter_add_with_values
create sequence s as int no cache;
create table t (b int);
insert t values (1), (2);
alter table t add a int null default next value for s with values;
select * from t order by a;
go

-- ## temporal 361 default_type_mismatch
create sequence s as bigint start with 3000000000 no cache;
create table t (a int default next value for s);
insert t default values;
go

-- ## temporal 362 default_tinyint_col
create sequence s as int start with 300 no cache;
create table t (a tinyint default next value for s);
insert t default values;
select * from t;
go

-- ## temporal 363 default_string_col
create sequence s as int no cache;
create table t (a varchar(10) default next value for s);
insert t default values;
select * from t;
go

-- ## temporal 364 assign_var
create sequence s as int no cache;
declare @a int = next value for s, @b int;
set @b = next value for s;
select @a, @b;
select @a = next value for s, @b = next value for s;
select @a, @b;
go

-- ## temporal 365 assign_var_from_rows
create sequence s as int no cache;
declare @a int;
select @a = next value for s from (values (1), (2), (3)) v(x);
select @a;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 366 if_condition
create sequence s as int start with 1 no cache;
if next value for s = 1 select 'one';
while next value for s < 4 print 'w';
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 367 exec_arg
create sequence s as int no cache;
go
create procedure p @a int as select @a;
go
exec p next value for s;
go

-- ## temporal 368 func_arg
create sequence s as int no cache;
select abs(next value for s), cast(next value for s as varchar(10)), next value for s * 2;
go

-- ## temporal 369 choose_arg
create sequence s as int no cache;
select choose(2, next value for s, next value for s + 10);
go

-- ## temporal 370 in_return_proc
create sequence s as int no cache;
go
create procedure p as return next value for s;
go
declare @r int; exec @r = p; select @r; exec @r = p; select @r;
go

-- ## temporal 371 in_select_into
create sequence s as int no cache;
select next value for s n, x into t from (values (1), (2)) v(x);
select * from t order by n;
select type_name(system_type_id), is_nullable from sys.columns where object_id = object_id('t') and name = 'n';
go

-- ## temporal 372 in_output
create sequence s as int no cache;
create table t (a int);
insert t output next value for s values (1);
go

-- ## temporal 373 in_update_set
create sequence s as int no cache;
create table t (k int, n int);
insert t values (1, 0), (2, 0);
update t set n = next value for s;
select * from t order by k;
go

-- ## temporal 374 in_update_two_cols
create sequence s as int no cache;
create table t (k int, n int, m int);
insert t values (1, 0, 0), (2, 0, 0);
update t set n = next value for s, m = next value for s;
select * from t order by k;
go

-- ## temporal 375 in_update_where
create sequence s as int no cache;
create table t (k int, n int);
update t set n = 1 where k = next value for s;
go

-- ## temporal 376 in_delete_where
create sequence s as int no cache;
create table t (k int);
delete t where k = next value for s;
go

-- ## temporal 377 in_merge_update
create sequence s as int no cache;
create table t (k int, n int);
insert t values (1, 0);
merge t d using (values (1)) v(k) on d.k = v.k when matched then update set n = next value for s;
go

-- ## temporal 378 in_merge_insert
create sequence s as int no cache;
create table t (k int, n int);
merge t d using (values (1)) v(k) on d.k = v.k when not matched then insert values (v.k, next value for s);
go

-- ## temporal 379 in_check
create sequence s as int no cache;
create table t (a int check (a > next value for s));
go

-- ## temporal 380 in_computed
create sequence s as int no cache;
create table t (a int, b as next value for s);
go

-- ## temporal 381 in_view
create sequence s as int no cache;
go
create view v as select next value for s n;
go

-- ## temporal 382 in_func
create sequence s as int no cache;
go
create function f() returns int as begin return next value for s; end;
go

-- ## temporal 383 in_tvf
create sequence s as int no cache;
go
create function f() returns table as return select next value for s n;
go

-- ## temporal 384 in_proc
create sequence s as int no cache;
go
create procedure p as select next value for s n;
go
exec p; exec p;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 385 in_trigger
create sequence s as int no cache;
create table t (a int);
create table l (n int);
go
create trigger tr on t after insert as insert l select next value for s from inserted;
go
insert t values (1), (2);
select * from l order by n;
go

-- ## temporal 386 in_subquery
create sequence s as int no cache;
select (select next value for s);
go

-- ## temporal 387 in_derived
create sequence s as int no cache;
select * from (select next value for s n) d;
go

-- ## temporal 388 in_cte
create sequence s as int no cache;
with c as (select next value for s n) select * from c;
go

-- ## temporal 389 in_exists
create sequence s as int no cache;
select 1 where exists (select next value for s);
go

-- ## temporal 390 in_where
create sequence s as int no cache;
select 1 x where next value for s > 0;
go

-- ## temporal 391 in_groupby
create sequence s as int no cache;
select count(*) from (values (1)) v(x) group by next value for s;
go

-- ## temporal 392 in_having
create sequence s as int no cache;
select count(*) from (values (1)) v(x) having count(*) < next value for s;
go

-- ## temporal 393 in_orderby
create sequence s as int no cache;
select x from (values (1)) v(x) order by next value for s;
go

-- ## temporal 394 in_select_with_orderby
create sequence s as int no cache;
select next value for s, x from (values (1)) v(x) order by x;
go

-- ## temporal 395 in_top
create sequence s as int no cache;
select top (next value for s) x from (values (1)) v(x);
go

-- ## temporal 396 in_select_with_top
create sequence s as int no cache;
select top 1 next value for s from (values (1)) v(x);
go

-- ## temporal 397 in_select_with_offset
create sequence s as int no cache;
select next value for s over (order by x) from (values (1)) v(x) order by x offset 0 rows;
go

-- ## temporal 398 in_distinct
create sequence s as int no cache;
select distinct next value for s from (values (1)) v(x);
go

-- ## temporal 399 in_union
create sequence s as int no cache;
select next value for s union all select 1;
go

-- ## temporal 400 in_union_second
create sequence s as int no cache;
select 1 union all select next value for s;
go

-- ## temporal 401 in_aggregate
create sequence s as int no cache;
select max(next value for s) from (values (1)) v(x);
go

-- ## temporal 402 in_window_agg
create sequence s as int no cache;
select sum(next value for s) over () from (values (1)) v(x);
go

-- ## temporal 403 in_case
create sequence s as int no cache;
select case when 1 = 1 then next value for s end;
go

-- ## temporal 404 in_iif
create sequence s as int no cache;
select iif(1 = 1, next value for s, 0);
go

-- ## temporal 405 in_coalesce
create sequence s as int no cache;
select coalesce(next value for s, 0);
go

-- ## temporal 406 in_isnull
create sequence s as int no cache;
select isnull(next value for s, 0);
go

-- ## temporal 407 in_print
create sequence s as int no cache;
print next value for s;
go

-- ## temporal 408 in_join_on
create sequence s as int no cache;
select 1 from (values (1)) a(x) join (values (1)) b(y) on a.x = next value for s;
go

-- ## temporal 409 in_apply
create sequence s as int no cache;
select * from (values (1)) a(x) cross apply (select next value for s n) b;
go

-- ## temporal 410 in_set_rowcount
create sequence s as int no cache;
set rowcount 1;
select next value for s from (values (1), (2)) v(x);
set rowcount 0;
go

-- ## temporal 411 in_raiserror
create sequence s as int no cache;
declare @n int = next value for s;
raiserror('%d', 10, 1, @n);
go

-- ## temporal 412 in_waitfor_like
create sequence s as int no cache;
select next value for s from (values (1)) v(x) for json path;
go

-- ## temporal 413 in_for_xml
create sequence s as int no cache;
select next value for s n from (values (1), (2)) v(x) for xml raw;
go

-- ## temporal 414 in_insert_exec
create sequence s as int no cache;
create table t (a int);
insert t exec ('select next value for s');
select * from t;
go

-- ## temporal 415 in_cursor
create sequence s as int no cache;
declare c cursor for select next value for s from (values (1), (2)) v(x); open c; fetch c; fetch c; close c; deallocate c;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 416 in_dynamic
create sequence s as int no cache;
exec ('select next value for s');
exec sp_executesql N'select next value for s';
go

-- ## temporal 417 in_case_else_arm
create sequence s as int no cache;
select case 1 when 2 then 0 else next value for s end;
go

-- ## temporal 418 in_values_derived
create sequence s as int no cache;
select * from (values (next value for s)) v(n);
go

-- ## temporal 419 in_string_agg
create sequence s as int no cache;
select string_agg(next value for s, ',') from (values (1)) v(x);
go

-- ## temporal 420 in_generate_series
create sequence s as int no cache;
select value, next value for s from generate_series(1, 3) order by value;
go

-- ## temporal 421 in_generate_series_noorder
create sequence s as int no cache;
select next value for s n from generate_series(1, 3);
go

-- ## temporal 422 in_cross_join_rows
create sequence s as int no cache;
select count(distinct n), max(n) from (select next value for s n from (values (1), (2)) a(x) cross join (values (1), (2), (3)) b(y)) d;
go

-- ## temporal 423 getrange_basic
create sequence s as int start with 1 increment by 1 no cache;
declare @f sql_variant, @l sql_variant, @c int;
exec sp_sequence_get_range @sequence_name = N's', @range_size = 5, @range_first_value = @f output, @range_last_value = @l output, @range_cycle_count = @c output;
select @f f, @l l, @c c;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 424 getrange_cycle
create sequence s as int start with 1 minvalue 1 maxvalue 5 cycle no cache;
declare @f sql_variant, @l sql_variant, @c int;
exec sp_sequence_get_range 's', 12, @f output, @l output, @c output;
select @f f, @l l, @c c;
select next value for s;
go

-- ## temporal 425 getrange_exhaust
create sequence s as int start with 1 minvalue 1 maxvalue 5 no cache;
declare @f sql_variant;
exec sp_sequence_get_range 's', 6, @f output;
select @f;
exec sp_sequence_get_range 's', 5, @f output;
select @f;
exec sp_sequence_get_range 's', 1, @f output;
go

-- ## temporal 426 getrange_zero
create sequence s as int no cache;
declare @f sql_variant;
exec sp_sequence_get_range 's', 0, @f output;
go

-- ## temporal 427 getrange_negative
create sequence s as int no cache;
declare @f sql_variant;
exec sp_sequence_get_range 's', -1, @f output;
go

-- ## temporal 428 getrange_missing
declare @f sql_variant;
exec sp_sequence_get_range 'nosuch', 1, @f output;
go

-- ## temporal 429 getrange_noout
create sequence s as int no cache;
exec sp_sequence_get_range 's', 3;
select next value for s;
go

-- ## temporal 430 getrange_desc
create sequence s as int start with 10 increment by -2 no cache;
declare @f sql_variant, @l sql_variant;
exec sp_sequence_get_range 's', 3, @f output, @l output;
select @f, @l;
select next value for s;
go

-- ## temporal 431 getrange_bigint_size
create sequence s as bigint no cache;
declare @f sql_variant, @l sql_variant;
exec sp_sequence_get_range 's', 3000000000, @f output, @l output;
select @f, @l;
go

-- ## temporal 432 getrange_tran_rollback
create sequence s as int no cache;
declare @f sql_variant;
begin tran;
exec sp_sequence_get_range 's', 5, @f output;
rollback;
select next value for s;
go

-- ## temporal 433 getrange_schema_name
create schema x;
go
create sequence x.s as int no cache;
declare @f sql_variant;
exec sp_sequence_get_range 'x.s', 2, @f output;
select @f;
exec sp_sequence_get_range '[x].[s]', 2, @f output;
select @f;
go

-- ## temporal 434 getrange_lastused
create sequence s as int start with 1 no cache;
declare @f sql_variant;
exec sp_sequence_get_range 's', 4, @f output;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 435 getrange_exhausted_then_restart
create sequence s as int start with 1 maxvalue 3 no cache;
declare @f sql_variant;
exec sp_sequence_get_range 's', 3, @f output;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
select next value for s;
go

-- ## temporal 436 getrange_params_named_wrong
create sequence s as int no cache;
exec sp_sequence_get_range @sequence_name = 's', @range_size = 1, @foo = 1;
go

-- ## temporal 437 getrange_int_var
create sequence s as int no cache;
declare @f int;
exec sp_sequence_get_range 's', 3, @f output;
select @f;
go

-- ## temporal 438 getrange_tinyint_overflow_cycle
create sequence s as tinyint start with 250 cycle no cache;
declare @f sql_variant, @l sql_variant, @c int;
exec sp_sequence_get_range 's', 20, @f output, @l output, @c output;
select @f, @l, @c;
go

-- ## temporal 439 getrange_decimal
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999990 no cache;
declare @f sql_variant, @l sql_variant;
exec sp_sequence_get_range 's', 5, @f output, @l output;
select @f, @l;
go

-- ## temporal 440 next_bigint_vs_int_var
create sequence s as bigint start with 3000000000 no cache;
declare @a int;
set @a = next value for s;
go

-- ## temporal 441 decimal_arith
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999998 no cache;
select next value for s + 1;
select next value for s;
select next value for s;
go

-- ## temporal 442 decimal_incr
create sequence s as decimal(38, 0) start with 1 increment by 10000000000000000000000000000000000000 no cache;
select next value for s;
select next value for s;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 443 decimal_cycle_wrap
create sequence s as decimal(38, 0) start with 99999999999999999999999999999999999999 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 444 numeric_p_odd
create sequence s as numeric(3, 0) start with 998 no cache;
select next value for s;
select next value for s;
select next value for s;
go

-- ## temporal 445 decimal_default_precision
create sequence s as decimal;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 446 numeric_default_precision
create sequence s as numeric;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 447 decimal_p_only
create sequence s as decimal(10);
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 448 start_decimal_literal_on_int
create sequence s as int start with 5.0;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 449 start_huge_literal
create sequence s as decimal(38, 0) start with 123456789012345678901234567890123456789;
go

-- ## temporal 450 incr_bigint_literal_on_tinyint
create sequence s as tinyint increment by 300;
go

-- ## temporal 451 min_eq_max_nocycle
create sequence s as int minvalue 1 maxvalue 1 no cache;
select next value for s;
select next value for s;
go

-- ## temporal 452 min_eq_max_cycle
create sequence s as int minvalue 1 maxvalue 1 cycle no cache;
select next value for s;
select next value for s;
go

-- ## temporal 453 concurrent_like_two_stmts
create sequence s as int no cache;
create table t (a int, b int);
insert t select next value for s, x from (values (1), (2)) v(x);
insert t select next value for s, x from (values (3), (4)) v(x);
select * from t order by a;
go

-- ## temporal 454 seq_in_identity_table
create sequence s as int no cache;
create table t (id int identity, a int default next value for s);
insert t default values;
insert t default values;
select * from t;
go

-- ## temporal 455 seq_name_qualified_in_default
create schema x;
go
create sequence x.s as int no cache;
create table t (a int default next value for x.s);
insert t default values;
select * from t;
go

-- ## temporal 456 seq_owner_schema_drop
create schema x;
go
create sequence x.s;
drop schema x;
go

-- ## temporal 457 seq_create_proc_body
create procedure p as create sequence s; select next value for s;
go
exec p;
exec p;
go

-- ## temporal 458 seq_create_alter_same_batch
create sequence s as int no cache;
alter sequence s restart with 50;
select next value for s;
go

-- ## temporal 459 seq_create_and_use_tinyint_default_start
create sequence s as tinyint;
select next value for s;
go

-- ## temporal 460 seq_create_and_use_smallint_default_start
create sequence s as smallint;
select next value for s;
go

-- ## temporal 461 seq_desc_default_start
create sequence s as int increment by -1;
select next value for s;
select name, type_name(system_type_id) ty, start_value, increment, minimum_value, maximum_value, is_cycling, is_cached, cache_size, current_value, last_used_value, is_exhausted, precision, scale from sys.sequences order by name;
go

-- ## temporal 462 seq_desc_default_start_tinyint
create sequence s as tinyint increment by -1;
select next value for s;
go

-- ## temporal 463 seq_alter_type
create sequence s as int;
alter sequence s as bigint;
go

-- ## temporal 464 seq_next_value_for_spaces
create sequence s as int no cache;
select next   value
for s;
go

-- ## temporal 465 seq_next_value_keyword_case
create sequence s as int no cache;
select NeXt VaLuE fOr s;
go

-- ## temporal 466 seq_next_value_bracketed
create sequence [s s] as int no cache;
select next value for [s s];
go

-- ## temporal 467 seq_next_value_var
create sequence s as int no cache;
declare @n sysname = 's';
select next value for @n;
go

-- ## temporal 468 seq_next_value_missing_for
create sequence s as int no cache;
select next value s;
go

-- ## temporal 469 systables
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type, temporal_type_desc, case when history_table_id = object_id('t_h') then 'h' when history_table_id is null then 'null' else '?' end hid from sys.tables order by name;
go

-- ## temporal 470 systables_off
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
select name, temporal_type, temporal_type_desc, history_table_id from sys.tables order by name;
go

-- ## temporal 471 systables_period_only
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
select name, temporal_type_desc from sys.tables;
go

-- ## temporal 472 sysperiods
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select p.name, p.period_type, p.period_type_desc, object_name(p.object_id) o, p.start_column_id, p.end_column_id from sys.periods p;
go

-- ## temporal 473 sysperiods_cols_mid
create table t (s datetime2 generated always as row start not null, id int primary key, e datetime2 generated always as row end not null, x int, period for system_time (s, e)) with (system_versioning = on);
select start_column_id, end_column_id from sys.periods;
go

-- ## temporal 474 sysperiods_offperiod
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
select count(*) from sys.periods;
go

-- ## temporal 475 syscolumns_gen
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select object_name(object_id) o, name, generated_always_type, generated_always_type_desc, is_hidden from sys.columns where object_id in (object_id('t'), object_id('t_h')) order by o, column_id;
go

-- ## temporal 476 sysallcolumns_gen
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, generated_always_type from sys.all_columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 477 objectproperty
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select objectproperty(object_id('t'), 'TableTemporalType') a, objectproperty(object_id('t_h'), 'TableTemporalType') b, objectpropertyex(object_id('t'), 'TableTemporalType') c, objectproperty(object_id('t'), 'TableHasClustIndex') d, objectproperty(object_id('t_h'), 'TableHasClustIndex') e;
go

-- ## temporal 478 columnproperty
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select columnproperty(object_id('t'), 'ValidFrom', 'GeneratedAlwaysType') a, columnproperty(object_id('t'), 'ValidTo', 'GeneratedAlwaysType') b, columnproperty(object_id('t'), 'ValidTo', 'IsHidden') c, columnproperty(object_id('t'), 'v', 'IsHidden') d, columnproperty(object_id('t_h'), 'ValidTo', 'IsHidden') e;
go

-- ## temporal 479 infoschema_columns
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select table_name, column_name, data_type, is_nullable, datetime_precision from information_schema.columns where table_name in ('t', 't_h') order by table_name, ordinal_position;
go

-- ## temporal 480 infoschema_tables
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select table_name, table_type from information_schema.tables order by table_name;
go

-- ## temporal 481 sp_help_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_help 't';
go

-- ## temporal 482 sp_columns_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_columns 't';
go

-- ## temporal 483 sys_objects
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, type, type_desc from sys.objects where is_ms_shipped = 0 order by name;
go

-- ## temporal 484 sys_dm_db_partition
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1), (2);
waitfor delay '00:00:00.050';
update t set v = 1;
select object_name(object_id) o, sum(row_count) from sys.dm_db_partition_stats where object_id in (object_id('t'), object_id('t_h')) group by object_id order by o;
go

-- ## temporal 485 sp_describe_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_describe_first_result_set N'select * from t for system_time all';
go

-- ## temporal 486 sp_describe_hidden
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_describe_first_result_set N'select id, ValidFrom from t';
go

-- ## temporal 487 sys_stats_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select s.name, s.auto_created from sys.stats s where object_id = object_id('t_h');
go

-- ## temporal 488 object_definition_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select object_definition(object_id('t'));
go

-- ## temporal 489 sys_sql_expression_deps
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id from dbo.t for system_time all;
go
select referenced_entity_name from sys.sql_expression_dependencies where referencing_id = object_id('vt');
go

-- ## temporal 490 history_id_after_rename
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_rename 't_h', 'hh';
select object_name(history_table_id) from sys.tables where name = 't';
go

-- ## temporal 491 is_memory_optimized_cols
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, is_memory_optimized, is_remote_data_archive_enabled, is_external, is_node, is_edge, ledger_type_desc from sys.tables order by name;
go

-- ## temporal 492 temporal_type_desc_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table x (a int);
select temporal_type_desc, count(*) from sys.tables group by temporal_type_desc order by 1;
go

-- ## temporal 493 periodtype_datetime2
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 494 periodtype_datetime
create table t (id int primary key, s datetime generated always as row start not null, e datetime generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 495 periodtype_date
create table t (id int primary key, s date generated always as row start not null, e date generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 496 periodtype_datetimeoffset
create table t (id int primary key, s datetimeoffset generated always as row start not null, e datetimeoffset generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 497 periodtype_smalldatetime
create table t (id int primary key, s smalldatetime generated always as row start not null, e smalldatetime generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 498 periodtype_int
create table t (id int primary key, s int generated always as row start not null, e int generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 499 periodtype_datetime2-0-
create table t (id int primary key, s datetime2(0) generated always as row start not null, e datetime2(0) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 500 periodtype_datetimeoffset-0-
create table t (id int primary key, s datetimeoffset(0) generated always as row start not null, e datetimeoffset(0) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 501 periodtype_datetime2-3-
create table t (id int primary key, s datetime2(3) generated always as row start not null, e datetime2(3) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 502 periodtype_datetimeoffset-3-
create table t (id int primary key, s datetimeoffset(3) generated always as row start not null, e datetimeoffset(3) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 503 periodtype_datetime2-7-
create table t (id int primary key, s datetime2(7) generated always as row start not null, e datetime2(7) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 504 periodtype_datetimeoffset-7-
create table t (id int primary key, s datetimeoffset(7) generated always as row start not null, e datetimeoffset(7) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select name, temporal_type_desc from sys.tables order by name;
select c.name, type_name(c.system_type_id) ty, c.scale, c.generated_always_type_desc from sys.columns c where object_id = object_id('t') order by column_id;
go

-- ## temporal 505 periodmix_datetime2-7-_datetime2-3-
create table t (id int primary key, s datetime2(7) generated always as row start not null, e datetime2(3) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
select count(*) from sys.periods;
go

-- ## temporal 506 periodmix_datetime2-3-_datetime2-7-
create table t (id int primary key, s datetime2(3) generated always as row start not null, e datetime2(7) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
select count(*) from sys.periods;
go

-- ## temporal 507 periodmix_datetime2-0-_datetime2-0-
create table t (id int primary key, s datetime2(0) generated always as row start not null, e datetime2(0) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
select count(*) from sys.periods;
go

-- ## temporal 508 periodnull_start_null
create table t (id int primary key, s datetime2 generated always as row start null, e datetime2 generated always as row end not null, period for system_time (s, e));
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 509 periodnull_end_null
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end null, period for system_time (s, e));
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 510 periodnull_start_notnull
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 511 periodnull_start_
create table t (id int primary key, s datetime2 generated always as row start , e datetime2 generated always as row end not null, period for system_time (s, e));
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 512 periodnull_end_
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end , period for system_time (s, e));
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 513 perioddecl_swapped
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (e, s));
select count(*) n from sys.periods;
go

-- ## temporal 514 perioddecl_same
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, s));
select count(*) n from sys.periods;
go

-- ## temporal 515 perioddecl_missing
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, x));
select count(*) n from sys.periods;
go

-- ## temporal 516 perioddecl_nonperiod
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (id, e));
select count(*) n from sys.periods;
go

-- ## temporal 517 perioddecl_twice
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e), period for system_time (s, e));
select count(*) n from sys.periods;
go

-- ## temporal 518 perioddecl_none
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null);
select count(*) n from sys.periods;
go

-- ## temporal 519 perioddecl_app_time
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for application_time (s, e));
select count(*) n from sys.periods;
go

-- ## temporal 520 two_starts
create table t (id int primary key, s datetime2 generated always as row start not null, s2 datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 521 two_ends
create table t (id int primary key, s datetime2 generated always as row start not null, e2 datetime2 generated always as row end not null, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 522 period_only_no_generated
create table t (id int primary key, s datetime2 not null, e datetime2 not null, period for system_time (s, e));
go

-- ## temporal 523 period_plain_cols_sv
create table t (id int primary key, s datetime2 not null, e datetime2 not null, period for system_time (s, e)) with (system_versioning = on);
go

-- ## temporal 524 period_default_on_col
create table t (id int primary key, s datetime2 generated always as row start not null default sysutcdatetime(), e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 525 period_identity
create table t (id int primary key, s datetime2 generated always as row start not null identity, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 526 period_computed
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, x as datediff(day, s, e), period for system_time (s, e)) with (system_versioning = on);
insert t (id) values (1); select id, case when x > 0 then 1 else 0 end from t;
go

-- ## temporal 527 period_computed_persisted
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, x as year(e) persisted, period for system_time (s, e)) with (system_versioning = on);
insert t (id) values (1); select id, x from t; select x from t_h;
go

-- ## temporal 528 period_check_constraint
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null check (e > '2000-01-01'), period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
insert t (id) values (1); select count(*) from t;
go

-- ## temporal 529 period_unique
create table t (id int primary key, s datetime2 generated always as row start not null unique, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
insert t (id) values (1); select count(*) from t;
go

-- ## temporal 530 period_in_pk
create table t (id int not null, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e), primary key (id, s)) with (system_versioning = on (history_table = dbo.th));
select count(*) from sys.tables where temporal_type = 2;
go

-- ## temporal 531 period_collate
create table t (id int primary key, s datetime2 generated always as row start collate Latin1_General_CI_AS not null, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 532 period_sparse
create table t (id int primary key, s datetime2 generated always as row start sparse not null, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 533 generated_start_after_null
create table t (id int primary key, s datetime2 not null generated always as row start, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 534 generated_hidden_before
create table t (id int primary key, s datetime2 hidden generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 535 generated_txid
create table t (id int primary key, tx bigint generated always as transaction_id start hidden not null, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 536 generated_seq
create table t (id int primary key, q bigint generated always as sequence_number start hidden not null, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 537 no_pk_sv
create table t (id int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 538 no_pk_sv_named
create table t (id int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 539 sv_off_create
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = off);
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 540 sv_on_noperiod
create table t (id int primary key) with (system_versioning = on);
go

-- ## temporal 541 sv_on_noperiod_named
create table t (id int primary key) with (system_versioning = on (history_table = dbo.th));
go

-- ## temporal 542 sv_history_unqualified
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = th));
select name from sys.tables order by name;
go

-- ## temporal 543 sv_history_3part
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = $(DB).dbo.th));
select name from sys.tables order by name;
go

-- ## temporal 544 sv_history_badschema
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = nosuch.th));
select name from sys.tables order by name;
go

-- ## temporal 545 sv_history_otherschema
create schema h;
go
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = h.th));
select schema_name(schema_id) s, name, temporal_type from sys.tables order by name;
go

-- ## temporal 546 sv_history_selfname
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.t));
go

-- ## temporal 547 sv_history_bracket
create table [my t] (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.[my t hist]));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 548 sv_history_existing_view
create view th as select 1 x;
go
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
go

-- ## temporal 549 sv_history_tempname
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = #th));
go

-- ## temporal 550 sv_temp_table
create table #t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
go

-- ## temporal 551 sv_temp_period_only
create table #t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
insert #t (id) values (1); select count(*) from #t;
go

-- ## temporal 552 sv_tablevar
declare @t table (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
go

-- ## temporal 553 anon_history_name
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on);
select left(name, 25) p, case when name = 'MSSQL_TemporalHistoryFor_' + cast(object_id('t') as varchar(20)) then 1 else 0 end ok, temporal_type from sys.tables where temporal_type = 1;
go

-- ## temporal 554 anon_history_schema
create schema app;
go
create table app.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on);
select schema_name(schema_id) s, left(name, 25) p from sys.tables where temporal_type = 1;
go

-- ## temporal 555 anon_history_index
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on);
select left(i.name, 28) n, i.type_desc, i.is_unique from sys.indexes i join sys.tables t on t.object_id = i.object_id where t.temporal_type = 1;
select c.name, ic.key_ordinal, ic.is_descending_key from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id join sys.tables t on t.object_id = ic.object_id where t.temporal_type = 1 order by ic.key_ordinal;
go

-- ## temporal 556 named_history_index
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select i.name, i.type_desc, i.is_unique, i.index_id from sys.indexes i where object_id = object_id('t_h');
exec sp_helpindex 't_h';
go

-- ## temporal 557 named_history_columns
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, x nvarchar(max) null, y decimal(9,2) not null default 1, z int identity(1,1), ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select c.name, type_name(c.user_type_id) ty, c.max_length, c.is_nullable, c.is_identity, c.generated_always_type, c.is_hidden from sys.columns c where object_id = object_id('t_h') order by column_id;
select count(*) from sys.default_constraints where parent_object_id = object_id('t_h');
go

-- ## temporal 558 history_rowguid
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, g uniqueidentifier rowguidcol not null default newid(), ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, is_rowguidcol from sys.columns where object_id = object_id('t_h') and name = 'g';
go

-- ## temporal 559 history_rowversion
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, rv rowversion, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, type_name(user_type_id) ty from sys.columns where object_id = object_id('t_h') order by column_id;
insert t (id) values (1); update t set v = 1; select count(*) from t_h;
go

-- ## temporal 560 history_sparse
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, sp int sparse null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, is_sparse from sys.columns where object_id = object_id('t_h') and name = 'sp';
go

-- ## temporal 561 history_computed_nonpersisted
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c as v * 2, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, is_computed, type_name(user_type_id) ty from sys.columns where object_id = object_id('t_h') order by column_id;
insert t (id, v) values (1, 5); update t set v = 6; select * from t_h;
go

-- ## temporal 562 history_collation
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c varchar(10) collate Latin1_General_BIN null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, collation_name from sys.columns where object_id = object_id('t_h') and name = 'c';
go

-- ## temporal 563 history_fk_parent
create table p (id int primary key);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, pid int null references p(id), ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select count(*) fks from sys.foreign_keys where parent_object_id = object_id('t_h');
go

-- ## temporal 564 history_check_copied
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c int null check (c > 0), ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select count(*) cks from sys.check_constraints where parent_object_id = object_id('t_h');
go

-- ## temporal 565 history_unique_copied
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c int null unique, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select count(*) from sys.indexes where object_id = object_id('t_h') and is_unique = 1;
go

-- ## temporal 566 history_data_compression
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select p.data_compression_desc from sys.partitions p where p.object_id = object_id('t_h');
go

-- ## temporal 567 hidden_star_hidden
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1, 'a');
select * from t;
select * from t for system_time all;
select * from t_h;
go

-- ## temporal 568 hidden_insert_nolist_hidden
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1, 'a', default, default);
select count(*) from t;
go

-- ## temporal 569 hidden_catalog_hidden
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, is_hidden from sys.columns where object_id = object_id('t') order by column_id;
select name, is_hidden from sys.columns where object_id = object_id('t_h') order by column_id;
select column_name from information_schema.columns where table_name = 't' order by ordinal_position;
go

-- ## temporal 570 hidden_selectinto_hidden
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
select * into t2 from t;
select name, is_hidden, generated_always_type from sys.columns where object_id = object_id('t2') order by column_id;
select t.* into t3 from t;
select count(*) from sys.columns where object_id = object_id('t3');
go

-- ## temporal 571 hidden_star_none
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1, 'a');
select * from t;
select * from t for system_time all;
select * from t_h;
go

-- ## temporal 572 hidden_insert_nolist_none
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1, 'a', default, default);
select count(*) from t;
go

-- ## temporal 573 hidden_catalog_none
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, is_hidden from sys.columns where object_id = object_id('t') order by column_id;
select name, is_hidden from sys.columns where object_id = object_id('t_h') order by column_id;
select column_name from information_schema.columns where table_name = 't' order by ordinal_position;
go

-- ## temporal 574 hidden_selectinto_none
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
select * into t2 from t;
select name, is_hidden, generated_always_type from sys.columns where object_id = object_id('t2') order by column_id;
select t.* into t3 from t;
select count(*) from sys.columns where object_id = object_id('t3');
go

-- ## temporal 575 hidden_only_one
create table t (id int primary key, s datetime2 generated always as row start hidden not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
insert t (id) values (1);
select *, case when e = '9999-12-31 23:59:59.9999999' then 1 end x from t;
go

-- ## temporal 576 hidden_alias_star
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select a.* from t a;
select a.*, a.ValidTo from t a;
go

-- ## temporal 577 hidden_cte_star
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
with c as (select * from t) select * from c;
with c as (select *, ValidTo x from t) select id, case when x = '9999-12-31 23:59:59.9999999' then 1 end from c;
go

-- ## temporal 578 hidden_view_star
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select * from t;
go
select name from sys.columns where object_id = object_id('vt') order by column_id;
go

-- ## temporal 579 hidden_values_count
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1);
go

-- ## temporal 580 hidden_values_4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1, 'a', 3);
go

-- ## temporal 581 hidden_alter_add
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column ValidFrom add hidden;
select name, is_hidden from sys.columns where object_id = object_id('t') order by column_id;
select * from t;
go

-- ## temporal 582 hidden_alter_drop
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column ValidTo drop hidden;
select name, is_hidden from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## temporal 583 hidden_alter_nonperiod
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column v add hidden;
go

-- ## temporal 584 hidden_on_regular_col
create table t (id int primary key, v int hidden);
go

-- ## temporal 585 adopt_create_exact
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 586 adopt_alter_exact
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 587 adopt_create_reordered
create table dbo.t_h (v int null, id int not null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 588 adopt_alter_reordered
create table dbo.t_h (v int null, id int not null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 589 adopt_create_extra_col
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, z int null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 590 adopt_alter_extra_col
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, z int null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 591 adopt_create_missing_col
create table dbo.t_h (id int not null, v int null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 592 adopt_alter_missing_col
create table dbo.t_h (id int not null, v int null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 593 adopt_create_renamed
create table dbo.t_h (id int not null, vv int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 594 adopt_alter_renamed
create table dbo.t_h (id int not null, vv int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 595 adopt_create_type_bigint
create table dbo.t_h (id bigint not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 596 adopt_alter_type_bigint
create table dbo.t_h (id bigint not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 597 adopt_create_len
create table dbo.t_h (id int not null, v int null, w varchar(30) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 598 adopt_alter_len
create table dbo.t_h (id int not null, v int null, w varchar(30) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 599 adopt_create_nvarchar
create table dbo.t_h (id int not null, v int null, w nvarchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 600 adopt_alter_nvarchar
create table dbo.t_h (id int not null, v int null, w nvarchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 601 adopt_create_prec
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2(3) not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 602 adopt_alter_prec
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2(3) not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 603 adopt_create_nullable_id
create table dbo.t_h (id int null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 604 adopt_alter_nullable_id
create table dbo.t_h (id int null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 605 adopt_create_notnull_v
create table dbo.t_h (id int not null, v int not null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 606 adopt_alter_notnull_v
create table dbo.t_h (id int not null, v int not null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 607 adopt_create_nullable_period
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 608 adopt_alter_nullable_period
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 609 adopt_create_collation
create table dbo.t_h (id int not null, v int null, w varchar(20) collate Latin1_General_BIN null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 610 adopt_alter_collation
create table dbo.t_h (id int not null, v int null, w varchar(20) collate Latin1_General_BIN null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 611 adopt_create_pk
create table dbo.t_h (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 612 adopt_alter_pk
create table dbo.t_h (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 613 adopt_create_unique
create table dbo.t_h (id int not null unique, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 614 adopt_alter_unique
create table dbo.t_h (id int not null unique, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 615 adopt_create_identity
create table dbo.t_h (id int not null identity, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 616 adopt_alter_identity
create table dbo.t_h (id int not null identity, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 617 adopt_create_check
create table dbo.t_h (id int not null check (id > 0), v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 618 adopt_alter_check
create table dbo.t_h (id int not null check (id > 0), v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 619 adopt_create_default
create table dbo.t_h (id int not null default 0, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 620 adopt_alter_default
create table dbo.t_h (id int not null default 0, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 621 adopt_create_computed
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, c as id + 1);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 622 adopt_alter_computed
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, c as id + 1);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 623 adopt_create_computed_replacing
create table dbo.t_h (id int not null, v as id, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 624 adopt_alter_computed_replacing
create table dbo.t_h (id int not null, v as id, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 625 adopt_create_rowversion
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, rv rowversion);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 626 adopt_alter_rowversion
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, rv rowversion);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 627 adopt_create_sparse
create table dbo.t_h (id int not null, v int sparse null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 628 adopt_alter_sparse
create table dbo.t_h (id int not null, v int sparse null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 629 adopt_create_case_names
create table dbo.t_h (ID int not null, V int null, W varchar(20) null, VALIDFROM datetime2 not null, VALIDTO datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 630 adopt_alter_case_names
create table dbo.t_h (ID int not null, V int null, W varchar(20) null, VALIDFROM datetime2 not null, VALIDTO datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 631 adopt_create_alias_type
create type myint from int;
go
create table dbo.t_h (id int not null, v myint null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 632 adopt_alter_alias_type
create type myint from int;
go
create table dbo.t_h (id int not null, v myint null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 633 adopt_create_own_period
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start not null, ValidTo datetime2 generated always as row end not null, period for system_time (ValidFrom, ValidTo));
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 634 adopt_alter_own_period
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start not null, ValidTo datetime2 generated always as row end not null, period for system_time (ValidFrom, ValidTo));
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 635 adopt_create_two_problems
create table dbo.t_h (id bigint not null, vv int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 636 adopt_alter_two_problems
create table dbo.t_h (id bigint not null, vv int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 637 adopt_create_fk
create table p (id int primary key);
create table dbo.t_h (id int not null references p(id), v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 638 adopt_alter_fk
create table p (id int primary key);
create table dbo.t_h (id int not null references p(id), v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 639 adopt_create_rowguid
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, g uniqueidentifier rowguidcol null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 640 adopt_alter_rowguid
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null, g uniqueidentifier rowguidcol null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 641 dcc_good_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2001-01-01', '2002-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 642 dcc_good_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2001-01-01', '2002-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 643 dcc_good_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2001-01-01', '2002-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 644 dcc_create_good
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2001-01-01', '2002-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 645 dcc_end_before_start_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2000-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 646 dcc_end_before_start_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2000-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 647 dcc_end_before_start_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2000-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 648 dcc_create_end_before_start
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2000-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 649 dcc_end_equal_start_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 650 dcc_end_equal_start_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 651 dcc_end_equal_start_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 652 dcc_create_end_equal_start
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2001-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 653 dcc_overlap_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2002-01-01'), (1, 2, 'b', '2001-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 654 dcc_overlap_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2002-01-01'), (1, 2, 'b', '2001-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 655 dcc_overlap_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2002-01-01'), (1, 2, 'b', '2001-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 656 dcc_create_overlap
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2002-01-01'), (1, 2, 'b', '2001-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 657 dcc_future_end_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 658 dcc_future_end_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 659 dcc_future_end_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 660 dcc_create_future_end
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 661 dcc_max_end_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31 23:59:59.9999999');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 662 dcc_max_end_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31 23:59:59.9999999');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 663 dcc_max_end_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31 23:59:59.9999999');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 664 dcc_create_max_end
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '9999-12-31 23:59:59.9999999');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 665 dcc_gap_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2002-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 666 dcc_gap_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2002-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 667 dcc_gap_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2002-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 668 dcc_create_gap
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 2, 'b', '2002-01-01', '2003-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 669 dcc_dup_rows_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 670 dcc_dup_rows_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 671 dcc_dup_rows_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 672 dcc_create_dup_rows
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2001-01-01'), (1, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 673 dcc_orphan_key_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (99, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 674 dcc_orphan_key_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (99, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 675 dcc_orphan_key_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (99, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 676 dcc_create_orphan_key
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (99, 1, 'a', '2000-01-01', '2001-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 677 dcc_after_current_start_on
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2099-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 678 dcc_after_current_start_off
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2099-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h, data_consistency_check = off));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 679 dcc_after_current_start_default
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2099-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
insert t (id, v, w) values (1, 3, 'c');
alter table t set (system_versioning = on (history_table = dbo.t_h));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
select count(*) n from t for system_time as of '2000-06-01';
go

-- ## temporal 680 dcc_create_after_current_start
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
insert t_h values (1, 1, 'a', '2000-01-01', '2099-01-01');
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on));
select temporal_type from sys.tables where name = 't';
select count(*) n from t for system_time all;
go

-- ## temporal 681 retention_create_1_day
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 682 retention_create_2_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 2 days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 683 retention_create_3_week
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 3 week));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 684 retention_create_1_weeks
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 weeks));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 685 retention_create_6_months
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 6 months));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 686 retention_create_1_month
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 month));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 687 retention_create_2_year
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 2 year));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 688 retention_create_1_years
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 years));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 689 retention_create_infinite
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = infinite));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 690 retention_create_0_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 0 days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 691 retention_create_m1_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = -1 days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 692 retention_create_3_hours
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 3 hours));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 693 retention_create_1_minute
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 minute));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 694 retention_create_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 695 retention_create_1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 696 retention_create_2147483647_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 2147483647 days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 697 retention_create_2147483648_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 2147483648 days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 698 retention_create_1p5_days
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1.5 days));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 699 retention_create_null
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = null));
select history_retention_period p, history_retention_period_unit u, history_retention_period_unit_desc d from sys.tables where name in ('t', 't_h') order by name;
go

-- ## temporal 700 retention_alter_1_day
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
select history_retention_period p, history_retention_period_unit_desc d from sys.tables where name = 't';
go

-- ## temporal 701 retention_alter_infinite
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on (history_table = dbo.t_h, history_retention_period = infinite));
select history_retention_period p, history_retention_period_unit_desc d from sys.tables where name = 't';
go

-- ## temporal 702 retention_alter_0_weeks
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on (history_table = dbo.t_h, history_retention_period = 0 weeks));
select history_retention_period p, history_retention_period_unit_desc d from sys.tables where name = 't';
go

-- ## temporal 703 retention_alter_5_fortnights
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on (history_table = dbo.t_h, history_retention_period = 5 fortnights));
select history_retention_period p, history_retention_period_unit_desc d from sys.tables where name = 't';
go

-- ## temporal 704 retention_db_option
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
select is_temporal_history_retention_enabled from sys.databases where name = db_name();
alter database current set temporal_history_retention off;
select is_temporal_history_retention_enabled from sys.databases where name = db_name();
go

-- ## temporal 705 retention_adopted_heap
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
go

-- ## temporal 706 retention_adopted_ci
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create clustered index cx on t_h (ValidTo, ValidFrom);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
select history_retention_period from sys.tables where name = 't';
go

-- ## temporal 707 retention_adopted_ci_wrong
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create clustered index cx on t_h (id);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
go

-- ## temporal 708 retention_adopted_cci
create table dbo.t_h (id int not null, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
create clustered columnstore index cx on t_h;
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
select history_retention_period from sys.tables where name = 't';
go

-- ## temporal 709 retention_drop_index
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_retention_period = 1 day));
drop index ix_t_h on t_h;
select count(*) from sys.indexes where object_id = object_id('t_h') and index_id = 1;
go

-- ## temporal 710 retention_option_order
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_retention_period = 3 days, data_consistency_check = on));
select history_retention_period from sys.tables where temporal_type = 2;
go

-- ## temporal 711 options_repeated
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, history_table = dbo.t_h2));
go

-- ## temporal 712 options_dcc_repeated
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, data_consistency_check = on, data_consistency_check = off));
go

-- ## temporal 713 options_unknown
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h, foo = bar));
go

-- ## temporal 714 options_empty_parens
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on ());
go

-- ## temporal 715 alter_off_on_same
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
alter table t set (system_versioning = off);
select name, temporal_type from sys.tables order by name;
alter table t set (system_versioning = on (history_table = dbo.t_h));
select name, temporal_type from sys.tables order by name;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 716 alter_off_twice
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
alter table t set (system_versioning = off);
go

-- ## temporal 717 alter_off_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h set (system_versioning = off);
go

-- ## temporal 718 alter_off_missing
alter table nosuch set (system_versioning = off);
go

-- ## temporal 719 alter_on_already
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on);
go

-- ## temporal 720 alter_on_already_same
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on (history_table = dbo.t_h));
select count(*) from sys.tables where temporal_type = 2;
go

-- ## temporal 721 alter_on_already_other
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table x (a int);
alter table t set (system_versioning = on (history_table = dbo.x));
go

-- ## temporal 722 alter_on_already_missing
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = on (history_table = dbo.nosuch));
go

-- ## temporal 723 alter_on_noperiod
create table t (id int primary key);
alter table t set (system_versioning = on);
go

-- ## temporal 724 alter_on_anon
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on);
select left(name, 25), temporal_type from sys.tables order by temporal_type;
go

-- ## temporal 725 alter_on_anon_again
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on);
alter table t set (system_versioning = off);
alter table t set (system_versioning = on);
select count(*) n, sum(case when temporal_type = 1 then 1 else 0 end) h from sys.tables;
select count(*) from sys.tables where name like 'MSSQL[_]TemporalHistoryFor[_]%[_]%';
go

-- ## temporal 726 alter_on_history_of_other
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table dbo.t2 (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t2 set (system_versioning = on (history_table = dbo.t_h));
go

-- ## temporal 727 alter_on_base_as_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table dbo.t2 (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t2 set (system_versioning = on (history_table = dbo.t));
go

-- ## temporal 728 alter_on_self
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t set (system_versioning = on (history_table = dbo.t));
go

-- ## temporal 729 alter_on_in_tran_rollback
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
begin tran;
alter table t set (system_versioning = on (history_table = dbo.t_h));
rollback;
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 730 alter_off_in_tran_rollback
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
begin tran;
alter table t set (system_versioning = off);
rollback;
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 731 alter_off_history_writable
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
alter table t set (system_versioning = off);
insert t_h (id, v, w, ValidFrom, ValidTo) values (5, 5, 'x', '2000-01-01', '2001-01-01');
update t_h set v = 9;
delete t_h where id = 5;
select id, v from t_h;
update t set v = 3;
select count(*) from t_h;
go

-- ## temporal 732 alter_off_period_still
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
insert t (id, v) values (1, 1);
select id, case when ValidTo = '9999-12-31 23:59:59.9999999' then 1 else 0 end from t;
insert t (id, ValidFrom) values (2, '2000-01-01');
go

-- ## temporal 733 alter_off_then_drop_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
alter table t drop period for system_time;
select count(*) from sys.periods;
select name, generated_always_type from sys.columns where object_id = object_id('t') order by column_id;
insert t (id, ValidFrom, ValidTo) values (1, '2000-01-01', '2001-01-01');
select count(*) from t;
go

-- ## temporal 734 drop_period_while_on
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t drop period for system_time;
go

-- ## temporal 735 drop_period_none
create table t (id int);
alter table t drop period for system_time;
go

-- ## temporal 736 drop_period_twice
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo));
alter table t drop period for system_time;
alter table t drop period for system_time;
go

-- ## temporal 737 addperiod_plain_0
create table t (id int primary key, s datetime2 not null default sysutcdatetime(), e datetime2 not null default '9999-12-31 23:59:59.9999999');
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 738 addperiod_plain_2
create table t (id int primary key, s datetime2 not null default sysutcdatetime(), e datetime2 not null default '9999-12-31 23:59:59.9999999');
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 739 addperiod_nullable_0
create table t (id int primary key, s datetime2 null, e datetime2 null);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 740 addperiod_nullable_2
create table t (id int primary key, s datetime2 null, e datetime2 null);
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 741 addperiod_prec3_0
create table t (id int primary key, s datetime2(3) not null default '2000-01-01', e datetime2(3) not null default '9999-12-31 23:59:59.999');
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 742 addperiod_prec3_2
create table t (id int primary key, s datetime2(3) not null default '2000-01-01', e datetime2(3) not null default '9999-12-31 23:59:59.999');
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 743 addperiod_prec3_short_0
create table t (id int primary key, s datetime2(3) not null default '2000-01-01', e datetime2(3) not null default '9999-12-31 23:59:59.998');
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 744 addperiod_prec3_short_2
create table t (id int primary key, s datetime2(3) not null default '2000-01-01', e datetime2(3) not null default '9999-12-31 23:59:59.998');
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 745 addperiod_datetime_0
create table t (id int primary key, s datetime not null default getdate(), e datetime not null default '9999-12-31');
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 746 addperiod_datetime_2
create table t (id int primary key, s datetime not null default getdate(), e datetime not null default '9999-12-31');
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 747 addperiod_end_short_0
create table t (id int primary key, s datetime2 not null default '2000-01-01', e datetime2 not null default '9999-12-31');
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 748 addperiod_end_short_2
create table t (id int primary key, s datetime2 not null default '2000-01-01', e datetime2 not null default '9999-12-31');
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 749 addperiod_start_future_0
create table t (id int primary key, s datetime2 not null default '2090-01-01', e datetime2 not null default '9999-12-31 23:59:59.9999999');
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 750 addperiod_start_future_2
create table t (id int primary key, s datetime2 not null default '2090-01-01', e datetime2 not null default '9999-12-31 23:59:59.9999999');
insert t (id) values (1), (2);
alter table t add period for system_time (s, e);
select name, generated_always_type_desc from sys.columns where object_id = object_id('t') order by column_id;
alter table t set (system_versioning = on (history_table = dbo.th));
select temporal_type from sys.tables where name = 't';
go

-- ## temporal 751 addperiod_combined
create table t (id int primary key);
insert t values (1);
alter table t add s datetime2 generated always as row start hidden not null constraint dfs default sysutcdatetime(), e datetime2 generated always as row end hidden not null constraint dfe default convert(datetime2, '9999-12-31 23:59:59.9999999'), period for system_time (s, e);
select name, generated_always_type_desc, is_hidden from sys.columns where object_id = object_id('t') order by column_id;
select id, case when e = '9999-12-31 23:59:59.9999999' then 1 else 0 end from t;
alter table t set (system_versioning = on (history_table = dbo.th));
update t set id = id;
select count(*) from th;
go

-- ## temporal 752 addperiod_combined_nodefault
create table t (id int primary key);
insert t values (1);
alter table t add s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e);
select count(*) from t;
go

-- ## temporal 753 addperiod_combined_empty
create table t (id int primary key);
alter table t add s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e);
select count(*) from sys.periods;
go

-- ## temporal 754 addperiod_already
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add period for system_time (ValidFrom, ValidTo);
go

-- ## temporal 755 addperiod_missing_col
create table t (id int primary key, s datetime2 not null);
alter table t add period for system_time (s, e);
go

-- ## temporal 756 addperiod_wrongtype
create table t (id int primary key, s int not null, e int not null);
alter table t add period for system_time (s, e);
go

-- ## temporal 757 addperiod_mismatch_prec
create table t (id int primary key, s datetime2(3) not null, e datetime2(7) not null default '9999-12-31 23:59:59.9999999');
alter table t add period for system_time (s, e);
go

-- ## temporal 758 addperiod_same_col
create table t (id int primary key, s datetime2 not null);
alter table t add period for system_time (s, s);
go

-- ## temporal 759 add_generated_col_without_period
create table t (id int primary key);
alter table t add s datetime2 generated always as row start not null default sysutcdatetime();
go

-- ## temporal 760 prop_add_col
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add z int null;
select name from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 761 prop_add_col_notnull_default
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 1;
alter table t add z int not null default 7;
select z from t; select z from t_h;
go

-- ## temporal 762 prop_add_col_notnull_default_values
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 1;
alter table t add z int not null default 7 with values;
select z from t; select z from t_h;
go

-- ## temporal 763 prop_add_col_notnull_nodefault
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add z int not null;
go

-- ## temporal 764 prop_add_identity
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add z int identity;
select name, is_identity from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 765 prop_add_computed
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add z as v + 1;
select name, is_computed from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 766 prop_add_computed_persisted
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add z as v + 1 persisted;
select name, is_computed from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 767 prop_add_rowversion
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add rv rowversion;
select name, type_name(user_type_id) from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 768 prop_add_sparse
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add z int sparse null;
select name, is_sparse from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 769 prop_drop_col
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t drop column w;
select name from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 770 prop_drop_period_col
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t drop column ValidTo;
go

-- ## temporal 771 prop_alter_col_type
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column v bigint null;
select name, type_name(user_type_id) from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 772 prop_alter_col_len
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column w varchar(50) null;
select name, max_length from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 773 prop_alter_col_notnull
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column v int not null;
select name, is_nullable from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 774 prop_alter_col_notnull_histnull
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 1;
alter table t alter column v int not null;
select is_nullable from sys.columns where object_id = object_id('t_h') and name = 'v';
go

-- ## temporal 775 prop_alter_col_collate
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column w varchar(20) collate Latin1_General_BIN null;
select collation_name from sys.columns where object_id = object_id('t_h') and name = 'w';
go

-- ## temporal 776 prop_alter_period_col
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t alter column ValidFrom datetime2(3) not null;
go

-- ## temporal 777 prop_alter_history_direct
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h add z int null;
go

-- ## temporal 778 prop_alter_history_drop
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h drop column w;
go

-- ## temporal 779 prop_alter_history_altercol
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h alter column w varchar(50) null;
go

-- ## temporal 780 prop_history_add_index
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create index ix2 on t_h (id);
select count(*) from sys.indexes where object_id = object_id('t_h');
go

-- ## temporal 781 prop_history_add_constraint
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h add constraint ck1 check (id > 0);
go

-- ## temporal 782 prop_history_add_pk
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h add constraint pk1 primary key (id, ValidFrom);
go

-- ## temporal 783 prop_history_add_default
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t_h add constraint df1 default 0 for v;
select count(*) from sys.default_constraints where parent_object_id = object_id('t_h');
go

-- ## temporal 784 prop_rename_col
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_rename 't.w', 'w2', 'COLUMN';
select name from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 785 prop_rename_table
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_rename 't', 't9';
select name, temporal_type from sys.tables order by name;
go

-- ## temporal 786 prop_rename_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
exec sp_rename 't_h', 't_h9';
select name, temporal_type from sys.tables order by name;
insert t9 (id) values (1);
go

-- ## temporal 787 prop_add_pk_after
create table t (id int not null, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.th));
alter table t add constraint pk primary key (id);
select count(*) from sys.key_constraints where parent_object_id = object_id('th');
go

-- ## temporal 788 prop_add_fk
create table p (id int primary key);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add constraint fk foreign key (v) references p(id);
select count(*) from sys.foreign_keys where parent_object_id = object_id('t_h');
go

-- ## temporal 789 prop_add_check
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add constraint ck check (v > 0);
select count(*) from sys.check_constraints where parent_object_id = object_id('t_h');
go

-- ## temporal 790 prop_switch
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table x (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 not null, ValidTo datetime2 not null);
alter table x switch to t;
go

-- ## temporal 791 prop_rebuild
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t rebuild;
alter table t_h rebuild;
select count(*) from sys.tables where temporal_type > 0;
go

-- ## temporal 792 prop_add_multiple
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add a int null, b varchar(5) null;
select name from sys.columns where object_id = object_id('t_h') order by column_id;
go

-- ## temporal 793 prop_add_lob
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t add b varchar(max) null;
insert t (id, b) values (1, replicate(cast('x' as varchar(max)), 9000));
waitfor delay '00:00:00.050';
update t set b = 'y';
select len(b) from t_h;
go

-- ## temporal 794 prop_system_versioning_alter_column_off
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
alter table t alter column v bigint;
alter table t set (system_versioning = on (history_table = dbo.t_h));
go

-- ## temporal 795 prop_drop_index_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
drop index ix_t_h on t_h;
select count(*) from sys.indexes where object_id = object_id('t_h') and type > 0;
go

-- ## temporal 796 tx_updates_1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 0 where id = 1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 797 autocommit_updates_1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 0 where id = 1;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 798 tx_updates_2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 0 where id = 1;
update t set v = 1 where id = 1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 799 autocommit_updates_2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 0 where id = 1;
waitfor delay '00:00:00.050';
update t set v = 1 where id = 1;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 800 tx_updates_3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 0 where id = 1;
update t set v = 1 where id = 1;
update t set v = 2 where id = 1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 801 autocommit_updates_3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 0 where id = 1;
waitfor delay '00:00:00.050';
update t set v = 1 where id = 1;
waitfor delay '00:00:00.050';
update t set v = 2 where id = 1;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 802 tx_updates_4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 0 where id = 1;
update t set v = 1 where id = 1;
update t set v = 2 where id = 1;
update t set v = 3 where id = 1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 803 autocommit_updates_4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 0 where id = 1;
waitfor delay '00:00:00.050';
update t set v = 1 where id = 1;
waitfor delay '00:00:00.050';
update t set v = 2 where id = 1;
waitfor delay '00:00:00.050';
update t set v = 3 where id = 1;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 804 tx_insert_update_delete
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
begin tran;
insert t (id) values (1);
update t set v = 1;
delete t;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 805 tx_insert_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
begin tran;
insert t (id) values (1);
update t set v = 1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 806 tx_delete_reinsert
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
begin tran;
delete t;
insert t (id, v) values (1, 2);
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 807 tx_reinsert_then_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
begin tran;
delete t;
insert t (id, v) values (1, 2);
update t set v = 3;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 808 tx_rollback
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 2;
delete t;
rollback;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 809 tx_savepoint
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 2;
save tran s1;
update t set v = 3;
rollback tran s1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 810 tx_savepoint_delete
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
begin tran;
save tran s1;
delete t where id = 1;
rollback tran s1;
delete t where id = 2;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 811 tx_failed_stmt
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
begin tran;
update t set v = 1 / (v - 2);
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 812 tx_xact_abort
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
set xact_abort on;
begin tran;
update t set v = 5;
insert t (id) values (1);
commit;
go
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 813 tx_period_equal_in_tran
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
begin tran;
insert t (id) values (1), (2);
update t set v = 1 where id = 1;
commit;
select count(distinct ValidFrom) from t;
select count(*) from t_h where ValidFrom = ValidTo;
go

-- ## temporal 814 tx_start_vs_sysutc
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
begin tran;
declare @a datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id) values (1);
commit;
select case when ValidFrom <= @a then 'le' else 'gt' end from t;
go

-- ## temporal 815 tx_start_first_write
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
begin tran;
waitfor delay '00:00:00.050';
declare @a datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id) values (1);
commit;
select case when ValidFrom <= @a then 'le' else 'gt' end from t;
go

-- ## temporal 816 tx_start_after_select
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (9);
begin tran;
select count(*) from t;
waitfor delay '00:00:00.050';
declare @a datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id) values (1);
commit;
select case when ValidFrom <= @a then 'le' else 'gt' end from t where id = 1;
go

-- ## temporal 817 update_no_change
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = v;
select count(*) from t_h;
go

-- ## temporal 818 update_no_rows
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2 where id = 99;
select count(*) from t_h;
go

-- ## temporal 819 update_pk
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
update t set id = id + 10;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 820 update_from_join
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table s (id int, nv int);
insert s values (1, 100), (1, 200);
insert t (id, v) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
update t set v = s.nv from t join s on s.id = t.id;
select count(*) from t_h;
select id, v from t order by id;
go

-- ## temporal 821 update_top
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (3, 3);
waitfor delay '00:00:00.050';
update top (2) t set v = 0;
select count(*) from t_h;
go

-- ## temporal 822 update_output
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
declare @o table (id int, ov int, nv int, oe datetime2, ne datetime2, os datetime2, ns datetime2);
update t set v = 2 output inserted.id, deleted.v, inserted.v, deleted.ValidTo, inserted.ValidTo, deleted.ValidFrom, inserted.ValidFrom into @o;
select id, ov, nv, case when oe = '9999-12-31 23:59:59.9999999' then 1 end a, case when ne = '9999-12-31 23:59:59.9999999' then 1 end b, sign(datediff_big(microsecond, os, ns)) c from @o;
go

-- ## temporal 823 delete_output
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
declare @o table (id int, e datetime2);
delete t output deleted.id, deleted.ValidTo into @o;
select id, case when e = '9999-12-31 23:59:59.9999999' then 1 else 0 end from @o;
select count(*), sum(case when ValidTo = '9999-12-31 23:59:59.9999999' then 1 else 0 end) from t_h;
go

-- ## temporal 824 insert_output
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @o table (id int, e datetime2);
insert t (id) output inserted.id, inserted.ValidTo into @o values (1);
select id, case when e = '9999-12-31 23:59:59.9999999' then 1 else 0 end from @o;
go

-- ## temporal 825 insert_output_direct_end
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) output inserted.id, inserted.ValidTo values (1);
go

-- ## temporal 826 delete_top
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (3, 3);
waitfor delay '00:00:00.050';
delete top (2) from t;
select count(*) from t_h;
select count(*) from t;
go

-- ## temporal 827 delete_all_then_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
delete t;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 828 insert_select_from_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
insert t (id, v) select id + 10, v from t_h;
select id, v from t order by id;
go

-- ## temporal 829 insert_exec
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create procedure p as select 1, 5;
go
insert t (id, v) exec p;
select id, v from t;
go

-- ## temporal 830 selectinto_temporal_target
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select 1 id into t2 from t;
select * into t from t_h;
go

-- ## temporal 831 merge_insert
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when not matched then insert (id, v) values (s.id, s.v);
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 832 merge_tx_insert
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
begin tran;
update t set v = v + 100;
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when not matched then insert (id, v) values (s.id, s.v);
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 833 merge_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when matched then update set v = s.v;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 834 merge_tx_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
begin tran;
update t set v = v + 100;
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when matched then update set v = s.v;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 835 merge_delete
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when matched then delete;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 836 merge_tx_delete
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
begin tran;
update t set v = v + 100;
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when matched then delete;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 837 merge_all3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when matched and s.v < 0 then delete when matched then update set v = s.v when not matched then insert (id, v) values (s.id, s.v);
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 838 merge_tx_all3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
begin tran;
update t set v = v + 100;
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when matched and s.v < 0 then delete when matched then update set v = s.v when not matched then insert (id, v) values (s.id, s.v);
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 839 merge_notmatchedbysource
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when not matched by source then delete;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 840 merge_tx_notmatchedbysource
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
begin tran;
update t set v = v + 100;
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when not matched by source then delete;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 841 merge_nbs_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when not matched by source then update set v = -1;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 842 merge_tx_nbs_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2), (5, 5);
waitfor delay '00:00:00.050';
begin tran;
update t set v = v + 100;
merge t d using (values (1, 10), (2, -1), (3, 30)) s(id, v) on d.id = s.id when not matched by source then update set v = -1;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 843 merge_output
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
declare @o table (a nvarchar(10), id int, e datetime2);
merge t d using (values (1, 10), (3, 30)) s(id, v) on d.id = s.id when matched then update set v = s.v when not matched then insert (id, v) values (s.id, s.v) output $action, inserted.id, inserted.ValidTo into @o;
select a, id, case when e = '9999-12-31 23:59:59.9999999' then 1 end from @o order by id;
go

-- ## temporal 844 merge_dup_source
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
merge t d using (values (1, 10), (1, 11)) s(id, v) on d.id = s.id when matched then update set v = s.v;
select count(*) from t_h;
go

-- ## temporal 845 trigger_after_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create trigger tr on t after update as begin update t set w = 'trg' where id in (select id from inserted); end;
go
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 846 trigger_after_insert
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create trigger tr on t after insert as begin update t set w = 'trg' where id in (select id from inserted); end;
go
insert t (id, v) values (1, 1);
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 847 trigger_instead_of
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create trigger tr on t instead of update as begin select 'blocked'; end;
go
insert t (id, v) values (1, 1);
update t set v = 2;
select count(*) from t_h;
go

-- ## temporal 848 trigger_on_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create trigger tr on t_h after insert as begin select 'h' x; end;
go

-- ## temporal 849 trigger_inserted_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create trigger tr on t after update as begin select case when i.ValidTo = d.ValidTo then 'sameend' else 'diff' end, sign(datediff_big(microsecond, d.ValidFrom, i.ValidFrom)) from inserted i join deleted d on i.id = d.id; end;
go
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
go

-- ## temporal 850 fk_cascade_delete
create table p (id int primary key);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, pid int null references p(id) on delete cascade, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert p values (1);
insert t (id, pid) values (1, 1), (2, 1);
waitfor delay '00:00:00.050';
delete p;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 851 fk_cascade_update
create table p (id int primary key);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, pid int null references p(id) on update cascade, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert p values (1);
insert t (id, pid) values (1, 1);
waitfor delay '00:00:00.050';
update p set id = 2;
select id, pid from t for system_time all order by pid;
go

-- ## temporal 852 fk_set_null
create table p (id int primary key);
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, pid int null references p(id) on delete set null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert p values (1);
insert t (id, pid) values (1, 1);
waitfor delay '00:00:00.050';
delete p;
select id, pid from t for system_time all order by pid;
go

-- ## temporal 853 fk_temporal_parent
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int primary key, tid int references t(id));
insert t (id) values (1);
insert c values (1, 1);
delete t;
go

-- ## temporal 854 identity_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, z int identity(10, 5), ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1), (2);
waitfor delay '00:00:00.050';
update t set v = z;
select id, z, v from t_h order by id;
go

-- ## temporal 855 rowversion_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, rv rowversion, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 1;
select case when h.rv < t.rv then 'lt' else 'ge' end from t_h h cross join t;
go

-- ## temporal 856 computed_history_value
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c as v * 2 persisted, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 5);
waitfor delay '00:00:00.050';
update t set v = 6;
select c from t_h; select c from t;
go

-- ## temporal 857 default_col_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, d int not null default 42, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set d = 1;
select d from t_h;
go

-- ## temporal 858 check_violation
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c int null check (c > 0), ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, c) values (1, 1);
waitfor delay '00:00:00.050';
update t set c = -1;
select count(*) from t_h;
go

-- ## temporal 859 unique_violation
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, c int null unique, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, c) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
update t set c = 1 where id = 2;
select count(*) from t_h;
go

-- ## temporal 860 pk_violation
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
insert t (id) values (1);
select count(*) from t_h;
go

-- ## temporal 861 rowcount_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1), (2);
waitfor delay '00:00:00.050';
update t set v = 1;
select @@rowcount;
go

-- ## temporal 862 scope_identity
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, z int identity, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select scope_identity(), @@identity;
waitfor delay '00:00:00.050';
update t set v = 1;
select scope_identity(), @@identity;
go

-- ## temporal 863 view_update_through
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t;
go
insert vt values (1, 1);
waitfor delay '00:00:00.050';
update vt set v = 2;
waitfor delay '00:00:00.050';
delete vt;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 864 view_insert_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, ValidFrom from dbo.t;
go
insert vt (id, v, ValidFrom) values (1, 1, '2000-01-01');
go

-- ## temporal 865 cursor_update_temporal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1), (2, 2);
waitfor delay '00:00:00.050';
declare c cursor for select v from t for update of v; open c; fetch c; update t set v = 9 where current of c; delete t where current of c; close c; deallocate c;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 866 snapshot_isolation
alter database current set allow_snapshot_isolation on;
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
set transaction isolation level snapshot;
begin tran;
update t set v = 2;
commit;
set transaction isolation level read committed;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 867 nested_tran
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
begin tran;
begin tran;
update t set v = 2;
commit;
update t set v = 3;
commit;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 868 implicit_tran
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
set implicit_transactions on;
update t set v = 2;
update t set v = 3;
commit;
set implicit_transactions off;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 869 proc_dml
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create procedure p as begin update t set v = isnull(v, 0) + 1; end;
go
insert t (id) values (1);
waitfor delay '00:00:00.050';
exec p;
waitfor delay '00:00:00.050';
exec p;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 870 dynamic_dml
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
exec ('update t set v = 1');
waitfor delay '00:00:00.050';
exec sp_executesql N'update t set v = @x', N'@x int', 2;
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;
go

-- ## temporal 871 many_rows
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) select value, value from generate_series(1, 300);
waitfor delay '00:00:00.050';
update t set v = v + 1 where id % 3 = 0;
waitfor delay '00:00:00.050';
delete t where id % 5 = 0;
select count(*) cur, (select count(*) from t_h) h, (select count(*) from t for system_time all) a from t;
go

-- ## temporal 872 upsert_same_key_many
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 0);
waitfor delay '00:00:00.050';
update t set v = 1;
waitfor delay '00:00:00.050';
update t set v = 2;
waitfor delay '00:00:00.050';
update t set v = 3;
waitfor delay '00:00:00.050';
update t set v = 4;
waitfor delay '00:00:00.050';
update t set v = 5;
select v from t for system_time all order by ValidFrom;
select count(*) from t_h where ValidFrom < ValidTo;
go

-- ## temporal 873 history_rows_lob_after_delete
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, b varchar(max) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, b) values (1, replicate(cast('q' as varchar(max)), 10000));
waitfor delay '00:00:00.050';
delete t;
select len(b) from t_h;
select len(b) from t for system_time all;
go

-- ## temporal 874 versioning_off_dml
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
alter table t set (system_versioning = off);
waitfor delay '00:00:00.050';
update t set v = 2;
delete t;
select count(*) from t_h;
go

-- ## temporal 875 versioning_off_update_start
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
alter table t set (system_versioning = off);
declare @a datetime2 = (select ValidFrom from t);
waitfor delay '00:00:00.050';
update t set v = 2;
select case when ValidFrom > @a then 'advanced' else 'same' end from t;
go

-- ## temporal 876 concurrent_tx_period_start
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
begin tran;
select 1;
waitfor delay '00:00:00.050';
update t set v = 2;
commit;
select count(*) from t_h;
go

-- ## temporal 877 asof_t0
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time as of @t0 order by id, ValidFrom;
go

-- ## temporal 878 asof_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time as of @t1 order by id, ValidFrom;
go

-- ## temporal 879 asof_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time as of @t2 order by id, ValidFrom;
go

-- ## temporal 880 asof_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time as of @t3 order by id, ValidFrom;
go

-- ## temporal 881 asof_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time as of @t4 order by id, ValidFrom;
go

-- ## temporal 882 between_t0_t0
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t0 and @t0 order by id, ValidFrom;
go

-- ## temporal 883 fromto_t0_t0
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t0 to @t0 order by id, ValidFrom;
go

-- ## temporal 884 contained_t0_t0
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t0, @t0) order by id, ValidFrom;
go

-- ## temporal 885 between_t0_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t0 and @t1 order by id, ValidFrom;
go

-- ## temporal 886 fromto_t0_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t0 to @t1 order by id, ValidFrom;
go

-- ## temporal 887 contained_t0_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t0, @t1) order by id, ValidFrom;
go

-- ## temporal 888 between_t0_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t0 and @t2 order by id, ValidFrom;
go

-- ## temporal 889 fromto_t0_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t0 to @t2 order by id, ValidFrom;
go

-- ## temporal 890 contained_t0_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t0, @t2) order by id, ValidFrom;
go

-- ## temporal 891 between_t0_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t0 and @t3 order by id, ValidFrom;
go

-- ## temporal 892 fromto_t0_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t0 to @t3 order by id, ValidFrom;
go

-- ## temporal 893 contained_t0_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t0, @t3) order by id, ValidFrom;
go

-- ## temporal 894 between_t0_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t0 and @t4 order by id, ValidFrom;
go

-- ## temporal 895 fromto_t0_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t0 to @t4 order by id, ValidFrom;
go

-- ## temporal 896 contained_t0_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t0, @t4) order by id, ValidFrom;
go

-- ## temporal 897 between_t1_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t1 and @t1 order by id, ValidFrom;
go

-- ## temporal 898 fromto_t1_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t1 to @t1 order by id, ValidFrom;
go

-- ## temporal 899 contained_t1_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t1, @t1) order by id, ValidFrom;
go

-- ## temporal 900 between_t1_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t1 and @t2 order by id, ValidFrom;
go

-- ## temporal 901 fromto_t1_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t1 to @t2 order by id, ValidFrom;
go

-- ## temporal 902 contained_t1_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t1, @t2) order by id, ValidFrom;
go

-- ## temporal 903 between_t1_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t1 and @t3 order by id, ValidFrom;
go

-- ## temporal 904 fromto_t1_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t1 to @t3 order by id, ValidFrom;
go

-- ## temporal 905 contained_t1_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t1, @t3) order by id, ValidFrom;
go

-- ## temporal 906 between_t1_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t1 and @t4 order by id, ValidFrom;
go

-- ## temporal 907 fromto_t1_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t1 to @t4 order by id, ValidFrom;
go

-- ## temporal 908 contained_t1_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t1, @t4) order by id, ValidFrom;
go

-- ## temporal 909 between_rev_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t1 and @t0 order by id, ValidFrom;
go

-- ## temporal 910 fromto_rev_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t1 to @t0 order by id, ValidFrom;
go

-- ## temporal 911 contained_rev_t1
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t1, @t0) order by id, ValidFrom;
go

-- ## temporal 912 between_t2_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t2 and @t2 order by id, ValidFrom;
go

-- ## temporal 913 fromto_t2_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t2 to @t2 order by id, ValidFrom;
go

-- ## temporal 914 contained_t2_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t2, @t2) order by id, ValidFrom;
go

-- ## temporal 915 between_t2_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t2 and @t3 order by id, ValidFrom;
go

-- ## temporal 916 fromto_t2_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t2 to @t3 order by id, ValidFrom;
go

-- ## temporal 917 contained_t2_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t2, @t3) order by id, ValidFrom;
go

-- ## temporal 918 between_t2_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t2 and @t4 order by id, ValidFrom;
go

-- ## temporal 919 fromto_t2_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t2 to @t4 order by id, ValidFrom;
go

-- ## temporal 920 contained_t2_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t2, @t4) order by id, ValidFrom;
go

-- ## temporal 921 between_rev_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t2 and @t0 order by id, ValidFrom;
go

-- ## temporal 922 fromto_rev_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t2 to @t0 order by id, ValidFrom;
go

-- ## temporal 923 contained_rev_t2
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t2, @t0) order by id, ValidFrom;
go

-- ## temporal 924 between_t3_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t3 and @t3 order by id, ValidFrom;
go

-- ## temporal 925 fromto_t3_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t3 to @t3 order by id, ValidFrom;
go

-- ## temporal 926 contained_t3_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t3, @t3) order by id, ValidFrom;
go

-- ## temporal 927 between_t3_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t3 and @t4 order by id, ValidFrom;
go

-- ## temporal 928 fromto_t3_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t3 to @t4 order by id, ValidFrom;
go

-- ## temporal 929 contained_t3_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t3, @t4) order by id, ValidFrom;
go

-- ## temporal 930 between_rev_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t3 and @t0 order by id, ValidFrom;
go

-- ## temporal 931 fromto_rev_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t3 to @t0 order by id, ValidFrom;
go

-- ## temporal 932 contained_rev_t3
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t3, @t0) order by id, ValidFrom;
go

-- ## temporal 933 between_t4_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t4 and @t4 order by id, ValidFrom;
go

-- ## temporal 934 fromto_t4_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t4 to @t4 order by id, ValidFrom;
go

-- ## temporal 935 contained_t4_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t4, @t4) order by id, ValidFrom;
go

-- ## temporal 936 between_rev_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between @t4 and @t0 order by id, ValidFrom;
go

-- ## temporal 937 fromto_rev_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from @t4 to @t0 order by id, ValidFrom;
go

-- ## temporal 938 contained_rev_t4
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in (@t4, @t0) order by id, ValidFrom;
go

-- ## temporal 939 all_timeline
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time all order by id, ValidFrom;select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from dbo.t_h order by id, ValidFrom;
go

-- ## temporal 940 all_counts_per_form
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select (select count(*) from t) cur, (select count(*) from t for system_time all) a, (select count(*) from t_h) h, (select count(*) from t for system_time as of @t2) ao, (select count(*) from t for system_time between @t1 and @t3) bt, (select count(*) from t for system_time from @t1 to @t3) ft, (select count(*) from t for system_time contained in (@t0, @t4)) ci;
go

-- ## temporal 941 between_literal_wide
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time between '2000-01-01' and '9999-12-31 23:59:59.9999999' order by id, ValidFrom;
go

-- ## temporal 942 contained_literal_wide
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by id, ValidFrom;
go

-- ## temporal 943 fromto_literal_wide
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time from '2000-01-01' to '9999-12-31 23:59:59.9999999' order by id, ValidFrom;
go

-- ## temporal 944 asof_literal_past
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select count(*) from t for system_time as of '2000-01-01';
go

-- ## temporal 945 asof_literal_future
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, w, case when ValidTo = '9999-12-31 23:59:59.9999999' then 'cur' else 'old' end st, sign(datediff_big(microsecond, ValidFrom, ValidTo)) d from t for system_time as of '2999-01-01' order by id, ValidFrom;
go

-- ## temporal 946 period_order
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, v, row_number() over (partition by id order by ValidFrom) rn, lead(v) over (partition by id order by ValidFrom) nv, case when lag(ValidTo) over (partition by id order by ValidFrom) = ValidFrom then 'contig' else 'first' end c from t for system_time all order by id, ValidFrom;
go

-- ## temporal 947 history_contig
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select h.id, h.v, case when exists (select 1 from t for system_time all x where x.id = h.id and x.ValidFrom = h.ValidTo) then 'next' else 'end' end from t_h h order by h.id, h.ValidFrom;
go

-- ## temporal 948 datediff_sign
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
select id, sign(datediff_big(microsecond, @t1, ValidFrom)) a, sign(datediff_big(microsecond, ValidTo, @t4)) b from t for system_time all order by id, ValidFrom;
go

-- ## temporal 949 between_vars_period_bounds
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @t0 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
insert t (id, v, w) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c');
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 11 where id = 1;
waitfor delay '00:00:00.050';
declare @t2 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
delete t where id = 2;
waitfor delay '00:00:00.050';
declare @t3 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = 12, w = 'z' where id = 1; insert t (id, v) values (4, 40);
waitfor delay '00:00:00.050';
declare @t4 datetime2 = sysutcdatetime();
declare @s datetime2, @e datetime2; select @s = ValidFrom, @e = ValidTo from t_h where id = 1 and v = 10;
select v from t for system_time between @e and @e order by v;
select v from t for system_time from @e to @e order by v;
select v from t for system_time contained in (@s, @e) order by v;
select v from t for system_time as of @e order by v;
select v from t for system_time as of @s order by v;
go

-- ## temporal 950 shape_view_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, w, ValidFrom, ValidTo from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 951 shape_view_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, w, ValidFrom, ValidTo from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 952 shape_view_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, w, ValidFrom, ValidTo from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 953 shape_view_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, w, ValidFrom, ValidTo from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 954 shape_view_star_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select * from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 955 shape_view_star_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select * from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 956 shape_view_star_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select * from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 957 shape_view_star_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select * from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 958 shape_view_join_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int primary key, n varchar(5));
insert c values (1, 'x'), (2, 'y'), (3, 'z');
go
create view vt as select t.id, t.v, c.n, t.ValidFrom, t.ValidTo from dbo.t join dbo.c on c.id = t.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 959 shape_view_join_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int primary key, n varchar(5));
insert c values (1, 'x'), (2, 'y'), (3, 'z');
go
create view vt as select t.id, t.v, c.n, t.ValidFrom, t.ValidTo from dbo.t join dbo.c on c.id = t.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 960 shape_view_join_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int primary key, n varchar(5));
insert c values (1, 'x'), (2, 'y'), (3, 'z');
go
create view vt as select t.id, t.v, c.n, t.ValidFrom, t.ValidTo from dbo.t join dbo.c on c.id = t.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 961 shape_view_join_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int primary key, n varchar(5));
insert c values (1, 'x'), (2, 'y'), (3, 'z');
go
create view vt as select t.id, t.v, c.n, t.ValidFrom, t.ValidTo from dbo.t join dbo.c on c.id = t.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 962 shape_view_two_temporal_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select a.id, a.v, b.v v2, a.ValidFrom, a.ValidTo from dbo.t a join dbo.t b on a.id = b.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 963 shape_view_two_temporal_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select a.id, a.v, b.v v2, a.ValidFrom, a.ValidTo from dbo.t a join dbo.t b on a.id = b.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 964 shape_view_two_temporal_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select a.id, a.v, b.v v2, a.ValidFrom, a.ValidTo from dbo.t a join dbo.t b on a.id = b.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 965 shape_view_two_temporal_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select a.id, a.v, b.v v2, a.ValidFrom, a.ValidTo from dbo.t a join dbo.t b on a.id = b.id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 966 shape_view_union_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, ValidFrom, ValidTo from dbo.t union all select id, v, ValidFrom, ValidTo from dbo.t where id = 1;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 967 shape_view_union_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, ValidFrom, ValidTo from dbo.t union all select id, v, ValidFrom, ValidTo from dbo.t where id = 1;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 968 shape_view_union_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, ValidFrom, ValidTo from dbo.t union all select id, v, ValidFrom, ValidTo from dbo.t where id = 1;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 969 shape_view_union_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v, ValidFrom, ValidTo from dbo.t union all select id, v, ValidFrom, ValidTo from dbo.t where id = 1;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 970 shape_view_agg_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, count(*) n from dbo.t group by id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
go

-- ## temporal 971 shape_view_agg_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, count(*) n from dbo.t group by id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
go

-- ## temporal 972 shape_view_agg_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, count(*) n from dbo.t group by id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
go

-- ## temporal 973 shape_view_agg_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, count(*) n from dbo.t group by id;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
go

-- ## temporal 974 shape_view_nested_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt0 as select id, v from dbo.t;
go
create view vt as select * from vt0;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 975 shape_view_nested_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt0 as select id, v from dbo.t;
go
create view vt as select * from vt0;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 976 shape_view_nested_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt0 as select id, v from dbo.t;
go
create view vt as select * from vt0;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 977 shape_view_nested_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt0 as select id, v from dbo.t;
go
create view vt as select * from vt0;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 978 shape_view_schemabinding_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt with schemabinding as select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 979 shape_view_schemabinding_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt with schemabinding as select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 980 shape_view_schemabinding_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt with schemabinding as select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 981 shape_view_schemabinding_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt with schemabinding as select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 982 shape_view_nontemporal_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int);
go
create view vt as select id from dbo.c;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 983 shape_view_nontemporal_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int);
go
create view vt as select id from dbo.c;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 984 shape_view_nontemporal_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int);
go
create view vt as select id from dbo.c;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 985 shape_view_nontemporal_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create table c (id int);
go
create view vt as select id from dbo.c;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 986 shape_view_with_forst_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t for system_time all;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 987 shape_view_with_forst_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t for system_time all;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 988 shape_view_with_forst_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t for system_time all;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 989 shape_view_with_forst_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t for system_time all;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 990 shape_view_hist_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t_h;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time all;
select id, v from vt for system_time all order by 1, 2;
go

-- ## temporal 991 shape_view_hist_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t_h;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time as of @t1;
select id, v from vt for system_time as of @t1 order by 1, 2;
go

-- ## temporal 992 shape_view_hist_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t_h;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time between '2000-01-01' and @t1;
select id, v from vt for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 993 shape_view_hist_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t_h;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from vt for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 994 shape_itvf_all
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create function ft() returns table as return select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from ft() for system_time all;
select id, v from ft() for system_time all order by 1, 2;
go

-- ## temporal 995 shape_itvf_as
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create function ft() returns table as return select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from ft() for system_time as of @t1;
select id, v from ft() for system_time as of @t1 order by 1, 2;
go

-- ## temporal 996 shape_itvf_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create function ft() returns table as return select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from ft() for system_time between '2000-01-01' and @t1;
select id, v from ft() for system_time between '2000-01-01' and @t1 order by 1, 2;
go

-- ## temporal 997 shape_itvf_contained
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create function ft() returns table as return select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) n from ft() for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select id, v from ft() for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999') order by 1, 2;
go

-- ## temporal 998 view_forst_alias
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t;
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select a.id, a.v from vt for system_time all as a order by 1, 2;
select a.id, a.v from vt for system_time all a where a.v > 10 order by 1, 2;
go

-- ## temporal 999 view_forst_in_view_and_outer
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vt as select id, v from dbo.t for system_time as of '2000-01-01';
go
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) from vt for system_time all;
go

-- ## temporal 1000 join_both_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) from t for system_time all a join t for system_time as of @t1 b on a.id = b.id;
go

-- ## temporal 1001 join_forst_and_plain
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select a.id, a.v, b.v from t for system_time all a left join t b on a.id = b.id order by a.id, a.v;
go

-- ## temporal 1002 join_forst_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) from t for system_time all a join t_h h on a.id = h.id and a.ValidFrom = h.ValidFrom;
go

-- ## temporal 1003 apply_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select a.id, x.n from (values (1), (2)) a(id) cross apply (select count(*) n from t for system_time all where id = a.id) x order by a.id;
go

-- ## temporal 1004 apply_forst_correlated_time
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select h.id, h.v, x.v from t_h h outer apply (select v from t for system_time as of h.ValidTo where id = h.id) x;
go

-- ## temporal 1005 cte_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
with c as (select id, v from t for system_time all) select id, count(*) from c group by id order by id;
go

-- ## temporal 1006 cte_forst_recursive
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
with c as (select id, v, 1 lvl from t for system_time all where id = 1 union all select c.id, c.v, lvl + 1 from c where lvl < 2) select count(*) from c;
go

-- ## temporal 1007 subq_exists_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id from (values (1), (2), (3)) a(id) where exists (select 1 from t for system_time all where id = a.id) order by id;
go

-- ## temporal 1008 subq_in_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select count(*) from t_h where id in (select id from t for system_time as of @t1);
go

-- ## temporal 1009 subq_scalar_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select (select count(*) from t for system_time all) a, (select max(v) from t for system_time as of @t1) b;
go

-- ## temporal 1010 union_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time as of @t1 union select id, v from t order by 1, 2;
go

-- ## temporal 1011 except_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time all except select id, v from t order by 1, 2;
go

-- ## temporal 1012 groupby_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, count(*) n, min(v) mn, max(v) mx from t for system_time all group by id order by id;
go

-- ## temporal 1013 window_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v, count(*) over (partition by id) n from t for system_time all order by id, v;
go

-- ## temporal 1014 top_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select top 2 id, v from t for system_time all order by v desc;
go

-- ## temporal 1015 offset_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time all order by v offset 1 rows fetch next 2 rows only;
go

-- ## temporal 1016 distinct_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select distinct id from t for system_time all order by id;
go

-- ## temporal 1017 pivot_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select * from (select id, v from t for system_time all) s pivot (count(v) for id in ([1], [2])) p;
go

-- ## temporal 1018 cursor_forst
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
declare c cursor for select v from t for system_time all order by v; open c; declare @v int; fetch c into @v; while @@fetch_status = 0 begin print @v; fetch c into @v; end; close c; deallocate c;
go

-- ## temporal 1019 cursor_forst_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
declare c cursor for select v from t for system_time all for update; open c; fetch c; update t set v = 0 where current of c; close c; deallocate c;
go

-- ## temporal 1020 forst_json
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time all order by id, v for json path;
go

-- ## temporal 1021 forst_xml
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time all order by id, v for xml raw;
go

-- ## temporal 1022 forst_where_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time all where ValidTo < '9999-12-31 23:59:59.9999999' order by id, v;
select id, v from t for system_time all where ValidFrom >= @t1 order by id, v;
go

-- ## temporal 1023 forst_orderby_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id, v from t for system_time all order by ValidFrom, id;
select id, v from t for system_time all order by ValidTo desc, id;
go

-- ## temporal 1024 forst_star_count_cols
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select * from t for system_time all order by id, v;
go

-- ## temporal 1025 forst_star_hidden
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start hidden not null, ValidTo datetime2 generated always as row end hidden not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select * from t for system_time all order by id, v;
select *, ValidTo from t for system_time all where 1 = 0;
go

-- ## temporal 1026 forst_var_reassigned
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
declare @x datetime2 = '2000-01-01';
select count(*) from t for system_time as of @x;
set @x = '9999-01-01';
select count(*) from t for system_time as of @x;
go

-- ## temporal 1027 forst_loop
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
declare @i int = 0; while @i < 3 begin select count(*) from t for system_time all; set @i += 1; end;
go

-- ## temporal 1028 forst_rowcount
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 10), (2, 20);
waitfor delay '00:00:00.050';
declare @t1 datetime2 = sysutcdatetime();
waitfor delay '00:00:00.050';
update t set v = v + 1;
waitfor delay '00:00:00.050';
delete t where id = 2;
select id from t for system_time all; select @@rowcount;
go

-- ## temporal 1029 forst_lob
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, b varchar(max) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, b) values (1, replicate(cast('a' as varchar(max)), 9000));
waitfor delay '00:00:00.050';
update t set b = replicate(cast('b' as varchar(max)), 100);
waitfor delay '00:00:00.050';
update t set b = 'c';
select len(b), left(b, 1) from t for system_time all order by ValidFrom;
go

-- ## temporal 1030 forst_nvarchar_max
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, b nvarchar(max) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, b) values (1, replicate(cast(N'é' as nvarchar(max)), 5000));
waitfor delay '00:00:00.050';
update t set b = N'x';
select len(b), left(b, 1) from t for system_time all order by ValidFrom;
go

-- ## temporal 1031 forst_xml_col
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, x xml null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, x) values (1, '<a/>');
waitfor delay '00:00:00.050';
update t set x = '<b/>';
select cast(x as varchar(20)) from t for system_time all order by ValidFrom;
go

-- ## temporal 1032 forst_uniqueidentifier_key
create table t (id uniqueidentifier primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
insert t (id) values ('11111111-1111-1111-1111-111111111111');
waitfor delay '00:00:00.050';
delete t;
select count(*) from t for system_time all;
go

-- ## temporal 1033 forst_composite_key
create table t (a int, b int, v int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e), primary key (a, b)) with (system_versioning = on);
insert t (a, b, v) values (1, 1, 1), (1, 2, 2);
waitfor delay '00:00:00.050';
update t set v = v * 10;
select a, b, v from t for system_time all order by a, b, v;
go

-- ## temporal 1034 forst_clustered_pk_order
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (3, 3), (1, 1), (2, 2);
waitfor delay '00:00:00.050';
update t set v = v + 1;
select id, v from t for system_time all;
go

-- ## temporal 1035 forst_no_orderby
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (2, 2), (1, 1);
waitfor delay '00:00:00.050';
update t set v = v + 1;
select id, v from t for system_time all;
select id, v from t_h;
go

-- ## temporal 1036 drop_base
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
drop table t;
go

-- ## temporal 1037 drop_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
drop table t_h;
go

-- ## temporal 1038 drop_both
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
drop table t, t_h;
go

-- ## temporal 1039 drop_if_exists
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
drop table if exists t;
go

-- ## temporal 1040 drop_after_off
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
drop table t;
drop table t_h;
select count(*) from sys.tables;
go

-- ## temporal 1041 drop_schema
create schema s;
go
create table s.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = s.th));
drop schema s;
go

-- ## temporal 1042 drop_view_over
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view v1 with schemabinding as select id, v from dbo.t;
go
drop table t;
go

-- ## temporal 1043 truncate_base
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
truncate table t;
go

-- ## temporal 1044 truncate_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
truncate table t_h;
go

-- ## temporal 1045 truncate_after_off
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
waitfor delay '00:00:00.050';
update t set v = 1;
alter table t set (system_versioning = off);
truncate table t_h;
truncate table t;
select count(*) from t_h;
go

-- ## temporal 1046 insert_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t_h (id, v, w, ValidFrom, ValidTo) values (1, 1, 'a', '2000-01-01', '2001-01-01');
go

-- ## temporal 1047 insert_history_select
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t_h select 1, 1, 'a', '2000-01-01', '2001-01-01';
go

-- ## temporal 1048 update_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
update t_h set v = 1;
go

-- ## temporal 1049 update_history_where
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
update t_h set v = 1 where 1 = 0;
go

-- ## temporal 1050 delete_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
delete t_h;
go

-- ## temporal 1051 delete_history_where
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
delete t_h where 1 = 0;
go

-- ## temporal 1052 merge_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
merge t_h d using (select 1 id) s on d.id = s.id when matched then delete;
go

-- ## temporal 1053 insert_history_view
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create view vh as select * from t_h;
go
insert vh values (1, 1, 'a', '2000-01-01', '2001-01-01');
go

-- ## temporal 1054 insert_period_explicit
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, ValidFrom) values (1, '2000-01-01');
go

-- ## temporal 1055 insert_period_explicit_end
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, ValidTo) values (1, '2000-01-01');
go

-- ## temporal 1056 insert_period_default_kw
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, ValidFrom, ValidTo) values (1, default, default);
select count(*) from t;
go

-- ## temporal 1057 insert_period_null
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, ValidFrom) values (1, null);
go

-- ## temporal 1058 insert_period_select
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, ValidFrom, ValidTo) select 1, '2000-01-01', '2001-01-01';
go

-- ## temporal 1059 insert_period_nolist_values
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t values (1, 1, 'a', '2000-01-01', '2001-01-01');
go

-- ## temporal 1060 update_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
update t set ValidFrom = '2000-01-01';
go

-- ## temporal 1061 update_period_end
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
update t set ValidTo = ValidTo;
go

-- ## temporal 1062 update_period_nomatch
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
update t set ValidFrom = '2000-01-01' where 1 = 0;
go

-- ## temporal 1063 update_period_default
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
update t set ValidFrom = default;
go

-- ## temporal 1064 merge_period_insert
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
merge t d using (select 1 id) s on d.id = s.id when not matched then insert (id, ValidFrom) values (1, '2000-01-01');
go

-- ## temporal 1065 merge_period_update
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
merge t d using (select 1 id) s on d.id = s.id when matched then update set ValidTo = '2000-01-01';
go

-- ## temporal 1066 identity_insert_period
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, z int identity, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
set identity_insert t on;
insert t (id, z) values (1, 5);
select z from t;
go

-- ## temporal 1067 bulk_period_off
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
update t set ValidFrom = '2000-01-01';
go

-- ## temporal 1068 forst_nontemporal
create table x (id int);
select * from x for system_time all;
go

-- ## temporal 1069 forst_history
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t_h for system_time all;
go

-- ## temporal 1070 forst_period_only
create table t (id int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e));
select * from t for system_time all;
go

-- ## temporal 1071 forst_after_off
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
alter table t set (system_versioning = off);
select * from t for system_time all;
go

-- ## temporal 1072 forst_temp
create table #x (id int);
select * from #x for system_time all;
go

-- ## temporal 1073 forst_tablevar
declare @x table (id int);
select * from @x for system_time all;
go

-- ## temporal 1074 forst_func_arg
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of sysutcdatetime();
go

-- ## temporal 1075 forst_subquery_arg
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of (select sysutcdatetime());
go

-- ## temporal 1076 forst_column_arg
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of ValidFrom;
go

-- ## temporal 1077 forst_paren_literal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of ('2000-01-01');
go

-- ## temporal 1078 forst_int_arg
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of 1;
go

-- ## temporal 1079 forst_time_arg
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @x time = '10:00'; select * from t for system_time as of @x;
go

-- ## temporal 1080 forst_date_var
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @x date = '2000-01-01'; select count(*) from t for system_time as of @x;
go

-- ## temporal 1081 forst_dto_var
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
declare @x datetimeoffset = '2000-01-01 +05:00'; select count(*) from t for system_time as of @x;
go

-- ## temporal 1082 forst_bad_string
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of 'notadate';
go

-- ## temporal 1083 forst_null
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select count(*) from t for system_time as of null;
go

-- ## temporal 1084 forst_null_between
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select count(*) from t for system_time between null and '9999-12-31';
go

-- ## temporal 1085 forst_contained_noparen
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time contained in '2000-01-01', '2001-01-01';
go

-- ## temporal 1086 forst_between_to
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time between '2000-01-01' to '2001-01-01';
go

-- ## temporal 1087 forst_from_and
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time from '2000-01-01' and '2001-01-01';
go

-- ## temporal 1088 forst_unknown
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time latest;
go

-- ## temporal 1089 forst_missing_arg
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t for system_time as of;
go

-- ## temporal 1090 forst_after_alias
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t a for system_time all;
go

-- ## temporal 1091 forst_hint_before
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select * from t with (nolock) for system_time all;
go

-- ## temporal 1092 forst_hint_after
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select count(*) from t for system_time all a with (nolock);
go

-- ## temporal 1093 forst_hint_after_noalias
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select count(*) from t for system_time all with (nolock);
go

-- ## temporal 1094 forst_in_update_target
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
update t for system_time all set v = 1;
go

-- ## temporal 1095 forst_in_update_from
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
update t set v = 5 from t for system_time all a where a.id = t.id;
select v from t;
go

-- ## temporal 1096 forst_in_delete_from
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
delete t from t for system_time all a where a.id = t.id;
select count(*) from t;
go

-- ## temporal 1097 forst_in_merge_using
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
create table x (id int, n int);
merge x d using (select id, count(*) n from t for system_time all group by id) s on d.id = s.id when not matched then insert values (s.id, s.n);
select * from x;
go

-- ## temporal 1098 forst_in_merge_target
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
merge t for system_time all d using (select 1 id) s on d.id = s.id when matched then delete;
go

-- ## temporal 1099 forst_on_synonym
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
create synonym sy for dbo.t;
insert t (id) values (1);
select count(*) from sy for system_time all;
go

-- ## temporal 1100 forst_on_cte
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
with c as (select * from t) select count(*) from c for system_time all;
go

-- ## temporal 1101 forst_3part
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select count(*) from $(DB).dbo.t for system_time all;
go

-- ## temporal 1102 forst_insert_into_select
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
select id, v into x from t for system_time all;
select * from x order by v;
go

-- ## temporal 1103 forst_in_view_def_param
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create function f(@d datetime2) returns table as return select id, v from dbo.t for system_time as of @d;
go
insert t (id, v) values (1, 1);
select * from f('9999-12-31');
select * from f('2000-01-01');
go

-- ## temporal 1104 forst_in_proc_param
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create procedure p @d datetime2 as select count(*) from dbo.t for system_time as of @d;
go
insert t (id, v) values (1, 1);
exec p '9999-12-31';
exec p '2000-01-01';
exec p null;
go

-- ## temporal 1105 forst_sp_executesql
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
exec sp_executesql N'select count(*) from t for system_time as of @d', N'@d datetime2', '9999-12-31';
exec sp_executesql N'select count(*) from t for system_time between @a and @b', N'@a datetime2, @b datetime2', '2000-01-01', '9999-12-31';
exec sp_executesql N'select count(*) from t for system_time as of @d', N'@d int', 5;
go

-- ## temporal 1106 forst_proc_int_param
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
go
create procedure p @d int as select count(*) from dbo.t for system_time as of @d;
go

-- ## temporal 1107 forst_varchar_var
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
declare @d varchar(30) = '9999-12-31'; select count(*) from t for system_time as of @d;
set @d = 'junk'; select count(*) from t for system_time as of @d;
go

-- ## temporal 1108 forst_datetime_var
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
declare @d datetime = '9999-12-31'; select count(*) from t for system_time as of @d;
go

-- ## temporal 1109 forst_smalldatetime_var
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
declare @d smalldatetime = '2079-06-06'; select count(*) from t for system_time as of @d;
go

-- ## temporal 1110 forst_sqlvariant_var
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
declare @d sql_variant = cast('9999-12-31' as datetime2); select count(*) from t for system_time as of @d;
go

-- ## temporal 1111 forst_n_literal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select count(*) from t for system_time as of N'9999-12-31';
go

-- ## temporal 1112 forst_odbc_literal
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select count(*) from t for system_time as of {ts '2099-01-01 00:00:00'};
go

-- ## temporal 1113 forst_negative_lit
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
select count(*) from t for system_time as of -1;
go

-- ## temporal 1114 forst_bigdate
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select count(*) from t for system_time as of '9999-12-31 23:59:59.9999999';
select count(*) from t for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999999');
select count(*) from t for system_time contained in ('2000-01-01', '9999-12-31 23:59:59.9999998');
go

-- ## temporal 1115 forst_datetime_prec
create table t (id int primary key, s datetime2(0) generated always as row start not null, e datetime2(0) generated always as row end not null, period for system_time (s, e)) with (system_versioning = on);
insert t (id) values (1);
select count(*) from t for system_time as of '9999-12-31 23:59:59';
select count(*) from t for system_time as of '9999-12-31 23:59:58';
select case when e = '9999-12-31 23:59:59' then 1 end from t;
go

-- ## temporal 1116 forst_alias_brackets
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select [x].id from t for system_time all [x];
select x.id from t for system_time all as x;
go

-- ## temporal 1117 forst_column_qualified_by_table
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id) values (1);
select t.id from t for system_time all;
go

-- ## temporal 1118 forst_two_refs_same_table
create table dbo.t (id int not null primary key, v int null, w varchar(20) null, ValidFrom datetime2 generated always as row start  not null, ValidTo datetime2 generated always as row end  not null, period for system_time (ValidFrom, ValidTo)) with (system_versioning = on (history_table = dbo.t_h));
insert t (id, v) values (1, 1);
waitfor delay '00:00:00.050';
update t set v = 2;
select count(*) from t for system_time all a cross join t for system_time all b;
go
