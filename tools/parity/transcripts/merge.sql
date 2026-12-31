-- ## merge 1
create table t (id int primary key, v varchar(20), n decimal(9, 2), x xml, d date, m varchar(max))
go
merge t using (values (1, null), (2, 'abc')) s (id, v) on t.id = s.id when not matched then insert (id, v) values (s.id, s.v); select id, v from t order by id
go
merge t using (values (1, null), (2, '<a/>')) s (id, v) on t.id = s.id when matched then update set x = s.v; select id, cast(x as varchar(9)) from t order by id
go
merge t using (values (1, 1), (2, 2.55)) s (id, v) on t.id = s.id when matched then update set n = s.v; select id, n from t order by id
go
merge t using (values (1, 'a'), (2, N'é')) s (id, v) on t.id = s.id when matched then update set v = s.v; select id, v from t order by id
go
merge t using (values (1, null), (2, '2020-01-02')) s (id, v) on t.id = s.id when matched then update set d = s.v; select id, d from t order by id
go
merge t using (values (1, null), (2, null)) s (id, v) on t.id = s.id when matched then update set d = s.v; select id, d from t order by id
go
merge t using (values (1, null), (2, null)) s (id, v) on t.id = s.id when matched then update set x = s.v; select count(*) from t where x is null
go
merge t using (values (1, 1), (2, 'abc')) s (id, v) on t.id = s.id when matched then update set v = s.v
go
insert t (id, v) values (5, null), (6, 'q')
go
insert t (id, x) values (7, null), (8, '<b/>')
go
insert t (id, d) values (9, null), (10, '2020-01-02')
go
insert t (id, x) select a, b from (values (11, null), (12, '<c/>')) q (a, b)
go
update t set x = q.b from t join (values (11, null), (12, '<c/>')) q (a, b) on q.a = t.id
go
merge t using (values (1, null), (2, null)) s (id, v) on t.id = s.id when matched then update set v = isnull(s.v, 'dflt'); select id, v from t where id < 3 order by id
go

-- ## merge 2
create table t (id int primary key, v varchar(20), n decimal(9, 2), x xml, d date, u uniqueidentifier, b varbinary(9), sv sql_variant)
go
merge t using (values (1, null, null), (2, '6F9619FF-8B86-D011-B42D-00C04FC964FF', 0x01)) s (id, u, b) on t.id = s.id when not matched then insert (id, u, b) values (s.id, s.u, s.b); select id, u, b from t order by id
go
merge t using (select 1 id, null d union all select 2, null) s on t.id = s.id when matched then update set d = s.d, u = s.d; select id, d from t order by id
go
merge t using (values (1, 'a'), (2, null, 3)) s (id, v) on t.id = s.id when matched then update set v = s.v
go
merge t using (values (1, null), (2, null)) s (id, v) on t.id = s.id and t.v = s.v when matched then delete; select @@rowcount
go
with s as (select 1 id, null v) merge t using s on t.id = s.id when matched and s.v is null then update set d = s.v, v = 'n'; select id, v from t order by id
go
merge t using (values (1, 1.5), (2, 2)) s (id, n) on t.id = s.id when matched then update set v = s.n; select id, v from t order by id
go
merge t using (values (1, 1), (2, 2.25)) s (id, n) on t.id = s.id when matched then update set sv = s.n; select id, sv, sql_variant_property(sv, 'BaseType'), sql_variant_property(sv, 'Scale') from t order by id
go
merge t using (values (1, 'a'), (2, 'bcd')) s (id, v) on t.id = s.id when matched then update set sv = s.v; select id, sql_variant_property(sv, 'MaxLength'), sql_variant_property(sv, 'TotalBytes') from t order by id
go
merge t using (values (1, null), (2, 'abc')) s (id, v) on t.id = s.id when matched then update set v = s.v output inserted.v, s.v, $action;
go
declare @p int = null; merge t using (values (1, @p), (2, 'abc')) s (id, v) on t.id = s.id when matched then update set v = s.v
go
merge t using (values (1, null), (2, cast('2020-01-01' as datetime))) s (id, d) on t.id = s.id when matched then update set d = s.d; select id, d from t order by id
go
merge t using (values (1, null)) s (id, v) on t.id = s.id when matched then update set x = s.v, n = s.v, b = s.v, u = s.v, sv = s.v; select count(*) from t where sv is null
go

-- ## merge 3
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert as begin try select 1/0 end try begin catch print 'c' end catch
go
insert zz_ft values (1, 1)
print 'on'
go
exec ('insert zz_ft values (1, 1); print ''on''')
print 'on2'
go
create proc #p as insert zz_ft values (1, 1); print 'on'
go
exec #p
print 'on2'
go
begin try insert zz_ft values (1, 1); print 'on' end try begin catch print concat('caught ', error_number(), ' ', xact_state()) end catch
print 'on2'
go
begin tran
go
insert zz_ft values (1, 1)
print 'on'
go
print @@trancount
go
begin tran; begin try insert zz_ft values (1, 1); print 'on' end try begin catch print concat('caught ', error_number(), ' ', xact_state()) end catch
print 'on2'
go
print @@trancount
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert, update, delete as begin declare @i int = (select count(*) from inserted), @d int = (select count(*) from deleted); print concat('fired ', @i, ' ', @d, ' ', @@rowcount, case when update(n) then ' n' end, ' ', columns_updated()) end
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
go
merge zz_ft t using (select 1 k) s on t.id = s.k when not matched by source then delete when not matched then insert (id, n) values (s.k, 3) when matched then update set n = 1;
go
merge zz_ft t using (select 1 k where 1 = 0) s on t.id = s.k when matched then update set n = 1;
go
merge zz_ft t using (select 1 k where 1 = 0) s on t.id = s.k when matched and t.n = 5 then delete when matched then update set n = 1;
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched and t.n = 5 then delete when matched then update set n = 1;
print @@rowcount
go
drop trigger zz_tr
go
create trigger zz_t1 on zz_ft after update as print concat('upd ', (select count(*) from inserted))
go
create trigger zz_t2 on zz_ft after insert as print concat('ins ', (select count(*) from inserted))
go
create trigger zz_t3 on zz_ft after delete as print concat('del ', (select count(*) from deleted))
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
go
merge zz_ft t using (select 2 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create view zz_fv as select id, n from zz_ft
go
create trigger zz_tr on zz_fv instead of insert, update, delete as begin declare @i int = (select count(*) from inserted), @d int = (select count(*) from deleted); print concat('instead ', @i, ' ', @d) end
go
merge zz_fv t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
go
drop view zz_fv
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert, update as select 1/0
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3);
print 'on'
go
merge zz_ft t using (select 1 k) s on t.id = s.k when not matched then insert (id, n) values (s.k, 3);
print 'on'
go
drop table zz_ft
go

-- ## merge 4
create table zz_ft (id int primary key, n int); insert zz_ft values (1, 1), (2, 2), (3, 3)
go
create trigger zz_ti on zz_ft after insert as print concat('ins ', @@rowcount)
go
create trigger zz_tu on zz_ft after update as print concat('upd ', @@rowcount)
go
create trigger zz_td on zz_ft after delete as print concat('del ', @@rowcount)
go
merge zz_ft t using (values (1), (2), (4)) s(k) on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
print @@rowcount
go
merge zz_ft t using (values (1), (2), (4)) s(k) on t.id = s.k when matched and t.id > 90 then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
print @@rowcount
go
merge top (0) zz_ft t using (values (1), (2), (4)) s(k) on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
go
declare @o table (a varchar(10)); merge zz_ft t using (values (1)) s(k) on t.id = s.k when matched and t.id > 90 then update set n = 1 when not matched then insert (id, n) values (s.k, 3) output $action into @o; select * from @o
go
create view zz_fv as select id, n from zz_ft where id < 3
go
merge zz_fv t using (values (1)) s(k) on t.id = s.k when matched and t.id > 90 then update set n = 1 when not matched then insert (id, n) values (s.k, 3);
go
drop trigger zz_ti; drop trigger zz_tu; drop trigger zz_td; drop view zz_fv
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert, update as begin declare @i int = (select count(*) from inserted); print concat('fired ', @i, ' ', @@nestlevel, ' ', trigger_nestlevel()); if @i = 0 raiserror('z', 16, 1) end
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3);
select @@rowcount r, @@error e
select * from zz_ft
go
drop table zz_ft
go
-- reconnect
create table zz_ft (id int primary key, n int)
go
create trigger zz_t1 on zz_ft after insert, update as begin declare @i int = (select count(*) from inserted); print concat('one ', @i, case when exists (select 1 from deleted) then ' upd' end) end
go
create trigger zz_t2 on zz_ft after update, delete as begin declare @i int = (select count(*) from inserted); print concat('two ', @i) end
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3) when not matched by source then delete;
go
insert zz_ft values (5, 5)
go
merge zz_ft t using (select 1 k) s on t.id = s.k when not matched by source then delete when matched then update set n = 1 when not matched then insert (id, n) values (s.k, 3);
go
drop table zz_ft
go

-- ## merge 5
create table t (id int primary key, i int, k int); insert t values (1, 1, 0), (2, 2, 0), (3, 3, 0), (4, 7, 0), (5, 1, 0)
go
begin tran; declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched and t.i > @v then update set @v = @v + 1, k = @v; select concat((select string_agg(k, ',') within group (order by id) from t), ' | ', @n, ' ', @v); rollback
go
begin tran; declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched and t.i >= @v then update set k = @v, @v = t.i + 5; select concat((select string_agg(k, ',') within group (order by id) from t), ' | ', @n, ' ', @v); rollback
go
begin tran; declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched then update set k = (select max(@v)), @v = @v + 1; select concat((select string_agg(k, ',') within group (order by id) from t), ' | ', @n, ' ', @v); rollback
go
begin tran; declare @v int = 1, @n int = 0; merge t using (select 9 id) s on t.id = s.id when not matched then insert (id, i, k) values (s.id, @v, @v) when not matched by source then update set @v = @v + 1, k = @v; select concat((select string_agg(k, ',') within group (order by id) from t), ' | ', @n, ' ', @v); rollback
go

-- ## merge 6
create table t (a int primary key, b int, c varchar(20), d decimal(9, 2)); insert t values (1, 2, 'x', 1), (2, 1, 'y', 2)
go
create function f (@x int) returns int with inline = off as begin return 4 end
go
create view v1 as select x.a, x.b, x.c, x.d from (select a, count(*) b, min(c) c, sum(d) d from t group by a) x
go
create view v4 as select x.a, x.b, x.c, x.d from (select a, isnull(b, 0) b, replace(c, 'o', '0') c, d from v1 where (select max(s.c) from t s where s.a = s.a) like '_') x
go
select b a, avg(d) d from v4 group by b
go
select b a, count(distinct c) b, avg(d) d from v4 group by b
go
select b a, count(distinct c) b, string_agg(c, ',') within group (order by c) c, avg(d) d from v4 group by b
go
select b a, count(distinct c) b, string_agg(c, ',') within group (order by c) c, avg(d) d from v1 group by b
go
select b a, count(distinct c) b, string_agg(c, ',') within group (order by c) c, avg(d) d from t group by b
go
declare @r int = 0; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r += u.v, b = @r; select @r; select * from t
go
declare @r int = 100; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r -= u.v; select @r
go
declare @r int = 1; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r *= u.v, @r = @r + 1; select @r
go
declare @r int = 100; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r /= u.v; select @r
go
declare @r int = 7; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r %= u.v; select @r
go
declare @r int = 7; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r |= u.v; select @r
go
declare @r int = 7; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r &= u.v; select @r
go
declare @r int = 7; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r ^= u.v; select @r
go
declare @s varchar(99) = 'a'; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @s += t.c; select len(@s)
go
declare @r int = 7; merge t using (select 1 a, 5 v) u on t.a = u.a when matched then update set b += u.v; select * from t
go
declare @r int = 7; merge t using (select 1 a, 5 v) u on t.a = u.a when matched then update set @r = b += u.v; select * from t
go
declare @r int = 7; merge t using (select 1 a, 5 v) u on t.a = u.a when matched then update set @r += b = u.v; select * from t
go

-- ## merge 7
create table t (a int primary key, b int, c varchar(20), d decimal(9, 2), e as b + 1, g rowversion); insert t (a, b, c, d) values (1, 2, 'x', 1), (2, 1, 'y', 2)
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += u.v; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += 1, d -= u.v; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set t.b *= u.v; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b /= 2, d %= 2; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b |= 4; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b &= 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b ^= 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set c += '!'; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += default; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set a += 0; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += u.v, b = 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set nosuch += 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set u.b += 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += b, d += b; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set d += u.v * 1.5; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += '5'; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += 'x'; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set c += 'aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa'; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b +=; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b + = 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set e += 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set g += 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set b += null; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r = @r + b, b += @r; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r += u.v, @r2 -= u.v; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r += default; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r +=; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r += b = 5; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r = b += 5; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r = b = 5; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @r += (select max(a) from t); select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @s += t.c; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
declare @r int = 7, @r2 int = 100, @s varchar(9) = ''; merge t using (select 1 a, 5 v union all select 2, 6) u on t.a = u.a when matched then update set @nosuch += 1; select a, b, c, d from t; update t set b = 3 - a, c = case a when 1 then 'x' else 'y' end, d = a; select @r, @r2, @s
go
create view w as select a, b + 0 k, b, d from t
go
merge w using (select 1 a, 5 v) u on w.a = u.a when matched then update set b += u.v; select a, b from t
go
merge w using (select 1 a, 5 v) u on w.a = u.a when matched then update set k += u.v; select a, b from t
go
merge t as x using (select 1 a, 5 v) u on x.a = u.a when matched then update set x.b += u.v when not matched by source then update set b -= 10; select a, b from t
go
merge t as x using (select 1 a, 5 v) u on x.a = u.a when matched then update set t.b += u.v; select a, b from t
go
merge t using t s on t.a = s.a when matched then update set b += s.b output deleted.b, inserted.b, $action; select a, b from t
go

