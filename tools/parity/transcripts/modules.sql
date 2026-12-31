-- ## modules 1
create function fs(@a int, @b int = 7) returns int as begin return @a * 10 + @b end
go
create function fz() returns int as begin return 4 end
go
create function fv(@a varchar(3)) returns varchar(5) as begin return @a + '!' end
go
create function fdiv(@a int) returns int as begin return 1 / @a end
go
create function fdt(@a date) returns date as begin return dateadd(day, 1, @a) end
go
exec fs
go
exec fs @z = 1
go
exec fs 1, @z = 2
go
exec fs @a = 1, @z = 2
go
exec fs @a = 1, @a = 2
go
exec fs @a = 'x'
go
exec fs @a = 'x', @a = 2
go
exec fs @a = 'x', @z = 2
go
exec fs 1, 2, 3
go
exec dbo.fs 1, 2, 3
go
exec fz 1
go
exec fz @q = 1
go
declare @x int = 5, @r int; exec @r = fs @x output, 4; select @x, @r
go
declare @x int = 5, @r int; exec @r = fs @a = @x output, @a = 6; select @x, @r
go
declare @r int; exec @r = fs default, 4; select @r
go
declare @r int; exec @r = fs 4, default; select @r
go
declare @r varchar(9); exec @r = fv 'abcdef'; select @r
go
declare @r varchar(2); exec @r = fv 'abcdef'; select @r
go
declare @r int = 5; exec @r = fv 'ab'; select @r
go
declare @r int = 5; exec @r = fdiv 0; select @r, @@error
go
exec dbo.fdiv 0
go
exec DBO.fdiv @a = 0
go
declare @d datetime = '2024-01-01'; exec fdt @d
go
exec fdt 5
go
declare @i int = 5; exec fdt @i
go
exec fdt 'garbage'
go
exec dbo.fdt 'garbage'
go
declare @r money; exec @r = fdt '2024-01-01'; select @r
go
begin try exec dbo.fdiv 0 end try begin catch select error_number(), error_procedure(), error_line() end catch
go
begin try exec dbo.fs end try begin catch select error_number(), error_procedure(), error_line() end catch
go

-- ## modules 2
create function f1(@a int) returns int as
begin
  declare @x int = 3;
  set @x = 1 / @a;
  return @x + 5
end
go
create function f2(@a int) returns int as
begin
  declare @x int = 3;

  select @x = 1 / @a;
  set @x = @x + 1;
  return @x
end
go
create function f3(@a int) returns int as
begin
  declare @x int = 3;
  declare @t table (i int primary key);
  insert @t values (1), (@a);
  select @x = count(*) + @x from @t;
  return @x
end
go
create function f4(@a int) returns int as
begin
  return dbo.f1(@a) + 1
end
go
create function f5(@a int) returns int as
begin
  declare @x int = 3;
  exec @x = f1 @a;
  return @x
end
go
create function f6(@a int) returns int as
begin
  if @a = 0 return 1 / @a;
  return isnull(object_id(N'f6'), 0) * 0 + @@procid * 0 + @@nestlevel
end
go
create proc p as
begin
  declare @r int = 9;
  exec @r = f1 0;
  select @r, @@error, @@rowcount;
  exec @r = f6 1;
  select @r;
  select dbo.f6(1)
end
go
declare @r int = 9; exec @r = f1 0; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f2 0; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f3 1; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f3 2; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f4 0; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f5 0; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f5 1; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f6 0; select @r, @@error, @@rowcount
go
declare @r int = 9; exec @r = f6 1; select @r, @@error, @@rowcount
go
exec p
go
begin try exec f1 0 end try begin catch select error_number(), error_procedure(), error_line(), xact_state() end catch
go
begin try exec f4 0 end try begin catch select error_number(), error_procedure(), error_line() end catch
go
begin try select dbo.f4(0) end try begin catch select error_number(), error_procedure(), error_line() end catch
go
set xact_abort on; begin tran; exec f1 0; select @@trancount
go
if @@trancount > 0 rollback
go
select 5; exec f1 1; select @@rowcount
go
select 5; exec f6 1; select @@rowcount, @@error
go
set nocount on; exec f6 1; select 1
go
create table t (a int); insert t exec f1 1; select * from t
go
exec f1 1 with recompile
go
exec f1 1 with result sets none
go
exec('exec f1 0; select 1')
go
exec sp_executesql N'exec @r = f1 1', N'@r int output', 3
go
declare @r int; exec sp_executesql N'exec @r = f1 1', N'@r int output', @r output; select @r
go

-- ## modules 3
create trigger zz_tr on zz_t for insert as
go
create trigger zz_tr on zz_t for insert as ;
go
create trigger zz_tr on zz_t for insert as begin end
go
create trigger zz_tr on zz_t for insert as begin ; end
go
create trigger zz_tr on zz_t for insert as l:
go
drop trigger if exists zz_tr
go
create function zz_f() returns int as begin end
go
create function zz_f() returns int as begin ; end
go
create function zz_f() returns @t table (a int) as begin end
go
create function zz_f() returns @t table (a int) as begin return end
go
drop function if exists zz_f
go
create procedure zz_q () as select 1
go
create procedure zz_q as
go
drop procedure if exists zz_q
go
create procedure zz_q as ;
go
drop procedure if exists zz_q
go
create procedure zz_q as ;;
go
drop procedure if exists zz_q
go
create procedure zz_q as begin end
go
drop procedure if exists zz_q
go
begin try select 1 end try begin catch ;; end catch
go
begin try ; end try begin catch end catch
go
begin try ; select 1 end try begin catch ; select 2 end catch
go
begin try select 1 end try begin catch ; select 2 ; end catch
go
if 1 = 1 ;
go
if 1 = 1 ; else select 1
go
drop type zz_n.a.b
go
drop type a.zz_n
go
drop type if exists a.zz_n
go
drop schema if exists zz_n
go
drop schema zz_n, zz_m
go
drop type zz_n, zz_m
go

-- ## modules 4
create table c (id int primary key, name varchar(30), parent int, credit decimal(9, 2)); insert c values (1, 'Ann', null, 10), (2, 'Bob', 1, 20.5), (3, 'Cid', 1, null), (4, 'Dee', 2, 7)
go
create table o (id int identity primary key, cid int, total money, placed date, status char(1)); insert o (cid, total, placed, status) values (1, 10, '2026-01-05', 'N'), (1, 20, '2026-02-10', 'S'), (2, 5.5, '2026-02-11', 'N'), (3, 100, '2026-03-01', 'C')
go
create function fullname (@id int) returns varchar(100) as begin declare @n varchar(100), @p int; select @n = name, @p = parent from c where id = @id; while @p is not null begin select @n = name + '/' + @n, @p = parent from c where id = @p end return @n end
go
create function fact (@n int) returns bigint as begin if @n <= 1 return 1; return @n * dbo.fact(@n - 1) end
go
create function csv (@cid int) returns varchar(max) as begin declare @r varchar(max); select @r = coalesce(@r + ',', '') + cast(total as varchar(20)) from o where cid = @cid order by id; return @r end
go
create function initcap (@s varchar(50)) returns varchar(50) as begin declare @i int = 1, @r varchar(50) = '', @c char(1), @p char(1) = ' '; while @i <= len(@s) begin set @c = substring(@s, @i, 1); set @r += case when @p = ' ' then upper(@c) else lower(@c) end; set @p = @c; set @i += 1 end return @r end
go
create function monthstart (@d date) returns date with schemabinding as begin return dateadd(month, datediff(month, 0, @d), 0) end
go
create procedure addorder @cid int, @total money, @id int output as begin set nocount on; if not exists (select 1 from c where id = @cid) begin raiserror('no customer %d', 16, 1, @cid); return -1 end; begin try begin tran; insert o (cid, total, placed, status) values (@cid, @total, '2026-04-01', 'N'); set @id = scope_identity(); update c set credit = isnull(credit, 0) - @total where id = @cid; if (select credit from c where id = @cid) < -50 throw 50001, 'over credit', 1; commit; return 0 end try begin catch if @@trancount > 0 rollback; set @id = null; throw end catch end
go
create procedure page @page int, @size int = 2, @sort varchar(10) = 'id' as select id, name, count(*) over () total from c order by case when @sort = 'name' then name end desc, case when @sort = 'id' then id end offset (@page - 1) * @size rows fetch next @size rows only
go
create procedure dyn @col sysname, @v int as begin declare @sql nvarchar(max) = N'select id, name from c where ' + quotename(@col) + N' = @v order by id'; exec sp_executesql @sql, N'@v int', @v = @v end
go
create trigger otr on o after insert, update as begin set nocount on; if update(total) update c set credit = isnull(credit, 0) + 1 from c join inserted i on i.cid = c.id end
go
select id, dbo.fullname(id) from c order by id
go
select dbo.fact(5), dbo.fact(20)
go
select id, dbo.csv(id) from c order by id
go
select dbo.initcap('hello wORLD foo'), dbo.initcap(''), dbo.initcap(null)
go
select dbo.monthstart(placed) m, sum(total) t from o group by dbo.monthstart(placed) order by m
go
declare @id int, @rc int; exec @rc = addorder 1, 12.5, @id output; select @rc, @id; select * from c where id = 1; select count(*) from o
go
declare @id int, @rc int; exec @rc = addorder 99, 1, @id output; select @rc, @id
go
declare @id int = 7, @rc int = 5; begin try exec @rc = addorder 2, 500, @id output end try begin catch select error_number(), error_message(), error_procedure(), error_line(), @@trancount end catch; select @rc, @id; select credit from c where id = 2; select count(*) from o; insert o (cid, total, placed, status) values (2, 1, '2026-05-01', 'N'); select scope_identity()
go
exec page 1
go
exec page 2, @sort = 'name'
go
exec page 1, 10, 'name'
go
exec dyn 'parent', 1
go
exec dyn 'id]; drop table c; --', 1
go
exec dyn 'nosuch', 1
go
select c.name, x.* from c outer apply (select top 1 total, status from o where o.cid = c.id order by placed desc) x order by c.id
go
update o set status = 'X' where cid = 1; select credit from c where id = 1; update o set total = total where cid = 1; select credit from c where id = 1
go
declare @t table (id int, r varchar(20)); update o set status = 'Z' output inserted.id, deleted.status + '>' + inserted.status into @t where total > 50; select * from @t
go
declare cur cursor local fast_forward for select id, name from c order by id; declare @i int, @n varchar(30), @r varchar(200) = ''; open cur; fetch next from cur into @i, @n; while @@fetch_status = 0 begin set @r += concat(@i, @n, ';'); fetch next from cur into @i, @n end close cur; deallocate cur; select @r
go
with x as (select *, row_number() over (partition by cid order by placed desc) rn from o) delete x where rn > 1; select id, cid from o order by id
go
select status, count(*) n, sum(total) s from o group by rollup(status) order by grouping(status), status
go
select name, isnull(cast(credit as varchar(20)), 'n/a') from c order by credit desc, id
go
select format(sum(total), 'C', 'en-US') from o
go
select datename(month, placed) + ' ' + cast(year(placed) as varchar) m from o order by placed
go
merge c using (values (4, 'Dee2'), (5, 'Eve')) s(id, name) on s.id = c.id when matched then update set name = s.name when not matched then insert (id, name) values (s.id, s.name) output $action, inserted.id, deleted.name; select count(*) from c
go
truncate table o; insert o (cid, total) values (1, 1); select id from o
go
select top 2 with ties parent, name from c order by parent
go

-- ## modules 5
create table t (id int identity primary key, a int, txt text, r rowversion, c as a + 1); create table u (k int not null, x int not null, y int not null, z int); create unique index i1 on u (x); create unique index i2 on u (y); alter index i1 on u disable; create table w (k int not null, v int); create unique index w1 on w (k); alter index w1 on w disable; create table m (a int, b int not null unique, r rowversion)
go
create synonym sy for t
go
create synonym sv for vt
go
create view vt as select id, a, txt, r, c from t
go
create view vj as select t.id, t.a, w.v, w.k, t.txt, t.c from t join w on w.k = t.id
go
create view vm as select a from m
go
create procedure dq @q nvarchar(max) as select 1 m, column_ordinal o, name, is_hidden h, is_nullable n, is_identity_column i, is_updateable u, is_computed_column cc, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, name, is_hidden, is_nullable, is_identity_column, is_updateable, is_computed_column, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) union all select 0, column_ordinal, name, is_hidden, is_nullable, is_identity_column, is_updateable, is_computed_column, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 0) order by 1, 2
go
exec dq N'select a from sy'
go
exec dq N'select a, id from vt'
go
exec dq N'select id, a, v, c from vj'
go
exec dq N'select v, k from vj'
go
exec dq N'select z from u'
go
exec dq N'select v from w'
go
exec dq N'declare @t table (id int primary key, a int); select a from @t'
go
exec dq N'select name from sys.objects'
go
exec dq N'insert m (a, b) output inserted.a, inserted.b, 5 q values (1, 1)'
go
exec dq N'delete m output deleted.a, deleted.r'
go
exec dq N'update m set a = 1 output inserted.a, deleted.b'
go
exec dq N'select a from vm'
go
exec dq N'select v.a from vm v left join t on t.id = v.a'
go
exec dq N'select t.a, vm.a from vm left join t on t.id = vm.a'
go
exec dq N'select * from (select id, a from t) q'
go
exec dq N'with q as (select id, a from t) select a from q'
go
exec dq N'select a from sv'
go

-- ## modules 6
create table t (id int identity primary key, a int); create table w (k int not null primary key, v int); create table i2 (n int identity unique, b int)
go
create view v1 as select id, a from t
go
create view v2 as select id, a from v1
go
create view vj as select t.id, w.v from t join w on w.k = t.id
go
create view vl as select t.id, w.v from t left join w on w.k = t.id
go
create view vr as select t.id, w.v from w left join t on w.k = t.id
go
create view vc as select t.id, w.v from t cross join w
go
create view vi as select t.id, i2.n from t join i2 on i2.n = t.id
go
create view ve as select id from t where exists (select 1 from w where w.k = t.id)
go
create view vd as select distinct id from t
go
create view vg as select id, count(*) c from t group by id
go
create view vu as select id from t union all select k from w
go
create view vt as select top 5 id from t order by id
go
create view vq as select q.id from (select id from t) q
go
create view vw as with q as (select id from t) select id from q
go
create view vx as select id + 0 id, id as z from t
go
create view vjj as select id from vj
go
create view va as select t.id, x.v from t cross apply (select v from w where k = t.id) x
go
create view vs as select t.id, (select max(v) from w) m from t
go
create function fi() returns table as return select t.id, w.v from t join w on w.k = t.id
go
create function f1() returns table as return select id from t
go
select o.name, c.name, c.is_identity, c.is_nullable, c.is_computed from sys.columns c join sys.objects o on o.object_id = c.object_id where o.type in ('V', 'IF') and o.schema_id = 1 order by o.name, c.column_id
go
select 'v1' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from v1', null, 0) order by column_ordinal
go
select 'v2' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from v2', null, 0) order by column_ordinal
go
select 'vj' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vj', null, 0) order by column_ordinal
go
select 'vl' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vl', null, 0) order by column_ordinal
go
select 'vr' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vr', null, 0) order by column_ordinal
go
select 'vc' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vc', null, 0) order by column_ordinal
go
select 'vi' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vi', null, 0) order by column_ordinal
go
select 've' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from ve', null, 0) order by column_ordinal
go
select 'vd' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vd', null, 0) order by column_ordinal
go
select 'vg' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vg', null, 0) order by column_ordinal
go
select 'vu' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vu', null, 0) order by column_ordinal
go
select 'vt' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vt', null, 0) order by column_ordinal
go
select 'vq' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vq', null, 0) order by column_ordinal
go
select 'vw' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vw', null, 0) order by column_ordinal
go
select 'vx' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vx', null, 0) order by column_ordinal
go
select 'vjj' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vjj', null, 0) order by column_ordinal
go
select 'va' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from va', null, 0) order by column_ordinal
go
select 'vs' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from vs', null, 0) order by column_ordinal
go
select 'fi()' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from fi()', null, 0) order by column_ordinal
go
select 'f1()' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select * from f1()', null, 0) order by column_ordinal
go
select 'tj' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select t.id, w.v from t join w on w.k = t.id', null, 0) order by column_ordinal
go
select 'tl' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select t.id from w left join t on w.k = t.id', null, 0) order by column_ordinal
go
select 'dj' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select q.id from (select t.id, w.v from t join w on w.k = t.id) q', null, 0) order by column_ordinal
go
select 'cj' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select id from q', null, 0) order by column_ordinal
go
select 'vjt' v, name, is_identity_column i, is_updateable u, is_computed_column c, is_nullable n from sys.dm_exec_describe_first_result_set(N'select v.id, t.id from vj v join t on t.id = v.id', null, 0) order by column_ordinal
go

-- ## modules 7
create view v as select id, a, c, a + 5 as e from m
go
create procedure dq @q nvarchar(max) as select column_ordinal o, name, is_nullable n, is_identity_column i, is_updateable u, is_computed_column cc from sys.dm_exec_describe_first_result_set(@q, null, 0) order by 1
go
exec dq N'merge m using s on m.id = s.x when matched then update set a = s.y output $action, inserted.id, inserted.a, deleted.r, inserted.c, inserted.d, s.x, s.z, s.y + 1 as w, 5 as f, deleted.g;'
go
exec dq N'update m set a = 1 output inserted.id, deleted.a, inserted.r, inserted.c, inserted.d, s.x, s.z, inserted.txt from m join s on s.x = m.id'
go
exec dq N'delete v output deleted.id, deleted.a, deleted.c, deleted.e'
go
exec dq N'insert v (a) output inserted.id, inserted.a, inserted.c, inserted.e, getdate() as t values (1)'
go
exec dq N'update m set a = 1 output inserted.*'
go
exec dq N'select id, a, r, c, d, txt, g from m'
go

-- ## modules 8
create table p (id int identity(10, 5) not null primary key, a int); create table u (k int not null, x int); insert p (a) values (1), (2)
go
create table h (id int identity not null primary key, a int, s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time (s, e)) with (system_versioning = on (history_table = dbo.hh))
go
create view vtwice as select id, id as id2 from p
go
create view vexcept as select id, a from p except select k, x from u
go
create view vinter as select id, a from p intersect select k, x from u
go
create view vunion as select id, a from p union select k, x from u
go
create view vtwo as select id, a from p except select id, a from p
go
create view vright as select k as id, x from u except select id, a from p
go
create view vall as select id, a from h for system_time all
go
create view vasof as select id, a from h for system_time as of '2024-01-01'
go
create view vhist as select id, a from h
go
create view vtop as select top 1 id, a from p
go
create view vtwo2 as select id, id + 0 as z, id as again from p
go
select o.name, c.name col, c.is_identity from sys.columns c join sys.views o on o.object_id = c.object_id order by o.name, c.column_id
go
select id, id as id2 into iTwice from p
go
select id, a into iExcept from p except select k, x from u
go
select id, a into iInter from p intersect select k, x from u
go
select id, a into iUnion from p union select k, x from u
go
select id, a into iExEx from p except select k, x from u except select k, x from u
go
select id, a into iPar from (select id, a from p except select k, x from u) q
go
select id, a into iAll from h for system_time all
go
select id, a into iAsof from h for system_time as of '2024-01-01'
go
select id, a into iHist from h
go
select o.name, c.name col, c.is_identity from sys.columns c join sys.tables o on o.object_id = c.object_id where o.name like 'i%' and o.name <> 'u' order by o.name, c.column_id
go
declare @v varbinary(max) = cast(replicate(cast('a' as varchar(max)), 8001) as varbinary(max)); select convert(varchar(20), cast(@v as rowversion), 1), convert(varchar(20), try_cast(@v as rowversion), 1)
go
declare @v varchar(max) = replicate(cast('a' as varchar(max)), 8001); select cast(@v as rowversion)
go
declare @j nvarchar(max) = N'[{"a":"' + replicate(cast('1' as nvarchar(max)), 9000) + N'"}]'; select a from openjson(@j) with (a int)
go
declare @j nvarchar(max) = N'[{"a":"' + replicate(cast('1' as nvarchar(max)), 9000) + N'"}]'; select a from openjson(@j) with (a bit)
go
declare @j nvarchar(max) = N'[{"a":' + replicate(cast('1' as nvarchar(max)), 9000) + N'}]'; select a from openjson(@j) with (a int)
go
declare @j nvarchar(max) = N'[{"a":"' + replicate(cast('1' as nvarchar(max)), 3000) + N'"}]'; select a from openjson(@j) with (a int)
go
declare @j nvarchar(max) = N'[{"a":"' + replicate(cast('1' as nvarchar(max)), 5000) + N'"}]'; select a from openjson(@j) with (a date)
go
declare @j nvarchar(max) = N'[{"a":"' + replicate(cast('1' as nvarchar(max)), 5000) + N'"}]'; select a from openjson(@j) with (a float)
go
select datalength(cast(cast(1.5 as decimal(38, 2)) as sql_variant)), datalength(cast(cast(1.5 as decimal(9, 2)) as sql_variant)), datalength(cast(1.5 as sql_variant)), datalength(cast(1.5 as decimal(38, 2)))
go

-- ## modules 9
create view zz_iv2 as select Id, h, v from zz_iv
go
create view zz_iv3 as select a.Id, a.g, b.g as g2 from zz_i a left join zz_i b on a.Id = b.Id
go
create view zz_iv4 as select Id, g from zz_i union all select Id, g from zz_i
go
create view zz_iv5 as select distinct Id, g from zz_i
go
create view zz_iv6 as select Id, g, count(*) c from zz_i group by Id, g
go
select object_name(object_id), name, is_rowguidcol, is_identity, columnproperty(object_id, name, 'IsRowGuidCol') from sys.columns where object_name(object_id) like 'zz_iv%' order by 1, column_id
go
select $rowguid from zz_iv3
go
select $rowguid from zz_iv4
go
select $rowguid from zz_iv5
go
select $rowguid from zz_iv6
go
select $rowguid from zz_iv2
go
select $rowguid into zz_ii from zz_iv2; select name, is_rowguidcol from sys.columns where object_id = object_id('zz_ii'); drop table zz_ii
go
select g into zz_ii from zz_i; select name, is_rowguidcol from sys.columns where object_id = object_id('zz_ii'); drop table zz_ii
go
select objectproperty(object_id('zz_iv'), 'TableHasRowGuidCol'), objectproperty(object_id('zz_i'), 'TableHasRowGuidCol')
go
create function zz_if() returns table as return select Id, g from zz_i
go
select $rowguid, $identity from zz_if()
go
drop function zz_if; drop view zz_iv, zz_iv2, zz_iv3, zz_iv4, zz_iv5, zz_iv6; drop table zz_i
go

-- ## modules 10
select 1
go
create table mh_0 (a int primary key, b int, c varchar(20), d decimal(9, 2)); create table mh_1 (a int not null, b int not null, c varchar(20), d decimal(9, 2), primary key (a, b)); create table mh_2 (a int, b int, c varchar(20) not null, d decimal(9, 2) not null); create index mh_i on mh_2 (a)
go
insert mh_0 values (0, 1, 'zero', 0), (1, 2, 'one', 1.5), (2, null, 'two', null), (3, 0, null, -3.25), (4, 1, 'Four', 4), (5, 5, 'five ', 5.05), (6, null, null, null)
go
insert mh_1 select a.value, b.value, nullif(concat('k', a.value * b.value), 'k0'), nullif(a.value - b.value, 0) * 1.25 from generate_series(0, 3) a cross join generate_series(0, 2) b
go
insert mh_2 values (0, 0, 'x', 1), (0, 0, 'x', 1), (1, null, 'one', 2.5), (null, 1, 'y', 3), (null, null, '', 0), (4, 2, 'Four', -1), (9, 9, 'nine', 9.99)
go
create or alter function dbo.mh_t0(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select top (isnull(abs(@x), 1)) x.a, x.b, x.c, x.d from (select @x a, t0.b b, t1.c c, 2 / nullif(t0.a, 0) d from dbo.mh_2 t0 left join dbo.mh_1 t1 on t1.a = t0.a and t1.c like 'k%' where cast(t1.d as int) in (2, -1, 3)) x order by x.a, x.b, x.c, x.d) x
go
create or alter function dbo.mh_f1(@x int = 2, @y varchar(20) = 'one') returns int as begin return -1 end
go
create or alter function dbo.mh_f2(@x int = 2, @y varchar(20) = 'one') returns varchar(200) with schemabinding as begin return (select max(q.c) from dbo.mh_0 q where (@x is not null and q.a between q.b and @x)) end
go
create or alter function dbo.mh_f3(@x int = 2, @y varchar(20) = 'one') returns varchar(200) with schemabinding as begin return 'k2' end
go
create or alter function dbo.mh_t4(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select distinct len(coalesce(t0.c, cast(t0.d as varchar(30)), '?')) a, dbo.mh_f1(iif(3 <> t0.b, 1, 0), coalesce(t0.c, cast(t0.d as varchar(30)), '?')) b, cast(t0.b as varchar(12)) c, t0.d d from dbo.mh_1 t0 union all select t0.b a, count(*) b, min(cast(t0.b as varchar(12))) c, avg(t0.d) d from dbo.mh_0 t0 where (select sum(s.d) from dbo.mh_1 s where (s.c like '_' or exists (select 1 from dbo.mh_t0(s.a, default) e where e.a = @x))) <> cast(t0.a as decimal(9, 2)) group by t0.b) x
go
create or alter view dbo.mh_v5 as select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select t0.a a, max(t0.a) b, string_agg(t0.c, ',') within group (order by t0.c) c, max(isnull(t0.d, 0)) d from dbo.mh_t0(3, 'one') t0 where coalesce(t0.a, t0.a, 0) in (3, 2, 0) group by t0.a) x
go
create or alter procedure dbo.mh_p6 @x int = 2, @y varchar(20) = 'one', @o int = null output as set nocount on; declare @i int, @s varchar(200), @n decimal(18, 4), @k int; set @i = len(case when coalesce('x', cast(0 as varchar(30)), '?') like 'k%' then 'one' end); select @i = count(*), @n = sum(q.d) from dbo.mh_v5 q where dbo.mh_f1(@x, q.c) not in (select n.a from dbo.mh_0 n where n.a is not null); if @x in (1, 3, 2) begin select t0.b a, abs(@x + t0.b) % 4 b, dbo.mh_f2(abs(t0.a) % 4, @y) c, t0.d d from dbo.mh_v5 t0 where (select max(s.a) from dbo.mh_t4(t0.a + t0.b, @y) s where (t0.d <= s.d or @x between t0.a and 3)) not in (select n.a from dbo.mh_2 n where n.a is not null) end else select @x a, t0.a b, @y c, t0.d d from dbo.mh_t0(abs(@x) % 4, default) t0 union all select abs(iif(@x between @x and @x, 1, 0)) % 4 a, case when case when coalesce(t1.c, cast(t1.d as varchar(30)), '?') is not null then t0.c end between cast(t1.b as varchar(12)) and t0.c then 5 + t1.a else t0.b end b, replace(t1.c, 'o', '0') c, isnull(t1.d, 0) d from dbo.mh_t4(dbo.mh_f1(3, 'Four'), 'Four') t0 right join dbo.mh_0 t1 on t1.a = t0.a where t1.b + t0.b in (select n.a from dbo.mh_v5 n where n.a is not null); set @o = isnull(@i, 5); return 2
go
create or alter view dbo.mh_v7 as select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select top (3) x.a, x.b, x.c, x.d from (select t1.a + (select count(distinct s.c) from dbo.mh_v5 s where t0.a <> len(t0.c)) a, t0.b b, t1.c c, t1.d + t1.a d from dbo.mh_0 t0 outer apply dbo.mh_t0(t0.a, t0.c) t1) x order by x.a, x.b, x.c, x.d) x
go
create or alter function dbo.mh_f8(@x int = 2, @y varchar(20) = 'one') returns int as begin return (select count(*) from dbo.mh_t4(len('x'), 'Four') q where not exists (select 1 from dbo.mh_0 e where e.a = iif(q.c like 'f%', 1, 0))) end
go
select a, b, c, d from dbo.mh_v7 order by a, b, c, d
go
select t1.a + (select count(distinct s.c) from dbo.mh_v5 s where t0.a <> len(t0.c)) a, t0.b b, t1.c c, t1.d + t1.a d from dbo.mh_0 t0 outer apply dbo.mh_t0(t0.a, t0.c) t1 order by 1, 2, 3, 4
go
select t0.a, t0.c, t1.a x, t1.c y from dbo.mh_0 t0 outer apply dbo.mh_t0(t0.a, t0.c) t1 order by 1, 2, 3, 4
go
select count(distinct s.c) from dbo.mh_v5 s
go

-- ## modules 11
create table #t (id int primary key, n int check (n < 100))
go
insert #t values (1, 200)
go
merge #t t using (select 1 k) s on t.id = s.k when not matched then insert values (1, 200);
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert, update as begin declare @c int = (select count(*) from inserted); print concat('fired ', @c); end
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3);
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3);
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as begin try select 1/0 end try begin catch print 'c' end catch
go
insert zz_ft values (1, 1)
print 'on'
go
print 'next'
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as select 1/0
go
insert zz_ft values (1, 1)
print 'on'
go
merge zz_ft t using (select 1 k) s on t.id = s.k when not matched then insert (id, n) values (s.k, 3);
print 'on'
go
drop table zz_ft
go
-- reconnect
create proc #q as begin try select * from #nosuch end try begin catch print 'caught' end catch
go
exec #q
go
-- reconnect
create proc #q @a int as begin try if @a = 5 select * from #nosuch end try begin catch print 'caught' end catch
go
exec #q 5
go
-- reconnect
create proc #q @a int as begin try if @a = 5 select * from #nosuch; if @a = 6 insert #u values (5) end try begin catch print 'caught' end catch
go
exec #q 5
go
-- reconnect
create proc #q @a int as begin begin try if @a = 1 select 1 / 0; if @a = 5 select * from #nosuch end try begin catch print 'caught'; if @a < 4 throw; end catch; select 1 end
go
exec #q 5
go
-- reconnect
goto L1
begin tran
L1: print 'L1'
go
-- reconnect
goto L1
begin tran
L1 : print 'L1'
go
-- reconnect
goto L1
select 1 a
L1: print 'L1'
go
-- reconnect
goto L1
select 1
L1: print 'L1'
go
-- reconnect
goto L1
commit
L1: print 'L1'
go
-- reconnect
goto L1
rollback tran
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
select * from #t
L1: print 'L1'
go
-- reconnect
create proc #p as print 'p'
go
goto L1
exec #p
L1: print 'L1'
go
-- reconnect
goto L1
save tran
L1: print 'L1'
go

-- ## modules 12
create schema s9
go
create proc s9.p1 as select 5 five
go
create proc p1 as select 1 one
go
declare @s nvarchar(300) = quotename(@@servername) + '...p1'; exec @s
go
declare @s nvarchar(300) = quotename(@@servername) + '..s9.p1'; exec @s
go
declare @s nvarchar(300) = quotename(@@servername) + '.' + db_name() + '..p1'; exec @s
go
declare @s nvarchar(300) = quotename(@@servername) + '.' + db_name() + '.s9.p1'; exec @s
go
declare @q nvarchar(max) = 'exec ' + quotename(@@servername) + '...p1'; exec(@q)
go
declare @q nvarchar(max) = 'exec ' + quotename(@@servername) + '..s9.p1'; exec(@q)
go
declare @q nvarchar(max) = 'exec ' + quotename(@@servername) + '.' + db_name() + '..p1'; exec(@q)
go
declare @s nvarchar(300) = quotename(@@servername) + '..p1'; exec @s
go
declare @s nvarchar(300) = quotename(@@servername) + '...nope'; exec @s
go
declare @s nvarchar(300) = quotename(@@servername) + '..s9.nope'; exec @s
go
declare @s nvarchar(300) = quotename(@@servername) + '.nodb..nope'; exec @s
go
declare @q nvarchar(max) = 'exec nosrv..s9.p1'; exec(@q)
go
declare @q nvarchar(max) = 'select * from nosrv..s9.p1'; exec(@q)
go

-- ## modules 13
create table t (id int)
go
declare @p int; exec sp_executesql N'create view v1 as select 1 a', N'@p int', @p
go
exec sp_executesql N'create view v1 as select 1 a'
go
declare @p int; exec sp_executesql N'create proc q1 as select 1 a', N'@p int', @p
go
exec sp_executesql N'create proc q1 as select 1 a'
go
declare @p int; exec sp_executesql N'create procedure q2 as select 1 a', N'@p int', @p
go
exec sp_executesql N'create procedure q2 as select 1 a'
go
declare @p int; exec sp_executesql N'create function g1() returns int as begin return 1 end', N'@p int', @p
go
exec sp_executesql N'create function g1() returns int as begin return 1 end'
go
declare @p int; exec sp_executesql N'create trigger tr1 on t after insert as print 1', N'@p int', @p
go
exec sp_executesql N'create trigger tr1 on t after insert as print 1'
go
declare @p int; exec sp_executesql N'create schema s1', N'@p int', @p
go
exec sp_executesql N'create schema s1'
go
declare @p int; exec sp_executesql N'create or alter view v2 as select 1 a', N'@p int', @p
go
exec sp_executesql N'create or alter view v2 as select 1 a'
go
declare @p int; exec sp_executesql N'alter view v2 as select 2 a', N'@p int', @p
go
exec sp_executesql N'alter view v2 as select 2 a'
go
declare @p int; exec sp_executesql N'create or alter proc q3 as select 1', N'@p int', @p
go
exec sp_executesql N'create or alter proc q3 as select 1'
go
declare @p int; exec sp_executesql N'create rule r1 as @x > 1', N'@p int', @p
go
exec sp_executesql N'create rule r1 as @x > 1'
go
declare @p int; exec sp_executesql N'create default d1 as 1', N'@p int', @p
go
exec sp_executesql N'create default d1 as 1'
go
declare @p int; exec sp_executesql N'create table tt1 (a int)', N'@p int', @p
go
exec sp_executesql N'create table tt1 (a int)'
go
declare @p int; exec sp_executesql N'/* c */ create view v3 as select 1 a', N'@p int', @p
go
exec sp_executesql N'/* c */ create view v3 as select 1 a'
go
declare @p int; exec sp_executesql N'create type y1 from int', N'@p int', @p
go
exec sp_executesql N'create type y1 from int'
go
declare @p int; exec sp_executesql N'create sequence s2', N'@p int', @p
go
exec sp_executesql N'create sequence s2'
go
declare @p int; exec sp_executesql N'create synonym sy1 for t', N'@p int', @p
go
exec sp_executesql N'create synonym sy1 for t'
go
declare @p int; exec sp_executesql N'create or alter function g2() returns int as begin return 1 end', N'@p int', @p
go
exec sp_executesql N'create or alter function g2() returns int as begin return 1 end'
go
declare @p int; exec sp_executesql N'alter proc q1 as select 2', N'@p int', @p
go
exec sp_executesql N'alter proc q1 as select 2'
go
declare @p int; exec sp_executesql N'with x as (select 1 a) select * from x', N'@p int', @p
go
exec sp_executesql N'with x as (select 1 a) select * from x'
go
declare @p int; exec sp_executesql N'create or alter trigger tr2 on t after insert as print 2', N'@p int', @p
go
exec sp_executesql N'create or alter trigger tr2 on t after insert as print 2'
go
exec sp_executesql N'select @@nestlevel n'
go
exec sp_executesql N'select @@nestlevel n', N'@p int', 1
go
exec ('select @@nestlevel n')
go
create proc nl as select @@nestlevel n
go
exec nl
go
exec sp_executesql N'exec nl'
go
exec ('set language French'); select @@language l
go
exec sp_executesql N'set language French'
go
create proc lang as set language French
go
exec lang
go
exec ('set quoted_identifier off'); select sessionproperty('QUOTED_IDENTIFIER') q
go
exec ('set quoted_identifier off; exec (''select "x" y'')')
go
exec sp_executesql N'set quoted_identifier off'; select sessionproperty('QUOTED_IDENTIFIER') q
go
exec ('set parseonly on'); select 1 a
go
exec ('set parseonly on; select 1 a'); select 2 a
go
select 3 a
go
exec sp_executesql N'set parseonly on'
go
select 4 a
go
exec ('begin tran; begin try select cast(''x'' as int) end try begin catch select xact_state() x end catch')
go
if @@trancount > 0 rollback
go
create proc doom as begin tran; begin try select cast('x' as int) end try begin catch select xact_state() x end catch
go
exec doom
go
if @@trancount > 0 rollback
go
exec sp_executesql N'begin tran; begin try select cast(''x'' as int) end try begin catch select xact_state() x end catch'
go
if @@trancount > 0 rollback
go

-- ## modules 14
create procedure p as select 1
go
set ansi_nulls off
go
select sessionproperty('ansi_nulls'), @@options & 32, case when null = null then 'eq' else 'ne' end
go
exec p
go
select sessionproperty('ansi_nulls'), @@options & 32, case when null = null then 'eq' else 'ne' end
go
-- reconnect
create table w(a int)
go
create trigger tr on w after insert as declare @x int
go
set ansi_nulls off
go
select sessionproperty('ansi_nulls'), @@options & 32, case when null = null then 'eq' else 'ne' end
go
insert w values(1)
go
select sessionproperty('ansi_nulls'), @@options & 32, case when null = null then 'eq' else 'ne' end
go
-- reconnect
create function f() returns int as begin return 1 end
go
set ansi_nulls off
go
select sessionproperty('ansi_nulls'), @@options & 32, case when null = null then 'eq' else 'ne' end
go
select dbo.f()
go
select sessionproperty('ansi_nulls'), @@options & 32, case when null = null then 'eq' else 'ne' end
go

-- ## modules 15
declare @a int; set @a = nocount
go
if 1 = 0 begin declare @a int; set @a = nocount end
go
if 1 = 0 begin declare @a int; set @a = x.y end
go
if 1 = 0 begin declare @a int; set @a += foo + 1 end
go
if 1 = 0 begin declare @a int; set @a = (select foo) end
go
if 1 = 0 begin declare @a int = foo end
go
if 1 = 0 print foo
go
if 1 = 0 return foo
go
if foo = 1 select 1
go
if 1 = 0 begin if foo = 1 select 1 end
go
if 1 = 0 begin while foo = 1 select 1 end
go
if 1 = 0 raiserror (foo, 16, 1)
go
if 1 = 0 throw 50000, foo, 1
go
if 1 = 0 exec (foo)
go
if 1 = 0 begin declare @t table (a int); insert @t values (foo) end
go
create procedure zz_q as return foo
go
create procedure zz_q as declare @a int; set @a = foo
go
create procedure zz_q as print foo
go
create procedure zz_q as if foo = 1 select 1
go
create procedure zz_q @a int as set @a = @b
go
if 1 = 0 exec @p = sp_who
go
if 1 = 0 exec sp_who @p
go
if 1 = 0 exec @p
go
create procedure zz_q () as select 1
go
create procedure zz_q (@a int) as select 1
go
drop procedure zz_q
go
create procedure zz_q as
go
create procedure zz_q as begin end
go
create procedure zz_q as ;
go
create trigger zz_tr on zz_t for insert as
go
create trigger zz_tr on zz_t for insert as begin end
go
create trigger zz_tr on zz_t for insert as ;
go
create function zz_f() returns int as begin end
go
create function zz_f() returns @t table (a int) as begin end
go
create function zz_f() returns @t table (a int) as begin return end
go
drop function zz_f
go
begin try select 1 end try begin catch ; end catch
go
begin try ; end try begin catch end catch
go
begin try end try begin catch end catch
go
begin try select 1 end try begin catch end catch
go
begin ; end
go
begin end
go
if 1 = 1 begin ; end
go
while 1 = 0 begin ; end
go
create procedure zz_e @x varchar(20) = null as select isnull(@x, 'none')
go
exec zz_e throw
go
exec zz_e return
go
exec zz_e throw, 1
go
begin try select 1/0 end try begin catch exec zz_e throw end catch
go
begin try select 1/0 end try begin catch exec zz_e; throw end catch
go
begin try select 1/0 end try begin catch select 1 throw end catch
go
exec zz_e offset
go
exec zz_e merge
go
exec zz_e @x = throw
go
drop procedure zz_e
go
drop type .zz_n
go
drop schema if exists dbo.zz_n
go
drop schema dbo.zz_n
go
create schema a.b
go

-- ## modules 16
create proc p @a int, @b int = 2 as select @a
go
create proc z as select 9
go
exec p 1, 2, 3; select 'after', @@trancount
go
exec p 1; exec p 1, 2, 3; select 'after', @@trancount
go
exec p 1, 2, 3; select 'after', @@trancount
go
begin tran; exec p 1, 2, 3; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec p 1, 2, 3 end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
exec z; exec z 1; select 'after'
go
exec p; select 'after'
go
exec p @z = 1, @a = 2; select 'after'
go
exec p @a = 1, @a = 2; select 'after'
go
begin tran; begin try exec p end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
declare @o int; exec p @o output; select 'after'
go
exec p 'x'; select 'after'
go
declare @d datetime = getdate(); exec p @d; select 'after'
go
create proc big as return 2147483647
go
create function fb() returns int as begin return 2147483647 end
go
declare @x decimal(5, 2) = 1.5; exec @x = big; select @x, @@error
go
declare @x decimal(5, 2) = 1.5; exec @x = fb; select @x, @@error
go
declare @x tinyint = 1; exec @x = fb; select @x, @@error
go
declare @x varchar(3) = 'q'; exec @x = fb; select @x, @@error
go
create function fc() returns varchar(9) as begin return 'abc' end
go
declare @x decimal(5, 2) = 1.5; exec @x = fc; select @x, @@error
go
declare @x int = 1; exec @x = fc; select @x, @@error
go
declare @x date = '2020-01-01'; exec @x = fc; select @x, @@error
go

-- ## modules 17
create proc p @a int, @b int = 2 as select @a
go
create function f(@a int, @b int = 2) returns int as begin return @a end
go
create function fn(@a int) returns int with returns null on null input as begin return isnull(@a, -1) end
go
create function fx(@a int) returns int as begin declare @x int; if @a = 1 exec @x = sp_executesql N'select 1 one'; if @a = 2 exec p 7; if @a = 4 exec @x = sp_executesql N'create table #q (a int); select 2 two'; if @a = 5 exec @x = sp_getapplock 'zz', 'Shared', 'Session'; return @x end
go
exec p @z = 1; select 'after', @@rowcount
go
exec p 1
go
exec p @z = 1; select 'after', @@rowcount
go
exec p @z = 1, @a = 1; select 'after', @@rowcount
go
exec f @z = 1; select 'after', @@rowcount
go
exec f 1
go
exec f @z = 1; select 'after', @@rowcount
go
exec p @a = 1, @a = 2; select 'after', @@rowcount
go
select 1 union all select 2; exec p; select 'after', @@rowcount
go
select 1 union all select 2; exec p 'x'; select 'after', @@rowcount
go
select 1 union all select 2; declare @o int; exec p @o output; select 'after', @@rowcount
go
select 1 union all select 2; declare @d datetime = getdate(); exec p @d; select 'after', @@rowcount
go
declare @r int = 5; exec @r = fn null; select @r
go
select dbo.fn(null)
go
exec fx 1
go
exec fx 2
go
exec fx 4
go
select dbo.fx(1)
go
select dbo.fx(2)
go
declare @r int; exec @r = fx 5; select @r; exec sp_releaseapplock 'zz', 'Session'
go
create proc big as return 2147483647
go
create function fb(@b int) returns int as begin return 2147483647 + @b end
go
declare @i int = 0, @x decimal(5, 2) = 1.5; begin try exec @x = fb @b = @i end try begin catch select error_number() end catch; select @x, @@error
go
declare @i int = 0, @x decimal(5, 2) = 1.5; begin try exec @x = big end try begin catch select error_number() end catch; select @x, @@error
go
begin try exec p 'x' end try begin catch select error_number() end catch
go
begin try exec p @b = 1 end try begin catch select error_number() end catch
go
declare @i int = 0, @x decimal(5, 2) = 1.5; begin tran; begin try exec @x = big end try begin catch select error_number() end catch; select @x, @@error, xact_state(); if @@trancount > 0 rollback
go

-- ## modules 18
create proc p @a int, @b int = 2 as select @a
go
create function fx(@a int) returns int as begin declare @x int; if @a = 2 exec p 7; return 5 end
go
exec fx 2; select 'after'
go
begin tran; exec fx 2; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec fx 2 end try begin catch select error_number(), error_procedure(), error_line(), xact_state() end catch; if @@trancount > 0 rollback
go
select dbo.fx(2); select 'after'
go
create proc po @a int, @o varchar(9) output as set @o = 'abc'; select @a
go
declare @i int = 3; exec po 1, @i output; select @i, @@error
go
declare @i int = 3; begin try exec po 1, @i output; select 'in' end try begin catch select error_number() end catch; select @i, @@error
go
create proc rs as return 300
go
declare @i tinyint = 3; begin try exec @i = rs; select 'in' end try begin catch select error_number() end catch; select @i, @@error
go
declare @i tinyint = 3; exec @i = rs; select @i, @@error, @@rowcount
go
create proc outer1 as declare @i tinyint = 3; exec @i = rs; select @i, @@error
go
begin try exec outer1; select 'in' end try begin catch select error_number() end catch
go
begin try exec ('declare @i tinyint = 3; exec @i = rs; select @i, @@error'); select 'in' end try begin catch select error_number() end catch
go
set xact_abort on; begin tran; declare @i tinyint = 3; exec @i = rs; select @i, @@error, @@trancount
go
set xact_abort off; if @@trancount > 0 rollback
go
create proc z as select 9
go
exec z 1; select 'after'
go
exec z
go
begin tran; exec z 1; select 'after', @@trancount; if @@trancount > 0 rollback
go
create function fz() returns int as begin return 1 end
go
exec fz; exec fz 1; select 'after'
go

-- ## modules 19
create proc p @a int, @b int = 2 as select @a
go
create proc z as return 300
go
create function rf(@a int, @b int = 2) returns int as begin if @a = 0 return @b; return dbo.rf(@a - 1, default) end
go
create function fn(@a int) returns int with returns null on null input as begin return isnull(@a, -1) end
go
create function fx(@a int) returns int as begin declare @x int; if @a = 1 exec @x = sp_executesql N'select 1 one'; if @a = 2 exec p 7; return 5 end
go
create function g(@a int) returns int as begin declare @x int; exec @x = rf; return @x end
go
select dbo.rf(3, 9)
go
declare @r int; exec @r = fn null; select @r
go
exec p 1; begin tran; begin try exec p 1, 2, 3 end try begin catch select concat(error_number(), ' ', xact_state()) end catch; rollback
go
declare @t tinyint = 3; begin try exec @t = z; select concat(@t, ' ', @@error) end try begin catch select 'caught' end catch
go
begin try select dbo.g(1) end try begin catch select concat(error_number(), ' ', error_line(), ' ', isnull(error_procedure(), '-')) end catch
go
begin tran; begin try exec fx 2 end try begin catch select concat(error_number(), ' ', xact_state()) end catch; rollback
go
select concat(iif(N'ที่' like N'ท%', 1, 0), iif(N'की' like N'क%', 1, 0), iif(N'की' like N'क_', 1, 0), iif(N'e' + nchar(769) like N'e%', 1, 0), iif(N'abc' like N'%' + nchar(769) + N'%', 1, 0), iif(N'بَ' like N'ب%', 1, 0), iif(N'بَ' collate Arabic_100_CI_AS like N'ب%', 1, 0), patindex(N'%ี%', N'ที่'))
go
select concat(iif(N'कु' = N'क' collate Latin1_General_100_CI_AI, 1, 0), iif(nchar(2307) > N'' collate Latin1_General_CI_AS, 1, 0), charindex(nchar(3656), N'ที่' collate Thai_CI_AS))
go

-- ## modules 20
create proc p1 as select 1 one
go
create proc [odd name] as select 2 odd
go
create proc p2 as select 3 three
go
create proc p2;2 as select 4 four
go
create schema s9
go
create proc s9.p1 as select 5 five
go
create synonym syn for p1
go
create table lg (a int)
go
declare @p nvarchar(300) = N'odd name'; exec @p
go
declare @p nvarchar(300) = N'[odd name]'; exec @p
go
declare @p nvarchar(300) = N'dbo.[odd name]'; exec @p
go
declare @p nvarchar(300) = N'dbo.odd name'; exec @p
go
declare @p nvarchar(300) = N'"odd name"'; exec @p
go
declare @p nvarchar(300) = N'[dbo].[p1]'; exec @p
go
declare @p nvarchar(300) = N's9.p1'; exec @p
go
declare @p nvarchar(300) = N's9 .p1'; exec @p
go
declare @p nvarchar(300) = N's9. p1'; exec @p
go
declare @p nvarchar(300) = N'.p1'; exec @p
go
declare @p nvarchar(300) = N'..p1'; exec @p
go
declare @p nvarchar(300) = N'...p1'; exec @p
go
declare @p nvarchar(300) = N'dbo..p1'; exec @p
go
declare @p nvarchar(300) = N'p1.'; exec @p
go
declare @p nvarchar(300) = N'p1;1'; exec @p
go
declare @p nvarchar(300) = N'p1;2'; exec @p
go
declare @p nvarchar(300) = N'[p1];1'; exec @p
go
declare @p nvarchar(300) = N'p1;0'; exec @p
go
declare @p nvarchar(300) = N'p1;x'; exec @p
go
declare @p nvarchar(300) = N'p1;'; exec @p
go
declare @p nvarchar(300) = N'p1 ;1'; exec @p
go
declare @p nvarchar(300) = N'p1; 1'; exec @p
go
declare @p nvarchar(300) = N'nope'; exec @p
go
declare @p nvarchar(300) = N's9.nope'; exec @p
go
declare @p nvarchar(300) = N'nope.p1'; exec @p
go
declare @p nvarchar(300) = N'syn'; exec @p
go
declare @p nvarchar(300) = N'p1 '; exec @p
go
declare @p nvarchar(300) = N' p1'; exec @p
go
declare @p nvarchar(300) = N'[p1] '; exec @p
go
declare @p nvarchar(300) = N' [p1]'; exec @p
go
declare @p nvarchar(300) = N'[p1]x'; exec @p
go
declare @p nvarchar(300) = N'x[p1]'; exec @p
go
declare @p nvarchar(300) = N'exec p1'; exec @p
go
declare @p nvarchar(300) = N'p1 5'; exec @p
go
declare @p nvarchar(300) = N''; exec @p
go
declare @p nvarchar(300) = N' '; exec @p
go
declare @p nvarchar(300) = N'p1	'; exec @p
go
declare @p nvarchar(300) = N'dbo.p1.x.y.z'; exec @p
go
declare @p nvarchar(300) = N'[p1'; exec @p
go
declare @p nvarchar(300) = N'p1]'; exec @p
go
declare @p nvarchar(300) = N'[p]]1]'; exec @p
go
declare @p nvarchar(300) = N'lg'; exec @p
go
declare @p nvarchar(300) = N'dbo.lg'; exec @p
go
declare @p nvarchar(300) = N'p1--'; exec @p
go
declare @p nvarchar(300) = N'@p1'; exec @p
go
declare @p nvarchar(300) = N'#p1'; exec @p
go
declare @p nvarchar(300) = N'[dbo.p1]'; exec @p
go
declare @p nvarchar(300) = N'[p1].[x].[y]'; exec @p
go
declare @p nvarchar(300) = N'p2;2'; exec @p
go
declare @p nvarchar(300) = N'p2 ;2'; exec @p
go
declare @p nvarchar(300) = N'[p2];2'; exec @p
go
declare @p nvarchar(300) = N'p2;3'; exec @p
go
declare @p nvarchar(300) = N'dbo.p2;2'; exec @p
go
declare @p nvarchar(300) = N'..p2;2'; exec @p
go
declare @p nvarchar(300) = N'p2;02'; exec @p
go
declare @p nvarchar(300) = N'sp_who2 x'; exec @p
go
declare @p nvarchar(300) = N'sys.sp_datatype_info'; exec @p
go
declare @p nvarchar(300) = N'..sp_datatype_info'; exec @p
go
declare @p nvarchar(300) = N'sp_datatype_info '; exec @p
go
declare @p nvarchar(300) = N'sp_datatype_info;1'; exec @p
go
declare @p nvarchar(300) = N'sp_datatype_info;2'; exec @p
go
declare @p nvarchar(300) = N'nosrv...p1'; exec @p
go
declare @p nvarchar(300) = N'nosrv.db..p1'; exec @p
go
declare @p nvarchar(300) = N'nosrv.db.dbo.p1'; exec @p
go
declare @p nvarchar(300) = N'.db.dbo.p1'; exec @p
go
declare @p nvarchar(300) = N'..dbo.p1'; exec @p
go

-- ## modules 21
create table t (a int, b int)
go
create table p (a int primary key, b int)
go
create function cntw () returns int with inline = off as begin return (select count(*) from dbo.t) + (select count(*) from dbo.p) end
go
create function pl (@x int) returns int as begin return @x + 1 end
go
create function pb (@x int) returns int with schemabinding as begin return @x + 1 end
go
create function pv (@x int) returns int as begin declare @r int = @x; return @r end
go
create function pi (@x int) returns int as begin if @x > 1 return 1; return 0 end
go
select object_name(object_id) n, is_inlineable, inline_type from sys.sql_modules where object_name(object_id) in ('pl','pb','pv','pi','cntw') order by 1
go

-- ## modules 22
create table ref (k int primary key, w varchar(20)); insert ref values (1, 'one'), (2, 'two')
go
create function fr (@x int) returns varchar(20) as begin return (select w from dbo.ref where k = @x) end
go
create procedure pv @x int as
set nocount on;
declare @n int = 1;
if exists (select 1 from ref where k = @x)
  select 'has', @n;
select dbo.fr(@x)
go
exec pv 1
go
exec pv 1
go
exec sp_rename 'ref', 'gone'
go
exec pv 1
go
exec pv 1
go
exec pv 1
go

-- ## modules 23
create table zk(id int primary key with (ignore_dup_key = on), n int); create table src(id int); insert src values (1), (1), (2)
go
create function dbo.one(@a int) returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return @i end
go
create procedure py as if 1 = 0 select * from missing cross join src if 1 = 0 insert src values (1, 2) select 'after'
go
insert zk values (1, 1), (1, dbo.one(1)), (2, dbo.one(2))
go
insert zk select 5, 1 union all select 5, 2 union all select 6, dbo.one(1)
go
delete zk; insert zk(id, n) values (1, 1), (1, 1), (2, 1); select dbo.one(3)
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select nosuch from #x select 'after'
go

-- ## modules 24
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## modules 25
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## modules 26
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create function dbo.ck() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select count(*) from dbo.zk) end
go
insert zk values (1, dbo.ck()), (1, dbo.ck()), (2, dbo.ck()), (3, dbo.ck()); select * from zk order by id
go

-- ## modules 27
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create function dbo.ck() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select count(*) from dbo.zk) end
go
insert zk values (1, dbo.ck()), (1, dbo.ck()), (2, dbo.ck()), (3, dbo.ck())
go

-- ## modules 28
create table t (id int)
go
create view v_getd as select getdate() x
go
create function f_getd() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_getd) end
go
create view v_sysd as select sysdatetime() x
go
create function f_sysd() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_sysd) end
go
create view v_curt as select current_timestamp x
go
create function f_curt() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_curt) end
go
create function f_newi() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_newi) end
go
create function f_rnd() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_rnd) end
go
create view v_rnds as select rand(5) x
go
create function f_rnds() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_rnds) end
go
create view v_cgr as select crypt_gen_random(4) x
go
create function f_cgr() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_cgr) end
go
create view v_rc as select @@rowcount x
go
create function f_rc() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_rc) end
go
create function f_spid() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_spid) end
go
create view v_oid as select object_id('t') x
go
create function f_oid() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_oid) end
go
create view v_usr as select user_name() x
go
create function f_usr() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_usr) end
go
create view v_err as select @@error x
go
create function f_err() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_err) end
go
create view v_hn as select host_name() x
go
create function f_hn() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_hn) end
go
create view v_sess as select session_context(N'x') x
go
create function f_sess() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_sess) end
go
create view v_tz as select current_timezone() x
go
create function f_tz() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_tz) end
go
create view v_cd as select current_date x
go
create function f_cd() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_cd) end
go
create view v_xs as select @@trancount x
go
create function f_xs() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_xs) end
go
create view v_fmt as select format(1, 'N') x
go
create function f_fmt() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_fmt) end
go
create view v_idc as select ident_current('t') x
go
create function f_idc() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_idc) end
go
create view v_plain as select 1 x
go
create function f_plain() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_plain) end
go
create view v_ctx as select context_info() x
go
create function f_ctx() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_ctx) end
go
create view v_rcb as select rowcount_big() x
go
create function f_rcb() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_rcb) end
go
create view v_utc as select getutcdate() x
go
create function f_utc() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_utc) end
go
create view v_sdo as select sysdatetimeoffset() x
go
create function f_sdo() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_sdo) end
go
create view v_svr as select serverproperty('x') x
go
create function f_svr() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_svr) end
go
create view v_pr as select parse('1' as int) x
go
create function f_pr() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_pr) end
go
create view v_xm as select cast('<a/>' as xml).value('.', 'int') x
go
create function f_xm() returns sql_variant as begin return (select cast(x as varchar(50)) from dbo.v_xm) end
go
create view w1 as select x from v_getd
go
create function g_view2() returns sql_variant as begin return (select x from dbo.w1) end
go
create view w2 as select id from t where exists (select 1 from v_newi)
go
create function g_where() returns int as begin return (select max(id) from dbo.w2) end
go
create function g_unread() returns int as begin return (select max(id) from dbo.w3) end
go
create function tv() returns table as return select getdate() d
go
create function g_tvf() returns datetime as begin return (select d from dbo.tv()) end
go
create function tv2() returns table as return select d from (select getdate() d from t) x
go
create function g_tvf2() returns datetime as begin return (select d from dbo.tv2()) end
go
create function tvm() returns @r table (d datetime) as begin insert @r values (getdate()) return end
go
create function g_tvm() returns datetime as begin return (select d from dbo.tvm()) end
go
create function sf() returns datetime as begin return getdate() end
go
create function g_sf() returns datetime as begin return dbo.sf() end
go
create view w4 as select dbo.sf() d
go
create function g_vsf() returns datetime as begin return (select d from dbo.w4) end
go
create synonym sy for dbo.v_getd
go
create function g_syn() returns sql_variant as begin return (select x from dbo.sy) end
go
create view later as select 1 x
go
create function g_later() returns sql_variant as begin return (select x from dbo.later) end
go
create function g_apply(@a int) returns datetime as begin declare @d datetime; select @d = y.d from t cross apply dbo.tv() y; return @d end
go
create function g_cgr() returns varbinary(4) as begin return crypt_gen_random(4) end
go
create function g_cd() returns date as begin return current_date end
go
create function g_tz() returns varchar(99) as begin return current_timezone() end
go
create function g_rcb() returns bigint as begin return rowcount_big() end
go
create function g_err() returns int as begin return @@error end
go
create function g_ident() returns int as begin return @@identity end
go
create function g_scope() returns int as begin return scope_identity() end
go
create function g_ro() returns int as begin declare @a int = 1 option (recompile) return @a end
go
create function g_goto() returns int as begin declare @a int = 1 goto q q: return @a end
go
create function g_cte() returns int as begin declare @a int; with c as (select 1 x) select @a = x from c return @a end
go
create function g_ord() returns int as begin declare @a int; select @a = id from t order by id return @a end
go
create function g_top() returns int as begin declare @a int; select top 1 @a = id from t order by id return @a end
go
create function g_agg() returns varchar(99) as begin return (select string_agg(cast(id as varchar(9)), ',') from t) end
go
create function g_xmlpath() returns varchar(99) as begin return (select id from t for xml path('')) end
go
create function g_two(@x int) returns int as begin if @x = 1 return 1 else return 2 return 3 end
go
create function g_ifr(@x int) returns int as begin declare @r int if @x = 1 set @r = 1 else set @r = 2 return @r end
go
create function g_ifs(@x int) returns int as begin declare @r int if exists (select 1 from t) set @r = 1 return @r end
go
create function g_try(@x xml) returns int as begin return (select count(*) from @x.nodes('/a') n(c)) end
go
create function g_json(@x nvarchar(max)) returns int as begin return (select count(*) from openjson(@x)) end
go
create function g_ss(@x nvarchar(max)) returns int as begin return (select count(*) from string_split(@x, ',')) end
go
create function g_exec(@x int) returns int as begin declare @r int exec @r = dbo.g_ifr 1 return @r end
go
create function g_cur() returns int as begin declare @r int declare c cursor for select 1 open c fetch c into @r close c deallocate c return @r end
go
create function g_dist() returns int as begin return (select count(distinct id) from t) end
go
create function g_multi() returns int as begin declare @a int, @b int; select @a = max(id), @b = min(id) from t return @a + @b end
go
create function g_brk() returns int as begin declare @a int = 1; begin set @a = 2 end return @a end
go
create function g_nolock() returns int as begin return (select max(id) from t with (nolock)) end
go
create function g_win() returns int as begin return (select max(r) from (select row_number() over (order by id) r from t) x) end
go
create function g_pfn(@x int) returns int as begin return try_cast('a' as int) end
go
select o.name, m.is_inlineable, m.inline_type from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by o.name
go
alter view later as select getdate() x
go
select o.name, m.is_inlineable, m.inline_type from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.name = 'g_later'
go

-- ## modules 29
create table t (id int)
go
create type al from int
go
create function tv(@i int) returns table as return select @i + 1 y
go
create function f3x() returns int as begin return (select string_agg('a', ',') from t) end
go
create function o1() returns int as begin declare @a int; select top 1 @a = id from t order by id return @a end
go
create function o2() returns int as begin declare @a int; select top 2 @a = id from t order by id return @a end
go
create function o3() returns int as begin declare @a int; select top (1) @a = id from t order by id return @a end
go
create function o4() returns int as begin return (select max(id) from (select top 5 id from t order by id) x) end
go
create function o5() returns int as begin return (select id from t order by id offset 0 rows fetch next 1 rows only) end
go
create function o6() returns int as begin declare @a int; select @a = max(id) from (select top 5 id from t order by id) x return @a end
go
create function o7() returns int as begin declare @a int; set @a = (select top 1 id from t order by id) return @a end
go
create function o8() returns int as begin return (select top 1 id from t order by id) end
go
create function o9() returns int as begin return (select top 3 max(id) from t order by max(id)) end
go
create function o10() returns int as begin declare @a int; select @a = id from t order by id offset 0 rows fetch next 1 rows only return @a end
go
create function o11() returns int as begin declare @a int; select @a = row_number() over (order by id) from t return @a end
go
create function o12() returns int as begin declare @a int; select top 100 percent @a = id from t order by id return @a end
go
create function o13() returns int as begin declare @a int; select top 1 with ties @a = id from t order by id return @a end
go
create function o14(@n int) returns int as begin declare @a int; select top (@n) @a = id from t order by id return @a end
go
create function g1() returns int as begin return (select max(id) from t group by rollup (id) having count(*) > 9) end
go
create function g2() returns int as begin return (select max(id) from t group by cube (id) having count(*) > 9) end
go
create function g3() returns int as begin return (select max(id) from t group by grouping sets ((id), ()) having count(*) > 9) end
go
create function g4() returns int as begin return (select top 1 id from t group by id) end
go
create function g5() returns int as begin declare @a int; select @a = count(*) from t group by id return @a end
go
create function c1() returns int as begin return (select count(*) from sys.objects) end
go
create function c2() returns int as begin return (select count(*) from information_schema.tables) end
go
create function c3() returns int as begin return object_id('t') end
go
create function c4() returns int as begin return (select max(id) from zz_nosuch) end
go
create function c5() returns int as begin return (select count(*) from sys.dm_exec_sessions) end
go
create function u1(@x al) returns int as begin return @x end
go
create function u2(@x int) returns int as begin declare @y al = 1 return @x end
go
create function u3(@x int) returns int as begin return cast(@x as al) end
go
create function s1() returns int as begin declare @a int; select @a = id, @a = 2 from t return @a end
go
create function s2() returns int as begin declare @a int; select @a = isnull(@a, 0) + 1 return @a end
go
create function s3() returns int as begin declare @a int; select @a = sum(id) from t where id <> @a return @a end
go
create function s4() returns int as begin declare @a int, @b int; select @a = id, @b = @a from t return @b end
go
create function s5() returns int as begin declare @a int; set @a = 1 set @a += 2 return @a end
go
create function s6() returns int as begin declare @a int; select @a += id from t return @a end
go
create function s7() returns int as begin declare @a int; select @a = id from t where id = 1 union select 2 return @a end
go
create function x1() returns varchar(max) as begin return (select id from t for json path) end
go
create function x2() returns varchar(max) as begin return (select id from t for xml auto) end
go
create function x3(@x xml) returns varchar(max) as begin return cast(@x as varchar(9)) end
go
create function x4() returns varchar(max) as begin declare @h hierarchyid = hierarchyid::GetRoot() return @h.GetLevel() end
go
create function x5() returns varchar(max) as begin declare @h hierarchyid = '/1/' return cast(@h as varchar(9)) end
go
create function x6() returns varchar(max) as begin return (select count(*) from t where contains(id, 'a')) end
go
create function e1() returns int as begin return error_number() end
go
create function e2() returns int as begin return error_line() end
go
create function e3() returns int as begin return xact_state() end
go
create function e4() returns int as begin return @@fetch_status end
go
create function e5() returns int as begin return @@nestlevel end
go
create function e6() returns int as begin return @@identity end
go
create function e7() returns int as begin return ident_current('t') end
go
create function e8() returns int as begin return @@dbts end
go
create function e9() returns varchar(max) as begin return @@servername end
go
create function e10() returns int as begin return @@total_read end
go
create function e11() returns int as begin return @@cpu_busy end
go
create function e12() returns int as begin return trigger_nestlevel() end
go
create function e13() returns int as begin return @@procid end
go
create function e14() returns int as begin return cursor_status('local', 'c') end
go
create function e16() returns int as begin return min_active_rowversion() end
go
create function e17() returns int as begin return current_transaction_id() end
go
create function e18() returns varchar(max) as begin return connectionproperty('net_transport') end
go
create function e19() returns int as begin return getansinull() end
go
create function e20() returns int as begin return @@options end
go
create function e21() returns int as begin return @@datefirst end
go
create function e22() returns int as begin return @@textsize end
go
create function e23() returns varchar(max) as begin return original_login() end
go
create function e24() returns varchar(max) as begin return app_name() end
go
create function e25() returns varchar(max) as begin return suser_sname() end
go
create function e26() returns int as begin return is_member('x') end
go
create function e27() returns int as begin return has_perms_by_name(null, null, 'x') end
go
create function e28() returns varchar(max) as begin return formatmessage('a') end
go
create function e29() returns int as begin return checksum(1) end
go
create function e30() returns int as begin return isnumeric('1') end
go
create function e31() returns varchar(max) as begin return eventdata() end
go
create function e32() returns varchar(max) as begin return newsequentialid() end
go
create function e33() returns varchar(max) as begin return textptr(null) end
go
create function e34() returns varchar(max) as begin return @@version end
go
create function e35() returns int as begin return @@max_precision end
go
create function e36() returns varchar(max) as begin return pwdencrypt('a') end
go
create function e37() returns varchar(max) as begin return hashbytes('md5', 'a') end
go
create function e38() returns varchar(max) as begin return encryptbypassphrase('a', 'b') end
go
create function e39() returns varchar(max) as begin return decryptbypassphrase('a', 0x01) end
go
create function e40() returns varchar(max) as begin return key_guid('a') end
go
create function e41() returns varchar(max) as begin return columns_updated() end
go
create function f1() returns int as begin return dbo.o1() end
go
create function f2() returns int as begin return (select max(id) from t cross apply dbo.tv(id) x) end
go
create function f3() returns int as begin return dbo.f3x() end
go
create function f4(@x int) returns int as begin if @x > 1 set @x = 2 else if @x > 0 set @x = 1 return @x end
go
create function f5(@x int) returns int as begin if @x > 1 begin declare @q int = 2 set @x = @q end return @x end
go
create function f6(@x int) returns int as begin begin set @x = 1 return @x end end
go
create function f7(@x int) returns int as begin begin; print 'a'; return 1 end end
go
create function f8(@x int) returns int as begin if @x = 1 return 1 return 2 end
go
create function f9(@x int) returns int as begin if @x = 1 return 1 else return 2 end
go
create function f10(@x int) returns int as begin return case when exists (select 1 from t) then 1 else 0 end end
go
create function w1() returns int as begin return (select max(id) from t option (maxdop 1)) end
go
create function w2() returns int as begin declare @a int; select @a = max(id) from t option (maxdop 1) return @a end
go
create function w3() returns int as begin return (select max(id) from t with (index(0))) end
go
create function w4() returns int as begin declare @a int; select @a = id from t tablesample (100 percent) return @a end
go
create function w5() returns int as begin return (select max(x) from (values (1), (2)) v(x)) end
go
create function w6() returns int as begin return (select max(p) from (select percentile_cont(0.5) within group (order by id) over () p from t) x) end
go
create function w7() returns int as begin return (select approx_count_distinct(id) from t) end
go
create function w8() returns int as begin return (select [1] from t pivot (count(id) for id in ([1])) p) end
go
create function w9() returns int as begin return (select max(v) from (select id, id j from t) s unpivot (v for k in (id, j)) p) end
go
create function w10() returns int as begin return (select checksum_agg(id) from t) end
go
create function w11() returns int as begin return (select count(*) from t for system_time all) end
go
create function w12() returns int as begin return (select max(id) from t where id in (select id from t) and id = any (select id from t)) end
go
create function w13() returns int as begin return (select id from t intersect select id from t) end
go
create function w14() returns int as begin return (select last_value(id) over (order by id) from t) end
go
create function t1() returns varchar(max) as begin declare @a int = 1; ; return @a end
go
create function t2() returns varchar(max) as begin declare @a varchar(max) = 'a' return @a end
go
create function t3() returns varchar(max) as begin declare @a sql_variant = 1 return @a end
go
create function t4() returns varchar(max) as begin declare @v vector(2) = '[1,2]' return 1 end
go
create function t5() returns varchar(max) as begin declare @v json = '{}' return 1 end
go
create function t6() returns varchar(max) as begin declare @v geometry return 1 end
go
create function t7() returns varchar(max) as begin declare @v rowversion return 1 end
go
create function t8() returns varchar(max) as begin declare @v cursor return 1 end
go
select o.name, m.is_inlineable from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by o.name
go
select 1
go

-- ## modules 30
create table t (id int)
go
create table [newid] (id int)
go
create type al from int
go
create view vstr as select string_agg(id, ',') x from t
go
create view vcte as with c as (select id from t) select id from c
go
create view vsys as select name from sys.objects
go
create view vord as select top 5 id from t order by id
go
create function tstr() returns table as return select string_agg(id, ',') x from t
go
create function tcte() returns table as return with c as (select id from t) select id from c
go
create function q3(@x int) returns int as begin return 1 end
go
create function ret() returns al as begin return 1 end
go
create function sb() returns int with schemabinding as begin return 1 end
go
create function rn(@x int) returns int with returns null on null input as begin return 1 end
go
create function rx() returns xml as begin return null end
go
create function rh() returns hierarchyid as begin return null end
go
create function rg() returns geometry as begin return null end
go
create function rv() returns vector(2) as begin return null end
go
create function rt() returns nvarchar(max) as begin return null end
go
create function a_connections() returns sql_variant as begin return cast(@@connections as sql_variant) end
go
create function a_idle() returns sql_variant as begin return cast(@@idle as sql_variant) end
go
create function a_io_busy() returns sql_variant as begin return cast(@@io_busy as sql_variant) end
go
create function a_pack_received() returns sql_variant as begin return cast(@@pack_received as sql_variant) end
go
create function a_pack_sent() returns sql_variant as begin return cast(@@pack_sent as sql_variant) end
go
create function a_packet_errors() returns sql_variant as begin return cast(@@packet_errors as sql_variant) end
go
create function a_timeticks() returns sql_variant as begin return cast(@@timeticks as sql_variant) end
go
create function a_total_errors() returns sql_variant as begin return cast(@@total_errors as sql_variant) end
go
create function a_total_write() returns sql_variant as begin return cast(@@total_write as sql_variant) end
go
create function a_langid() returns sql_variant as begin return cast(@@langid as sql_variant) end
go
create function a_language() returns sql_variant as begin return cast(@@language as sql_variant) end
go
create function a_lock_timeout() returns sql_variant as begin return cast(@@lock_timeout as sql_variant) end
go
create function a_max_connections() returns sql_variant as begin return cast(@@max_connections as sql_variant) end
go
create function a_remserver() returns sql_variant as begin return cast(@@remserver as sql_variant) end
go
create function a_servicename() returns sql_variant as begin return cast(@@servicename as sql_variant) end
go
create function a_trancount() returns sql_variant as begin return cast(@@trancount as sql_variant) end
go
create function a_cursor_rows() returns sql_variant as begin return cast(@@cursor_rows as sql_variant) end
go
create function a_microsoftversion() returns sql_variant as begin return cast(@@microsoftversion as sql_variant) end
go
create function a_max_precision() returns sql_variant as begin return cast(@@max_precision as sql_variant) end
go
create function v_databases() returns int as begin return (select count(*) from sys.databases) end
go
create function v_tables() returns int as begin return (select count(*) from sys.tables) end
go
create function v_columns() returns int as begin return (select count(*) from sys.columns) end
go
create function v_sysobjects() returns int as begin return (select count(*) from sys.sysobjects) end
go
create function v_dm_exec_requests() returns int as begin return (select count(*) from sys.dm_exec_requests) end
go
create function v_dm_tran_locks() returns int as begin return (select count(*) from sys.dm_tran_locks) end
go
create function v_sysusers() returns int as begin return (select count(*) from sys.sysusers) end
go
create function v_types() returns int as begin return (select count(*) from sys.types) end
go
create function v_indexes() returns int as begin return (select count(*) from sys.indexes) end
go
create function v_dm_os_wait_stats() returns int as begin return (select count(*) from sys.dm_os_wait_stats) end
go
create function v_partitions() returns int as begin return (select count(*) from sys.partitions) end
go
create function v_sql_modules() returns int as begin return (select count(*) from sys.sql_modules) end
go
create function v_configurations() returns int as begin return (select count(*) from sys.configurations) end
go
create function v_syscomments() returns int as begin return (select count(*) from sys.syscomments) end
go
create function v_all_objects() returns int as begin return (select count(*) from sys.all_objects) end
go
create function v_master_files() returns int as begin return (select count(*) from sys.master_files) end
go
create function d1() returns int as begin declare @a int; select @a = id from t order by id offset 0 rows fetch next 2 rows only return @a end
go
create function d2() returns int as begin declare @a int; select @a = id from t order by id offset 1 rows return @a end
go
create function d3() returns int as begin declare @a int; select @a = 1 order by 1 return @a end
go
create function d4() returns int as begin declare @a int; select top (1 + 0) @a = id from t order by id return @a end
go
create function d5() returns int as begin declare @a int; select top 1 percent @a = id from t order by id return @a end
go
create function d6() returns int as begin declare @a int; select distinct top 1 @a = id from t order by id return @a end
go
create function r2() returns int as begin return (select count(*) from vstr) end
go
create function r3() returns int as begin return (select count(*) from vcte) end
go
create function r4() returns int as begin return (select count(*) from vsys) end
go
create function r5() returns int as begin return (select count(*) from vord) end
go
create function r6() returns int as begin return (select count(*) from vrow) end
go
create function r7() returns int as begin return (select count(*) from dbo.tstr()) end
go
create function r8() returns int as begin return (select count(*) from dbo.tcte()) end
go
create function r9() returns int as begin return (select count(*) from t, vstr) end
go
create function k1() returns int as begin declare @a int; exec sp_executesql N'' return 1 end
go
create function k2() returns int as begin return (select count(*) from (select string_agg(id, ',') x from t) y) end
go
create function k3(@x int) returns int as begin while 1 = 0 set @x = 1 return @x end
go
create function k4(@x int) returns int as begin declare @q table (a int) return @x end
go
create function n1() returns int as begin return (select max(id) from "t") end
go
create function n2() returns int as begin return (select max(id) from dbo.[newid]) end
go
create function n3() returns int as begin return (select max([getdate]) from (select id [getdate] from t) x) end
go
create function m1(@x int output) returns int as begin return 1 end
go
create function m2(@x int = 3) returns int as begin return @x end
go
create function m3(@x varchar(max)) returns int as begin return len(@x) end
go
create function m4(@x json) returns int as begin return 1 end
go
create function m5(@x sql_variant) returns int as begin return 1 end
go
create function q1(@x int) returns int as begin return dbo.q1(@x) end
go
create function q2(@x int) returns int as begin return dbo.q3(@x) end
go
create function h1() returns int as begin return (select max(id) from t where contains(*, 'a')) end
go
create function h2() returns int as begin declare @c cursor return 1 end
go
create function i1() returns int as begin declare @a int; select @a = @a + id from t return @a end
go
create function i2() returns int as begin declare @a int; select @a = @a + 1 from (select 1 x) y return @a end
go
create function i3() returns int as begin declare @a int; select @a = isnull(@a, 0) + id from t where id = 1 return @a end
go
create function i4() returns int as begin declare @a int; declare @b int; select @a = @b, @b = @a from t return @a end
go
create function i5() returns int as begin declare @a int; select @a = @a + (select max(id) from t) return @a end
go
create function i6() returns int as begin declare @a int; select @a = case when @a > 1 then 2 end from t return @a end
go
create function i7() returns int as begin declare @a int; set @a = (select @a + max(id) from t) return @a end
go
create function i8() returns int as begin declare @a int; select @a = max(id) + @a from t return @a end
go
create function i9() returns int as begin declare @a int; select @a = 1, @a = @a + 1 return @a end
go
create function q4(@x int) returns int as begin return dbo.q2(@x) end
go
alter function q3(@x int) returns int as begin return dbo.q2(@x) end
go
select o.name, m.is_inlineable from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by o.name
go
select 1
go

-- ## modules 31
create table t (id int)
go
create function fact(@x int) returns int as begin declare @r int = 1; if @x > 1 set @r = @x * dbo.fact(@x - 1); return @r end
go
create function fact2(@x int) returns int as begin if @x <= 1 return 1; return @x * dbo.fact2(@x - 1) end
go
create function fact3(@x int) returns int as begin return case when @x <= 1 then 1 else @x * dbo.fact3(@x - 1) end end
go
create function fact4(@x int) returns int as begin return (select dbo.fact4(@x)) end
go
create function fact5(@x int) returns int as begin return (select max(id) from t where id = dbo.fact5(1)) end
go
create function fact6(@x int) returns int as begin declare @r int; select @r = dbo.fact6(@x - 1); return @r end
go
create function fact7(@x int) returns int as begin return (select max(fact7.id) from t fact7) end
go
create function fact8(@x int) returns int as begin return dbo.other(1) end
go
create function fact9(@x int) returns int as begin declare @r int = dbo.fact9(@x - 1); return @r end
go
create function w1(@x int) returns int as begin declare @a int; set @a = @a + (select max(id) from t) return @a end
go
create function w2(@x int) returns int as begin declare @a int; set @a = @a + (select 1) return @a end
go
create function w3(@x int) returns int as begin declare @a int; set @a = (select max(id) from t where id > @a) return @a end
go
create function w4(@x int) returns int as begin declare @a int; set @a = (select max(id) from t) return @a end
go
create function w5(@x int) returns int as begin declare @a int; select @a = (select max(id) from t where id > @a) return @a end
go
create function w6(@x int) returns int as begin declare @a int; set @a += (select max(id) from t) return @a end
go
create function w7(@x int) returns int as begin declare @a int; if @a = (select max(id) from t) set @a = @a + 1 return @a end
go
create function w8(@x int) returns int as begin declare @a int; select @a = @a + 1 where exists (select 1 from t) return @a end
go
create function w9(@x int) returns int as begin declare @a int; select @a = 1, @x = @a + 1 from t return @a end
go
create function w10(@x int) returns int as begin declare @a int; select @x = @a + id from t return @x end
go
create function w11(@x int) returns int as begin return (select max(id + @x) from t) end
go
create function w12(@x int) returns int as begin declare @a int; set @a = isnull(@a, (select max(id) from t)) return @a end
go
create function y1(@x int) returns int as begin declare @a int; select @a = x from (select 1 x) q order by x return @a end
go
create function y2(@x int) returns int as begin declare @a int; select @a = max(id) from t order by max(id) return @a end
go
create function y3(@x int) returns int as begin declare @a int; set @a = (select top 5 max(id) from t order by 1) return @a end
go
create function y4(@x int) returns int as begin declare @a int; select @a = id from t order by id offset 0 rows fetch first 1 row only return @a end
go
create function y5(@x int) returns int as begin declare @a int; select @a = id from t order by id offset 3 rows fetch next 1 rows only return @a end
go
select o.name, m.is_inlineable from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by o.name
go
alter function fact(@x int) returns int as begin declare @r int = 1; if @x > 1 set @r = @x * dbo.fact(@x - 1); return @r end
go
alter function fact2(@x int) returns int as begin if @x <= 1 return 1; return @x * dbo.fact2(@x - 1) end
go
alter function fact3(@x int) returns int as begin return case when @x <= 1 then 1 else @x * dbo.fact3(@x - 1) end end
go
alter function fact4(@x int) returns int as begin return (select dbo.fact4(@x)) end
go
select o.name, m.is_inlineable, 'is_inlineable' from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.name like 'fact%' order by o.name
go
select 1
go

-- ## modules 32
create table t (id int)
go
create function dbo.f(@x int) returns int as begin return case when @x <= 0 then 0 else dbo.f(@x - 1) end end
go
create function dbo.f2(@x int) returns int as begin return case when @x <= 1 then 1 else @x * dbo.f2(@x - 1) end end
go
create function f3(@x int) returns int as begin return case when @x <= 0 then 0 else dbo.f3(@x - 1) end end
go
create function dbo.f4(@x int) returns int as begin declare @r int = 1; if @x > 1 set @r = @x * dbo.f4(@x - 1); return @r end
go
create function dbo.f5(@x int) returns int with inline = on as begin return case when @x <= 0 then 0 else dbo.f5(@x - 1) end end
go
create function dbo.f6(@x int) returns int with inline = on as begin return (select string_agg(id, ',') from t) end
go
create function dbo.a1(@x int) returns int as begin return 1 end
go
create function dbo.a2(@x int) returns int as begin return dbo.a1(@x) end
go
alter function dbo.a1(@x int) returns int as begin return case when @x < 1 then 0 else dbo.a2(@x - 1) end end
go
select name, m.is_inlineable, m.inline_type from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by o.name
go
select dbo.f(5), dbo.f2(5), dbo.f4(5), dbo.a2(6)
go
select max(dbo.f(id)) from t
go
select compatibility_level from sys.databases where name = db_name()
go
declare @a int = 1; select @a = @a + 1 where 1 = 1; select 1
go
create function g1() returns int as begin declare @a int; select @a = @a + 1 where 1 = 1 return @a end
go
create function g2() returns int as begin declare @a int, @b int; select @a = @a + 1, @b = (select max(id) from t) return @a end
go
create function g3() returns int as begin declare @a int; set @a = (select max(id) from t) + 1 set @a = @a + 1 return @a end
go
create function g4() returns int as begin declare @a int, @b int; select @b = @a, @a = id from t return @a end
go
create function g5() returns int as begin declare @a int, @b int; select @b = (select max(id) from t where id = @a), @a = 1 return @a end
go
create function g6() returns int as begin declare @a int; select @a = id from t with (nolock) order by id return @a end
go
create function g7() returns int as begin declare @a int; select @a = a.id from t a, v_g a2 return @a end
go
create view v_g as select getdate() d
go
create function g8() returns int as begin declare @a int; select @a = a.id from t a, v_g a2 return @a end
go
create function g9() returns int as begin return (select count(*) from t v_g) end
go
create function g10() returns int as begin return (select max(v_g) from (select id v_g from t) x) end
go
create function g11() returns int as begin return (select count(*) from t where exists (select 1 from dbo.v_g)) end
go
create function g12() returns int as begin declare @a int; set @a = 1; with c(x) as (select id from t) select @a = max(x) from c return @a end
go
create function g13() returns int as begin declare @a int; select @a = count(*) from t group by id with rollup return @a end
go
create function g14() returns int as begin declare @a int; select @a = id from t union all select id from t order by id return @a end
go
create function g15() returns int as begin declare @a int; if exists (select top 5 id from t order by id) set @a = 1 return @a end
go
select o.name, m.is_inlineable from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by o.name
go

-- ## modules 33
create table t (id int primary key, g int); insert t select value, value % 5 from generate_series(1, 200)
go
create function inner_draw () returns float as begin return (select r from v) end
go
create function inner_id () returns varchar(50) as begin return (select r from vn) end
go
create function outer_draw (@x int) returns float as begin return dbo.inner_draw() + @x end
go
create function outer_id (@x int) returns varchar(50) as begin return dbo.inner_id() end
go
select count(distinct dbo.outer_draw(1)), count(distinct dbo.outer_draw(id)), count(distinct dbo.outer_id(1)), count(distinct dbo.outer_id(id)), count(distinct dbo.inner_draw()) from t
go
declare @a int; select distinct top 1 @a = id from t order by id; select @a
go
declare @a int; select distinct top 1 @a = id from t order by id desc; select @a
go
declare @a int; select distinct @a = id from t; select @a
go
declare @a int; select distinct @a = g from t; select @a
go
declare @a int; select distinct @a = g from t order by g; select @a
go
declare @a int; select distinct @a = g from t order by g desc; select @a
go
declare @a int; select distinct @a = g from t order by 1 desc; select @a
go
declare @a int = 0; select distinct @a = @a + g from t; select @a
go
declare @a int = 0; select distinct @a += g from t; select @a
go
declare @a int, @b int; select distinct @a = g, @b = id / 100 from t order by id / 100 desc, g; select @a, @b
go
declare @a int; select distinct top 2 @a = g from t order by g; select @a
go
declare @a int; select distinct @a = g + 1 from t order by g + 1; select @a
go
declare @a varchar(max) = ''; select distinct @a = @a + cast(g as varchar(9)) from t; select @a
go
declare @a varchar(max) = ''; select distinct @a = @a + cast(g as varchar(9)) from t order by 1; select @a
go
declare @a int; select distinct @a = g from t where id < 0; select @a
go
declare @a int; select distinct @a = count(*) from t group by g; select @a, @@rowcount
go
declare @a int; select distinct @a = g from t order by g; select @@rowcount
go

-- ## modules 34
create table t (id int primary key, g int, s varchar(5)); insert t select value, (value * 7) % 10, char(64 + value) from generate_series(1, 10)
go
create view v as select -id n, s, id from t
go
create view vv as select n, s from v
go
declare @s varchar(max) = ''; select @s = @s + s from vv order by n; select @@rowcount, @s
go

-- ## modules 35
create table mw_0 (a int primary key, b int, c varchar(20), d decimal(9, 2)); create table mw_1 (a int not null, b int not null, c varchar(20), d decimal(9, 2), primary key (a, b)); create table mw_2 (a int, b int, c varchar(20) not null, d decimal(9, 2) not null); create index mw_i on mw_2 (a)
go
insert mw_0 values (0, 1, 'zero', 0), (1, 2, 'one', 1.5), (2, null, 'two', null), (3, 0, null, -3.25), (4, 1, 'Four', 4), (5, 5, 'five ', 5.05), (6, null, null, null)
go
insert mw_1 select a.value, b.value, nullif(concat('k', a.value * b.value), 'k0'), nullif(a.value - b.value, 0) * 1.25 from generate_series(0, 3) a cross join generate_series(0, 2) b
go
insert mw_2 values (0, 0, 'x', 1), (0, 0, 'x', 1), (1, null, 'one', 2.5), (null, 1, 'y', 3), (null, null, '', 0), (4, 2, 'Four', -1), (9, 9, 'nine', 9.99)
go
create or alter function dbo.mw_t0(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select top (3) x.a, x.b, x.c, x.d from (select coalesce(4 + @x, @x, 0) a, (select count(distinct s.c) from dbo.mw_2 s where cast(@x as varchar(12)) > '') b, (select max(s.c) from dbo.mw_2 s where (@y = t0.c and t1.c like 'k%')) c, cast(@x as decimal(9, 2)) d from dbo.mw_1 t0 join dbo.mw_0 t1 on t1.b = t0.a and t0.c = t0.c) x order by x.a, x.b, x.c, x.d) x
go
create or alter function dbo.mw_f1(@x int = 2, @y varchar(20) = 'one') returns int with schemabinding as begin return iif('one' like 'k%', 1, 0) end
go
create or alter view dbo.mw_v2 as select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select dbo.mw_f1(4, case when coalesce(t1.b, t1.b, 0) = t0.b then t1.c end) a, t0.b b, case when case when (1 between t1.a and t1.b or not exists (select 1 from dbo.mw_2 e where e.a = t0.a)) then 'five' end like 'k%' then concat(t0.c, '-', t0.b) end c, t0.d d from dbo.mw_t0(iif(exists (select 1 from dbo.mw_1 e where e.a = 1), 1, 0), 'five') t0 join dbo.mw_2 t1 on t1.a = t0.a and t0.d is null union all select dbo.mw_f1(iif(t0.a is null, 1, 0), t0.c) a, coalesce(isnull(2, -1), t0.b + t0.b, 0) b, coalesce(concat(t0.c, '-', 4), cast(round(t0.d, 1) as varchar(30)), '?') c, t0.d + t0.a d from dbo.mw_t0(1, 'x') t0) x
go
create or alter function dbo.mw_t3(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select case when exists (select 1 from dbo.mw_v2 e where e.a = nullif(t1.b, 0)) then 0 else 3 end a, @x b, @y c, cast(@x as decimal(9, 2)) d from dbo.mw_t0(0, @y) t0 left join dbo.mw_t0(4, '') t1 on t1.a = t0.b and t1.c is null where abs(@x) % 4 <= case when coalesce(t1.c, cast(1.5 as varchar(30)), '?') <> isnull(@y, 'none') then t1.a else t1.a end) x
go
create or alter function dbo.mw_f4(@x int = 2, @y varchar(20) = 'one') returns int as begin return iif(0 in (5, 5, 5), 1, 0) end
go
create or alter function dbo.mw_t5(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select t0.b a, count(*) b, min(t0.c) c, max(cast(t0.a as decimal(9, 2))) d from dbo.mw_0 t0 group by t0.b) x
go
create or alter view dbo.mw_v6 as select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select (select sum(s.b) from dbo.mw_t0(t0.a, t0.c) s where isnull(t0.a, 2) = t0.a) a, abs(case when t0.c like '%o%' then 4 else t0.b end) % 4 b, concat(replace(t0.c, 'o', '0'), '-', coalesce(t0.a, t0.a, 0)) c, t0.d d from dbo.mw_v2 t0) x
go
create or alter function dbo.mw_t7(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select x.a, x.b, x.c, x.d from (select y.*, row_number() over (partition by y.b order by y.a, y.b, y.c, y.d) n from (select t0.b a, len(coalesce(@y, cast(t0.d as varchar(30)), '?')) b, t0.c c, isnull(t0.d, 0) d from (select g.a, g.b, g.c, g.d from (values (4, 1, 'k2', 0.5), (2, 3, 'v', 2)) g(a, b, c, d)) t0 where @x > iif(exists (select 1 from dbo.mw_v6 e where e.a = t0.a), 1, 0)) y) x where x.n = 1) x
go
create or alter procedure dbo.mw_p8 @x int = 2, @y varchar(20) = 'one', @o int = null output as set nocount on; declare @i int, @s varchar(200), @n decimal(18, 4), @k int; create table #q (a int, b int, c varchar(200), d decimal(18, 4)); insert #q (a, b, c, d) select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select abs(iif(@x between t0.a and t0.b, 1, 0)) % 4 a, dbo.mw_f1(nullif(t0.b, 3), isnull(@y, 'none')) b, coalesce(coalesce(t0.c, cast(t0.d as varchar(30)), '?'), cast(t0.d as varchar(30)), '?') c, case when @x = t0.b then t0.d else 0 end d from dbo.mw_v6 t0) x; select @i = isnull(@i, 0) + 1, @n = isnull(@n, 0) + isnull(q.d, 1) from dbo.mw_v2 q where (select max(@y) from #q s where isnull(q.d, 0) = -1.25 + q.b) like '_'; with w as (select (select sum(s.b) from dbo.mw_2 s where (4 = @x and t0.a in (select n.a from dbo.mw_v2 n where n.a is not null))) a, 5 + iif(t0.d is not null, 1, 0) b, @y c, case when -1.25 > t0.d then t0.d else 0 end d from dbo.mw_v2 t0 intersect select coalesce(@x, abs(@x) % 4, 0) a, t1.a b, left(left(@y, 3), 3) c, round(0, 1) d from dbo.mw_t5(dbo.mw_f4(@x, @y), '') t0 cross apply (select max(i.a) a, count(*) b, max(concat(@y, '-', @x)) c, sum(i.d) d from dbo.mw_v6 i where isnull(i.b, 5) in (0, 5, 5)) t1 where @x between nullif(4, 2) and nullif(4, -1)) select w.b, count(*) n, max(w.c) c from w group by w.b; set @o = isnull(@i, cast(0 as int)); return 1
go
select t0.a, t0.b, (select count(*) from dbo.mw_t3(t0.a, t0.c)) n, t1.b from dbo.mw_1 t0 outer apply dbo.mw_t3(t0.a, t0.c) t1 order by 1, 2
go

