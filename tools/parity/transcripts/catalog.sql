-- ## catalog 1
create table base (i int)
go
create table w0 (a rowversion, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w0') and is_computed = 1 order by column_id
go
create table w1 (a decimal(9, 2), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w1') and is_computed = 1 order by column_id
go
create table w2 (a date, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w2') and is_computed = 1 order by column_id
go
create table w3 (a uniqueidentifier, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w3') and is_computed = 1 order by column_id
go
create table w4 (a varbinary(16), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w4') and is_computed = 1 order by column_id
go
create table w5 (a money, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w5') and is_computed = 1 order by column_id
go
create table w6 (a float, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w6') and is_computed = 1 order by column_id
go
create table w7 (a bit, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w7') and is_computed = 1 order by column_id
go
create table w8 (a binary(5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w8') and is_computed = 1 order by column_id
go
create table w9 (a decimal(38, 0), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w9') and is_computed = 1 order by column_id
go
create table w10 (a time(2), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w10') and is_computed = 1 order by column_id
go
create table w11 (a datetimeoffset, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w11') and is_computed = 1 order by column_id
go
create table w12 (a smalldatetime, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w12') and is_computed = 1 order by column_id
go
create table w13 (a real, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w13') and is_computed = 1 order by column_id
go
create table w14 (a tinyint, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w14') and is_computed = 1 order by column_id
go
create table w15 (a bigint, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w15') and is_computed = 1 order by column_id
go
create table w16 (a smallmoney, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w16') and is_computed = 1 order by column_id
go
create table w17 (a numeric(5, 5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w17') and is_computed = 1 order by column_id
go
create table w18 (a datetime, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w18') and is_computed = 1 order by column_id
go
create table w19 (a datetime2(3), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w19') and is_computed = 1 order by column_id
go
create table w20 (a smallint, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w20') and is_computed = 1 order by column_id
go
create table w21 (a char(5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w21') and is_computed = 1 order by column_id
go
create table w22 (a nchar(5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w22') and is_computed = 1 order by column_id
go
create table w23 (a sysname, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w23') and is_computed = 1 order by column_id
go
select concat(cast(0x0000000000000A41 as rowversion), 'x'), datalength(concat(cast(0x4142434400000A41 as rowversion), 'x'))
go
select concat(cast(0x0000000000000A41 as rowversion), N'x')
go
create table s1 (a int null sparse)
go
create table s2 (a int default 1 sparse)
go
create table s3 (a int not null sparse)
go
create table s4 (a int constraint q check (a > 1) sparse)
go
create table s5 (a varchar(5) collate Latin1_General_CI_AS sparse null)
go
create table s6 (a varchar(5) sparse collate Latin1_General_CI_AS null)
go
create table s7 (a int unique sparse)
go
create table s8 (a varchar(5) null collate Latin1_General_CI_AS)
go
create table s9 (a varchar(5) not null collate Latin1_General_CI_AS)
go
create table t1 (a varchar(5) default 'x' collate Latin1_General_CI_AS)
go
create table t2 (a int null identity)
go
create table t3 (a int not null identity)
go
create table t4 (a int default 1 identity)
go
create table t5 (a int primary key identity)
go
create table t6 (a uniqueidentifier not null rowguidcol)
go
create table t9 (a int identity not null primary key)
go
create table u1 (a int check (a > 1) identity)
go
create table u2 (a varchar(5) unique collate Latin1_General_CI_AS)
go
create table u3 (a int identity not null not for replication)
go
create table u4 (a uniqueidentifier rowguidcol not null)
go
create table u5 (a uniqueidentifier primary key rowguidcol)
go

-- ## catalog 2
create table t (a int, b varchar(9)); create table p (id int primary key, x int unique, y int); create table h (Id int, Val int, check (id > 0), constraint c2 check (VAL > id))
go
exec sp_describe_first_result_set N'select * from t', null, 1
go
exec sp_describe_first_result_set N'select * from p', null, 1
go
exec sp_describe_first_result_set N'select t.a, p.y, t.a + 1 z from t join p on p.id = t.a', null, 1
go
exec sp_describe_first_result_set N'select a as q from t', null, 2
go
alter table h add check (VAL <> 5); alter table h add x int check (X > VAL)
go
select left(name, 12), parent_column_id, definition from sys.check_constraints where parent_object_id = object_id('h') order by definition
go
select left(constraint_name, 12), column_name from information_schema.constraint_column_usage where table_name = 'h' order by 1, 2
go
create table t1395 (c0y int null unique nonclustered, c1 as (convert(varchar(10), c0y)) persisted not null, c2y sysname not null)
go
exec sp_describe_first_result_set N'select * from t1395'
go
select name, is_nullable from sys.columns where object_id = object_id('t1395')
go

-- ## catalog 3
create schema s2
go
create table t (a int, b varchar(9)); create table p (id int primary key, x int unique, y int); create table s2.k (k1 int not null, k2 int not null, v int, primary key (k1, k2)); create table un (u int not null unique, w int)
go
create view v as select id, y, x + 1 z from p
go
declare @q nvarchar(max) = N'select y from p'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select id, y as q, y + 1, 5 as five from p'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select v, k2 from s2.k'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select y, z from v'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select t.a, p.y from t join p on p.id = t.a'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select u, w from un'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select count(*) c, y from p group by y'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select 1 a, ''x'' b'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select q.y from (select y from p) q'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
declare @q nvarchar(max) = N'select y from p union all select a from t'; select 1 m, column_ordinal o, is_hidden h, name, source_database d, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, is_hidden, name, source_database, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go

-- ## catalog 4
create table t (a int null, n int not null, c as a + 1 persisted not null, d as n + 1 persisted not null, e as isnull(a, 0) persisted not null, f as n * 2 persisted, g as concat(a, 'x') persisted not null, h as n); insert t (a, n) values (1, 1)
go
select * into x from t; select name, is_nullable from sys.columns where object_id = object_id('x') order by column_id
go
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id
go
create view v as select a, c, d, e, f, g, h from t
go
select name, is_nullable from sys.columns where object_id = object_id('v') order by column_id
go
select name, is_nullable from sys.dm_exec_describe_first_result_set(N'select * from t', null, 0) order by column_ordinal
go
select name, is_nullable from sys.dm_exec_describe_first_result_set(N'select c + 1 q, isnull(c, 0) r, coalesce(c, a) s, d + 1 t, case when n = 1 then c else 0 end u from t', null, 0) order by column_ordinal
go
select isnull(c, 0) i, c, c + 1 p into y from t; select name, is_nullable from sys.columns where object_id = object_id('y') order by column_id
go
create table pk (a int not null, c as a + 1 persisted primary key); select name, is_nullable from sys.dm_exec_describe_first_result_set(N'select * from pk', null, 0) order by column_ordinal
go
alter table t add z as a * 5 persisted not null
go
select a, 1 from t where 1 = 0; alter table t add z as n * 5 persisted not null; select name, is_nullable from sys.dm_exec_describe_first_result_set(N'select z from t', null, 0) order by column_ordinal
go

-- ## catalog 5
create table a (x int null unique, y int not null unique, z int); create table b (x int null unique, z int); create table c (x int not null, y int null, z int, unique (x, y)); create table d (x int null, y int not null, primary key nonclustered (y), unique clustered (x)); create table e (x int null, y int null unique, z as concat(x, 'a') unique); create table f (x int, y int not null, z int not null, unique (y), unique (z))
go
select 'a', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select * from a', null, 1) order by column_ordinal
go
select 'b', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select * from b', null, 1) order by column_ordinal
go
select 'c', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select * from c', null, 1) order by column_ordinal
go
select 'd', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select * from d', null, 1) order by column_ordinal
go
select 'e', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select * from e', null, 1) order by column_ordinal
go
select 'f', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select * from f', null, 1) order by column_ordinal
go
select 'b2', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select z from b', null, 1) order by column_ordinal
go
select 'a2', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select z from a', null, 1) order by column_ordinal
go
select 'e2', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select x from e', null, 1) order by column_ordinal
go
create table q (m int, n int, check (q.m > 1), check ([q].[n] > m), constraint k check (dbo.q.n > 5), w as (n + 1), v as (q.m * 2))
go
create table q (m int, n int, check (q.m > 1), check ([q].[n] > m), w as (n + 1))
go
select object_name(referencing_id) n, referencing_minor_id, referenced_minor_id, referenced_entity_name from sys.sql_expression_dependencies where referenced_entity_name = 'q' order by referencing_minor_id, referenced_minor_id
go

-- ## catalog 6
create table p (id int primary key, y int)
go
create procedure q as select y from p
go
select name, is_hidden, source_table, is_part_of_unique_key from sys.dm_exec_describe_first_result_set_for_object(object_id('q'), 1) order by column_ordinal
go
select name, is_hidden, source_table, is_part_of_unique_key from sys.dm_exec_describe_first_result_set_for_object(object_id('q'), 0) order by column_ordinal
go
create table #t (id int primary key, y int); select name, is_hidden, source_schema, left(source_table, 5), is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select y from #t', null, 1) order by column_ordinal
go

-- ## catalog 7
create table m (a int not null, b int not null, c int not null, v int); create unique index i1 on m (a); create unique index i2 on m (b); alter index i1 on m disable
go
create table n (a int not null, b int not null, v int); create unique index j1 on n (a); create unique index j2 on n (b)
go
create table o (a int not null constraint pk_o primary key nonclustered, b int not null, v int); create unique index o2 on o (b); alter index pk_o on o disable
go
select 'm', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select v from m', null, 1)
go
select 'n', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select v from n', null, 1)
go
select 'o', name, is_hidden, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(N'select v from o', null, 1)
go

-- ## catalog 8
create table #b (id int, v varbinary(9)); create table b (id int, v varbinary(9))
go
exec sp_describe_undeclared_parameters N'insert into #b (v) values (@p)'
go
exec sp_describe_undeclared_parameters N'select * from #b where id = @p'
go
exec sp_describe_undeclared_parameters N'insert into b (v) values (@p)'
go
exec sp_describe_undeclared_parameters N'select id into #z from b where id = @p'
go
exec sp_describe_undeclared_parameters N'select * from b where id = @p and exists (select 1 from #b)'
go
exec sp_describe_first_result_set N'select * from #b'
go
exec sp_describe_undeclared_parameters N'create table #q (i int); insert #q values (@p)'
go
declare @p varchar(1); insert b (v) values (@p)
go
declare @t table (i int); exec sp_describe_undeclared_parameters N'declare @t table (i int); insert @t values (@p)'
go

-- ## catalog 9
select 1; exec nodb.dbo.x; select 2
go
if 1 = 0 exec nodb.dbo.x; select 2
go
create proc p as select 1; exec nodb.dbo.x; select 2
go
exec p
go
begin try exec nodb.dbo.x end try begin catch select error_number(), error_state(), error_line(), error_procedure() end catch
go
select 1; exec nodb..x @a = 1; select 2
go
declare @p sysname = 'nodb.dbo.x'; select 1; exec @p; select 2
go
begin tran; exec nodb.dbo.x; select @@trancount
go
select @@trancount
go
exec('select 1; exec nodb.dbo.x'); select 3
go
exec nodb.sys.sp_who
go
exec nodb..sp_help
go
exec nodb.dbo.sp_executesql N'select 1'
go

-- ## catalog 10 names without an owner
create schema s2
go
create schema s1
go
create table s1.t (a int constraint p1 primary key, x int); create table s2.t (b int constraint p2 primary key); create table dbo.t (c int constraint p3 primary key); create table s1.only1 (a int constraint p4 primary key, r int constraint f1 references s2.t (b)); create table s2.two (a int constraint p5 primary key); create table s1.two (a int constraint p6 primary key); create table dbo.t_x (a int)
go
create procedure s1.pr @a int as select 1
go
create procedure s2.pr @b int as select 1
go
create procedure dbo.pr @c int as select 1
go
create procedure s1.ponly @d int as select 1
go
create function s1.fonly (@e int) returns int as begin return 1 end
go
exec sp_tables 't'
go
exec sp_tables 'only1'
go
exec sp_tables 'two'
go
exec sp_tables 't_'
go
exec sp_tables 't%'
go
exec sp_tables '[t]'
go
exec sp_tables 't_x'
go
exec sp_tables 't', @fUsePattern = 0
go
exec sp_tables 'two', @fUsePattern = 0
go
exec sp_tables 't', ''
go
exec sp_tables 't', '%'
go
exec sp_columns 't'
go
exec sp_columns 'only1'
go
exec sp_columns 'two'
go
exec sp_columns 't%'
go
exec sp_columns 't', '%'
go
exec sp_columns 't', ''
go
exec sp_columns 't', @fUsePattern = 0
go
exec sp_columns_100 'two'
go
exec sp_pkeys 't'
go
exec sp_pkeys 'only1'
go
exec sp_pkeys 't', ''
go
exec sp_pkeys 't', '%'
go
exec sp_pkeys 't', 's1'
go
exec sp_fkeys 't'
go
exec sp_fkeys 't', 's2'
go
exec sp_fkeys null, null, null, 'only1'
go
exec sp_fkeys null, null, null, 'only1', 's1'
go
exec sp_statistics 't'
go
exec sp_statistics 'only1'
go
exec sp_statistics 't', '%'
go
exec sp_statistics 't', ''
go
exec sp_special_columns 't'
go
exec sp_special_columns 'only1'
go
exec sp_special_columns 't', 's1'
go
exec sp_table_privileges 'two'
go
exec sp_table_privileges 't'
go
exec sp_column_privileges 't'
go
exec sp_column_privileges 'only1'
go
exec sp_stored_procedures 'pr'
go
exec sp_stored_procedures 'ponly'
go
exec sp_stored_procedures 'p%'
go
exec sp_sproc_columns 'pr'
go
exec sp_sproc_columns 'ponly'
go
exec sp_sproc_columns 'p%'
go
exec sp_sproc_columns 'pr', '%'
go
exec sp_sproc_columns 'fonly'
go
exec sp_sproc_columns_100 'pr'
go
-- ## catalog 11 an empty owner
create schema s1
go
create table s1.only1 (a int constraint p1 primary key); create table t2 (b int)
go
exec sp_tables 'only1', ''
go
exec sp_tables 'only_', ''
go
exec sp_tables 'only%', ''
go
exec sp_tables 't2', ''
go
exec sp_tables 't_', ''
go
exec sp_tables 'only1', null
go
exec sp_tables 'only_', null
go
exec sp_tables 'only1', '', null, '''TABLE'''
go
exec sp_tables 'only1', '', @fUsePattern = 0
go
exec sp_tables '%', '', null, '''TABLE'''
go
exec sp_tables null, '', null, '''TABLE'''
go
exec sp_tables 'nosuch', ''
go
exec sp_columns 'only1', ''
go
exec sp_columns 't2', ''
go
-- ## catalog 12 a case-sensitive database
create database zz_own_case collate SQL_Latin1_General_CP1_CS_AS
go
use zz_own_case
go
create table TestEntity (Id int identity constraint PkT primary key, n numeric(19,2), nt ntext, v varchar(10)); create index Ix on TestEntity (n)
go
create schema S2
go
create table S2.child (id int constraint pkc primary key, p int constraint fk1 references TestEntity (Id)); create table S2.TestEntity (x int constraint pk2 primary key)
go
create procedure Pr @A int, @b varchar(10) output as select 1
go
create function Fn (@X int) returns int as begin return @X end
go
create synonym sy for TestEntity
go
exec sp_tables 'TestEntity'
go
exec sp_tables 'testentity'
go
exec sp_tables 'Test%', 'dbo'
go
exec sp_tables 'Test%', 'DBO'
go
exec sp_tables 'TestEntity', null, 'zz_own_case', "'TABLE'"
go
exec sp_tables 'TestEntity', '%', 'zz_own_case', "'table'"
go
exec sp_tables @table_name = 'TestEntity', @table_owner = 'dbo', @fUsePattern = 0
go
exec sp_tables 'TestEntity', 'dbo', 'ZZ_OWN_CS'
go
exec sp_columns 'TestEntity'
go
exec sp_columns 'testentity'
go
exec sp_columns 'TestEntity', 'dbo', null, 'id'
go
exec sp_columns 'TestEntity', 'dbo', null, 'I%'
go
exec sp_columns_100 'TestEntity', 'dbo', null, 'n_'
go
exec sp_pkeys 'TestEntity'
go
exec sp_pkeys 'testentity'
go
exec sp_pkeys 'child'
go
exec sp_pkeys 'child', 'S2'
go
exec sp_pkeys 'child', 's2'
go
exec sp_fkeys 'TestEntity'
go
exec sp_fkeys @fktable_name = 'child'
go
exec sp_fkeys @fktable_name = 'child', @fktable_owner = 'S2'
go
exec sp_fkeys 'sy'
go
exec sp_fkeys 'testentity', 'dbo'
go
exec sp_statistics 'TestEntity'
go
exec sp_statistics 'testentity'
go
exec sp_statistics 'TestEntity', 'dbo', null, 'ix'
go
exec sp_statistics 'child'
go
exec sp_special_columns 'TestEntity'
go
exec sp_special_columns 'child'
go
exec sp_special_columns 'testentity'
go
exec sp_table_privileges 'TestEntity', 'dbo'
go
exec sp_table_privileges 'testentity', 'dbo'
go
exec sp_column_privileges 'TestEntity', 'dbo', null, 'Id'
go
exec sp_column_privileges 'TestEntity', 'dbo', null, 'id'
go
exec sp_stored_procedures 'Pr'
go
exec sp_stored_procedures 'pr'
go
exec sp_stored_procedures 'P%', 'dbo'
go
exec sp_sproc_columns 'Pr'
go
exec sp_sproc_columns 'pr'
go
exec sp_sproc_columns 'Pr', null, null, '@a'
go
exec sp_sproc_columns 'Pr', null, null, '%'
go
exec sp_sproc_columns 'Pr', null, null, '@RETURN_VALUE'
go
exec sp_sproc_columns 'Pr', null, null, '@return_value'
go
exec sp_sproc_columns_100 'Fn'
go
exec sp_datatype_info
go
exec sp_help 'testentity'
go
exec sp_helptext 'PR'
go
exec sp_helpindex 'testentity'
go
exec sp_depends 'testentity'
go
exec sp_spaceused 'testentity'
go
exec sp_rename 'testentity', 'x'
go
select name from sys.tables where name = 'testentity'
go
select TABLE_NAME from INFORMATION_SCHEMA.TABLES where TABLE_NAME like 'test%'
go
select table_name from information_schema.tables
go
select * from SYS.tables
go
select NAME from sys.tables
go
-- ## catalog 13 the list of table types
create table tt1 (a int)
go
create view tv1 as select 1 a
go
exec sp_tables 't_1', null, null, N'''TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''''''TABLE'''',''''VIEW'''''''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''''''TABLE'''',''''VIEW''''''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLE'',''VIEW'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLE'',''VIEW''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''''TABLE'''''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''''TABLE''''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'x''TABLE''y'
go
exec sp_tables @table_name = 'tt1', @table_type = N'x''TABLE''y', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''VIEW''''TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''VIEW''''TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'TABLE'
go
exec sp_tables @table_name = 'tt1', @table_type = N'TABLE', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLE'
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLE', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''table'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''table''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N''' TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N''' TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLE '''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLE ''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''SYSTEM TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''SYSTEM TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''SYSTEM TABLE'',''TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''SYSTEM TABLE'',''TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N''''''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N''''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N''
go
exec sp_tables @table_name = 'tt1', @table_type = N'', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'%'
go
exec sp_tables @table_name = 'tt1', @table_type = N'%', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''%'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''%''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''T%'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''T%''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLE'' ,''VIEW'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLE'' ,''VIEW''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''BASE TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''BASE TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''BASE TABLE'',''TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''BASE TABLE'',''TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'[''TABLE'']'
go
exec sp_tables @table_name = 'tt1', @table_type = N'[''TABLE'']', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'"TABLE"'
go
exec sp_tables @table_name = 'tt1', @table_type = N'"TABLE"', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLES'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLES''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''VIEW'',,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,''TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''VIEW'',,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,''TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''VIEW'',,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,''TABLE'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''VIEW'',,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,,''TABLE''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''SYNONYM'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''SYNONYM''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''GLOBAL TEMPORARY'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''GLOBAL TEMPORARY''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLE'',''VIEW'',''SYNONYM'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''TABLE'',''VIEW'',''SYNONYM''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''taßle'''
go
exec sp_tables @table_name = 'tt1', @table_type = N'''taßle''', @fUsePattern = 0
go
exec sp_tables 't_1', null, null, N'''TABLE'''
go
exec sp_tables 't_1', null, null, N'''table'''
go
exec sp_tables 't_1', null, null, N'''''''TABLE'''',''''VIEW'''''''
go
exec sp_tables 't_1', null, null, N'''Table'',''VIEW'''
go
-- ## catalog 14 the rows a routine returns by
create procedure pr @a int, @b varchar(10) output as select 1
go
exec sp_sproc_columns_100 'pr', null, null, null, '3'
go
exec sp_sproc_columns_100 'pr', null, null, '%', '3'
go
exec sp_sproc_columns_100 'pr', null, null, '@a', '3'
go
exec sp_sproc_columns_100 'pr', null, null, '@%', '3'
go
exec sp_sproc_columns_100 'pr', null, null, '', '3'
go
exec sp_sproc_columns_100 'p%', null, null, '%', '3'
go
exec sp_sproc_columns_100 'pr', 'dbo', null, '%', '3'
go
exec sp_sproc_columns_100 'pr', '%', null, '%', '3'
go
exec sp_sproc_columns_100 'pr', 'dbo', null, '@R%', '3'
go
exec sp_sproc_columns_100 'pr', null, null, '@RETURN_VALUE', '3'
go
exec sp_sproc_columns_100 '%', 'dbo', null, '@r%'
go
exec sp_sproc_columns_100 'pr', null, null, 'a'
go
create function fs (@x int) returns int as begin return @x end
go
create function ft (@x int) returns table as return select @x a
go
create function fm (@x int) returns @t table (a int, b varchar(3)) as begin return end
go
exec sp_sproc_columns_100 'fs', null, null, null
go
exec sp_sproc_columns_100 'fs', null, null, '%'
go
exec sp_sproc_columns_100 'fs', null, null, '@RETURN%'
go
exec sp_sproc_columns_100 'ft', null, null, null
go
exec sp_sproc_columns_100 'ft', null, null, '%'
go
exec sp_sproc_columns_100 'fm', null, null, null
go
exec sp_sproc_columns_100 'fm', null, null, '%'
go
exec sp_sproc_columns_100 'fm', null, null, 'a'
go
exec sp_sproc_columns_100 'fm', null, null, '@TABLE_RETURN_VALUE'
go
exec sp_sproc_columns 'fm', null, null, '%'
go
exec sp_sproc_columns 'fs', null, null, '%'
go
exec sp_sproc_columns_100 'fs', null, null, '@return_value'
go
exec sp_sproc_columns_100 'fs', null, null, '%', 3, 0
go
exec sp_sproc_columns_100 'fs', null, null, null, 3, 0
go
create procedure pr2 @a int as select 1
go
exec sp_sproc_columns_90 'pr2', null, null, '%'
go
exec sp_sproc_columns_90 'fm', null, null, '%'
go
exec sp_sproc_columns 'pr2', null, null, '%'
go
exec sp_sproc_columns 'pr2', null, null, '@R%'
go
exec sp_sproc_columns_90 'pr2', null, null, null
go
exec sp_sproc_columns_170 'pr2', null, null, '%'
go
exec sp_sproc_columns_100 'pr2', null, null, '@return_value'
go
-- ## catalog 15 a column, an index or a key renamed without its type
create table dbo.t (id int not null constraint pk_t primary key, a int constraint uq_a unique, b int constraint df_b default 1, c int constraint ck_c check (c > 0), d int constraint fk_d references dbo.t(id)); create index ix_b on t(b); create statistics st_c on t(c)
go
create schema s2
go
create table s2.u (id int not null constraint pk_u primary key, pk_same int); create index pk_same on s2.u(pk_same); create type dbo.ty from int
go
exec sp_rename 'dbo.t.pk_t', 'pk_t2'
go
exec sp_rename 'dbo.t.uq_a', 'uq_a2'
go
exec sp_rename 'dbo.t.ix_b', 'ix_b2'
go
exec sp_rename 't.ix_b', 'ix_b3'
go
exec sp_rename 't.ix_b2', 'ix_b3'
go
exec sp_rename 'dbo.t.b', 'b2'
go
exec sp_rename 't.b', 'b2'
go
exec sp_rename 't.b2', 'b3'
go
exec sp_rename 'dbo.t.ck_c', 'ck_c2'
go
exec sp_rename 'dbo.t.df_b', 'df_b2'
go
exec sp_rename 'dbo.t.fk_d', 'fk_d2'
go
exec sp_rename 't.fk_d', 'fk_d2'
go
exec sp_rename 'dbo.ck_c', 'ck_c2'
go
exec sp_rename 'dbo.t.st_c', 'st_c2'
go
exec sp_rename 's2.u.pk_same', 'zz'
go
exec sp_rename 'dbo.ty', 'ty2'
go
exec sp_rename 'dbo.t.nosuch', 'x'
go
exec sp_rename 't.nosuch', 'x'
go
exec sp_rename 'dbo.nosuch.a', 'x'
go
exec sp_rename 'nosuch.dbo.t.a', 'x'
go
exec sp_rename 't', 't9'
go
exec sp_rename 't9.a', 'a9', 'OBJECT'
go
exec sp_rename 'dbo.t9.pk_t2', 'pk_t3', 'OBJECT'
go
exec sp_rename 'dbo.t9.pk_t2', 'pk_t3', 'INDEX'
go
select name, type from sys.objects where is_ms_shipped = 0 order by name
go
select name from sys.indexes where object_id in (object_id('t9'), object_id('s2.u')) order by name
go
select name from sys.columns where object_id in (object_id('t9'), object_id('s2.u')) order by name
go
select name from sys.stats where object_id in (object_id('t9'), object_id('s2.u')) order by name
go
declare @n nvarchar(300) = db_name() + N'.dbo.t9.uq_a2'; exec sp_rename @n, 'uq_a3'
go
declare @n nvarchar(300) = db_name() + N'.dbo.t9.ix_b3'; exec sp_rename @n, 'ix_b4'
go
declare @n nvarchar(300) = db_name() + N'.dbo.t9.a'; exec sp_rename @n, 'a4'
go
declare @n nvarchar(300) = db_name() + N'.dbo.t9'; exec sp_rename @n, 't10'
go
declare @n nvarchar(300) = db_name() + N'.dbo.nosuch'; exec sp_rename @n, 't10'
go
declare @n nvarchar(300) = db_name() + N'.dbo.nosuch.a'; exec sp_rename @n, 't10'
go
declare @n nvarchar(300) = db_name() + N'.dbo.t10.nosuch'; exec sp_rename @n, 't10'
go
select name from sys.indexes where object_id in (object_id('t10'), object_id('s2.u')) order by name
go
create table dbo.zzt (id int not null constraint zzpk primary key, a int, b int constraint a unique, c int constraint b unique);
go
create unique clustered index ix_v on dbo.zzv(id)
go
exec sp_rename 'dbo.zzt.a', 'q'
go
exec sp_rename 'dbo.zzt.b', 'q'
go
exec sp_rename 'dbo.zzt.a', 'q', 'column'
go
exec sp_rename 'master.dbo.zzt.a', 'q'
go
exec sp_rename 'nosuch.dbo.zzt', 'q'
go
exec sp_rename 'nosuch.dbo.zzt.a', 'q', 'column'
go
exec sp_rename 'nosuch.dbo.zzt.a', 'q', 'index'
go
exec sp_rename 'nosuch.dbo.zzt.a', 'q', 'object'
go
exec sp_rename 'nosuch.dbo.zzt.a', 'q', 'statistics'
go
exec sp_rename 'a.b.c.d.e', 'q'
go
exec sp_rename 'dbo.zzv.ix_v', 'ix_v2'
go
exec sp_rename 'dbo.zzt.zzpk', 'a'
go
exec sp_rename 'dbo.zzt.zzpk', 'zzt'
go
-- ## catalog 16 a view's column renamed
create table t (a int, b int not null, c varchar(5)); insert t values (1, 2, 'x')
go
create view v as select a, b, c as cc from t
go
create view w (p, q) as select a, b from v
go
create view x as select * from v
go
create procedure pr as select a, b from v
go
exec sp_rename 'dbo.v.a', 'a2', 'COLUMN'
go
select * from v
go
select a2 from v
go
select a from v
go
select name, column_id, is_nullable from sys.columns where object_id = object_id('v') order by column_id
go
select column_name from information_schema.columns where table_name = 'v' order by ordinal_position
go
select definition from sys.sql_modules where object_id = object_id('v')
go
select * from w
go
select * from x
go
exec pr
go
exec sp_rename 'v.b', 'b2'
go
exec sp_rename 'v.cc', 'B2', 'COLUMN'
go
exec sp_rename 'v.nosuch', 'B2', 'COLUMN'
go
exec sp_rename 'v.cc', 'c''c', 'column'
go
select [c'c], b2 from v where b2 = 2 order by a2
go
update v set a2 = 5
go
insert v (a2, b2) values (7, 8)
go
select * from t
go
select * into t2 from v
go
select name from sys.columns where object_id = object_id('t2') order by column_id
go
exec sp_refreshview 'v'
go
select * from v
go
exec sp_rename 'w.p', 'p2', 'column'
go
select * from w
go
exec sp_refreshview 'w'
go
begin tran; exec sp_rename 'v.a', 'zz', 'column'; select * from v; rollback; select * from v
go
create view sb with schemabinding as select a, b from dbo.t
go
exec sp_rename 'sb.a', 'a2', 'column'
go
select * from sb
go
create view sb2 with schemabinding as select b from dbo.sb
go
exec sp_rename 'sb.b', 'b2', 'column'
go
create unique clustered index ix on sb(b)
go
exec sp_rename 'sb.a2', 'a3', 'column'
go
exec sp_rename 'sb.b', 'b3', 'column'
go
select * from sb
go
select i.name, c.name from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('sb')
go
create trigger tv on v instead of insert as select a, b from inserted
go
exec sp_rename 'v.a', 'a8', 'column'
go
insert v (a8, b) values (1, 2)
go
alter view v as select a, b from t
go
select * from v
go
exec sp_rename 'v.a', 'b', 'column'
go
exec sp_rename 'v.a', 'A', 'column'
go
select * from v
go
create function f() returns table as return select a, b from t
go
exec sp_rename 'f.a', 'a2', 'column'
go
exec sp_columns 'v'
go
-- ## catalog 17 a renamed view column beside its triggers and indexes, and a list adding a key and what rests on it
create table t (a int, b int, c int); insert t values (1, 2, 3)
go
create view v as select a, b, c from t
go
create trigger tr on v instead of insert, update, delete as select a, b from inserted; select a, b from deleted
go
exec sp_rename 'v.b', 'bb', 'COLUMN'
go
insert v (a, bb, c) values (12, 1, 5)
go
update v set bb = 7
go
delete v where bb = 2
go
create trigger tr2 on v instead of insert as select bb from inserted
go
alter trigger tr on v instead of insert, update, delete as select bb from inserted
go
alter trigger tr on v instead of insert, update, delete as select * from inserted; if update(b) select 'b'; select columns_updated()
go
insert v (a, bb, c) values (12, 1, 5)
go
update v set bb = 7
go
insert v (a, b, c) values (12, 1, 5)
go
insert v (a, bb) output inserted.bb values (1, 2)
go
insert v (a, bb) output inserted.b values (1, 2)
go
exec sp_refreshview 'v'
go
insert v (a, b, c) values (12, 1, 5)
go
create view iv with schemabinding as select a, b, c from dbo.t
go
create unique clustered index ix on iv(a)
go
exec sp_rename 'iv.a', 'aa', 'column'
go
select * from iv
go
select c.name from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('iv')
go
declare @n nvarchar(200) = db_name() + '..t.c'; exec sp_rename @n, 'cc', 'column'
go
declare @n nvarchar(200) = db_name() + '..iv.ix'; exec sp_rename @n, 'ix2'
go
create table k (a int not null constraint kp primary key nonclustered, b int not null constraint ku unique)
go
create unique clustered index kp on k(a) with (drop_existing = on, ignore_dup_key = on)
go
create unique index ku on k(b) with (drop_existing = on, ignore_dup_key = on)
go
create table k2 (a int references k)
go
create unique clustered index kp on k(b) with (drop_existing = on)
go
create clustered index kp on k(a) with (drop_existing = on)
go
create unique clustered index kp on k(a desc) with (drop_existing = on)
go
create table bt (bn varbinary(8), s varchar(8)); insert bt values (0x41, 'a'), (0x61, 'A'), (0x42, 'b')
go
select substring(bn, 1, 1), count(*) from bt group by left(bn, 1)
go
select left(bn, 1), count(*) from bt group by substring(bn, 1, 1)
go
select distinct left(bn, 1) from bt order by substring(bn, 1, 1)
go
select left(bn, 1), count(*) from bt group by left(bn, 1)
go
select left(s, 1), count(*) from bt group by substring(s, 1, 1)
go
create table nq (x int);
go
alter table nq add a int, constraint m unique (a), e int constraint ff references nq(a)
go
alter table nq add a2 int not null, e2 int constraint ff2 references nq, constraint m2 primary key (a2)
go
alter table nq add e3 int constraint ff3 references nq(a3), a3 int unique
go
select f.name, i.name from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.parent_object_id = object_id('nq') and i.name not like 'UQ%' order by 1
go
-- ## catalog 18 what a constraint pins, signs and a later clustered key
create schema zs
go
create function f1() returns int as begin return 1 end
go
create function f2(@a int) returns bit as begin return 1 end
go
create function f3(@a int) returns int as begin return @a end
go
create function f4() returns int as begin return 1 end
go
create sequence s1 start with 1
go
create sequence s2 start with 1
go
create table t (a int default dbo.f1(), b int check (dbo.f2(b) = 1), c as dbo.f3(a), d int default next value for s1)
go
create table t1 (e int default (1 + next value for dbo.s1))
go
create table t2 (e int default (next value for dbo.s2))
go
create table t3 (a int, e int default ((next value for dbo.s2)))
go
create table t4 (a int, e int default (cast(next value for dbo.s2 as int)))
go
create table t5 (a int, e int default (-next value for dbo.s2))
go
create table t6 (a int, e varchar(20) default (concat('x', next value for dbo.s2)))
go
create table t7 (a int, e int default (next value for dbo.s2 + 1))
go
create table t8 (a int); alter table t8 add e int default (1 + next value for dbo.s2)
go
select object_name(parent_object_id) t, definition from sys.default_constraints order by 1
go
exec sp_rename 'f1', 'g1'
go
exec sp_rename 'dbo.f2', 'g2', 'object'
go
exec sp_rename 'f3', 'g3'
go
exec sp_rename 'f4', 'g4'
go
exec sp_rename 's1', 'r1'
go
exec sp_rename 's2', 'r2'
go
alter schema zs transfer dbo.f1
go
alter schema zs transfer dbo.f2
go
alter schema zs transfer dbo.f3
go
alter schema zs transfer dbo.g4
go
alter schema zs transfer dbo.s1
go
alter schema zs transfer dbo.r2
go
drop sequence s1
go
drop function f1
go
alter sequence s1 restart with 5
go
select schema_name(schema_id) s, name, type from sys.objects where type in ('FN', 'SO') order by 2
go
alter table t add constraint pk primary key nonclustered (b), constraint uc unique clustered (d)
go
create table u (a int not null, c int not null, d int)
go
alter table u add constraint pk2 primary key (a), constraint uc2 unique clustered (c)
go
select name, type_desc, index_id from sys.indexes where object_id = object_id('u') order by index_id
go
create table v (a int not null, c int not null, d int)
go
alter table v add constraint uc3 unique clustered (c), constraint pk3 primary key (a)
go
select name, type_desc, index_id from sys.indexes where object_id = object_id('v') order by index_id
go
create table w (a int not null, c int not null, d int)
go
alter table w add constraint uc4 unique (c), constraint pk4 primary key clustered (a), constraint uc5 unique clustered (d)
go
raiserror('%d', 16, 1, +1)
go
raiserror('%d', 16, 1, -1)
go
raiserror('%d', 16, 1, 1.5)
go
raiserror('%s', 16, 1, -1)
go
raiserror('%d', +16, 1, 1)
go
raiserror('%d', -16, 1, 1)
go
raiserror('%d', 16, +1, 1)
go
raiserror('%d', 16, 1, - 1)
go
raiserror('%d', 16, 1, -0x1)
go
raiserror('%d', 16, 1, 0x1)
go
raiserror('%d', 16, 1, null)
go
raiserror('%d', 16, 1, $1)
go
set rowcount -0
go
set rowcount +1
go
set rowcount -1
go
set rowcount 0
go
