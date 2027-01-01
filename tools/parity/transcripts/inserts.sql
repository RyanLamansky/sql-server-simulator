-- ## inserts 1 identity_insert
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
set identity_insert t on; begin try insert t (id, v) values (3, 3); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id; set identity_insert t off; insert t (v) values (4); select id, v, s, d, c from t order by id;
go

-- ## inserts 2 identity_insert_nolist
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
set identity_insert t on; begin try insert t values (3, 3, 'a', 1); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id; set identity_insert t off;
go

-- ## inserts 3 identity_gap_failed
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) values (null); end try begin catch end catch; insert t (v) values (1); select id, v, s, d, c from t order by id;
go

-- ## inserts 4 ident_current
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
insert t (v) values (1), (2); select ident_current('t'), ident_seed('t'), ident_incr('t');
go

-- ## inserts 5 into_cte
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
with c as (select v, s from t) insert c values (9, 'z'); select id, v, s, d, c from t order by id;
go

-- ## inserts 6 into_view
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
exec('create view tv as select v, s from t where v > 5 with check option'); begin try insert tv values (1, 'q'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 7 into_tablevar
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
declare @x table (a int primary key, b varchar(3)); begin try insert @x values (1, 'abcd'); end try begin catch select error_number(), error_message() end catch; insert @x values (1, 'a'); begin try insert @x values (1, 'b'); end try begin catch select error_number(), error_message() end catch; select * from @x;
go

-- ## inserts 8 into_temp
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
create table #x (a int, b as a + 1); insert #x values (1); insert #x (a) select a + 1 from #x; select * from #x order by a;
go

-- ## inserts 9 select_into
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
select k, v * 2 v2, cast(s as varchar(3)) s3 into newt from src; select name, system_type_id, max_length, is_nullable from sys.columns where object_id = object_id('newt') order by column_id;
go

-- ## inserts 10 select_into_identity
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
select identity(int, 1, 1) n, k into newt2 from src; select * from newt2 order by n;
go

-- ## inserts 11 output_into
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
declare @o table (id int, c int); insert t (v) output inserted.id, inserted.c into @o values (1), (2); select * from @o order by id;
go

-- ## inserts 12 unique_dup
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
create table q (a int unique); insert q values (1); begin try insert q values (1), (2); end try begin catch select error_number(), error_message() end catch; select * from q;
go

-- ## inserts 13 ignore_dup
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
create table q2 (a int); create unique index ix on q2 (a) with (ignore_dup_key = on); insert q2 values (1), (1), (2); select @@rowcount; select * from q2 order by a;
go

-- ## inserts 14 check_fail
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
alter table t add constraint ck check (v > 0); begin try insert t (v) values (0); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 15 fk_fail
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
create table p (id int primary key); create table cc (pid int references p(id)); begin try insert cc values (1); end try begin catch select error_number(), error_message() end catch;
go

-- ## inserts 16 insert_exec_nested
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
exec('create proc pr as begin create table #z (a int); insert #z exec(''select 1''); select * from #z; end'); create table h (a int); insert h exec pr; select * from h;
go

-- ## inserts 17 top_insert
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert top (2) t (v) select v from src where v is not null; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 18 rowcount_limit
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
set rowcount 1; insert t (v) select v from src where v is not null; set rowcount 0; select id, v, s, d, c from t order by id;
go

-- ## inserts 19 plain
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) select v, s from src where v is not null; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 20 nulls
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) select v, s from src; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 21 order_top
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) select top 2 v from src order by v desc; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 22 union
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) select 1 union all select 2 union select 2; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 23 cte
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) select v from (select v from src where k > 2) x; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 24 agg
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, d) select count(*), avg(d) from src; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 25 star
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t select * from src; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 26 too_few
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) select v from src; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 27 float_dec
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, d) select 1, d from src; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 28 trunc_n
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) select 1, s from src; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 29 exec
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) exec('select v from src where v > 150'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 30 exec_proc
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) exec sp_executesql N'select 5, N''p'''; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 31 one
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'a'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 32 one_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'a'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 33 multi
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'a'), (2, 'b'), (3, 'c'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 34 multi_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'a'), (2, 'b'), (3, 'c'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 35 default_kw
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (default, 'a'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 36 default_kw_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (default, 'a'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 37 default_values
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t default values; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 38 default_values_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t default output inserted.id, inserted.v, inserted.c values; select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 39 trunc
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'abcdefg'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 40 trunc_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'abcdefg'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 41 trunc_spaces
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'ab      '); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 42 trunc_spaces_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'ab      '); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 43 null_notnull
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (null, 'a'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 44 null_notnull_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (null, 'a'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 45 dec_round
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, d) values (1, 12.345); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 46 dec_round_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, d) output inserted.id, inserted.v, inserted.c values (1, 12.345); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 47 dec_over
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, d) values (1, 12345.6); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 48 dec_over_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, d) output inserted.id, inserted.v, inserted.c values (1, 12345.6); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 49 str_to_int
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) values ('12'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 50 str_to_int_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) output inserted.id, inserted.v, inserted.c values ('12'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 51 bad_str_to_int
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) values ('x12'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 52 bad_str_to_int_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) output inserted.id, inserted.v, inserted.c values ('x12'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 53 float_to_int
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) values (2.7e0); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 54 float_to_int_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) output inserted.id, inserted.v, inserted.c values (2.7e0); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 55 ragged
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'a'), (2); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 56 ragged_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'a'), (2); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 57 fewer
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 58 fewer_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 59 more
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) values (1, 2); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 60 more_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) output inserted.id, inserted.v, inserted.c values (1, 2); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 61 implicit_list
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t values (1, 'a', 2.5); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 62 implicit_rv_default
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t values (1, 'a', 2.5, default); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 63 explicit_identity
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (id, v) values (1, 1); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 64 explicit_identity_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (id, v) output inserted.id, inserted.v, inserted.c values (1, 1); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 65 computed
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, c) values (1, 2); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 66 computed_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, c) output inserted.id, inserted.v, inserted.c values (1, 2); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 67 subquery_value
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) values ((select max(v) from src)); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 68 subquery_value_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v) output inserted.id, inserted.v, inserted.c values ((select max(v) from src)); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 69 multi_mixed_types
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'a'), (2.5, 3); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 70 multi_mixed_types_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'a'), (2.5, 3); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 71 multi_bad_second
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) values (1, 'a'), ('x', 'b'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go

-- ## inserts 72 multi_bad_second_out
create table t (id int identity(10, 5) primary key, v int not null default 7, s varchar(5) null, d decimal(4, 1) null, c as v * 2, rv rowversion);
create table src (k int, v int, s nvarchar(20), d float);
insert src values (1, 100, N'x', 1.25), (2, null, N'toolongvalue', 2.75), (3, 300, null, 1e10), (4, 400, N'ok', -3.05);
go
begin try insert t (v, s) output inserted.id, inserted.v, inserted.c values (1, 'a'), ('x', 'b'); select @@rowcount rc, scope_identity() si, @@identity ii; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d, c from t order by id;
go
-- ## inserts 73 what each row of an INSERT sees of its table's identity
create table t (id bigint not null identity(1, 1) primary key, v int)
go
set identity_insert t on; insert t (id, v) values (ident_current('t') + ident_incr('t'), 1), (ident_current('t') + ident_incr('t'), 2), (ident_current('t') + ident_incr('t'), 3); set identity_insert t off; select * from t; select ident_current('t')
go
set identity_insert t on; insert t (id, v) select ident_current('t') + ident_incr('t'), n from (values (4), (5), (6)) x(n); set identity_insert t off; select * from t
go
insert t (v) values (ident_current('t')), (ident_current('t')), (ident_current('t')); select * from t
go
insert t (v) values (scope_identity()), (scope_identity()), (@@identity); select * from t
go
insert t (v) select ident_current('t') from (values (4), (5), (6)) x(n); select * from t
go
create table u (id int identity primary key, v int)
go
insert u (v) values ((select count(*) from u)), ((select count(*) from u)), ((select count(*) from u)); select * from u
go
insert u (v) values ((select max(id) from u)), ((select max(id) from u)); select * from u
go
declare @t table (id int identity, v int); insert @t (v) values (@@rowcount), (@@rowcount); select * from @t
go
create table h (id int not null identity, v int)
go
set identity_insert h on; insert h (id, v) values (ident_current('h') + 1, 1), (ident_current('h') + 1, 2), (10, ident_current('h')), (ident_current('h') + 1, 3); set identity_insert h off; select * from h
go
set identity_insert h on; insert h (id, v) output inserted.id values (ident_current('h') + 1, 1), (ident_current('h') + 1, 2); set identity_insert h off; select * from h
go
create trigger tr on h after insert as select count(*) c from inserted
go
set identity_insert h on; insert h (id, v) values (ident_current('h') + 1, 1), (ident_current('h') + 1, 2); set identity_insert h off; select * from h
go
create sequence sq start with 1
go
insert h (v) values (next value for sq), (next value for sq); select * from h
go
create table m (id int identity primary key, v int, u int unique)
go
insert m (v, u) values (ident_current('m'), 1), (ident_current('m'), 2), (ident_current('m'), 2)
go
-- ## inserts 74 what stands before an IDENT_CURRENT
create table t (id int not null identity primary key, v int, w int)
go
set identity_insert t on; insert t (v, id) values (ident_current('t'), 5), (ident_current('t'), 9), (ident_current('t'), 2); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (id, v) values (5, ident_current('t')), (9, ident_current('t')), (2, ident_current('t')); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) values (ident_current('t'), 5); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (id, v) values (5, ident_current('t')); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) values (ident_current('t'), ident_current('t') + 1), (ident_current('t'), ident_current('t') + 1); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) values (ident_current('t'), ident_current('t') + 1), (ident_current('t'), 7); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) values (ident_current('t'), 7), (ident_current('t'), ident_current('t') + 1); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id, w) values (ident_current('t'), 7, ident_current('t')), (ident_current('t'), 8, ident_current('t')); set identity_insert t off; select id, v, w from t order by id
go
truncate table t; declare @i int = 5, @j int = 9; set identity_insert t on; insert t (v, id, w) values (ident_current('t'), @i, ident_current('t')), (ident_current('t'), @j, ident_current('t')); set identity_insert t off; select id, v, w from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) select ident_current('t'), x from (values (5), (9), (2)) q(x); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) values (1, 5), (ident_current('t'), 9), (ident_current('t'), 10); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert t (v, id) values (ident_current('t') * 10, 5), (ident_current('t') * 10, 5 + 4); set identity_insert t off; select id, v from t order by id
go
truncate table t; set identity_insert t on; insert top (2) t (v, id) values (ident_current('t'), ident_current('t') + 1), (ident_current('t'), ident_current('t') + 1), (ident_current('t'), ident_current('t') + 1); set identity_insert t off; select id, v from t order by id
go
-- ## inserts 75 what qualifies a column in an INSERT's list
create table t (a int, b int, [c d] int); create table u (a int, z int)
go
create view v as select a, b from t
go
insert into dbo.t (dbo.t.a, dbo.t.b) values (1, 2)
go
insert t (t.a, b) values (3, 4)
go
insert t (x.a, b) values (5, 6)
go
insert t (x.y.a, u.b) values (7, 8)
go
insert t (x.y.z.a, b) values (9, 10)
go
insert t (x.y.z.w.a, b) values (9, 10)
go
insert t (..a, b) values (11, 12)
go
insert t (t..b) values (13)
go
insert t (t.nosuch) values (1)
go
insert t (x.nosuch) values (1)
go
insert t (t.a, a) values (1, 2)
go
insert t (t.a, u.a) values (1, 2)
go
insert t ([t].[c d]) values (1)
go
insert dbo.t (dbo.t.a) select a from u
go
insert v (v.a, dbo.v.b) values (21, 22)
go
insert t as q (q.a) values (1)
go
declare @t table (a int, b int); insert @t (t.a) values (1); insert @t (x.a, x.b) values (2, 3); select * from @t
go
declare @t table (a int); insert @t (@t.a) values (1)
go
create table #t (a int); insert #t (#t.a) values (1); select * from #t
go
merge t using (values (31, 32)) s (x, y) on 1 = 0 when not matched then insert (t.a, t.b) values (s.x, s.y);
go
merge t using (values (33, 34)) s (x, y) on 1 = 0 when not matched then insert (dbo.t.a, b) values (s.x, s.y);
go
merge t as tt using (values (35, 36)) s (x, y) on 1 = 0 when not matched then insert (tt.a, t.b) values (s.x, s.y);
go
insert t (t.a) output inserted.a into u (u.a) values (41)
go
insert t (t.a) output inserted.a into u (a) values (42)
go
update t set t.a = 51 where a = 41
go
update t set dbo.t.a = 52 where a = 51
go
update t set x.a = 53 where a = 52
go
insert t (t.a) exec ('select 61')
go
insert t (t.a) default values
go
insert into t (inserted.a) values (71)
go
insert t (t.$identity) values (1)
go
create table i (id int identity, a int)
go
set identity_insert i on; insert i (i.$identity, i.a) values (5, 6); set identity_insert i off
go
insert i ($identity, a) values (7, 8)
go
insert i (i.$action) values (7)
go
select * from t order by a, b
go
select * from u
go
select * from i
go
