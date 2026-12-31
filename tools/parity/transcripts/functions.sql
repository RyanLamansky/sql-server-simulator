-- ## functions 1 o1
create function dbo.o1() returns @r table (a int) as begin insert @r values (1); delete @r output deleted.*; return end
go

-- ## functions 2 o2
create function dbo.o2() returns @r table (a int) as begin insert @r output inserted.a values (1); return end
go

-- ## functions 3 o3
create function dbo.o3() returns @r table (a int) as begin insert @r values (1); update @r set a = 2 output inserted.a, deleted.a; return end
go

-- ## functions 4 o4
create function dbo.o4() returns @r table (a int) as begin merge @r t using (select 1 a) s on t.a = s.a when not matched then insert values (s.a) output $action; return end
go

-- ## functions 5 o5
create function dbo.o5() returns int as begin declare @t table (a int); insert @t output inserted.a values (1); return 1 end
go

-- ## functions 6 o6
create function dbo.o6() returns @r table (a int) as begin declare @t table (a int); insert @t output inserted.a into @r values (1); return end
go

-- ## functions 7 o7
create function dbo.o7() returns int as begin declare @t table (a int); delete @t output deleted.a; update @t set a = 1 output inserted.a; return 1 end
go

-- ## functions 8 o8
create table t2 (a int)
go
create function dbo.o8() returns int as begin declare @t table (a int); declare @x int; delete @t output deleted.a; select @x = 1 from t2; print 'x'; return 1 end
go

-- ## functions 9 o9
create function dbo.o9() returns int as begin declare @t table (a int); delete @t output 1; return 1 end
go

-- ## functions 10 o10
create proc po1 as begin declare @t table (a int); delete @t output deleted.a end
go

-- ## functions 11 o11
create table t2 (a int)
go
create function dbo.o10() returns int as begin declare @t table (a int); delete t2 output deleted.a; return 1 end
go

-- ## functions 12 o12
create function dbo.o11() returns int as begin declare @t table (a int);
delete @t
output deleted.a; return 1 end
go

-- ## functions 13 o13
create function dbo.o13() returns int as begin declare @t table (a int); declare @u table (a int); delete @t output deleted.a from @t join @u on 1 = 1; return 1 end
go

-- ## functions 14 o14
create function dbo.o14() returns int as begin declare @t table (a int); declare @u table (a int); update @t set a = 1 output inserted.a into @u output inserted.a; return 1 end
go

-- ## functions 15 pd1
create function dbo.pd1(@p timestamp = 'abc') returns int as begin return 1 end
go

-- ## functions 16 pd2
create function dbo.pd2(@p int = 'abc') returns int as begin return 1 end
go

-- ## functions 17 pd3
create function dbo.pd3(@p date = 1) returns int as begin return 1 end
go

-- ## functions 18 pd4
create function dbo.pd4(@p int = 1, @q date = 1) returns int as begin return nosuch end
go

-- ## functions 19 pd5
create function dbo.pd5(@p xml = 1) returns int as begin return 1 end
go

-- ## functions 20 pd6
create proc pp1 @p date = 1 as select 1
go

-- ## functions 21 pd7
create function dbo.pd7(@p date = 1) returns table as return select 1 a
go

-- ## functions 22 pd8
create function dbo.pd8(@p varbinary(10) = 1.5) returns int as begin return 1 end
go

-- ## functions 23 pd9
create function dbo.pd9(@p int = 0x01, @q uniqueidentifier = 1) returns int as begin return 1 end
go

-- ## functions 24 pd10
create function dbo.pd10(@p date = 1) returns @r table (a int) as begin return end
go

-- ## functions 25 pd11
create function dbo.pd11(@p date = 1, @q timestamp) returns int as begin return 1 end
go

-- ## functions 26 pd12
create function dbo.pd12(@q nosuchtype, @p date = 1) returns int as begin return 1 end
go

-- ## functions 27 pd13
create proc pp13 @p int = 'abc' as select @p
go
exec pp13
go

-- ## functions 28 pd14
create function dbo.pd14(@p int = 'abc') returns int as begin return @p end
go
select dbo.pd14(default)
go

-- ## functions 29 pd15
create function dbo.pd15(@p date = 'x', @q int) returns int as begin return 1 end
go

-- ## functions 30 pd16
create function dbo.pd16(@p bit = 'abc') returns int as begin return 1 end
go

-- ## functions 31 pd17
create proc pp17 @p xml = 1, @q timestamp = 'x' as select 1
go

-- ## functions 32 dm1
DECLARE @a nosuch; SELECT nosuchcol FROM sys.objects
go

-- ## functions 33 dm2
DECLARE @a nosuch; SELECT 1
go

-- ## functions 34 dm3
DECLARE @a nosuch, @b nosuch2; SELECT nosuchcol FROM sys.objects; select * from nosuchtable
go

-- ## functions 35 dm4
select 1; DECLARE @a nosuch; SELECT nosuchcol FROM sys.objects
go

-- ## functions 36 dm5
DECLARE @a nosuch; SELECT 1 +
go

-- ## functions 37 dm6
create proc pdm as DECLARE @a nosuch; SELECT nosuchcol FROM sys.objects
go

-- ## functions 38 ts1
create function dbo.ts1() returns @t table (a int, timestamp) as begin return end
go

-- ## functions 39 ts2
declare @t table (a int, timestamp); insert @t (a) values (1); select a from @t
go

-- ## functions 40 ts3
create function dbo.ts3() returns int as begin declare @t table (a int, timestamp); return 1 end
go

-- ## functions 41 ts4
create type tt4 as table (a int, timestamp)
go

-- ## functions 42 ts5
create function dbo.ts5() returns @t table (timestamp, a int) as begin return end
go

-- ## functions 43 ts6
declare @t table (timestamp); select * from @t
go

-- ## functions 44 ts7
create function dbo.ts7() returns @t table (a int, timestamp not null) as begin return end
go

-- ## functions 45 ts8
create table tx (a int, timestamp); insert tx (a) values (1); select name, type_name(system_type_id) from sys.columns where object_id = object_id('tx') order by column_id
go

-- ## functions 46 ts9
create table ty (a int, TimeStamp not null, b int); select name, type_name(system_type_id) from sys.columns where object_id = object_id('ty') order by column_id
go

-- ## functions 47 ts10
create table tz (a int, [timestamp])
go

-- ## functions 48 dm7
declare @t table (a nosuch); select nosuchcol from sys.objects
go

-- ## functions 49 dm8
declare @a nosuch; select dbo.nosuchfn()
go

-- ## functions 50 dm9
create function dbo.fdm() returns int as begin declare @a nosuch; return (select nosuchcol from sys.objects) end
go

-- ## functions 51 a_select
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 'a'; select dbo.f()
go

-- ## functions 52 a_nocount
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
set nocount on; select 'a'; select dbo.f()
go

-- ## functions 53 a_declare
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @x int; select dbo.f()
go

-- ## functions 54 a_try
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
begin try select dbo.f() end try begin catch select error_number() end catch
go

-- ## functions 55 a_short
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 1 where 1=0 and dbo.f()=1
go

-- ## functions 56 a_twice
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f(), dbo.f()
go

-- ## functions 57 a_dyn
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 'x'; exec('select dbo.f()')
go

-- ## functions 58 a_dyn2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
exec('select dbo.f()'); exec('select dbo.f()')
go

-- ## functions 59 a_update
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
update t set a = dbo.f()
go

-- ## functions 60 a_delete
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
delete t where a = dbo.f()
go

-- ## functions 61 a_into
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() x into #zz
go

-- ## functions 62 a_deadif
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
if 1=0 select dbo.f()
go

-- ## functions 63 a_while
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @i int = 0; while @i < 1 begin select dbo.f(); set @i += 1 end
go

-- ## functions 64 a_nested
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.g()
go

-- ## functions 65 a_error
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select @@error; select 1 where 1=0 and dbo.f()=1; select @@error
go

-- ## functions 66 a_recompile
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 'a'; select dbo.f() option (recompile)
go

-- ## functions 67 a_xact
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
set xact_abort on; select 'a'; select dbo.f()
go

-- ## functions 68 c1
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int; select @v = dbo.f()
go

-- ## functions 69 c2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t order by dbo.f()
go

-- ## functions 70 c3
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() from t group by dbo.f()
go

-- ## functions 71 c4
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select sum(dbo.f()) from t
go

-- ## functions 72 c5
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select sum(dbo.f()) over () from t
go

-- ## functions 73 c6
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select top (dbo.f()) a from t
go

-- ## functions 74 c7
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
with c as (select dbo.f() x) select * from c
go

-- ## functions 75 c8
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select * from t cross apply (select dbo.f() x) q
go

-- ## functions 76 c9
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() union all select 1
go

-- ## functions 77 c10
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
insert t select dbo.f()
go

-- ## functions 78 c11
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t where exists (select dbo.f())
go

-- ## functions 79 c12
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select (select dbo.f())
go

-- ## functions 80 c13
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @tv table(a int); select dbo.f() from @tv
go

-- ## functions 81 c14
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
merge t using (select 1 a) s on t.a = s.a when matched then update set a = dbo.f();
go

-- ## functions 82 c16
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select case when a = 1 then dbo.f() end from t
go

-- ## functions 83 c17
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select distinct dbo.f() from t
go

-- ## functions 84 c18
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() from t order by 1
go

-- ## functions 85 c19
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t group by a having count(*) > dbo.f()
go

-- ## functions 86 c20
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int = (select dbo.f())
go

-- ## functions 87 c21
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
if exists (select dbo.f()) print 1
go

-- ## functions 88 c22
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select isnull(dbo.f(), 0)
go

-- ## functions 89 c23
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int = dbo.f()
go

-- ## functions 90 c24
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
print dbo.f()
go

-- ## functions 91 d2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
if (select dbo.f()) = 1 print 1
go

-- ## functions 92 d3
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int; select @v = a from t where a = dbo.f()
go

-- ## functions 93 d4
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select distinct dbo.f() from t order by 1
go

-- ## functions 94 d6
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare c cursor for select dbo.f(); open c; fetch c; close c; deallocate c
go

-- ## functions 95 d8
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
with c as (select 1 x) select dbo.f() from c
go

-- ## functions 96 d10
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int = 1; select @v = 2, @v = dbo.f()
go

-- ## functions 97 d11
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t where a = dbo.f() order by a
go

-- ## functions 98 d12
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() from t group by a
go

-- ## functions 99 d15
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from (select dbo.f() a) q order by a
go

-- ## functions 100 d16
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t order by (select dbo.f())
go

-- ## functions 101 g1
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() from t order by dbo.f()
go

-- ## functions 102 g4
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t where a = dbo.f() group by a, dbo.f()
go

-- ## functions 103 g6
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select distinct a from t where a = dbo.f() order by a
go

-- ## functions 104 g7
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select (select top 1 a from t order by dbo.f())
go

-- ## functions 105 g9
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int; select @v = (select dbo.f())
go

-- ## functions 106 g11
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() from t where dbo.f() = 1
go

-- ## functions 107 g13
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select distinct a, dbo.f() from t order by a
go

-- ## functions 108 g22
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() x from t union select 1 order by x
go

-- ## functions 109 g25
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int; select @v = dbo.f() + a from t
go

-- ## functions 110 h1
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int; select @v = dbo.f() from t
go

-- ## functions 111 h3
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @v int; select @v = dbo.f() where 1 = 1
go

-- ## functions 112 h5
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() x from t union select 1
go

-- ## functions 113 h9
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select a from t where a = 1 union select a from t where a = dbo.f() order by 1
go

-- ## functions 114 hint
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() option (use hint('DISABLE_TSQL_SCALAR_UDF_INLINING'))
go

-- ## functions 115 k1
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f(); select nosuchcol from t
go

-- ## functions 116 k2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select nosuchcol from t; select dbo.f()
go

-- ## functions 117 k3
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f(); select 1 +
go

-- ## functions 118 k4
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f(), nosuchcol from t
go

-- ## functions 119 k5
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f() from nosuchtab
go

-- ## functions 120 k7
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select nosuchcol, dbo.f() from t
go

-- ## functions 121 k10
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
if nosuchcol2 = 1 select dbo.f() from t
go

-- ## functions 122 compat
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
alter database current set compatibility_level = 140
go
select 'a'; select dbo.f()
go

-- ## functions 123 cfg
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
alter database scoped configuration set tsql_scalar_udf_inlining = off
go
select 'a'; select dbo.f()
go

-- ## functions 124 rerun
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 'a'; select dbo.f()
go
select 'a'; select dbo.f()
go

-- ## functions 125 view
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
create view v as select dbo.f() x
go
select * from v
go

-- ## functions 126 itvf
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
create function dbo.itvf() returns table as return select dbo.f() x
go
select * from dbo.itvf()
go

-- ## functions 127 insvals
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
insert t values (dbo.f())
go

-- ## functions 128 update2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
update t set a = 1; select dbo.f()
go

-- ## functions 129 w1
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
update t set a = dbo.f(); select 'after'
go

-- ## functions 130 w2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select dbo.f(); select 'after'
go

-- ## functions 131 w3
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
update t set a = 1; select dbo.f(); update t set a = 2
go

-- ## functions 132 r1
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
create table zz1 (a int); select 'a'; select dbo.f() from zz1; drop table zz1
go

-- ## functions 133 r2
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
create table #x (a int); insert #x values (1); select dbo.f() from #x
go

-- ## functions 134 r3
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
declare @i int = 0; while @i < 2 begin select dbo.f() option (recompile); set @i += 1 end
go

-- ## functions 135 r4
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 'a'; select dbo.f() option (recompile)
go
select 'a'; select dbo.f() option (recompile)
go

-- ## functions 136 r5
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
create table zz1 (a int); insert zz1 values (1); declare @i int = 0; while @i < 2 begin select dbo.f() from zz1; set @i += 1 end
go

-- ## functions 137 r6
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
exec('select dbo.f()')
go
exec('select dbo.f()')
go

-- ## functions 138 r7
create table t (a int); insert t values (1),(2)
go
create function dbo.f() returns int as
begin
  declare @x int;
  -- 4
  -- 5
  select @x = count(*)
    from nosuch;
  return @x;
end
go
create function dbo.g() returns int as begin return dbo.f() end
go
select 1 x into #y; select dbo.f() from #y
go

-- ## functions 139 a_select
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select dbo.f(1)
go

-- ## functions 140 b_selfrom
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select dbo.f(a) from t
go

-- ## functions 141 c_shortcirc
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select 1 where 1 = 0 and dbo.f(1) = 1
go

-- ## functions 142 d_prior
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select 'first'; select dbo.f(1)
go

-- ## functions 143 e_try
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
begin try select dbo.f(1) end try begin catch select error_number() end catch
go

-- ## functions 144 f_set
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
declare @v int; set @v = dbo.f(1); select @v
go

-- ## functions 145 g_if
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
if dbo.f(1) = 1 select 1
go

-- ## functions 146 h_ret
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select 'x'; exec('select dbo.f(1)')
go

-- ## functions 147 i_where
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select a from t where dbo.f(a) = 1
go

-- ## functions 148 j_insert
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
insert t values (dbo.f(1))
go

-- ## functions 149 k_print
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
print dbo.f(1)
go

-- ## functions 150 l_call_twice
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
select dbo.f(1), dbo.f(2)
go

-- ## functions 151 m_nested_udf
create table t (a int); insert t values (1),(2)
go
create function dbo.f(@x int) returns int as begin declare @r int; select @r = a from missing_t where a = @x; return @r end
go
create function dbo.g(@x int) returns int as begin return dbo.f(@x) end
go
select dbo.g(1)
go

-- ## functions 152 n_multiline
create table t (a int)
go
create function dbo.f2(@x int) returns int as
begin
  declare @r int;

  select @r = a
  from missing_t;
  return @r
end
go
select dbo.f2(1)
go

-- ## functions 153 o_inline_expr
create table t (a int)
go
create function dbo.f3(@x int) returns int as begin return (select count(*) from missing_t) end
go
select dbo.f3(1)
go

-- ## functions 154 p_two_missing
create table t (a int)
go
create function dbo.f4(@x int) returns int as begin declare @r int; select @r = a from m1; select @r = a from m2; return @r end
go
select dbo.f4(1)
go

-- ## functions 155 q_existing
create table t (a int)
go
create function dbo.f5(@x int) returns int as begin declare @r int; select @r = a from t; return @r end
go
select dbo.f5(1)
go

-- ## functions 156 u0
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
select dbo.f();
go

-- ## functions 157 u1
create function f() returns int as begin
declare @n int;
select @n = count(*)
from nope;
return @n end;
go
select 1;
select dbo.f();
go

-- ## functions 158 u2
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
create table t (a int); insert t values (1), (2);
select dbo.f() from t;
go

-- ## functions 159 u3
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
begin try select dbo.f(); end try begin catch select error_number(), error_line(), error_procedure(); end catch
go

-- ## functions 160 u4
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
create procedure p as select dbo.f();
go
exec p;
go

-- ## functions 161 u5
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
declare @x int = dbo.f(); select @x;
go

-- ## functions 162 u6
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
create function g() returns int as begin return dbo.f() end;
go
select dbo.g();
go

-- ## functions 163 u7
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
select 1 where 1 = 0 and dbo.f() = 1;
go

-- ## functions 164 v0
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
select dbo.f();
select 'after';
go

-- ## functions 165 v1
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
declare @x int = dbo.f();
select 'after', @x;
go

-- ## functions 166 v2
create procedure p as select * from dbo.nope;
go
exec p;
select 'after';
go

-- ## functions 167 v3
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
declare @x int; set @x = dbo.f();
select 'after', @x;
go

-- ## functions 168 v4
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
declare @x int; select @x = dbo.f();
select 'after', @x;
go

-- ## functions 169 v5
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
if dbo.f() = 1 print 'x';
select 'after';
go

-- ## functions 170 v6
create function f() returns int as begin declare @n int; select @n = a from dbo.nope; return @n end;
go
declare @x int = dbo.f();
select 'after', @x;
go

-- ## functions 171 v7
exec('select * from dbo.nope');
select 'after';
go

-- ## functions 172 v8
create function f() returns @t table (a int) as begin insert @t select count(*) from dbo.nope; return end;
go
select * from dbo.f();
select 'after';
go

-- ## functions 173 v9
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
begin try declare @x int = dbo.f(); end try begin catch select error_number(), error_line(), error_procedure(); end catch
select 'after';
go

-- ## functions 174 v10
create function f() returns int as begin return (select count(*) from dbo.nope) end;
go
create procedure p as begin declare @x int = dbo.f(); select 'in p', @x; end;
go
exec p;
select 'after';
go
