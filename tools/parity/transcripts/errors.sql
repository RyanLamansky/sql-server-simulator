-- ## errors 1
begin try begin try exec ('select * from nosuch') end try begin catch ;throw; end catch end try begin catch select error_number() n end catch; select 'on' x
go
-- reconnect
begin try begin try exec ('selec 1') end try begin catch ;throw; end catch end try begin catch select error_number() n end catch; select 'on' x
go
-- reconnect
begin try begin try exec ('select nocol from sys.objects') end try begin catch ;throw; end catch end try begin catch select error_number() n end catch; select 'on' x
go
-- reconnect
begin try exec ('select * from nosuch') end try begin catch ;throw; end catch
select 'on' x
go
-- reconnect
create proc #p as begin try exec ('select * from nosuch') end try begin catch ;throw; end catch
go
begin try exec #p end try begin catch select error_number() n end catch; select 'on' x
go
exec #p; select 'on' x
go
-- reconnect
set xact_abort on; exec ('begin tran'); select @@trancount t, xact_state() x; rollback
go
-- reconnect
set xact_abort on; begin try exec ('begin tran') end try begin catch select error_number() n, @@trancount t, xact_state() x end catch; if @@trancount > 0 rollback
go
-- reconnect
create proc #p as begin tran
go
set xact_abort on; exec #p; select @@trancount t, xact_state() x; rollback
go
-- reconnect
set xact_abort on; begin tran; exec ('commit'); select @@trancount t, xact_state() x
go
-- reconnect
begin try exec ('begin tran') end try begin catch ;throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin try exec ('begin tran') end try begin catch ;throw 50001, 'x', 1; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin tran; begin try drop table #none end try begin catch set xact_abort on; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
set xact_abort on; begin tran; begin try drop table #none end try begin catch ;throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
set xact_abort on; begin tran; drop table #none; select @@trancount t, xact_state() x; rollback
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch ;throw 50001, 'mine', 1; end catch
go
select @@trancount t
go
-- reconnect
raiserror('x', 16, 1); begin try select @@error e end try begin catch end catch
go
-- reconnect
raiserror('x', 16, 1); begin select @@error e end
go
-- reconnect
begin try select 1/0 end try begin catch exec ('raiserror(''dyn'', 16, 5)') end catch; select @@error e
go
-- reconnect
begin try select 1/0 end try begin catch raiserror('dyn', 16, 5) end catch; select @@error e
go
-- reconnect
begin try exec ('raiserror(''low'', 5, 1) with seterror') end try begin catch end catch; select @@error e
go
-- reconnect
begin try raiserror('low', 5, 1) with seterror end try begin catch end catch; select @@error e
go
-- reconnect
create table #u (k int)
go
insert #u values (1, 2)
insert #u values (1, 2, 3)
select nocol from #u
go
-- reconnect
create table #u (k int)
go
select nocol from #u
insert #u values (1, 2)
select nocol2 from #u
go
-- reconnect
create table #u (k int)
go
insert #u (k) values (1, 2)
insert #u (k) values (1, 2, 3)
go
-- reconnect
create table #u (k int)
go
insert #u select 1, 2
insert #u select 1, 2, 3
go
-- reconnect
create table #u (k int)
go
insert #u (k, k) values (1, 2)
insert #u (k, k) values (1, 2)
go
-- reconnect
create table #u (k int)
go
insert #u values (1, 2)
select 1 +
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
select f from #u
select g from #u
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
select 1 x
update #u set f = 1
update #u set g = 1
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
delete #u where f = 1
insert #u (g) values (1)
select 1 x
go
-- reconnect
create table zz_u (k int)
go
alter table zz_u add e int null
update zz_u set f = 1
update zz_u set g = 1
go
drop table zz_u
go
-- reconnect
create table #u (k int)
go
update #u set f = 1
update #u set g = 1
go
-- reconnect
create table #u (k int)
go
update #u set f = 1
select g from #u
insert #u values (1, 2)
select h from #u
go
-- reconnect
create table #u (k int)
go
update #u set k = f
select g from #u
go
-- reconnect
create table #u (k int)
go
update t set f = 1 from #u t
select g from #u
go
-- reconnect
create table #u (k int)
go
insert #u (f) values (1)
insert #u (g) values (1)
select g from #u
go
-- reconnect
create table #u (k int)
go
merge #u t using (select 1 a) s on t.k = s.a when matched then update set f = 1;
select g from #u
go
-- reconnect
create table #u (k int)
go
insert #u values (1, 2)
selec
go
-- reconnect
create table #u (k int)
go
if 1 = 0 insert #u values (1, 2)
select g from #u
go

-- ## errors 2
declare @p nvarchar(4000) = replicate(N'x', 4000); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 4000); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 4000); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 4000); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 8000); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 8000); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 8000); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 8000); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(max) = replicate(N'x', 4000); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(max) = replicate(N'x', 4000); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(max) = replicate(N'x', 4000); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(max) = replicate(N'x', 4000); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 500); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 500); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 500); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 500); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 256); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 256); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 256); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('x', 256); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nchar(4000) = N'0.1'; begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nchar(4000) = N'0.1'; begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nchar(4000) = N'0.1'; begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nchar(4000) = N'0.1'; begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p char(300) = '0.1'; begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p char(300) = '0.1'; begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p char(300) = '0.1'; begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p char(300) = '0.1'; begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 1000); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 1000); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 1000); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = replicate(N'x', 1000); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 1995); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 1995); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 1995); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 1995); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 2100); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 2100); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 2100); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('x', 2100); begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = N'ab' + space(3000) + N'c'; begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = N'ab' + space(3000) + N'c'; begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = N'ab' + space(3000) + N'c'; begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p nvarchar(4000) = N'ab' + space(3000) + N'c'; begin try select cast(@p as bit) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('9', 500); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(8000) = replicate('9', 8000); begin try select cast(@p as int) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('9', 500); begin try select cast(@p as smallint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go
declare @p varchar(500) = replicate('9', 500); begin try select cast(@p as tinyint) end try begin catch select error_number() n, len(replace(error_message(), ' ', '_')) l, right(replace(error_message(), ' ', '_'), 50) e, left(error_message(), 60) h end catch
go

-- ## errors 3
begin try select cast(0xffffffffffffffffffff as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0xffffffffffffffffffff as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x01 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x01 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x05 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x05 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x050200 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x050200 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x05020001 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x05020001 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000041E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000041E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000241E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000241E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502010141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502010141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0506000141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0506000141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x2702000141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x2702000141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x2602000141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x2602000141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0002000141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0002000141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000141E201 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000141E201 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000141E2010000 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000141E2010000 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000141E2010001 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000141E2010001 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000141E2010000000000 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000141E2010000000000 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0C0200010000000001000000 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0C0200010000000001000000 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0502000141E2 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0502000141E2 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x0302000141E20100 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x0302000141E20100 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x4142 as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x4142 as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(cast('abc' as varbinary(10)) as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(cast('abc' as varbinary(10)) as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try select cast(0x26000001ffffffffffffffffffffffffffffffff as decimal(9,2)) v end try begin catch select error_number(), error_state(), error_message() end catch; begin try select cast(0x26000001ffffffffffffffffffffffffffffffff as decimal(38,0)) v end try begin catch select error_number(), error_state(), error_message() end catch
go

-- ## errors 4
begin try select cast('12345678901234567890.123456' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('12345678901234567890.123456' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('12345678901234567890.123456' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('12345678901234567890.123456' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('12345678901234567890.123456' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('99999999999x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('99999999999 5' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 5' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 5' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 5' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 5' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('99999999999 ' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 ' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 ' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 ' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999 ' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('2147483648x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483648x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483648x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483648x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483648x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('2147483647x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483647x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483647x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483647x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('2147483647x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('-99999999999x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-99999999999x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-99999999999x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-99999999999x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-99999999999x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('99999999999-' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999-' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999-' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999-' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999-' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('0000000000000001x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('0000000000000001x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('0000000000000001x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('0000000000000001x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('0000000000000001x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('00000000000000000001' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('00000000000000000001' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('00000000000000000001' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('00000000000000000001' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('00000000000000000001' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('99999x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('300x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('-300x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-300x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-300x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-300x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('-300x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('300.5' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300.5' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300.5' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300.5' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('300.5' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('9999999999999999999999x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999999x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999999x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999999x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999999x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('9223372036854775808x' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9223372036854775808x' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9223372036854775808x' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9223372036854775808x' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9223372036854775808x' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('9999999999999999999.5' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999.5' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999.5' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999.5' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('9999999999999999999.5' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('+99999999999e5' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('+99999999999e5' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('+99999999999e5' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('+99999999999e5' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('+99999999999e5' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('  99999999999.' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('  99999999999.' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('  99999999999.' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('  99999999999.' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('  99999999999.' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('1e10' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('1e10' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('1e10' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('1e10' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('1e10' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go
begin try select cast('99999999999abc99999999999' as int) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999abc99999999999' as smallint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999abc99999999999' as tinyint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999abc99999999999' as bigint) v end try begin catch select error_number(), left(error_message(), 60) end catch; begin try select cast('99999999999abc99999999999' as bit) v end try begin catch select error_number(), left(error_message(), 60) end catch
go

-- ## errors 5
create table b (v varchar(5) null, n nvarchar(2) null, c char(3) null, nc nchar(2) null, b varbinary(4) null, f binary(4) null, u varchar(5) collate Latin1_General_100_CI_AS_SC_UTF8, y sysname null)
go
begin try insert b (v) values (0x414243444546) end try begin catch select error_message() end catch
go
begin try insert b (n) values (0x410042004300) end try begin catch select error_message() end catch
go
begin try insert b (n) values (0x4100420043) end try begin catch select error_message() end catch
go
begin try insert b (c) values (0x41424344) end try begin catch select error_message() end catch
go
begin try insert b (nc) values (0x410042004300) end try begin catch select error_message() end catch
go
begin try insert b (v) values (0x41424344450001) end try begin catch select error_message() end catch
go
begin try insert b (v) values (0x4142434445000000) end try begin catch select error_message() end catch
go
begin try insert b (v) values (0x4142434445202020) end try begin catch select error_message() end catch
go
begin try insert b (u) values (0xC5BCC5BCC5BC) end try begin catch select error_message() end catch
go
begin try insert b (n) values (0x4100420020002000) end try begin catch select error_message() end catch
go
select v, n, c, nc, datalength(v) dv, datalength(n) dn, u from b
go
delete b
go
set ansi_warnings off
go
insert b (v, n, c, nc) values (0x414243444546, 0x410042004300, 0x41424344, 0x410042004300)
go
select v, n, c, nc, datalength(v) dv, datalength(n) dn from b
go
set ansi_warnings on
go
create table rv (r rowversion, k int); insert rv (k) values (1)
go
begin try insert b (b) select r from rv end try begin catch select error_message() end catch
go
begin try insert b (f) select r from rv end try begin catch select error_message() end catch
go
begin try insert b (v) select r from rv end try begin catch select error_message() end catch
go
begin try insert b (n) select r from rv end try begin catch select error_message() end catch
go
select datalength(b), datalength(f), datalength(v), datalength(n) from b
go
delete b
go
insert b (b, f) values (cast('2024-05-06 07:08' as datetime), cast('2024-05-06 07:08' as datetime))
go
insert b (b, f) values (cast('2024-05-06 07:08:09.123' as datetime2), cast('2024-05-06 07:08:09.123' as datetime2))
go
insert b (b, f) values (cast('2024-05-06 07:08:09.123 +01:00' as datetimeoffset), cast('2024-05-06' as date))
go
insert b (b, f) values (cast('07:08:09.1234567' as time), cast('07:08:09.1234567' as time))
go
insert b (b, f) values (cast(1.5 as float), cast(1.5 as float))
go
insert b (b, f) values (cast(1.5 as money), cast(1.5 as money))
go
insert b (b, f) values (cast(1.5 as real), cast(5 as smallint))
go
insert b (b, f) values (cast(123456789012 as bigint), cast(123456789012 as bigint))
go
insert b (b, f) values (cast(1 as bit), cast(1 as tinyint))
go
insert b (b, f) values (cast(1.5 as decimal(28, 2)), cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier))
go
select b, f from b
go
create table d (b varbinary(4) null, x as cast(k as decimal(20,2)) persisted, k int)
go
insert d (k) values (5)
go
update d set b = x
go
select b from d
go
create view dvw as select b from d
go
insert dvw values (1.25)
go
select b from d
go
create table id2 (b varbinary(4) not null primary key)
go
insert id2 values (1.25)
go
insert id2 values (1.26)
go
select b from id2 where b = 1.25
go
create function fb (@b varbinary(4)) returns varbinary(4) as begin return @b end
go
select dbo.fb(1.25), dbo.fb(cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)), dbo.fb(123456789012)
go
create function fr (@b decimal(10,2)) returns varbinary(4) as begin return @b end
go
select dbo.fr(1.25)
go
create function ft () returns @t table (b varbinary(4)) as begin insert @t values (1.25) return end
go
select b from ft()
go
create function fv (@v varbinary(6)) returns varchar(3) as begin return @v end
go
select dbo.fv(0x4142434445)
go

-- ## errors 6
begin tran; begin try select convert(int, 'x') end try begin catch end catch; begin try select 1/0 end try begin catch ;throw end catch
go
select @@trancount t, @@error e; if @@trancount > 0 rollback
go
-- reconnect
create table zz_tg (id int)
go
create trigger zz_trg on zz_tg after insert as select 1/0
go
begin tran; begin try insert zz_tg values (1) end try begin catch ;throw end catch
go
select @@trancount t, @@error e; if @@trancount > 0 rollback
go
begin try insert zz_tg values (1) end try begin catch begin tran; throw end catch
go
select @@trancount t, @@error e; if @@trancount > 0 rollback
go
drop table zz_tg
go
-- reconnect
set xact_abort on; begin tran; begin try exec ('select (') end try begin catch ;throw end catch
go
select @@trancount t, @@error e; if @@trancount > 0 rollback
go
-- reconnect
set xact_abort on; begin tran; begin try select 1/0 end try begin catch set xact_abort off; throw end catch
go
select @@trancount t, @@error e; if @@trancount > 0 rollback
go
-- reconnect
set xact_abort on; begin tran; begin try select 1/0 end try begin catch set xact_abort off; begin try select 1/0 end try begin catch ;throw end catch end catch
go
select @@trancount t, @@error e; if @@trancount > 0 rollback
go
-- reconnect
begin try begin try select 1/0 end try begin catch ;throw end catch end try begin catch select @@error e, error_number() n end catch
go
-- reconnect
begin try begin try select 1/0 end try begin catch ;throw 50001, 'x', 1 end catch end try begin catch select @@error e, error_number() n end catch
go
-- reconnect
begin try select 1/0 end try begin catch ;throw end catch
go
select @@error e
go
-- reconnect
throw 50001, 'x', 1
go
select @@error e
go
-- reconnect
raiserror('bad %d', 16, 1, 'x'); select @@error e
go
-- reconnect
raiserror('bad %z', 16, 1); select @@error e
go
-- reconnect
begin try raiserror('bad %d', 16, 1, 'x') end try begin catch select @@error e, error_number() n end catch
go
-- reconnect
raiserror('bad %d', 5, 1, 'x'); select @@error e
go
-- reconnect
raiserror('x', 16, 1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21); select @@error e
go
-- reconnect
declare @f float = 1; raiserror('x', 16, 1, @f); select @@error e
go
-- reconnect
create proc #p as begin try select 1/0 end try begin catch ;throw end catch
go
begin try exec #p end try begin catch select @@error e, error_number() n end catch
go
exec #p; select @@error e
go
select @@error e
go
-- reconnect
create table zz_t (id int primary key, v int); create table zz_u (id int, v int); insert zz_t values (1, 1); insert zz_u values (1, 10), (2, 20)
go
create synonym zz_st for zz_t
go
merge zz_st using zz_u on zz_st.id = zz_u.id when not matched then insert values (zz_u.id, zz_u.v) when matched then update set v = zz_st.v + zz_u.v;
select * from zz_t order by id
go
merge zz_st using zz_u as zz_t on zz_st.id = zz_t.id when matched then update set v = zz_t.v;
select * from zz_t order by id
go
merge dbo.zz_st using zz_u on zz_st.id = zz_u.id when matched then delete;
select count(*) c from zz_t
go
drop synonym zz_st; drop table zz_t, zz_u
go

-- ## errors 7
begin try select 1/0 end try begin catch begin try ;throw end try begin catch print concat(@@error, ' ', error_number()) end catch end catch; select @@error e
go
-- reconnect
begin try select 1/0 end try begin catch begin try throw end try begin catch select error_number() n end catch end catch
go
-- reconnect
begin try select 1/0 end try begin catch begin try throw; end try begin catch select error_number() n end catch end catch
go
-- reconnect
begin try select 1/0 end try begin catch
begin try select 2 a; throw end try begin catch select error_number() n end catch end catch
go

-- ## errors 8
declare @z int; begin try set @z = 1/0 end try begin catch begin try ;throw end try begin catch select concat(@@error, '|', error_number()) end catch end catch
go
-- reconnect
declare @z int; begin try set @z = 1/0 end try begin catch begin try declare @x int; throw end try begin catch begin try ;throw end try begin catch select concat(@@error, '|', error_number()) end catch end catch end catch
go
-- reconnect
declare @z int; begin try set @z = 1/0 end try begin catch begin try set @z = 1/0 end try begin catch declare @y int end catch; begin try ;throw end try begin catch select concat(@@error, '|', error_number(), '|', error_line()) end catch end catch
go
-- reconnect
declare @z int; begin try begin try set @z = 1/0 end try begin catch ;throw end catch end try begin catch select concat(@@error, '|', error_number()) end catch
go
-- reconnect
declare @z int; begin try begin try set @z = 1/0 end try begin catch ;throw 50001, 'x', 1 end catch end try begin catch select concat(@@error, '|', error_number()) end catch
go
-- reconnect
declare @z int; begin try raiserror('bad %d', 16, 1, 'x') end try begin catch select concat(@@error, '|', error_number()) end catch
go
-- reconnect
declare @z int; begin try raiserror('bad %z', 16, 1) end try begin catch select concat(@@error, '|', error_number()) end catch
go
-- reconnect
declare @z int; begin try raiserror('bad %d', 5, 1, 'x') end try begin catch select concat(@@error, '|', error_number()) end catch
go
-- reconnect
declare @z int; begin try raiserror('bad %d', 5, 1, 'x') with seterror end try begin catch select concat(@@error, '|', error_number()) end catch
go

-- ## errors 9
begin try raiserror('bad %d', 5, 1, 'x'); select 'on' a, @@error e end try begin catch select 'c' b end catch; select 'after' a, @@error e
go
-- reconnect
begin try raiserror('bad %d', 5, 1, 'x') with seterror; select 'on' a, @@error e end try begin catch select 'c' b end catch; select 'after' a, @@error e
go
-- reconnect
begin try raiserror('bad %z', 0, 1); select 'on' a, @@error e end try begin catch select 'c' b end catch
go
-- reconnect
begin try raiserror('bad %d', 10, 1, 'x'); select 'on' a, @@error e end try begin catch select 'c' b end catch
go
-- reconnect
begin try raiserror('bad %d', 11, 1, 'x'); select 'on' a, @@error e end try begin catch select 'c' b end catch
go
-- reconnect
create proc #p as raiserror('bad %d', 5, 1, 'x'); select 'on' a, @@error e
go
begin try exec #p end try begin catch select 'c' b end catch
go
-- reconnect
begin tran; set xact_abort on; begin try raiserror('bad %d', 5, 1, 'x'); select 'on' a, @@error e, xact_state() x end try begin catch select 'c' b, xact_state() x end catch; rollback
go
-- reconnect
begin tran; set xact_abort on; raiserror('bad %d', 5, 1, 'x'); select 'on' a, @@error e, xact_state() x; rollback
go
-- reconnect
begin try raiserror(60001, 5, 1); select 'on' a, @@error e end try begin catch select 'c' b, @@error e, error_number() n end catch
go
-- reconnect
raiserror(60001, 5, 1); select 'on' a, @@error e
go
-- reconnect
declare @f float = 1; begin try raiserror('bad %d', 5, 1, @f); select 'on' a, @@error e end try begin catch select 'c' b, @@error e, error_number() n end catch
go
-- reconnect
begin try raiserror('bad %d', 5, 1); select 'on' a, @@error e end try begin catch select 'c' b, @@error e, error_number() n end catch
go
-- reconnect
begin try raiserror('bad %d', 5, 1, 'x') with nowait; select 'on' a, @@error e end try begin catch select 'c' b end catch
go
-- reconnect
begin try exec sp_executesql N'raiserror(''bad %d'', 5, 1, ''x''); select concat(@@error, ''|on'') r' end try begin catch select 'caught' end catch
go
-- reconnect
begin try raiserror(60001, 10, 1); select concat(@@error, '|on') r end try begin catch select 'caught' end catch
go
-- reconnect
create proc #p as raiserror(60001, 5, 1) with seterror; select 'on' a, @@error e
go
begin try exec #p end try begin catch select 'c' b end catch
go
-- reconnect
create proc #p as raiserror('bad %d', 5, 1, 'x') with seterror; select 'on' a, @@error e
go
begin try exec #p end try begin catch select 'c' b end catch
go
-- reconnect
begin try select 1/0 end try begin catch raiserror('bad %d', 5, 1, 'x'); select 'on' a, @@error e end catch
go
-- reconnect
create table #t (i int); begin try declare @x int = (select max(i) from #t); raiserror('bad %d', 5, 1, 'x'); select @@rowcount r end try begin catch select 'c' b end catch
go

-- ## errors 10
create proc #q @a int as begin try if @a = 5 select * from #nosuch end try begin catch print 'caught' end catch; print 'on'
go
exec #q 5
print 'after'
go
begin try exec #q 5 end try begin catch print concat('outer ', error_number()) end catch
go
-- reconnect
create proc #q @a int as begin try while @a = 5 begin select * from #nosuch end end try begin catch print 'caught' end catch
go
exec #q 5
go
-- reconnect
create proc #q @a int as begin try begin select * from #nosuch end end try begin catch print 'caught' end catch
go
exec #q 5
go
-- reconnect
create proc #q @a int as begin try if @a = 5 begin select * from #nosuch end else print 'x' end try begin catch print 'caught' end catch
go
exec #q 5
go
-- reconnect
declare @a int = 5; begin try if @a = 5 select * from #nosuch end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
declare @a int = 5; begin try if @a = 5 insert #nosuch values (1) end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
declare @a int = 5; begin try if exists (select 1 from #nosuch) print 'x' end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
declare @a int = 5; begin try if @a = 5 if exists (select 1 from #nosuch) print 'x' end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
create proc #q @a int as begin try if @a = 5 exec #nosuch end try begin catch print 'caught' end catch; print 'on'
go
exec #q 5
go
-- reconnect
create proc #q @a int as begin try if @a = 5 begin try select * from #nosuch end try begin catch print 'inner' end catch end try begin catch print 'caught' end catch; print 'on'
go
exec #q 5
go
-- reconnect
create table #t (a int)
go
create proc #q @a int as begin try if @a = 5 select b from #t end try begin catch print 'caught' end catch; print 'on'
go
exec #q 5
go
-- reconnect
create table #t (a int)
go
declare @a int = 5; begin try if @a = 5 select b from #t end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
create table #t (a int)
go
declare @a int = 5; alter table #t add c int; begin try if @a = 5 select b from #t end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
create table #t (a int)
go
declare @a int = 5; alter table #t add c int; begin try if @a = 5 insert #t values (1) end try begin catch print 'caught' end catch; print 'on'
go
-- reconnect
create table #t (a int)
go
declare @a int = 5; alter table #t add c int; begin try insert #t values (1) end try begin catch print 'caught' end catch; print 'on'
go

-- ## errors 11
set nocount on; create table #e (vj varchar(20), s varchar(20)); create table #t (vj varchar(20), s varchar(20)); insert #t values ('[1,2]', 'x')
go
select regexp_replace(s, '(', 'b') x from #e
go
begin try select regexp_replace(s, '(', 'b') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_replace(s, '(', 'b') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_replace(s, '(', 'b') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_replace(s, '(', 'b') x from #t; select 'fine'
go
select regexp_count(s, '(') x from #e
go
begin try select regexp_count(s, '(') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_count(s, '(') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_count(s, '(') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_count(s, '(') x from #t; select 'fine'
go
select regexp_instr(s, '(') x from #e
go
begin try select regexp_instr(s, '(') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_instr(s, '(') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_instr(s, '(') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_instr(s, '(') x from #t; select 'fine'
go
select regexp_substr(s, '(') x from #e
go
begin try select regexp_substr(s, '(') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_substr(s, '(') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_substr(s, '(') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_substr(s, '(') x from #t; select 'fine'
go
select iif(regexp_like(s, '('), 1, 2) x from #e
go
begin try select iif(regexp_like(s, '('), 1, 2) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select iif(regexp_like(s, '('), 1, 2) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(iif(regexp_like(s, '('), 1, 2) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select iif(regexp_like(s, '('), 1, 2) x from #t; select 'fine'
go
select regexp_replace(s, 'a', 'b', 1, 0, 'x') x from #e
go
begin try select regexp_replace(s, 'a', 'b', 1, 0, 'x') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_replace(s, 'a', 'b', 1, 0, 'x') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_replace(s, 'a', 'b', 1, 0, 'x') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_replace(s, 'a', 'b', 1, 0, 'x') x from #t; select 'fine'
go
select regexp_count(s, 'a', 1, 'x') x from #e
go
begin try select regexp_count(s, 'a', 1, 'x') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_count(s, 'a', 1, 'x') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_count(s, 'a', 1, 'x') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_count(s, 'a', 1, 'x') x from #t; select 'fine'
go
select iif(regexp_like(s, 'a', 'x'), 1, 2) x from #e
go
begin try select iif(regexp_like(s, 'a', 'x'), 1, 2) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select iif(regexp_like(s, 'a', 'x'), 1, 2) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(iif(regexp_like(s, 'a', 'x'), 1, 2) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select iif(regexp_like(s, 'a', 'x'), 1, 2) x from #t; select 'fine'
go
select regexp_count(s, 'a', 0) x from #e
go
begin try select regexp_count(s, 'a', 0) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_count(s, 'a', 0) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_count(s, 'a', 0) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_count(s, 'a', 0) x from #t; select 'fine'
go
select regexp_count('a', 'a', 0) x from #e
go
begin try select regexp_count('a', 'a', 0) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_count('a', 'a', 0) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_count('a', 'a', 0) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_count('a', 'a', 0) x from #t; select 'fine'
go
select regexp_replace('a', 'a', 'b', 0) x from #e
go
begin try select regexp_replace('a', 'a', 'b', 0) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_replace('a', 'a', 'b', 0) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_replace('a', 'a', 'b', 0) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_replace('a', 'a', 'b', 0) x from #t; select 'fine'
go
select regexp_replace('a', '(', 'b') x from #e
go
begin try select regexp_replace('a', '(', 'b') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_replace('a', '(', 'b') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_replace('a', '(', 'b') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_replace('a', '(', 'b') x from #t; select 'fine'
go
select regexp_count('a', '(') x from #e
go
begin try select regexp_count('a', '(') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_count('a', '(') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_count('a', '(') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_count('a', '(') x from #t; select 'fine'
go
select iif(regexp_like('a', '('), 1, 2) x from #e
go
begin try select iif(regexp_like('a', '('), 1, 2) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select iif(regexp_like('a', '('), 1, 2) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(iif(regexp_like('a', '('), 1, 2) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select iif(regexp_like('a', '('), 1, 2) x from #t; select 'fine'
go
select regexp_count('a', 'a', 1, 'x') x from #e
go
begin try select regexp_count('a', 'a', 1, 'x') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select regexp_count('a', 'a', 1, 'x') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(regexp_count('a', 'a', 1, 'x') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select regexp_count('a', 'a', 1, 'x') x from #t; select 'fine'
go
select vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) x from #e
go
begin try select vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) x from #t; select 'fine'
go
select vector_distance('cosine', cast(vj as vector(2)), cast(vj as vector(3))) x from #e
go
begin try select vector_distance('cosine', cast(vj as vector(2)), cast(vj as vector(3))) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select vector_distance('cosine', cast(vj as vector(2)), cast(vj as vector(3))) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(vector_distance('cosine', cast(vj as vector(2)), cast(vj as vector(3))) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select vector_distance('cosine', cast(vj as vector(2)), cast(vj as vector(3))) x from #t; select 'fine'
go
select vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3))) x from #e
go
begin try select vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3))) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3))) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3))) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3))) x from #t; select 'fine'
go
select vector_norm(cast(vj as vector(2)), 'nope') x from #e
go
begin try select vector_norm(cast(vj as vector(2)), 'nope') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select vector_norm(cast(vj as vector(2)), 'nope') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(vector_norm(cast(vj as vector(2)), 'nope') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select vector_norm(cast(vj as vector(2)), 'nope') x from #t; select 'fine'
go
select vector_normalize(cast(vj as vector(2)), 'nope') x from #e
go
begin try select vector_normalize(cast(vj as vector(2)), 'nope') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select vector_normalize(cast(vj as vector(2)), 'nope') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(vector_normalize(cast(vj as vector(2)), 'nope') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select vector_normalize(cast(vj as vector(2)), 'nope') x from #t; select 'fine'
go
select string_escape(s, 'xml') x from #e
go
begin try select string_escape(s, 'xml') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select string_escape(s, 'xml') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(string_escape(s, 'xml') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select string_escape(s, 'xml') x from #t; select 'fine'
go
select string_escape('a', 'xml') x from #e
go
begin try select string_escape('a', 'xml') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select string_escape('a', 'xml') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(string_escape('a', 'xml') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select string_escape('a', 'xml') x from #t; select 'fine'
go
select cast('[1,2]' as vector(3)) x from #e
go
begin try select cast('[1,2]' as vector(3)) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select cast('[1,2]' as vector(3)) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(cast('[1,2]' as vector(3)) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select cast('[1,2]' as vector(3)) x from #t; select 'fine'
go
select json_value('{', '$.a') x from #e
go
begin try select json_value('{', '$.a') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_value('{', '$.a') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_value('{', '$.a') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_value('{', '$.a') x from #t; select 'fine'
go
select json_value(s, 'a') x from #e
go
begin try select json_value(s, 'a') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_value(s, 'a') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_value(s, 'a') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_value(s, 'a') x from #t; select 'fine'
go
select json_value('{}', 'strict $.a') x from #e
go
begin try select json_value('{}', 'strict $.a') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_value('{}', 'strict $.a') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_value('{}', 'strict $.a') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_value('{}', 'strict $.a') x from #t; select 'fine'
go
select json_query('{', '$.a') x from #e
go
begin try select json_query('{', '$.a') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_query('{', '$.a') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_query('{', '$.a') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_query('{', '$.a') x from #t; select 'fine'
go
select json_modify('{', '$.a', 1) x from #e
go
begin try select json_modify('{', '$.a', 1) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_modify('{', '$.a', 1) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_modify('{', '$.a', 1) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_modify('{', '$.a', 1) x from #t; select 'fine'
go
select json_path_exists('{', '$.a') x from #e
go
begin try select json_path_exists('{', '$.a') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_path_exists('{', '$.a') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_path_exists('{', '$.a') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_path_exists('{', '$.a') x from #t; select 'fine'
go
select json_path_exists(s, 'a') x from #e
go
begin try select json_path_exists(s, 'a') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select json_path_exists(s, 'a') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(json_path_exists(s, 'a') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select json_path_exists(s, 'a') x from #t; select 'fine'
go
select unistr('\zzzz') x from #e
go
begin try select unistr('\zzzz') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select unistr('\zzzz') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(unistr('\zzzz') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select unistr('\zzzz') x from #t; select 'fine'
go
select base64_decode('!!') x from #e
go
begin try select base64_decode('!!') x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select base64_decode('!!') x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(base64_decode('!!') as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select base64_decode('!!') x from #t; select 'fine'
go
select cast('x' as int) x from #e
go
begin try select cast('x' as int) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select cast('x' as int) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(cast('x' as int) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select cast('x' as int) x from #t; select 'fine'
go
select 1 / 0 x from #e
go
begin try select 1 / 0 x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select 1 / 0 x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(1 / 0 as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select 1 / 0 x from #t; select 'fine'
go
select cast($1234.5 as varchar(2)) x from #e
go
begin try select cast($1234.5 as varchar(2)) x from #e; select 'fine' end try begin catch select error_number() end catch
go
begin try select cast($1234.5 as varchar(2)) x from #t; select 'fine' end try begin catch select error_number() end catch
go
begin try declare @v sql_variant; select @v = cast(cast($1234.5 as varchar(2)) as varchar(9)) from #t; select 'fine' end try begin catch select error_number() end catch
go
if 1 = 0 select cast($1234.5 as varchar(2)) x from #t; select 'fine'
go

-- ## errors 12
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as if exists (select 1 from inserted) raiserror('z', 16, 1)
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as if exists (select 1 from inserted) begin raiserror('z', 16, 1) end
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as if exists (select 1 from inserted) begin raiserror('z', 16, 1); return end
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as begin raiserror('z', 16, 1); return; end
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as raiserror('z', 16, 1); if 1 = 0 print 'x'
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as raiserror('z', 16, 1); declare @x int
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as raiserror('z', 16, 1); declare @x int = 1
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as raiserror('z', 5, 1) with seterror
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as set xact_abort off; insert zz_ft values (1, 2)
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as set xact_abort off; select 1/0
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as set nocount on; raiserror('z', 16, 1)
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as raiserror('z', 16, 1); set nocount off
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as exec ('raiserror(''z'', 16, 1)')
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as exec ('raiserror(''z'', 16, 1); select 1 a')
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as declare @i int = 0; while @i < 1 begin set @i += 1; raiserror('z', 16, 1) end
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as begin try raiserror('z', 5, 1) end try begin catch print 'c' end catch
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as goto done; done: raiserror('z', 16, 1)
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as raiserror('z', 16, 1); lbl:
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
insert zz_ft values (3, 1)
go
select @@error e
go
begin try insert zz_ft values (2, 1); select @@error e, @@rowcount r end try begin catch print concat('c ', error_number(), ' ', @@error) end catch
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_t1 on zz_ft after insert as raiserror('one', 16, 1)
go
create trigger zz_t2 on zz_ft after insert as print 'two'
go
insert zz_ft values (1, 1); select @@error e
go
exec sp_settriggerorder 'zz_t1', 'last', 'insert'
go
insert zz_ft values (2, 1); select @@error e
go
drop trigger zz_t2
go
create proc #p as insert zz_ft values (3, 1)
go
exec #p; select @@error e
go
declare @r int; exec @r = #p; select @@error e, @r r
go
create proc #q as insert zz_ft values (4, 1); return @@error
go
declare @r int; exec @r = #q; select @@error e, @r r
go
insert zz_ft output inserted.id into zz_ft2 values (5, 1)
go
drop table zz_ft
go

-- ## errors 13
raiserror('x', 16, 1); lbl: select @@error e
go
-- reconnect
raiserror('x', 16, 1)
lbl:
select @@error e
go
-- reconnect
select 1 a union all select 2; lbl: select @@rowcount r
go
-- reconnect
raiserror('x', 16, 1); goto lbl; lbl: select @@error e
go
-- reconnect
select 1 a union all select 2; goto lbl; lbl: select @@rowcount r
go
-- reconnect
raiserror('x', 16, 1); if 1 = 0 goto lbl; lbl: select @@error e
go

-- ## errors 14
create table #t (id int not null primary key, n int null check (n < 100), s varchar(5) null, m tinyint not null default 1)
go
insert #t (id, n) values (4, 1), (7, 103)
insert #t (id, n) values (7, 103)
go
begin try insert #t (id, n) values (4, 1), (7, 103) end try begin catch select error_message() m end catch
go
begin try insert #t (id, n) values (7, 103) end try begin catch select error_message() m end catch
go
begin try insert #t (id, n) select 7, 103 union all select 8, 9 end try begin catch select error_message() m end catch
go
insert #t (id, n) values (7, 3)
begin try update #t set n = 103 end try begin catch select error_message() m end catch
begin try update #t set n = 103 where id = 7 end try begin catch select error_message() m end catch
begin try merge #t t using (select 9 k) s on t.id = s.k when not matched then insert (id, n) values (s.k, 107); end try begin catch select error_message() m end catch
go
create table zz_c1 (id int not null primary key, n int null check (n < 100), s varchar(5) null, m tinyint not null default 1)
go
begin try insert zz_c1 (id, n) values (4, 1), (7, 103) end try begin catch select error_message() m end catch
begin try insert zz_c1 (id, n) values (7, 103) end try begin catch select error_message() m end catch
begin try insert dbo.zz_c1 (id, n) values (7, 103) end try begin catch select error_message() m end catch
go
drop table zz_c1
go

