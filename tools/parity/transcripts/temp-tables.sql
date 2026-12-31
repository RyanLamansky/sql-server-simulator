-- ## temp-tables 1 temp_basic
create table #t (a int primary key, b varchar(5) default 'x'); insert #t (a) values (1), (2); select * from #t order by a
go

-- ## temp-tables 2 temp_scope_proc
create proc p as begin create table #t (a int); insert #t values (5); select * from #t; end
go
exec p; select object_id('tempdb..#t') o
go

-- ## temp-tables 3 temp_outer_visible
create proc p as select * from #t
go
create table #t (a int); insert #t values (7); exec p
go

-- ## temp-tables 4 temp_dup
create table #t (a int); create table #t (b int)
go

-- ## temp-tables 5 temp_drop_recreate
create table #t (a int); drop table #t; create table #t (b varchar(3)); insert #t values ('ab'); select * from #t
go

-- ## temp-tables 6 temp_object_id
create table #t (a int); select case when object_id('tempdb..#t') is not null then 1 end x, case when object_id('#t') is not null then 1 end y
go

-- ## temp-tables 7 temp_alter
create table #t (a int); alter table #t add b int default 3; insert #t (a) values (1); select * from #t
go

-- ## temp-tables 8 temp_index
create table #t (a int); create index ix on #t (a); select name from tempdb.sys.indexes where object_id = object_id('tempdb..#t') and index_id > 0
go

-- ## temp-tables 9 temp_fk
create table #p (id int primary key); create table #c (pid int references #p(id)); insert #c values (1); select count(*) from #c
go

-- ## temp-tables 10 temp_select_into
select 1 a, 'x' b into #t; select * from #t; select name, type_name(system_type_id) from tempdb.sys.columns where object_id = object_id('tempdb..#t') order by column_id
go

-- ## temp-tables 11 temp_collation
create table #t (s varchar(10)); insert #t values ('a'); select collation_name from tempdb.sys.columns where object_id = object_id('tempdb..#t')
go

-- ## temp-tables 12 temp_truncate
create table #t (a int identity, b int); insert #t (b) values (1), (2); truncate table #t; insert #t (b) values (3); select * from #t
go

-- ## temp-tables 13 global_temp
create table ##g (a int); insert ##g values (1); select * from ##g; drop table ##g
go

-- ## temp-tables 14 tv_basic
declare @t table (a int primary key, b int unique, c as a + b, d int default 9 check (d > 0)); insert @t (a, b) values (1, 2), (3, 4); select * from @t order by a
go

-- ## temp-tables 15 tv_dup_pk
declare @t table (a int primary key); insert @t values (1); insert @t values (1); select count(*) from @t
go

-- ## temp-tables 16 tv_rollback
declare @t table (a int); begin tran; insert @t values (1); rollback; select count(*) from @t
go

-- ## temp-tables 17 tv_in_tran_temp
create table #t (a int); begin tran; insert #t values (1); rollback; select count(*) from #t
go

-- ## temp-tables 18 tv_scope
declare @t table (a int); insert @t values (1)
go
select * from @t
go

-- ## temp-tables 19 tv_update_join
declare @t table (a int, b int); insert @t values (1, 0), (2, 0); update t set b = 5 from @t t where t.a = 2; select * from @t order by a
go

-- ## temp-tables 20 tv_update_unaliased
declare @t table (a int, b int); insert @t values (1, 0); update @t set b = 1 where @t.a = 1
go

-- ## temp-tables 21 tv_alter
declare @t table (a int); alter table @t add b int
go

-- ## temp-tables 22 tv_index
declare @t table (a int, index ix (a)); insert @t values (1); select * from @t
go

-- ## temp-tables 23 tv_output
declare @t table (a int identity, b int); insert @t (b) output inserted.a, inserted.b values (10), (20)
go

-- ## temp-tables 24 tv_select_into
declare @t table (a int); select * into @t from (values (1)) v(a)
go

-- ## temp-tables 25 tv_exec_insert
declare @t table (a int); insert @t exec('select 1 union all select 2'); select count(*) from @t
go

-- ## temp-tables 26 tv_nested_proc
create proc p as select 1 a
go
declare @t table (a int); insert @t exec p; select * from @t
go

-- ## temp-tables 27 tv_name_len
declare @t table (a int); select name from tempdb.sys.tables where name like '#%' and name not like '#t%' and 1 = 0
go

-- ## temp-tables 28 tempdb_qualified
create table #t (a int); insert tempdb..#t values (1); select * from tempdb.dbo.#t
go

-- ## temp-tables 29 temp_in_func
create function f() returns int as begin return (select count(*) from #t) end
go

-- ## temp-tables 30 tv_in_func
create function f() returns @r table (a int) as begin insert @r values (1); return; end
go
select * from dbo.f()
go
