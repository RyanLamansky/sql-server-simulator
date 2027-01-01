-- ## body-messages 1 notices of a view and a function
create table t (a int, b int); insert t values (1, 1), (1, 2), (2, null), (3, 4)
go
create view v as select a, sum(b) s from t group by a
go
create view v2 as select a, s from v where s > 0
go
create function f (@a int) returns table as return select a, sum(b) s from t where a >= @a group by a
go
create function m (@a int) returns @r table (a int, s int) as begin insert @r select a, sum(b) s from t where a >= @a group by a; return end
go
create function s (@a int) returns int as begin declare @r int; select @r = sum(b) from t where a >= @a; return @r end
go
create function si (@a int) returns int as begin return (select sum(b) from t where a >= @a) end
go
create function sw (@a int) returns int with inline = off as begin return (select sum(b) from t where a >= @a) end
go
create procedure p as select * from v
go
select * from v
go
select * from v2
go
select count(*) from v
go
select a from v
go
select * from f(1)
go
select * from m(1)
go
select dbo.s(1)
go
select dbo.si(1)
go
select dbo.sw(1)
go
declare @x int = dbo.s(1)
go
if exists (select * from v) print 'x'
go
if (select sum(s) from v) > 0 print 'x'
go
declare @n int; select @n = s from v; print 'after'
go
insert t select a, s from v
go
update t set b = (select max(s) from v) where a = 3
go
exec p
go
set ansi_warnings off
go
select * from v
go
select a, 1 / (a - 1) from t
go
create view vz as select a, 1 / (a - 1) z from t
go
set arithabort off; select * from vz
go
set arithabort off; select * from (select a, 1 / (a - 1) z from t) x
go
set arithignore on; select * from vz
go
set ansi_warnings on; set arithabort on; set arithignore off
go
select a from t where a = dbo.si(1)
go
select top 1 a, dbo.si(a) from t
go
create view vf as select a, dbo.si(a) x from t
go
select * from vf
go
select x from v left join (select 1 x) y on y.x = v.a where v.a = 1
go
select * from (select a from t) q cross apply f(q.a) where q.a = 2
go
set ansi_warnings off; set arithabort off
go
create view vq as select a, sum(1 / (a - 1)) z from t group by a
go
select * from vq
go
set ansi_warnings on; set arithabort on
go
create view vu as select a, sum(b) s from t group by a union all select a, max(b) from t where b is not null group by a
go
select * from vu
go
select * from vu where s > 3
go
select a, count(b) over (partition by a) c from t
go
create view vo as select a, count(b) over (partition by a) c, sum(b) over (order by a) s from t
go
select * from vo
go
select * from v where a = 1
go
select * from v where a = 3
go
create function sn (@a int) returns int as begin return dbo.si(@a) + 1 end
go
select dbo.sn(1)
go
declare @x int; set @x = dbo.si(1); select @x
go
declare @x int; select @x = dbo.si(1); select @x
go
declare @x int; select @x = dbo.si(a) from t; select @x
go
if dbo.si(1) > 0 print 'y'
go
print dbo.si(1)
go
update t set b = dbo.si(1) where a = 3
go
insert t values (9, dbo.si(1))
go
delete t where a = 9 and b = dbo.si(99)
go

-- ## body-messages 2 repeated declarations, temporal and graph names
create table t (a int, b int, d datetime2); create table n (id int primary key) as node; create table e as edge
go
declare @p int = 1
exec sp_help
declare @p int =
2

select 1

select 2
go
declare @p int = 1
declare @p int = 2
go
declare @p int = 1
declare @p int = 2
select 1
go
declare @p nvarchar(99) =
N'a
b
c'
exec sp_help
declare @p nvarchar(99) =
N'a
b
c'

exec sp_help 't', @p
go
declare @p int
declare @p int

select 1
go
select a
from t
for system_time as of '2020-01-01'
go
select a
from t
for system_time as of '2020-01-01'

select 2
go
select a

from t for system_time all
where a = 1
order by a
go
create procedure p1 as
begin

	select * from t
		left join t u for system_time all on 1 = 1

end
go
create function f1 (@d datetime2)
returns table
as
return
  select *
  from t
  for system_time as of @d
go
select
  t1.a
from
  t t1,
  e,
  t t2
where
  match(t1-(e)->t2)
  and t1.a = 1
order by t1.a
go
select t1.a
from t t1, e, t t2
where match(t1-(e)->t2)

select 1
go
insert t (a, b) select d, nope from t
go
insert t (a, b) select nope, d from t
go
insert t (a, b)
select d, b from t where nope = 1
go
insert t (a, b) select d, b from t order by nope
go
insert t (a, b) values ('2020', nope)
go
update t set a = d, b = nope
go
update t set b = nope, a = d
go
insert t (a, b) select j.d, j.nope from openjson('[{"d":1}]') with (d datetime2) j
go
create procedure p2 @x dbo.nott readonly, @y int as select * from @x
go
create procedure p2 @x dbo.nott readonly as select 1
go
create procedure p2 @x dbo.nott as select 1
go
create procedure p2 @y int, @x nott readonly as insert t (a) select a from @x
go
create procedure p2 @y int, @x nott as select @x
go
create function f2 (@x dbo.nott readonly) returns int as begin return (select count(*) from @x) end
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') select a from dbo.nope end
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') select a from dbo.t end
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') insert dbo.nope (a) select 1 end
go
create procedure p3 @x dbo.nott readonly with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') select a from @x end
go

-- ## body-messages 3 more of them
create table t (a int, b int, d datetime2); create table n (id int primary key) as node; create table e as edge
go
select 1 from t t1, e, t t2
where match(
t1
-(e)->
t2)
go
select 1 from n t1, t, n t2
where
match(
t1
-(t)->
t2)
go
declare @p int, @p int, @q int
go
declare @p int, @p int
, @q int
go
declare @p int, @p int =
3
, @q int
go
declare @p int
go
declare @p int; declare @p int

;
select 1
go
declare @p int; begin declare @p int

end
go
declare @p table (a int)
declare @p table (a int)

select 1
go
declare @p cursor
declare @p int

select 1
go
declare @p varchar(
10)
declare @p varchar(
10)

select 1
go
declare @p decimal(5,
2)
declare @p decimal(5,
2)

= 3
select 1
go
create procedure q1 @a int as
declare @a int

select 1
go
create procedure q1 @a int,
@a int
as
select 1
go
declare @p xml
declare @p xml
select @p
go
select a from t join t as
u
for system_time all on 1 = 1
go
select a from
dbo.
t for
system_time all
go
update t set a = 1 from
t for system_time all
go
insert t (a, nope, b) select nope2, d, a from t
go
insert t (a, nope, nope3) values (1, 2, 'x' + 1)
go
insert t (nope) select nope2 from t
go
insert t (a, nope) select a from t
go
merge t using t u on t.a = u.a when matched then update set nope = u.d, a = u.d;
go
merge t using t u on t.a = u.a when not matched then insert (a, nope) values (u.d, 1);
go
update t set a = d, nope = 1
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') update dbo.nope set a = 1 end
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') delete dbo.nope where a = 1 end
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') insert dbo.nope values (1, 2) end
go
create procedure p3 with native_compilation, schemabinding as begin atomic with (transaction isolation level = snapshot, language = N'us_english') select 1 x insert dbo.nope (a) select a from dbo.nope2 end
go

-- ## body-messages 4 a page that assigns
create table a(id int primary key, s int, v int); create table b(id int primary key, w int, x int); insert a select value, value, value from generate_series(1,400); insert b select value, value%20, 1 from generate_series(1,400)
go
declare @n int=0; select top 5 @n = @n + 1 from a join b on b.id = a.id where b.w = 3 order by a.id; select @n, @@rowcount
go
declare @n int=0, @m int = 0; select top 10 @n += a.id, @m += 1 from a join b on b.id = a.id where b.w = 3 order by a.id; select @n, @m
go
declare @s varchar(99)=''; select top 5 @s = @s + cast(a.id as varchar(9)) + ',' from a join b on b.id = a.id where b.w = 3 order by a.id; select @s
go
declare @n int=0; select @n = @n + a.id from a join b on b.id = a.id where b.w = 3 order by a.id offset 2 rows fetch next 4 rows only; select @n
go

-- ## body-messages 5 a count left behind an error
create table t (a int)
go
create procedure p as begin begin tran; insert nope values (1); commit end
go
create procedure o as begin exec p; select 'after', @@trancount, @@error; while @@trancount > 0 commit end
go
create procedure c as begin commit; insert nope values (1); begin tran end
go
create procedure n as begin exec p; insert t values (1) end
go
exec p; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
exec o
go
select @@trancount; if @@trancount > 0 rollback
go
exec n; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
begin tran; exec c; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
begin tran; exec c
go
if @@trancount > 0 rollback
go
begin try exec p end try begin catch select error_number(), error_message(), @@trancount, xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
begin try exec o end try begin catch select error_number(), error_message(), @@trancount, xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure q as begin begin try exec p end try begin catch select error_number(), @@trancount end catch end
go
exec q
go
select @@trancount; if @@trancount > 0 rollback
go
set implicit_transactions on; exec p; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
set implicit_transactions off
go
set xact_abort on; exec p; select @@error, @@trancount
go
select @@trancount
go
set xact_abort off
go
exec ('begin tran; insert nope values (1)'); select @@error, @@trancount
go
if @@trancount > 0 rollback
go
exec sp_executesql N'begin tran; insert nope values (1)'; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
exec sp_executesql N'begin tran; insert t values (1)'; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
create procedure i as begin insert t exec p end
go
insert t exec p; select @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create trigger tr on t after insert as begin begin tran; insert nope values (1) end
go
insert t values (5); select @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
drop trigger tr
go
create function f () returns int as begin return 1 end
go
create procedure e as begin begin tran; raiserror('x', 16, 1); return 5 end
go
declare @r int; exec @r = e; select @r, @@error, @@trancount; rollback
go
create procedure k as begin begin tran; select a.nope from t a join nope2 b on 1 = 1; commit end
go
exec k
go
if @@trancount > 0 rollback
go
create procedure x as begin begin tran; exec nope3; commit end
go
exec x
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure l as
begin
  begin tran
  select 1
  insert nope
  values (1)
  commit
end
go
exec l
go
if @@trancount > 0 rollback
go
create procedure r as begin begin tran; select 7; insert nope values (1) end
go
insert t exec r; select count(*), @@trancount from t
go
select @@trancount; if @@trancount > 0 rollback
go
select count(*) from t
go
create procedure z as begin begin tran; exec p; select @@trancount; commit; commit end
go
exec z; select @@error, @@trancount
go
if @@trancount > 0 rollback
go
create procedure y @o int output as begin set @o = 5; begin tran; insert nope values (1) end
go
declare @o int = 1, @r int = 9; exec @r = y @o output; select @o, @r, @@error, @@trancount
go
if @@trancount > 0 rollback
go
exec p; exec p; select @@trancount
go
if @@trancount > 0 rollback
go

-- ## body-messages 6 the same under INSERT EXEC
create table t (a int)
go
create procedure g as begin begin tran; select 7 end
go
create procedure h as begin select 7 where 1 = 0; begin tran end
go
create procedure r as begin begin tran; select 7; insert nope values (1) end
go
create procedure r0 as begin begin tran; insert nope values (1) end
go
create procedure r1 as begin select 7; insert nope values (1) end
go
insert t exec g; select @@error, @@trancount, @@rowcount
go
select count(*) from t; if @@trancount > 0 rollback; select count(*) from t
go
insert t exec h; select @@error, @@rowcount, @@trancount
go
if @@trancount > 0 rollback
go
insert t exec r; select @@error, @@rowcount, @@trancount
go
select count(*) from t; if @@trancount > 0 rollback; select count(*) from t
go
insert t exec r0; select @@error, @@rowcount, @@trancount
go
if @@trancount > 0 rollback
go
insert t exec r1; select @@error, @@rowcount, @@trancount
go
select count(*) from t; if @@trancount > 0 rollback; select count(*) from t
go
