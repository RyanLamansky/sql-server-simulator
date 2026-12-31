-- ## implicit-conversions 1 q00
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s = 1 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 2 q01
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s = 1 and id = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 3 q02
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where id = 1 and s = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 4 q03
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s > 0 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 5 q04
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where n = 1.5 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 6 q05
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s = '1' order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 7 q06
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where d = s order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 8 q07
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where f = s order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 9 q08
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, s + 1 x from t where id in (1, 3) order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 10 q09
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, s + 1 x from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 11 q10
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, s + 'z' x from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 12 q11
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, n + s x from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 13 q12
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, d + s x from t where id = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 14 q13
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, cast(s as int) x from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 15 q14
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, try_cast(s as int) x, try_cast(n as decimal(5,2)) y from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 16 q15
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where dt = '2020-01-01' order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 17 q16
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where dt = 20200101 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 18 q17
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where dt > 1 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 19 q18
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where u = 'not-a-guid'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 20 q19
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where b = 1 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 21 q20
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where b = '1' order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 22 q21
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, b + 1 x from t where id = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 23 q22
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s in (1, 2) order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 24 q23
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s between 0 and 5 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 25 q24
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select max(s + 0) from t where id <> 2; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 26 q25
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select sum(cast(s as int)) from t where id in (1, 3); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 27 q26
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t order by s + 0; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 28 q27
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, case when s = 1 then 'one' else 'other' end c from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 29 q28
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, coalesce(s, 0) c from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 30 q29
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, isnull(s, 0) c from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 31 q30
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, iif(s = 'abc', 1, s) c from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 32 q31
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where s like 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 33 q32
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where f = '1e10' order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 34 q33
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where d = '1.50' order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 35 q34
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where cast(id as varchar) = s order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 36 q35
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, len(d) l, len(f) lf from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 37 q36
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id, concat(d, f, dt) c from t order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 38 q37
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select top 1 id from t where s = 1 order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 39 q38
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t where exists (select 1 where s = 1) order by id; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 40 q39
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try select id from t t1 where s = (select max(s) from t); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 41 q40
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try update t set s = s + 1 where id = 1; select s from t where id = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 42 q41
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try update t set d = s where id = 3; select d from t where id = 3; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 43 q42
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try update t set d = n where id = 1; select d from t where id = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 44 q43
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try insert t (id, d) values (9, '9.999'); select d from t where id = 9; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 45 q44
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try insert t (id, d) values (9, 'x'); select d from t where id = 9; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## implicit-conversions 46 q45
create table t (id int primary key, s varchar(10), n nvarchar(10), d decimal(5,2), f float, dt datetime, u uniqueidentifier, b varbinary(4)); insert t values (1, '1', N'1.5', 1.5, 1.5, '2020-01-01', newid(), 0x01), (2, 'abc', N'x', 2.25, 1e10, '2020-02-02', null, 0x0102), (3, '  3 ', N' 3', -1, -0.5, null, null, null), (4, '1e2', N'1,5', 0, 0, '1900-01-01', null, 0x)
go
begin try insert t (id, f) values (9, '1e400'); end try begin catch select error_number() en, error_message() em; end catch;
go
