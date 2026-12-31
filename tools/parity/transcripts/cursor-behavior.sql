-- ## cursor-behavior 1 var_basic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare @c cursor; set @c = cursor for select id from t order by id; open @c; fetch next from @c; fetch next from @c; select cursor_status('variable', '@c') cs, @@fetch_status fs; close @c; deallocate @c; select cursor_status('variable', '@c') cs2;
go

-- ## cursor-behavior 2 var_assign_named
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global for select id from t; declare @c cursor; set @c = c; open @c; fetch next from c; fetch next from @c; close c; deallocate c; select cursor_status('variable', '@c') cs;
go

-- ## cursor-behavior 3 var_unallocated
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare @c cursor; begin try fetch next from @c end try begin catch select error_number(), error_message() end catch
go

-- ## cursor-behavior 4 local_global
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor local for select id from t; declare c cursor global for select v from t; open c; fetch next from c; close c; deallocate c; open global c; fetch next from global c; close global c; deallocate global c;
go

-- ## cursor-behavior 5 redeclare
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor for select id from t; begin try declare c cursor for select v from t end try begin catch select error_number(), error_message() end catch; deallocate c;
go

-- ## cursor-behavior 6 open_twice
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor for select id from t; open c; begin try open c end try begin catch select error_number(), error_message() end catch; close c; deallocate c;
go

-- ## cursor-behavior 7 fetch_closed
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor for select id from t; begin try fetch next from c end try begin catch select error_number(), error_message() end catch; deallocate c;
go

-- ## cursor-behavior 8 close_closed
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor for select id from t; begin try close c end try begin catch select error_number(), error_message() end catch; deallocate c;
go

-- ## cursor-behavior 9 prior_forward_only
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor forward_only for select id from t; open c; begin try fetch prior from c end try begin catch select error_number(), error_message() end catch; close c; deallocate c;
go

-- ## cursor-behavior 10 absolute_ff
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor fast_forward for select id from t; open c; begin try fetch absolute 2 from c end try begin catch select error_number(), error_message() end catch; close c; deallocate c;
go

-- ## cursor-behavior 11 into_vars
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare @i int, @v int, @s varchar(10); declare c cursor for select id, v, s from t order by id; open c; fetch next from c into @i, @v, @s; while @@fetch_status = 0 begin select @i i, @v v, @s s; fetch next from c into @i, @v, @s; end; close c; deallocate c;
go

-- ## cursor-behavior 12 into_wrong_count
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare @i int; declare c cursor for select id, v from t; open c; begin try fetch next from c into @i end try begin catch select error_number(), error_message() end catch; close c; deallocate c;
go

-- ## cursor-behavior 13 into_wrong_type
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare @i int; declare c cursor for select s from t where s = 'a'; open c; begin try fetch next from c into @i end try begin catch select error_number(), error_message() end catch; select @i; close c; deallocate c;
go

-- ## cursor-behavior 14 describe
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor scroll keyset optimistic for select id, v from t; open c; declare @r cursor; exec sp_describe_cursor @cursor_return = @r output, @cursor_source = N'global', @cursor_identity = N'c'; fetch next from @r; close @r; deallocate @r; close c; deallocate c;
go

-- ## cursor-behavior 15 describe_cols
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor static for select id, v from t; open c; declare @r cursor; exec sp_describe_cursor_columns @cursor_return = @r output, @cursor_source = N'global', @cursor_identity = N'c'; fetch next from @r; fetch next from @r; close @r; deallocate @r; close c; deallocate c;
go

-- ## cursor-behavior 16 describe_tables
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor keyset for select a.id from t a join t b on b.id = a.id; open c; declare @r cursor; exec sp_describe_cursor_tables @cursor_return = @r output, @cursor_source = N'global', @cursor_identity = N'c'; fetch next from @r; close @r; deallocate @r; close c; deallocate c;
go

-- ## cursor-behavior 17 cursor_rows_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor static for select id from t; open c; select @@cursor_rows; close c; deallocate c;
go

-- ## cursor-behavior 18 cursor_rows_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor keyset for select id from t; open c; select @@cursor_rows; close c; deallocate c;
go

-- ## cursor-behavior 19 tran_commit_close
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
set cursor_close_on_commit on; declare c cursor for select id from t; open c; begin tran; fetch next from c; commit; begin try fetch next from c end try begin catch select error_number(), error_message() end catch; select cursor_status('global', 'c'); deallocate c;
go

-- ## cursor-behavior 20 type_warning
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor keyset type_warning for select v % 20 g, count(*) from t group by v % 20; open c; fetch next from c; close c; deallocate c;
go

-- ## cursor-behavior 21 iso_sql92
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c insensitive scroll cursor for select id from t order by id for read only; open c; fetch last from c; close c; deallocate c;
go

-- ## cursor-behavior 22 iso_update
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor for select id, v from t for update; open c; fetch next from c; update t set v = 0 where current of c; close c; deallocate c; select id, v from t order by id;
go

-- ## cursor-behavior 23 nested_fetch_status
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c1 cursor for select id from t order by id; declare c2 cursor for select id from t where 1 = 0; open c1; open c2; fetch next from c1; fetch next from c2; select @@fetch_status fs; fetch next from c1; select @@fetch_status fs; close c1; close c2; deallocate c1; deallocate c2;
go

-- ## cursor-behavior 24 dynamic_order_dup
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor dynamic for select v from t order by v; open c; fetch next from c; select @@fetch_status; close c; deallocate c;
go

-- ## cursor-behavior 25 proc_output
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
exec('create procedure p @c cursor varying output as set @c = cursor for select id from t order by id; open @c'); declare @c cursor; exec p @c output; fetch next from @c; fetch next from @c; close @c; deallocate @c;
go

-- ## cursor-behavior 26 pk_plain_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 27 pk_plain_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 28 pk_plain_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 29 pk_plain_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 30 pk_plain_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 31 pk_plain_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 32 pk_plain_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 33 pk_plain_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 34 pk_plain_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 35 pk_ord_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 36 pk_ord_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 37 pk_ord_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 38 pk_ord_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 39 pk_ord_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 40 pk_ord_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 41 pk_ord_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 42 pk_ord_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 43 pk_ord_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 44 pk_where_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 45 pk_where_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 46 pk_where_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 47 pk_where_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 48 pk_where_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 49 pk_where_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 50 pk_where_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 51 pk_where_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 52 pk_where_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 53 pk_grp_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 54 pk_grp_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 55 pk_grp_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 56 pk_grp_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 57 pk_grp_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 58 pk_grp_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 59 pk_grp_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 60 pk_grp_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 61 pk_grp_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 62 pk_join_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 63 pk_join_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 64 pk_join_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 65 pk_join_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 66 pk_join_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 67 pk_join_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 68 pk_join_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 69 pk_join_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 70 pk_join_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 71 pk_union_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 72 pk_union_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 73 pk_union_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 74 pk_union_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 75 pk_union_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 76 pk_union_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 77 pk_union_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 78 pk_union_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 79 pk_union_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 80 pk_top_default
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 81 pk_top_static
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 82 pk_top_keyset
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 83 pk_top_dynamic
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 84 pk_top_fast_forward
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 85 pk_top_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 86 pk_top_static_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 87 pk_top_keyset_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 88 pk_top_dynamic_scroll
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 89 heap_plain_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 90 heap_plain_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 91 heap_plain_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 92 heap_plain_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 93 heap_plain_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 94 heap_plain_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 95 heap_plain_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 96 heap_plain_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 97 heap_plain_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 98 heap_ord_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 99 heap_ord_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 100 heap_ord_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 101 heap_ord_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 102 heap_ord_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 103 heap_ord_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 104 heap_ord_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 105 heap_ord_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 106 heap_ord_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 107 heap_where_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 108 heap_where_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 109 heap_where_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 110 heap_where_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 111 heap_where_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 112 heap_where_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 113 heap_where_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 114 heap_where_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 115 heap_where_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 116 heap_grp_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 117 heap_grp_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 118 heap_grp_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 119 heap_grp_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 120 heap_grp_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 121 heap_grp_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 122 heap_grp_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 123 heap_grp_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 124 heap_grp_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 125 heap_join_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 126 heap_join_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 127 heap_join_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 128 heap_join_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 129 heap_join_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 130 heap_join_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 131 heap_join_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 132 heap_join_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 133 heap_join_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 134 heap_union_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 135 heap_union_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 136 heap_union_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 137 heap_union_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 138 heap_union_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 139 heap_union_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 140 heap_union_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 141 heap_union_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 142 heap_union_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 143 heap_top_default
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 144 heap_top_static
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 145 heap_top_keyset
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 146 heap_top_dynamic
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 147 heap_top_fast_forward
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 148 heap_top_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 149 heap_top_static_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 150 heap_top_keyset_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 151 heap_top_dynamic_scroll
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 152 uq_plain_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 153 uq_plain_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 154 uq_plain_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 155 uq_plain_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 156 uq_plain_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 157 uq_plain_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 158 uq_plain_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 159 uq_plain_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 160 uq_plain_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id, v, s from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 161 uq_ord_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 162 uq_ord_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 163 uq_ord_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 164 uq_ord_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 165 uq_ord_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 166 uq_ord_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 167 uq_ord_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 168 uq_ord_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 169 uq_ord_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id, v, s from t order by v desc;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 170 uq_where_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 171 uq_where_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 172 uq_where_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 173 uq_where_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 174 uq_where_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 175 uq_where_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 176 uq_where_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 177 uq_where_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 178 uq_where_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id, v from t where v > 15;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 179 uq_grp_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 180 uq_grp_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 181 uq_grp_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 182 uq_grp_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 183 uq_grp_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 184 uq_grp_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 185 uq_grp_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 186 uq_grp_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 187 uq_grp_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select v % 20 g, count(*) c from t group by v % 20;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 188 uq_join_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 189 uq_join_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 190 uq_join_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 191 uq_join_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 192 uq_join_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 193 uq_join_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 194 uq_join_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 195 uq_join_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 196 uq_join_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select a.id, b.v from t a join t b on b.id = a.id + 1;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 197 uq_union_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 198 uq_union_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 199 uq_union_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 200 uq_union_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 201 uq_union_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 202 uq_union_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 203 uq_union_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 204 uq_union_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 205 uq_union_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select id from t union select id + 10 from t;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 206 uq_top_default
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 207 uq_top_static
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 208 uq_top_keyset
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 209 uq_top_dynamic
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 210 uq_top_fast_forward
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 211 uq_top_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 212 uq_top_static_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 213 uq_top_keyset_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 214 uq_top_dynamic_scroll
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll for select top 3 id, v from t order by id;
open c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch first from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch last from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch prior from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative 2 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch absolute -1 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch relative -10 from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c;
deallocate c;
select cursor_status('global', 'c') after_dealloc;
go

-- ## cursor-behavior 215 pk_default_none_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global   for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 216 pk_default_none_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global   for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 217 pk_default_none_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global   for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 218 pk_default_read_only_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 219 pk_default_read_only_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 220 pk_default_read_only_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 221 pk_default_scroll_locks_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 222 pk_default_scroll_locks_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 223 pk_default_scroll_locks_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 224 pk_default_optimistic_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 225 pk_default_optimistic_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 226 pk_default_optimistic_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global  optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 227 pk_static_none_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 228 pk_static_none_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 229 pk_static_none_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 230 pk_static_read_only_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 231 pk_static_read_only_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 232 pk_static_read_only_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 233 pk_static_scroll_locks_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 234 pk_static_scroll_locks_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 235 pk_static_scroll_locks_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 236 pk_static_optimistic_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 237 pk_static_optimistic_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 238 pk_static_optimistic_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 239 pk_keyset_none_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 240 pk_keyset_none_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 241 pk_keyset_none_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 242 pk_keyset_read_only_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 243 pk_keyset_read_only_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 244 pk_keyset_read_only_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 245 pk_keyset_scroll_locks_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 246 pk_keyset_scroll_locks_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 247 pk_keyset_scroll_locks_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 248 pk_keyset_optimistic_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 249 pk_keyset_optimistic_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 250 pk_keyset_optimistic_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 251 pk_dynamic_none_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 252 pk_dynamic_none_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 253 pk_dynamic_none_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 254 pk_dynamic_read_only_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 255 pk_dynamic_read_only_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 256 pk_dynamic_read_only_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 257 pk_dynamic_scroll_locks_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 258 pk_dynamic_scroll_locks_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 259 pk_dynamic_scroll_locks_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 260 pk_dynamic_optimistic_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 261 pk_dynamic_optimistic_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 262 pk_dynamic_optimistic_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 263 pk_fast_forward_none_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 264 pk_fast_forward_none_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 265 pk_fast_forward_none_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 266 pk_fast_forward_read_only_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 267 pk_fast_forward_read_only_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 268 pk_fast_forward_read_only_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 269 pk_fast_forward_scroll_locks_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 270 pk_fast_forward_scroll_locks_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 271 pk_fast_forward_scroll_locks_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 272 pk_fast_forward_optimistic_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 273 pk_fast_forward_optimistic_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 274 pk_fast_forward_optimistic_updof
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 275 heap_default_none_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global   for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 276 heap_default_none_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global   for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 277 heap_default_none_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global   for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 278 heap_default_read_only_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 279 heap_default_read_only_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 280 heap_default_read_only_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 281 heap_default_scroll_locks_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 282 heap_default_scroll_locks_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 283 heap_default_scroll_locks_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 284 heap_default_optimistic_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 285 heap_default_optimistic_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 286 heap_default_optimistic_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 287 heap_static_none_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 288 heap_static_none_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 289 heap_static_none_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 290 heap_static_read_only_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 291 heap_static_read_only_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 292 heap_static_read_only_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 293 heap_static_scroll_locks_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 294 heap_static_scroll_locks_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 295 heap_static_scroll_locks_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 296 heap_static_optimistic_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 297 heap_static_optimistic_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 298 heap_static_optimistic_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 299 heap_keyset_none_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 300 heap_keyset_none_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 301 heap_keyset_none_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 302 heap_keyset_read_only_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 303 heap_keyset_read_only_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 304 heap_keyset_read_only_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 305 heap_keyset_scroll_locks_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 306 heap_keyset_scroll_locks_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 307 heap_keyset_scroll_locks_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 308 heap_keyset_optimistic_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 309 heap_keyset_optimistic_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 310 heap_keyset_optimistic_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 311 heap_dynamic_none_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 312 heap_dynamic_none_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 313 heap_dynamic_none_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 314 heap_dynamic_read_only_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 315 heap_dynamic_read_only_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 316 heap_dynamic_read_only_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 317 heap_dynamic_scroll_locks_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 318 heap_dynamic_scroll_locks_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 319 heap_dynamic_scroll_locks_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 320 heap_dynamic_optimistic_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 321 heap_dynamic_optimistic_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 322 heap_dynamic_optimistic_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 323 heap_fast_forward_none_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 324 heap_fast_forward_none_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 325 heap_fast_forward_none_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 326 heap_fast_forward_read_only_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 327 heap_fast_forward_read_only_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 328 heap_fast_forward_read_only_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 329 heap_fast_forward_scroll_locks_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 330 heap_fast_forward_scroll_locks_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 331 heap_fast_forward_scroll_locks_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 332 heap_fast_forward_optimistic_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 333 heap_fast_forward_optimistic_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 334 heap_fast_forward_optimistic_updof
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 335 uq_default_none_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global   for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 336 uq_default_none_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global   for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 337 uq_default_none_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global   for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 338 uq_default_read_only_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 339 uq_default_read_only_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 340 uq_default_read_only_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 341 uq_default_scroll_locks_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 342 uq_default_scroll_locks_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 343 uq_default_scroll_locks_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 344 uq_default_optimistic_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 345 uq_default_optimistic_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 346 uq_default_optimistic_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global  optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 347 uq_static_none_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 348 uq_static_none_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 349 uq_static_none_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 350 uq_static_read_only_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 351 uq_static_read_only_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 352 uq_static_read_only_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 353 uq_static_scroll_locks_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 354 uq_static_scroll_locks_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 355 uq_static_scroll_locks_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 356 uq_static_optimistic_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 357 uq_static_optimistic_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 358 uq_static_optimistic_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 359 uq_keyset_none_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 360 uq_keyset_none_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 361 uq_keyset_none_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 362 uq_keyset_read_only_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 363 uq_keyset_read_only_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 364 uq_keyset_read_only_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 365 uq_keyset_scroll_locks_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 366 uq_keyset_scroll_locks_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 367 uq_keyset_scroll_locks_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 368 uq_keyset_optimistic_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 369 uq_keyset_optimistic_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 370 uq_keyset_optimistic_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 371 uq_dynamic_none_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 372 uq_dynamic_none_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 373 uq_dynamic_none_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 374 uq_dynamic_read_only_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 375 uq_dynamic_read_only_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 376 uq_dynamic_read_only_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 377 uq_dynamic_scroll_locks_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 378 uq_dynamic_scroll_locks_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 379 uq_dynamic_scroll_locks_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 380 uq_dynamic_optimistic_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 381 uq_dynamic_optimistic_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 382 uq_dynamic_optimistic_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 383 uq_fast_forward_none_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 384 uq_fast_forward_none_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward  for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 385 uq_fast_forward_none_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward  for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 386 uq_fast_forward_read_only_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 387 uq_fast_forward_read_only_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward read_only for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 388 uq_fast_forward_read_only_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward read_only for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 389 uq_fast_forward_scroll_locks_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 390 uq_fast_forward_scroll_locks_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 391 uq_fast_forward_scroll_locks_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward scroll_locks for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 392 uq_fast_forward_optimistic_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try update t set v = -1 where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 393 uq_fast_forward_optimistic_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward optimistic for select id, v, s from t;
open c;
fetch next from c;
fetch next from c;
begin try delete t where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 394 uq_fast_forward_optimistic_updof
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward optimistic for select id, v, s from t for update of v;
open c;
fetch next from c;
fetch next from c;
begin try update t set s = 'z' where current of c; end try begin catch select error_number() en, error_severity() es, error_state() est, error_message() em; end catch;
select @@rowcount rc;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
select id, v, s from t order by id;
go

-- ## cursor-behavior 395 pk_static_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 396 pk_static_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 397 pk_static_ins
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 398 pk_static_updkey
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 399 pk_keyset_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 400 pk_keyset_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 401 pk_keyset_ins
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 402 pk_keyset_updkey
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 403 pk_dynamic_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 404 pk_dynamic_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 405 pk_dynamic_ins
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 406 pk_dynamic_updkey
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 407 pk_fast_forward_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 408 pk_fast_forward_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 409 pk_fast_forward_ins
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 410 pk_fast_forward_updkey
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 411 pk_keyset_scroll_upd
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 412 pk_keyset_scroll_del
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 413 pk_keyset_scroll_ins
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 414 pk_keyset_scroll_updkey
create table t (id int primary key, v int not null, s varchar(10) null); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null), (4, 40, 'd'), (5, 50, 'e');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 415 heap_static_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 416 heap_static_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 417 heap_static_ins
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 418 heap_static_updkey
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 419 heap_keyset_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 420 heap_keyset_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 421 heap_keyset_ins
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 422 heap_keyset_updkey
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 423 heap_dynamic_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 424 heap_dynamic_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 425 heap_dynamic_ins
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 426 heap_dynamic_updkey
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 427 heap_fast_forward_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 428 heap_fast_forward_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 429 heap_fast_forward_ins
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 430 heap_fast_forward_updkey
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 431 heap_keyset_scroll_upd
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 432 heap_keyset_scroll_del
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 433 heap_keyset_scroll_ins
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 434 heap_keyset_scroll_updkey
create table t (id int not null, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 435 uq_static_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 436 uq_static_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 437 uq_static_ins
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 438 uq_static_updkey
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global static for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 439 uq_keyset_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 440 uq_keyset_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 441 uq_keyset_ins
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 442 uq_keyset_updkey
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 443 uq_dynamic_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 444 uq_dynamic_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 445 uq_dynamic_ins
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 446 uq_dynamic_updkey
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global dynamic for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 447 uq_fast_forward_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 448 uq_fast_forward_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 449 uq_fast_forward_ins
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 450 uq_fast_forward_updkey
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global fast_forward for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 451 uq_keyset_scroll_upd
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
update t set v = v + 1000 where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 452 uq_keyset_scroll_del
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
delete t where id = 2;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 453 uq_keyset_scroll_ins
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
insert t values (6, 60, 'f');
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go

-- ## cursor-behavior 454 uq_keyset_scroll_updkey
create table t (id int not null unique, v int not null, s varchar(10) null); insert t values (3, 30, null), (1, 10, 'a'), (5, 50, 'e'), (2, 20, 'b'), (4, 40, 'd');
go
declare c cursor global keyset scroll for select id, v from t order by id;
open c;
fetch next from c;
update t set id = id + 100 where id = 3;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
fetch next from c;
select @@fetch_status fs, @@cursor_rows cr, cursor_status('global', 'c') cs;
close c; deallocate c;
go
