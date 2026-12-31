-- ## control-flow 1 nested_try
create table t (id int primary key, v int check (v >= 0))
go
begin try begin try select 1/0; end try begin catch select 'inner', error_number(); select 1/0; end catch end try begin catch select 'outer', error_number(), error_line(); end catch
go

-- ## control-flow 2 throw_rethrow
create table t (id int primary key, v int check (v >= 0))
go
begin try begin try throw 50001, 'x', 1; end try begin catch throw; end catch end try begin catch select error_number(), error_message(), error_state(); end catch
go

-- ## control-flow 3 raiserror_levels
create table t (id int primary key, v int check (v >= 0))
go
raiserror('ten', 10, 1); raiserror('eleven', 11, 1); select @@error e; raiserror('sixteen', 16, 2) with nowait; select @@error e
go

-- ## control-flow 4 raiserror_fmt
create table t (id int primary key, v int check (v >= 0))
go
raiserror('%s has %d items and %5.2f', 16, 1, 'box', 3, 1.5)
go

-- ## control-flow 5 raiserror_msgid
create table t (id int primary key, v int check (v >= 0))
go
raiserror(50000, 16, 1)
go

-- ## control-flow 6 error_after
create table t (id int primary key, v int check (v >= 0))
go
select 1/0; select @@error e, @@rowcount r
go

-- ## control-flow 7 error_rowcount
create table t (id int primary key, v int check (v >= 0))
go
insert t values (1, 1); insert t values (1, 2); select @@error e, @@rowcount r; select count(*) from t
go

-- ## control-flow 8 xact_abort
create table t (id int primary key, v int check (v >= 0))
go
set xact_abort on; begin tran; insert t values (1, 1); insert t values (2, -1); select 'not reached'
go

-- ## control-flow 9 xact_abort_try
create table t (id int primary key, v int check (v >= 0))
go
set xact_abort on; begin try begin tran; insert t values (1, 1); insert t values (2, -1); end try begin catch select xact_state() xs, @@trancount tc; rollback; end catch; select count(*) from t
go

-- ## control-flow 10 tran_in_catch
create table t (id int primary key, v int check (v >= 0))
go
begin try begin tran; insert t values (1, -1); end try begin catch select xact_state() xs, @@trancount tc; if @@trancount > 0 rollback; end catch
go

-- ## control-flow 11 while_break
create table t (id int primary key, v int check (v >= 0))
go
declare @i int = 0; while @i < 10 begin set @i += 1; if @i = 3 continue; if @i = 6 break; select @i i; end
go

-- ## control-flow 12 while_error
create table t (id int primary key, v int check (v >= 0))
go
declare @i int = 0; while @i < 3 begin set @i += 1; begin try select 1/(@i - 2); end try begin catch select 'caught', @i; end catch end
go

-- ## control-flow 13 goto
create table t (id int primary key, v int check (v >= 0))
go
declare @i int = 0; top: set @i += 1; if @i < 3 goto top; select @i i
go

-- ## control-flow 14 goto_missing
create table t (id int primary key, v int check (v >= 0))
go
goto nowhere
go

-- ## control-flow 15 return_batch
create table t (id int primary key, v int check (v >= 0))
go
select 1; return; select 2
go

-- ## control-flow 16 return_value_batch
create table t (id int primary key, v int check (v >= 0))
go
return 5
go

-- ## control-flow 17 waitfor
create table t (id int primary key, v int check (v >= 0))
go
waitfor delay '00:00:00.01'; select 'ok'
go

-- ## control-flow 18 if_else_nested
create table t (id int primary key, v int check (v >= 0))
go
declare @x int = 5; if @x > 3 if @x > 10 select 'big' else select 'mid' else select 'small'
go

-- ## control-flow 19 case_error_lazy
create table t (id int primary key, v int check (v >= 0))
go
select case when 1 = 1 then 1 else 1/0 end
go

-- ## control-flow 20 error_proc_line
create table t (id int primary key, v int check (v >= 0))
go
begin try exec('select 1;
select 2;
select 1/0;'); end try begin catch select error_line(), error_procedure() end catch
go

-- ## control-flow 21 formatmessage
create table t (id int primary key, v int check (v >= 0))
go
select formatmessage('a %s b %d', 'x', 5)
go

-- ## control-flow 22 throw_no_semicolon
create table t (id int primary key, v int check (v >= 0))
go
begin try select 1 throw 50001, 'x', 1 end try begin catch select error_number() end catch
go

-- ## control-flow 23 throw_state_range
create table t (id int primary key, v int check (v >= 0))
go
throw 50001, 'x', 256
go

-- ## control-flow 24 throw_number_low
create table t (id int primary key, v int check (v >= 0))
go
throw 49999, 'x', 1
go

-- ## control-flow 25 print_types
create table t (id int primary key, v int check (v >= 0))
go
print 1; print 1.5; print null; print cast('abc' as varbinary(3)); print N'ü'
go

-- ## control-flow 26 set_error_in_catch
create table t (id int primary key, v int check (v >= 0))
go
begin try select 1/0; end try begin catch select @@error e1; select @@error e2; end catch
go

-- ## control-flow 27 error_message_null
create table t (id int primary key, v int check (v >= 0))
go
select error_number(), error_message()
go
