-- ## subqueries 1
create table g (i int, s varchar(9), d date, n int not null); insert g values (null, 'abc', null, 1); create table e (i int, s varchar(9), d date, n int not null); create table ix (i int primary key, v int, w varchar(9)); create table iy (i int primary key, v int); insert iy values (1, null), (2, 5); create table h (i int, v int); insert h values (1, 1), (2, null)
go
select 1 from g where i = s
go
select case when i = s then 1 else 0 end from g
go
select i + s from g
go
select i + 'x' from g
go
select 1 from g join h on h.v = g.s
go
select 1 from g where i in (1, s)
go
if exists (select 1 from e where i = 'x') select 1 else select 2
go
if exists (select 1 from g where i = 'x') select 1 else select 2
go
if exists (select 1 from e where i = 1 / 0) select 1 else select 2
go
if exists (select 1 from g where i = 1 / 0) select 1 else select 2
go
if not exists (select 1 from e where i = 'x') select 1
go
if (select count(*) from e where i = 'x') > 0 select 1 else select 2
go
select 1 where exists (select 1 from e where i = 'x')
go
select case when exists (select 1 from e where i = 'x') then 1 else 0 end
go
select case when exists (select 1 from e where i = 'x') then 1 else 0 end from g
go
select 1 from ix where i = 1 and v = 'x'
go
select 1 from iy where i = 1 and v = 'x'
go
select 1 from iy where i = 9 and v = 'x'
go
select 1 from iy where i = 'x'
go
select 1 from iy where i = 'x' and v = 5
go
select 1 from iy where i = 9 and i = 'x'
go
select v + 'x' from iy where i = 9
go
select v + 'x' from iy where i = 1
go
select v + 'x' from iy where i > 9
go
update iy set v = 1 where i = 'x'
go
update iy set v = v + 'x' where i = 9
go
update iy set v = v + 'x' where i > 9
go
delete iy where i = 9 and v = 'x'
go
update iy set v = 'x' where i = 9
go
update iy set v = 'x' where i > 9
go
select 1 from iy where i in ('x', 1)
go
select 1 from iy where i > 'x'
go
select top 1 1 from iy where v = 'x'
go
select 1 from iy a join iy b on a.i = b.v and a.v = 'x'
go
select 1 from h where v = 'x' and i = 3
go
select max(i) from h where v = 'x'
go
select 1 from h where v + 0 = 'x'
go
select 1 from h where v = 'x' + 'y'
go
select 1 from h where v = left('xyz', 1)
go
select 1 from h where v = upper('x')
go
declare @s varchar(9) = 'x'; select 1 from h where v = upper(@s)
go
declare @s varchar(9) = null; select 1 from h where v = @s
go
select 1 from h where v = ''
go
select 1 from h where v = null
go
select 1 from e where i = 'x' and i = 'y'
go
select 1 from e where d = 'x' and i = 'y'
go
select 1 from e where i = 'y' and d = 'x'
go
select 1 from e where n = 1 / 0 and i = 'y'
go
select 1 from e where i = 'y' and n = 1 / 0
go
select 'x' + i from e where d = 'x'
go
select 1 from e where 'x' = i
go
select 1 from e where 'x' in (i, n)
go
select 1 from e where 'x' between i and n
go
select 1 from e where n between 'x' and 'y'
go
select 1 from e where i = any (select 'x')
go
select 1 from e where i = (select 'x')
go
select 1 from g where i = (select 'x')
go
select 1 from h where i = cast('x' as varchar(5))
go
select -i from e where s = 5
go
select 1 from e where s = 5
go
select 1 from g where s = 5
go
select 1 from g where s = getdate()
go
select i | 'x' from e
go
select i % 'x' from e
go
select ~i from e where i & 'x' = 1
go
select abs('x') from e
go
select dateadd(day, 'x', d) from e
go
select dateadd(day, 1, 'x') from e
go
select datediff(day, d, 'x') from e
go
select left(s, 'x') from e
go
select substring(s, 'x', 1) from e
go
select replicate(s, 'x') from g
go
select round(n, 'x') from e
go
select power(n, 'x') from e
go
select isnull(d, 'x') from e
go
select 1 from e where d = 'x' or n = 1
go
select 1 from e where isnull(i, 'x') = 1
go
select 1 from g where isnull(n, 'x') = 1
go
select n from e union all select 'x'
go
select n from e union all select 'x' from e
go
select 1 from e order by i + 'x'
go
select 1 from e group by i + 'x'
go
select sum(i + 'x') from e
go
select row_number() over (order by i + 'x') from e
go
select 1 from e where i like 5
go
select string_agg(i + 'x', ',') from e
go
insert e (n) select 'x' from e
go
insert e (n) values ('x')
go
delete e where n = 'x'
go

-- ## subqueries 2
exec('select N''中ř'', unicode(N''中''), unicode(''中'')')
go
exec('select N''中'' ' + ', N''ř''')
go
declare @v varchar(100) = 'select N''中'', N''ř'''; exec(@v)
go
declare @v varchar(100) = ', N''ř'''; exec('select N''中''' + @v)
go
declare @v nvarchar(100) = N', N''ř'''; exec('select N''中''' + @v)
go
exec('select N''中''' + N', N''ř''')
go
exec('select ''' + 'ř' + '''')
go
exec('select unicode(N''ř'')') as user = 'dbo'
go
exec(N'select unicode(N''ř'')')
go
exec('exec(''select unicode(N''''ř'''')'')')
go
exec('select datalength(N''' + '😀' + '''), N''😀''')
go
create table #t (a nvarchar(20)); insert #t exec('select N''中'''); select unicode(a) from #t
go
drop table if exists zz_el; exec('create table zz_el ([čas] int, [中] int)'); select name, unicode(name) from sys.columns where object_id = object_id('zz_el') order by column_id; drop table zz_el
go
exec('print N''ř''; print ''ř''')
go
execute('raiserror(N''ř中'', 16, 1)')
go
declare @p varchar(20) = 'ř'; select unicode(@p), unicode('ř')
go
exec sp_executesql 'select 1'
go
drop procedure if exists zz_elp
go
create procedure zz_elp @n nvarchar(20), @v varchar(20) = 'ř' as select unicode(@n), unicode(@v)
go
exec zz_elp 'ř'
go
exec zz_elp @n = '中', @v = N'中'
go
exec zz_elp ř
go
exec zz_elp [ř中]
go
drop procedure zz_elp
go

-- ## subqueries 3
create table zz_l5 (a int) on 'ř中'
go
select 1 a into zz_l5 on 'ř中'
go
create table zz_l5 (a int)
go
drop table zz_l5
go
declare @p nvarchar(400) = cast(serverproperty('InstanceDefaultDataPath') as nvarchar(400)); exec (N'create database zz_own_l5d on (name = ''zz_ř'', filename = ''' + @p + N'zz_ř.mdf'') log on (name = ''zz_中'', filename = ''' + @p + N'zz_中.ldf'')')
go
select name, right(physical_name, 8) from sys.master_files where database_id = db_id('zz_own_l5d') order by file_id
go
declare @x xml = N'<ř a="ř"/>'; select @x.value('declare namespace n="ř"; (/ř/@a)[1]', 'nvarchar(5)')
go
select try_convert(date, '2020-01-01' , 'ř')
go
select json_value('{"ř":1}', '$.ř')
go
create table zz_l6 (a int primary key on 'PRIMARY') on 'PRIMARY'
go
create index zz_ix on zz_l6(a) on 'PRIMARY'
go
create table zz_l7 (a int, b text) on 'default' textimage_on 'default'
go
drop table if exists zz_l6, zz_l7
go

-- ## subqueries 4
create synonym s1 for t1; create synonym s2 for t2; create synonym s3 for t3
go
drop synonym s1, s2
go
drop synonym if exists s1, s3, s4
go
drop synonym s1, s2
go
select count(*) from sys.synonyms
go
create synonym s1 for t1
go
drop synonym s1, dbo.s9
go
select count(*) from sys.synonyms
go
create sequence q1; create sequence q2; create sequence q3
go
drop sequence q1, q2
go
drop sequence if exists q1, q3, q4
go
create type y1 from int; create type y2 from int
go
drop type y1, y2
go
drop type if exists y1, y2
go
create table t1 (a int); create table t2 (a int)
go
create trigger g1 on t1 after insert as return
go
create trigger g2 on t1 after insert as return
go
drop trigger g1, g2
go
create default d1 as 1
go
create default d2 as 2
go
drop default d1, d2
go
create rule r1 as @x > 1
go
create rule r2 as @x > 1
go
drop rule r1, r2
go
create schema h1
go
create schema h2
go
drop schema h1, h2
go
drop schema if exists h1, h2
go
create function f1() returns int as begin return 1 end
go
create function f2() returns int as begin return 1 end
go
drop function f1, f2
go
create statistics st1 on t1 (a); create statistics st2 on t1 (a)
go
drop statistics t1.st1, t1.st2
go
create index ix1 on t1 (a); create index ix2 on t1 (a)
go
drop index ix1 on t1, ix2 on t1
go
drop index if exists ix1 on t1, ix2 on t1
go
create xml schema collection x1 as '<a/>'
go
drop xml schema collection x1, x2
go
create partition function pf1 (int) as range for values (1); create partition function pf2 (int) as range for values (1)
go
drop partition function pf1, pf2
go
create fulltext catalog fc1
go
drop fulltext catalog fc1, fc2
go

-- ## subqueries 5
create table t (a int primary key, b int); insert t values (1, 1), (2, 5)
go
create function tf (@x int) returns table as return select @x + 1 a, @x b
go
create function tm (@x int) returns @r table (a int, b int) as begin insert @r values (@x + 1, @x) return end
go
begin tran; update t set b = 9 where 2 in (select n.a from tf(b) n); select string_agg(concat(a, ':', b), ' ') from t; rollback
go
begin tran; update t set b = 9 where 3 in (select n.a from tf((select max(s.a) from tf(b) s)) n); select string_agg(concat(a, ':', b), ' ') from t; rollback
go
begin tran; delete t where 3 in (select n.a from tf((select max(s.a) from tf(t.b) s)) n); select string_agg(concat(a, ':', b), ' ') from t; rollback
go
select a from t where 3 in (select n.a from tf((select max(s.a) from tf(b) s)) n)
go
select a from t where 3 in (select n.a from tf((select max(s.a) from tm(b) s)) n)
go
begin tran; update t set b = (select max(n.a) from tf((select b)) n); select string_agg(concat(a, ':', b), ' ') from t; rollback
go
begin tran; update t set b = (select max(n.a) from tf((select max(s.b) from t s where s.a = t.a)) n); select string_agg(concat(a, ':', b), ' ') from t; rollback
go
declare @t table (a int, b int); insert @t values (1, 1); update @t set b = 9 where 3 in (select n.a from tf((select max(s.a) from tf(b) s)) n); select * from @t
go
declare @t table (a int, b int); insert @t values (1, 1); update @t set b = 9 where 2 in (select n.a from tf(b) n); select * from @t
go
begin tran; merge t using (select 1 a) s on s.a = t.a when matched then update set b = (select max(n.a) from tf((select max(z.a) from tf(t.b) z)) n);; select string_agg(concat(a, ':', b), ' ') from t; rollback
go
select a from t cross apply (select n.a x from tf((select max(s.a) from tf(b) s)) n) y
go
select a, (select max(n.value) from generate_series(1, (select max(s.a) from tf(b) s)) n) from t
go
select a from t where exists (select 1 from string_split((select max(cast(s.a as varchar(9))) from tf(b) s), ',') n where n.value = '2')
go
begin tran; update t set b = 9 where exists (select 1 from string_split((select max(cast(s.a as varchar(9))) from tf(b) s), ',') n where n.value = '2'); select string_agg(concat(a, ':', b), ' ') from t; rollback
go
create function mm () returns @r table (a int, b int) as begin insert @r values (1, 1), (2, 5); update @r set b = 9 where 3 in (select n.a from dbo.tf((select max(s.a) from dbo.tf(b) s)) n); return end
go
select * from mm()
go

-- ## subqueries 6
create table s (a int, b int); insert s values (1, 2)
go
create table d (b int, c int); insert d values (5, 6)
go
create view vd as select b, c from d
go
select (select s.a from d s) from s
go
select (select max(s.a) from d s) from s s
go
select * from s where exists (select 1 from d s where s.a = 1)
go
select * from s where 1 in (select s.a from d s)
go
select * from s cross apply (select s.a r from d s) x
go
select * from s cross apply (select w.r from (select s.a r from d s) w) x
go
select * from s cross apply (select s.a r from (select b from d) s) x
go
select (select s.a from vd s) from s
go
select (select s.a from (values (1)) s(b)) from s
go
select * from s where exists (select 1 from d s join d t on t.b = s.a)
go
select * from s where exists (select 1 from d s group by s.a)
go
select * from s where exists (select 1 from d s order by s.a offset 0 rows)
go
select (select top 1 b from d s order by s.a) from s
go
update s set b = (select max(s.a) from d s)
go
delete s where exists (select 1 from d s where s.a = 1)
go
merge s using d on 1 = 1 when matched then update set b = (select max(s.a) from d s);
go
select * from s outer apply openjson((select max(s.a) from d s)) x
go
with s as (select a from s) select (select s.a from d s) from s
go
select (select dbo.s.a from d s) from dbo.s
go
select (select s.a from d as [S]) from s
go
select (select (select s.a from d) from d s) from s
go
select (select x.a from d s) from s x
go
select (select a from d s) from s
go
select (select s.* from d s) from s
go
select (select s.a from d s, s t) from s
go
select s.a from s where s.b = (select count(*) from string_split('a', 'b') s where s.a = 1)
go
select (select s.a from openjson('[1]') s) from s
go

-- ## subqueries 7
create table o(id int primary key, a int, b int) insert o select value, value % 50, value % 3 from generate_series(1,200)
go
create table i(id int primary key, a int, z int, s varchar(10)) insert i select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,2000)
go
create table x(id int primary key, a int, z int) create index xa on x(a) insert x select id, a, z from i
go
create table e(id int primary key, a int) insert e select value, value from generate_series(1,200)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b = 9 or exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b >= 0 or exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) or o.b >= 0
go
select count(*) from o where o.b = 0 or exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b = 9 and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.id <= 5 and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.id > 190 and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select sum(case when o.b >= 0 then 1 when exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then 2 end) from o
go
select sum(case when o.b = 9 then case when exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then 2 end else 1 end) from o
go
select sum(case when exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then 1 else 0 end) from o
go
select count(c) from (select case when exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then 1 end c from o) d
go
select top 1 id from o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) order by id
go
select top 5 id from o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) order by id
go
select top 150 id from o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) order by id
go
select top 1 case when exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then 1 end from o order by id
go
if exists (select 1 from o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)) select 1 else select 0
go
select count(*) from e o where o.a > 500 and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from e o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from e o join e f on f.id = o.id and f.a < 0 where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where a in (select i.a from i i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b >= 0 or a in (select i.a from i i where 10 / i.z > 0)
go
select count(*) from o where o.id <= 20 and a in (select i.a from i i where 10 / i.z > 0)
go
select sum(case when a in (select i.a from i i where 10 / i.z > 0) then 1 else 0 end) from o
go
select count(*) from o where a in (select i.a from i i where 10 / i.z > 0)
go
begin tran update o set b = 7 where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0); select @@rowcount; rollback
go
begin tran delete o where exists (select 1 from i i where i.a = o.a and 10 / i.z > 0); select @@rowcount; rollback
go
begin tran delete o where id <= 3 and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0); select @@rowcount; rollback
go
begin tran update o set b = case when exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then 1 else 2 end; select @@rowcount; rollback
go
begin tran merge o using e on e.id = o.id when matched and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then update set b = 1; select @@rowcount; rollback
go
begin tran merge o using e on e.id = o.id and o.id < 0 when matched and exists (select 1 from i i where i.a = o.a and 10 / i.z > 0) then update set b = 1; select @@rowcount; rollback
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and try_cast(i.s as int) > 0 and 10 / isnull(try_cast(i.s as int), 1) > 0)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and i.s like '[0-9]' and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and isnumeric(i.s) = 1 and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and i.s <> 'x' and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and case when i.s = 'x' then 0 else cast(i.s as int) end > 0)
go
select count(*) from o where exists (select 1 from i i where i.a = o.a and i.s <> 'x' and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b = 9 or exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b >= 0 or exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) or o.b >= 0
go
select count(*) from o where o.b = 0 or exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b = 9 and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.id <= 5 and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.id > 190 and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select sum(case when o.b >= 0 then 1 when exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then 2 end) from o
go
select sum(case when o.b = 9 then case when exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then 2 end else 1 end) from o
go
select sum(case when exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then 1 else 0 end) from o
go
select count(c) from (select case when exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then 1 end c from o) d
go
select top 1 id from o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) order by id
go
select top 5 id from o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) order by id
go
select top 150 id from o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) order by id
go
select top 1 case when exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then 1 end from o order by id
go
if exists (select 1 from o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)) select 1 else select 0
go
select count(*) from e o where o.a > 500 and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from e o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from e o join e f on f.id = o.id and f.a < 0 where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where a in (select i.a from x i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b >= 0 or a in (select i.a from x i where 10 / i.z > 0)
go
select count(*) from o where o.id <= 20 and a in (select i.a from x i where 10 / i.z > 0)
go
select sum(case when a in (select i.a from x i where 10 / i.z > 0) then 1 else 0 end) from o
go
select count(*) from o where a in (select i.a from x i where 10 / i.z > 0)
go
begin tran update o set b = 7 where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0); select @@rowcount; rollback
go
begin tran delete o where exists (select 1 from x i where i.a = o.a and 10 / i.z > 0); select @@rowcount; rollback
go
begin tran delete o where id <= 3 and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0); select @@rowcount; rollback
go
begin tran update o set b = case when exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then 1 else 2 end; select @@rowcount; rollback
go
begin tran merge o using e on e.id = o.id when matched and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then update set b = 1; select @@rowcount; rollback
go
begin tran merge o using e on e.id = o.id and o.id < 0 when matched and exists (select 1 from x i where i.a = o.a and 10 / i.z > 0) then update set b = 1; select @@rowcount; rollback
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and try_cast(i.s as int) > 0 and 10 / isnull(try_cast(i.s as int), 1) > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and i.s like '[0-9]' and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and isnumeric(i.s) = 1 and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and i.s <> 'x' and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and case when i.s = 'x' then 0 else cast(i.s as int) end > 0)
go
select count(*) from o where exists (select 1 from x i where i.a = o.a and i.s <> 'x' and i.z <> 0 and 10 / i.z > 0)
go

-- ## subqueries 8
create table o(id int primary key, a int, b int) insert o select value, value % 50, value % 3 from generate_series(1,200)
go
create table i(id int primary key, a int, z int) insert i select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end from generate_series(1,2000)
go
create table o130(id int primary key, a int) insert o130 select value, value % 50 from generate_series(1,130)
go
create table c(id int, a int, z int) create clustered index cc on c(a) insert c select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
select count(*) from o where o.b = 0 or exists (select 1 from i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and 10 / i.z > 0) or o.b >= 0
go
select count(c) from (select case when exists (select 1 from i where i.a = o.a and 10 / i.z > 0) then 1 end c from o) d
go
select id, case when exists (select 1 from i where i.a = o.a and 10 / i.z > 0) then 1 else 0 end from o where id > 195 order by id
go
begin tran update o set b = case when exists (select 1 from i where i.a = o.a and 10 / i.z > 0) then 1 else 2 end; select @@rowcount; rollback
go
select count(*) from o130 o where exists (select 1 from c where c.a = o.a and c.z <> 0 and 10 / c.z > 0)
go
select count(*) from o130 o where exists (select 1 from c where c.a = o.a and c.id <> 77 and 10 / c.z > 0)
go
select count(*) from o where a in (select big.a from big where 10 / big.z > 0)
go
select count(*) from o where a not in (select big.a from big where 10 / big.z > 0)
go
begin tran delete o where a in (select big.a from big where 10 / big.z > 0); select @@rowcount; rollback
go
select count(*) from o where not exists (select 1 from i where i.a = o.a and 10 / i.z > 0)
go

-- ## subqueries 9
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) alter table zz_rm add v int null
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) alter table zz_rm add v int null insert zz_rm values (1, 2) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) alter table zz_rm add v int null, w int null insert zz_rm values (1, 2, 3) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm (k) values (1) select k from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm select 1 select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) alter table zz_rm alter column k bigint select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) create index ix on zz_rm (k) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) select k from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table if exists zz_rm; create table zz_rm (k int) update zz_rm set k = 2 select k from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
if object_id('zz_rm') is not null drop table zz_rm; create table zz_rm (k int) insert zz_rm values (1) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table zz_rm; create table zz_rm (k int) insert zz_rm values (1) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
drop table zz_rm; select 1 as k into zz_rm insert zz_rm values (2) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
alter table zz_rm drop column b insert zz_rm values (1) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
alter table zz_rm add c int insert zz_rm values (1, 2, 3) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
alter table zz_rm add c int insert zz_rm values (1, 2) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
insert zz_rm values (1, 2) alter table zz_rm add c int insert zz_rm values (1, 2, 3) select * from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
insert zz_rm values (1, 2) alter table zz_rm add c int null select c from zz_rm
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
begin tran; drop table if exists zz_rm; create table zz_rm (k int) insert zz_rm values (1) select * from zz_rm; commit
go
drop table if exists zz_rm; create table zz_rm (a int, b int)
go
exec('drop table zz_rm; create table zz_rm (k int)') insert zz_rm values (1) select * from zz_rm
go
drop table if exists zz_rm
go

-- ## subqueries 10
drop table if exists zz_rm; create table zz_rm(k int, v binary(2))
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v binary(2))
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, w int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, w int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values (1); alter table zz_rm add v binary(2) null default (5) with values
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values (1); alter table zz_rm add v binary(2) null default (5) with values
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); alter table zz_rm add v binary(2) null
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); alter table zz_rm add v binary(2) null
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) select k from zz_rm alter table zz_rm add v int null
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
insert zz_rm values(1) alter table zz_rm add w int null
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) alter table zz_rm add v int null insert zz_rm values(1)
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null default (5) select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add x int null default (5) select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
insert zz_rm values(1) alter table zz_rm add v int null
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
insert zz_rm values(1) alter table zz_rm add v int null default (5)
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
select nope from zz_rm alter table zz_rm add v int null default (5)
go
drop table if exists zz_rm; create table zz_rm(k int, v int)
go
select nope from zz_rm alter table zz_rm add v int null
go
drop table if exists zz_rm
go

-- ## subqueries 11
drop table if exists zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v binary(2) null default (5) with values select v from zz_rm
go
drop table if exists zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm
go
drop table if exists zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(11); alter table zz_rm add v int null; exec('select k, v from zz_rm')
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(11); alter table zz_rm add v int null; exec('select k, v from zz_rm')
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(11); alter table zz_rm add v int null; exec('select k, v from zz_rm')
go
drop table if exists zz_rm
go
if object_id('zz_rm') is not null drop table zz_rm; create table zz_rm(k int); insert zz_rm values(12); alter table zz_rm add v int null
go
if object_id('zz_rm') is not null drop table zz_rm; create table zz_rm(k int); insert zz_rm values(12); alter table zz_rm add v int null
go
if object_id('zz_rm') is not null drop table zz_rm; create table zz_rm(k int); insert zz_rm values(12); alter table zz_rm add v int null
go
drop table if exists zz_rm
go
drop table if exists zz_rm; select 1 as k into zz_rm; insert zz_rm values(13); alter table zz_rm add v int null; select k from zz_rm
go
drop table if exists zz_rm; select 1 as k into zz_rm; insert zz_rm values(13); alter table zz_rm add v int null; select k from zz_rm
go
drop table if exists zz_rm; select 1 as k into zz_rm; insert zz_rm values(13); alter table zz_rm add v int null; select k from zz_rm
go
drop table if exists zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, w int); insert zz_rm values(1, 2); alter table zz_rm drop column w; select k from zz_rm where k = 14
go
drop table if exists zz_rm; create table zz_rm(k int, w int); insert zz_rm values(1, 2); alter table zz_rm drop column w; select k from zz_rm where k = 14
go
drop table if exists zz_rm; create table zz_rm(k int, w int); insert zz_rm values(1, 2); alter table zz_rm drop column w; select k from zz_rm where k = 14
go
drop table if exists zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int, w int); insert zz_rm values(1, 2); update zz_rm set w = 3; alter table zz_rm drop column w; select k from zz_rm where k = 1 and 15 = 15
go
drop table if exists zz_rm; create table zz_rm(k int, w int); insert zz_rm values(1, 2); update zz_rm set w = 3; alter table zz_rm drop column w; select k from zz_rm where k = 1 and 15 = 15
go
drop table if exists zz_rm; create table zz_rm(k int, w int); insert zz_rm values(1, 2); update zz_rm set w = 3; alter table zz_rm drop column w; select k from zz_rm where k = 1 and 15 = 15
go
drop table if exists zz_rm
go
create table #zz(k int); insert #zz values(1); alter table #zz add v int null; exec('select k, v from #zz'); drop table #zz
go
create table #zz(k int); insert #zz values(1); alter table #zz add v int null; exec('select k, v from #zz'); drop table #zz
go
create table #zz(k int); insert #zz values(1); alter table #zz add v int null; exec('select k, v from #zz'); drop table #zz
go
drop table if exists zz_rm
go
begin tran; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(16); alter table zz_rm add v int null; commit
go
begin tran; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(16); alter table zz_rm add v int null; commit
go
begin tran; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(16); alter table zz_rm add v int null; commit
go
drop table if exists zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(17); exec('alter table zz_rm add v int null')
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(17); exec('alter table zz_rm add v int null')
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(17); exec('alter table zz_rm add v int null')
go
drop table if exists zz_rm
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(@a); alter table zz_rm add v int null; select k from zz_rm where 18 = 18
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(@a); alter table zz_rm add v int null; select k from zz_rm where 18 = 18
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(@a); alter table zz_rm add v int null; select k from zz_rm where 18 = 18
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(19); alter table zz_rm add v int null
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(19); alter table zz_rm add v int null
go
drop table zz_rm
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(19); alter table zz_rm add v int null
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(19); alter table zz_rm add v int null
go
drop table if exists zz_rm
go

-- ## subqueries 12
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null -- 101
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null -- 101
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null select k from zz_rm -- 102
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(1) alter table zz_rm add v int null select k from zz_rm -- 102
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(103) alter table zz_rm add v int null -- 103
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(103) alter table zz_rm add v int null -- 103
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(104) alter table zz_rm add v int null select k from zz_rm -- 104
go
drop table if exists zz_rm create table zz_rm(k int) insert zz_rm values(104) alter table zz_rm add v int null select k from zz_rm -- 104
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 105
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 105
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 106
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 106
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(107); alter table zz_rm add v int null -- 107
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(107); alter table zz_rm add v int null -- 107
go
drop table if exists zz_rm; create table zz_rm (k int, v int)
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(108); alter table zz_rm add v int null; select k from zz_rm -- 108
go
drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(108); alter table zz_rm add v int null; select k from zz_rm -- 108
go
drop table if exists zz_rm
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 109
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 109
go
drop table if exists zz_rm
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 110
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 110
go
drop table if exists zz_rm
go
declare @a int; set @a = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 111
go
declare @a int; set @a = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 111
go
drop table if exists zz_rm
go
declare @a int; set @a = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 112
go
declare @a int; set @a = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 112
go
drop table if exists zz_rm
go
set nocount on; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 113
go
set nocount on; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null; select k from zz_rm -- 113
go
drop table if exists zz_rm
go
set nocount on; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 114
go
set nocount on; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(1); alter table zz_rm add v int null -- 114
go
drop table if exists zz_rm
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(@a); alter table zz_rm add v int null -- 115
go
declare @a int = 1; drop table if exists zz_rm; create table zz_rm(k int); insert zz_rm values(@a); alter table zz_rm add v int null -- 115
go
drop table if exists zz_rm
go

-- ## subqueries 13
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ') check (len(v) > 0)
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ') unique
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ') primary key
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) null default ('a  ') unique 
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) null default ('a  ') with values unique
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w int identity
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w int null
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w as (v + 'x')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w as (v + 'x') persisted
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w rowversion
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w varchar(max) not null default 'b'
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w nvarchar(max) not null default 'b' with values
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1); drop table if exists zz_r; create table zz_r (r varchar(10) primary key); insert zz_r values ('a')
go
alter table zz_g add v varchar(10) not null default ('a  ') references zz_r (r)
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default (cast(getdate() as varchar(3)) + '  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(20) not null default (left(convert(varchar(30), sysdatetime()), 0) + 'a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) sparse null default ('a  ') with values
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int primary key); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int) with (data_compression = page); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int, index cc clustered columnstore); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g select 1 from generate_series(1, 3)
go
alter table zz_g add v varchar(10) not null default ('a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(8000) not null default (replicate('a', 7000) + '  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k varchar(8000)); insert zz_g values (replicate('b', 8000))
go
alter table zz_g add v varchar(8000) not null default (replicate('a', 7000) + '  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a'+char(0)+char(0))
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ' + char(0))
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(10) not null default (0x412000)
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(10) not null default (0x4120)
go
select datalength(v) from zz_g
go
create type zz_al from varchar(10) not null
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v zz_al default ('a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v sysname default (N'a  ')
go
select datalength(v) from zz_g
go
drop table if exists zz_g; drop type zz_al
go

-- ## subqueries 14
declare @x varchar(2) = $1234.5; select 1
go
set ansi_warnings off; declare @x varchar(2) = $1234.5; select 2
go
set arithabort on; declare @x varchar(2) = $1234.5; select 3
go
set ansi_warnings on; declare @x varchar(2) = $1234.5; select 4
go
set arithabort off; declare @x varchar(2) = $1234.5; select 5
go
set ansi_warnings off; select cast($1234.5 as varchar(2)); select 6
go
declare @x varchar(2) = cast(12345 as bigint); select @x, 7
go
declare @x varchar(2) = 12345.6; select @x, 8
go
begin tran; declare @x varchar(2) = $1234.5; select 9
go
select @@trancount; if @@trancount > 0 rollback
go
begin try declare @x varchar(2) = $1234.5; select 10 end try begin catch select error_number(), xact_state() end catch
go
declare @i int = 2147483647; set @i = @i + 1; select @i, 11
go
select convert(varchar(2), $1234.5, 1); select 12
go
declare @m money = 922337203685477.5807; set @m = @m + 1; select @m, 13
go
declare @m smallmoney = $1234567; select @m, 14
go
declare @m money = cast(1e30 as float); select @m, 15
go
set ansi_warnings on; set ansi_nulls on
go
create table #t (id int, k int); insert #t values (1, 1), (2, null), (3, 3)
go
set ansi_nulls off
go
select id from #t where id not in (k, 9) order by id
go
select id from #t where id in (k, 9) order by id
go
select id from #t where k in (null, 1) order by id
go
select id from #t where k not in (null, 1) order by id
go
select id from #t where k in (1, null) or id = 9 order by id
go
select id from #t where k not in (1, 3) order by id
go
select id from #t where id not in (select k from #t) order by id
go
select id from #t where k in (select k from #t) order by id
go
select id from #t where k not in (select k from #t where k is null) order by id
go
select id from #t where k = any (select k from #t) order by id
go
select id from #t where k <> all (select k from #t where k is not null) order by id
go
select id from #t where id <> k order by id
go
select id from #t where k = null order by id
go
select id from #t where k <> null order by id
go
select id from #t where not (k = null) order by id
go
declare @n int; select id from #t where k = @n order by id
go
declare @n int; select id from #t where k in (@n, 1) order by id
go
declare @n int; select id from #t where k not in (@n, 1) order by id
go
declare @n int; select id from #t where id not in (@n, 1) order by id
go
declare @n int; select id from #t where id in (@n, 1) order by id
go
select a.id, b.id from #t a join #t b on a.k = b.k order by 1, 2
go
select id from #t where case when id in (k, 9) then 1 else 0 end = 0 order by id
go
select id from #t where case k when null then 1 else 0 end = 1 order by id
go
select id, case when id not in (k, 9) then 'n' when id in (k, 9) then 'y' else 'u' end from #t order by id
go
select id from #t where k between null and 5 order by id
go
select id from #t where id not in (k) order by id
go
select id from #t where id not in (k + 0, 9) order by id
go
select id from #t where k + 0 in (null, 9) order by id
go
select id from #t where id not in (null, 9) order by id
go

-- ## subqueries 15
set nocount on; create table #t (id int primary key, k int, s varchar(9)); insert #t values (1, 1, 'a'), (2, null, null), (3, 3, 'c'), (4, 9, 'a'); create table #u (id int primary key, v int not null, w int, s varchar(9)); insert #u values (1, 1, 1, 'a'), (2, 2, null, null), (3, 9, 9, 'q')
go
set ansi_nulls off
go
select id from #t where id in (k) order by id
go
select id from #t where id not in (k) order by id
go
select id from #t where id not in (k, 9) order by id
go
select id from #t where k in (id) order by id
go
select id from #t where k not in (id) order by id
go
select id from #t where k not in (id, 9) order by id
go
select id from #t where k in (id, null) order by id
go
select id from #t where k not in (id, null) order by id
go
select id from #t where k in (1, 3) order by id
go
select id from #t where k not in (1, 3) order by id
go
select id from #t where k not in (1) order by id
go
select id from #t where k <> 1 order by id
go
select id from #t where not (k = 1) order by id
go
select id from #t where k = id order by id
go
select id from #t where k <> id order by id
go
select id from #t where not (k = id) order by id
go
select id from #t where k = k order by id
go
select id from #t where k <> k order by id
go
select id from #t where k + 0 = k order by id
go
select id from #t where s in ('a') order by id
go
select id from #t where s not in ('a') order by id
go
select id from #t where s not in ('a', null) order by id
go
select id from #t where s not in (s) order by id
go
select id from #t where s <> 'a' order by id
go
select id from #t where k in (select v from #u) order by id
go
select id from #t where k not in (select v from #u) order by id
go
select id from #t where k in (select w from #u) order by id
go
select id from #t where k not in (select w from #u) order by id
go
select id from #t where id in (select w from #u) order by id
go
select id from #t where id not in (select w from #u) order by id
go
select id from #t where id not in (select w from #u where w is null) order by id
go
select id from #t where k in (select w from #u where w is null) order by id
go
select id from #t where k not in (select w from #u where w = 1) order by id
go
select id from #t where k in (select w from #u where #u.id = #t.id) order by id
go
select id from #t where k not in (select w from #u where #u.id = #t.id) order by id
go
select id from #t where s in (select s from #u) order by id
go
select id from #t where s not in (select s from #u) order by id
go
select id from #t where s not in (select s from #u where s is not null) order by id
go
select id from #t where k = any (select w from #u) order by id
go
select id from #t where k <> any (select w from #u) order by id
go
select id from #t where k = all (select w from #u where w is null) order by id
go
select id from #t where k <> all (select w from #u) order by id
go
select id from #t where k > any (select w from #u) order by id
go
select id from #t where k > all (select w from #u where w is not null) order by id
go
select id from #t where k <= all (select w from #u) order by id
go
select id from #t where k = (select w from #u where id = 2) order by id
go
select id from #t where k <> (select w from #u where id = 2) order by id
go
select id from #t where k = (select w from #u where id = 1) order by id
go
select id from #t where k <> (select w from #u where id = 1) order by id
go
select id from #t where id <> (select w from #u where id = 2) order by id
go
select id from #t where exists (select 1 from #u where w = k) order by id
go
select id from #t where not exists (select 1 from #u where w = k) order by id
go
select id from #t where exists (select 1 from #u where w <> k) order by id
go
select id from #t where exists (select w from #u intersect select k) order by id
go
select id from #t where nullif(k, 1) is null order by id
go
select id from #t where nullif(k, null) is null order by id
go
select id from #t where case k when null then 1 else 0 end = 1 order by id
go
select id from #t where case s when s then 1 else 0 end = 1 order by id
go
select id from #t where case when k = null then 1 else 0 end = 1 order by id
go
select id from #t where case when k in (null) then 1 else 0 end = 1 order by id
go
select id from #t where case when k not in (1) then 1 else 0 end = 1 order by id
go
select id from #t where iif(k = null, 1, 0) = 1 order by id
go
select id from #t where k between null and 9 order by id
go
select id from #t where k not between 1 and 2 order by id
go
select id from #t where s like null order by id
go
select id from #t where s not like 'a' order by id
go
select id from #t where k is distinct from 1 order by id
go
select id from #t where not k in (1, 3) order by id
go
select id from #t where not (k in (1, 3) or id = 1) order by id
go
select id from #t where k in (1, 3) and id > 0 order by id
go
select id from #t where k not in (1, 3) and id > 0 order by id
go
select id from #t where k in (cast(null as int), 1) order by id
go
select id from #t where k not in (cast(null as int), 1) order by id
go
select id from #t where k = cast(null as int) order by id
go
select id from #t where k <> cast(null as int) order by id
go
select id from #t where k = null + 1 order by id
go
select id from #t where k in (null + 1) order by id
go
select id from #t where (select k) = null order by id
go
select id from #t where (select k) in (null, 1) order by id
go
select id from #t where (select k) not in (1, 3) order by id
go
select id from #t where k + 0 = null order by id
go
select id from #t where k + 0 <> 1 order by id
go
select id from #t where k + 0 not in (1, 3) order by id
go
select id from #t where abs(k) not in (1, 3) order by id
go
select id from #t where abs(k) <> 1 order by id
go
select id from #t where abs(k) = null order by id
go
select id from #t where isnull(k, null) = null order by id
go
select id from #t where coalesce(k, k) <> 1 order by id
go
select id from #t where 1 <> k order by id
go
select id from #t where 1 not in (k) order by id
go
select id from #t where 1 in (k) order by id
go
select id from #t where null in (k, 9) order by id
go
select id from #t where null not in (k, 9) order by id
go
select id from #t where null = k order by id
go
select id from #t where null <> k order by id
go
select id from #t where null = null order by id
go
select id from #t where null <> 1 order by id
go
declare @n int, @one int = 1; select id from #t where k = @n order by id
go
declare @n int, @one int = 1; select id from #t where k <> @n order by id
go
declare @n int, @one int = 1; select id from #t where k in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where k not in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where k not in (@n, 1) order by id
go
declare @n int, @one int = 1; select id from #t where id not in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where id <> @n order by id
go
declare @n int, @one int = 1; select id from #t where @n = @n order by id
go
declare @n int, @one int = 1; select id from #t where @n <> 1 order by id
go
declare @n int, @one int = 1; select id from #t where @n in (1, 2) order by id
go
declare @n int, @one int = 1; select id from #t where @n not in (1, 2) order by id
go
declare @n int, @one int = 1; select id from #t where @n in (select w from #u) order by id
go
declare @n int, @one int = 1; select id from #t where @n not in (select v from #u) order by id
go
declare @n int, @one int = 1; select id from #t where 1 not in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where 1 <> @n order by id
go
declare @n int, @one int = 1; select id from #t where k = @n + 1 order by id
go
declare @n int, @one int = 1; select id from #t where k + @n = 1 order by id
go
declare @n int, @one int = 1; select id from #t where k = @one order by id
go
declare @n int, @one int = 1; select id from #t where k <> @one order by id
go
declare @n int, @one int = 1; select id from #t where k not in (@one) order by id
go
declare @n int, @one int = 1; select id from #t where @one not in (k) order by id
go
declare @n int, @one int = 1; select id from #t where @one <> k order by id
go
declare @n int; if @n not in (1, 2) select 'y' else select 'n'
go
declare @n int; if @n in (1, null) select 'y' else select 'n'
go
declare @n int, @m int; if @n = @m select 'y' else select 'n'
go
declare @n int, @m int = 1; if @n <> @m select 'y' else select 'n'
go
declare @n int, @m int = 1; if @m not in (@n, 2) select 'y' else select 'n'
go
declare @n int; select case @n when null then 'y' else 'n' end, case @n when 1 then 'y' else 'n' end, case when @n not in (1) then 'y' else 'n' end
go
select t.id, u.id from #t t join #u u on t.k in (u.w) order by 1, 2
go
select t.id, u.id from #t t join #u u on t.k = u.w order by 1, 2
go
select t.id, u.id from #t t join #u u on t.k not in (u.w) order by 1, 2
go
select k, count(*) from #t group by k having k in (null, 1) order by k
go
select k, count(*) from #t group by k having k not in (1) order by k
go
update #t set s = 'z' where k not in (1, 3); select id, s from #t order by id
go
delete #t where k not in (1, 3); select id from #t order by id
go
select sum(case when k not in (1) then 1 else 0 end), count(case when k in (null) then 1 end) from #t
go

-- ## subqueries 16
set nocount on; create table #t (id int primary key, k int, s varchar(9)); insert #t values (1, 1, 'a'), (2, null, null), (3, 3, 'c'), (4, 9, 'a'); create table #u (id int primary key, v int not null, w int, s varchar(9)); insert #u values (1, 1, 1, 'a'), (2, 2, null, null), (3, 9, 9, 'q')
go
set ansi_nulls off
go
select id from #t where id in (k) order by id
go
select id from #t where id not in (k) order by id
go
select id from #t where id not in (k, 9) order by id
go
select id from #t where k in (id) order by id
go
select id from #t where k not in (id) order by id
go
select id from #t where k not in (id, 9) order by id
go
select id from #t where k in (id, null) order by id
go
select id from #t where k not in (id, null) order by id
go
select id from #t where k in (1, 3) order by id
go
select id from #t where k not in (1, 3) order by id
go
select id from #t where k not in (1) order by id
go
select id from #t where k <> 1 order by id
go
select id from #t where not (k = 1) order by id
go
select id from #t where k = id order by id
go
select id from #t where k <> id order by id
go
select id from #t where not (k = id) order by id
go
select id from #t where k = k order by id
go
select id from #t where k <> k order by id
go
select id from #t where k + 0 = k order by id
go
select id from #t where s in ('a') order by id
go
select id from #t where s not in ('a') order by id
go
select id from #t where s not in ('a', null) order by id
go
select id from #t where s not in (s) order by id
go
select id from #t where s <> 'a' order by id
go
select id from #t where k in (select v from #u) order by id
go
select id from #t where k not in (select v from #u) order by id
go
select id from #t where k in (select w from #u) order by id
go
select id from #t where k not in (select w from #u) order by id
go
select id from #t where id in (select w from #u) order by id
go
select id from #t where id not in (select w from #u) order by id
go
select id from #t where id not in (select w from #u where w is null) order by id
go
select id from #t where k in (select w from #u where w is null) order by id
go
select id from #t where k not in (select w from #u where w = 1) order by id
go
select id from #t where k in (select w from #u where #u.id = #t.id) order by id
go
select id from #t where k not in (select w from #u where #u.id = #t.id) order by id
go
select id from #t where s in (select s from #u) order by id
go
select id from #t where s not in (select s from #u) order by id
go
select id from #t where s not in (select s from #u where s is not null) order by id
go
select id from #t where k = any (select w from #u) order by id
go
select id from #t where k <> any (select w from #u) order by id
go
select id from #t where k = all (select w from #u where w is null) order by id
go
select id from #t where k <> all (select w from #u) order by id
go
select id from #t where k > any (select w from #u) order by id
go
select id from #t where k > all (select w from #u where w is not null) order by id
go
select id from #t where k <= all (select w from #u) order by id
go
select id from #t where k = (select w from #u where id = 2) order by id
go
select id from #t where k <> (select w from #u where id = 2) order by id
go
select id from #t where k = (select w from #u where id = 1) order by id
go
select id from #t where k <> (select w from #u where id = 1) order by id
go
select id from #t where id <> (select w from #u where id = 2) order by id
go
select id from #t where exists (select 1 from #u where w = k) order by id
go
select id from #t where not exists (select 1 from #u where w = k) order by id
go
select id from #t where exists (select 1 from #u where w <> k) order by id
go
select id from #t where exists (select w from #u intersect select k) order by id
go
select id from #t where nullif(k, 1) is null order by id
go
select id from #t where nullif(k, null) is null order by id
go
select id from #t where case k when null then 1 else 0 end = 1 order by id
go
select id from #t where case s when s then 1 else 0 end = 1 order by id
go
select id from #t where case when k = null then 1 else 0 end = 1 order by id
go
select id from #t where case when k in (null) then 1 else 0 end = 1 order by id
go
select id from #t where case when k not in (1) then 1 else 0 end = 1 order by id
go
select id from #t where iif(k = null, 1, 0) = 1 order by id
go
select id from #t where k between null and 9 order by id
go
select id from #t where k not between 1 and 2 order by id
go
select id from #t where s like null order by id
go
select id from #t where s not like 'a' order by id
go
select id from #t where k is distinct from 1 order by id
go
select id from #t where not k in (1, 3) order by id
go
select id from #t where not (k in (1, 3) or id = 1) order by id
go
select id from #t where k in (1, 3) and id > 0 order by id
go
select id from #t where k not in (1, 3) and id > 0 order by id
go
select id from #t where k in (cast(null as int), 1) order by id
go
select id from #t where k not in (cast(null as int), 1) order by id
go
select id from #t where k = cast(null as int) order by id
go
select id from #t where k <> cast(null as int) order by id
go
select id from #t where k = null + 1 order by id
go
select id from #t where k in (null + 1) order by id
go
select id from #t where (select k) = null order by id
go
select id from #t where (select k) in (null, 1) order by id
go
select id from #t where (select k) not in (1, 3) order by id
go
select id from #t where k + 0 = null order by id
go
select id from #t where k + 0 <> 1 order by id
go
select id from #t where k + 0 not in (1, 3) order by id
go
select id from #t where abs(k) not in (1, 3) order by id
go
select id from #t where abs(k) <> 1 order by id
go
select id from #t where abs(k) = null order by id
go
select id from #t where isnull(k, null) = null order by id
go
select id from #t where coalesce(k, k) <> 1 order by id
go
select id from #t where 1 <> k order by id
go
select id from #t where 1 not in (k) order by id
go
select id from #t where 1 in (k) order by id
go
select id from #t where null in (k, 9) order by id
go
select id from #t where null not in (k, 9) order by id
go
select id from #t where null = k order by id
go
select id from #t where null <> k order by id
go
select id from #t where null = null order by id
go
select id from #t where null <> 1 order by id
go
declare @n int, @one int = 1; select id from #t where k = @n order by id
go
declare @n int, @one int = 1; select id from #t where k <> @n order by id
go
declare @n int, @one int = 1; select id from #t where k in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where k not in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where k not in (@n, 1) order by id
go
declare @n int, @one int = 1; select id from #t where id not in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where id <> @n order by id
go
declare @n int, @one int = 1; select id from #t where @n = @n order by id
go
declare @n int, @one int = 1; select id from #t where @n <> 1 order by id
go
declare @n int, @one int = 1; select id from #t where @n in (1, 2) order by id
go
declare @n int, @one int = 1; select id from #t where @n not in (1, 2) order by id
go
declare @n int, @one int = 1; select id from #t where @n in (select w from #u) order by id
go
declare @n int, @one int = 1; select id from #t where @n not in (select v from #u) order by id
go
declare @n int, @one int = 1; select id from #t where 1 not in (@n) order by id
go
declare @n int, @one int = 1; select id from #t where 1 <> @n order by id
go
declare @n int, @one int = 1; select id from #t where k = @n + 1 order by id
go
declare @n int, @one int = 1; select id from #t where k + @n = 1 order by id
go
declare @n int, @one int = 1; select id from #t where k = @one order by id
go
declare @n int, @one int = 1; select id from #t where k <> @one order by id
go
declare @n int, @one int = 1; select id from #t where k not in (@one) order by id
go
declare @n int, @one int = 1; select id from #t where @one not in (k) order by id
go
declare @n int, @one int = 1; select id from #t where @one <> k order by id
go
declare @n int; if @n not in (1, 2) select 'y' else select 'n'
go
declare @n int; if @n in (1, null) select 'y' else select 'n'
go
declare @n int, @m int; if @n = @m select 'y' else select 'n'
go
declare @n int, @m int = 1; if @n <> @m select 'y' else select 'n'
go
declare @n int, @m int = 1; if @m not in (@n, 2) select 'y' else select 'n'
go
declare @n int; select case @n when null then 'y' else 'n' end, case @n when 1 then 'y' else 'n' end, case when @n not in (1) then 'y' else 'n' end
go
select t.id, u.id from #t t join #u u on t.k in (u.w) order by 1, 2
go
select t.id, u.id from #t t join #u u on t.k = u.w order by 1, 2
go
select t.id, u.id from #t t join #u u on t.k not in (u.w) order by 1, 2
go
select k, count(*) from #t group by k having k in (null, 1) order by k
go
select k, count(*) from #t group by k having k not in (1) order by k
go
update #t set s = 'z' where k not in (1, 3); select id, s from #t order by id
go
delete #t where k not in (1, 3); select id from #t order by id
go
select sum(case when k not in (1) then 1 else 0 end), count(case when k in (null) then 1 end) from #t
go
insert #t values (2, null, null)
go
select id from #t where k in (k) order by id
go
select id from #t where k not in (k) order by id
go
select id from #t where k in (k, 9) order by id
go
select id from #t where k not in (k, 9) order by id
go
select id from #t where k + 1 in (k + 1) order by id
go
create index ix on #t (k)
go
select id from #t where k in (1, 3) order by id
go
select id from #t where k in (1, 3, null) order by id
go
select id from #t where k = 1 order by id
go
select k from #t where k in (3, 1)
go
select k from #t where not k in (3, 1) order by k
go
select id from #t where k in (select k from #t x where x.id = #t.id) order by id
go
select id from #t where k not in (select k from #t x where x.id <> #t.id) order by id
go
select id from #t where exists (select 1 from #u where #u.w in (#t.k)) order by id
go
select id from #t where not exists (select 1 from #u where #u.w in (#t.k)) order by id
go
select t.id, u.id from #t t left join #u u on u.w in (t.k) order by 1, 2
go
select t.id, u.id from #t t left join #u u on u.w in (t.k) where u.w not in (1) order by 1, 2
go
select t.id, u.id from #t t left join #u u on u.id = t.id where u.w in (1, null) order by 1, 2
go
select t.id, u.id from #t t left join #u u on u.id = t.id where u.w not in (1) order by 1, 2
go
select t.id, u.id from #t t left join #u u on u.id = t.id where u.w in (select w from #u) order by 1, 2
go
create procedure #p @a int as select id from #t where k in (@a, 3) order by id; select case @a when null then 'n' else 'y' end
go
exec #p null
go
exec #p 1
go
set ansi_nulls on
go
exec #p null
go
select id from #t where k not in (1, 3) order by id
go
select id from #t where k in (1, null) order by id
go
select case k when null then 1 else 0 end from #t order by id
go

-- ## subqueries 17
create table a (p int primary key, q int, v int); insert a values (1, 1, 1), (2, 1, 5), (3, 2, 3); create table b (p int, v int, u int); insert b values (1, 2, 3), (2, 8, 4)
go
select t0.p, (select count(*) from a t0 where t0.p in (select t0.v)) n from b t0 order by 1
go
select t0.p, (select count(*) from a t0 where t0.p = (select t0.v)) n from b t0 order by 1
go
select t0.p, (select max(t0.p) from a t0 where t0.p in (select t0.v from b z)) n from b t0 order by 1
go
select t0.p from b t0 where exists (select 1 from a t0 where t0.p in (select t0.v) and t0.q = 2) order by 1
go
select t0.p, x.p from b t0 cross apply (select t0.p from a t0 where t0.p in (select t0.v)) x order by 1, 2
go
select t0.p, x.p from b t0 cross apply (select t0.p from a t0 where t0.p in (select z.v from b z where z.p = t0.q)) x order by 1, 2
go
select t0.p, (select count(*) from a where p in (select v)) n from b t0 order by 1
go
select t0.p, (select count(*) from a where p = (select v)) n from b t0 order by 1
go
select p, (select count(*) from a where p in (select v from b z where z.u = q + 2)) n from b order by 1
go
select t0.p, (select count(*) from a t0 where t0.p = any (select t0.v)) n from b t0 order by 1
go
select t0.p, (select count(*) from a t0 where exists (select 1 from b z where z.v = t0.p and z.p = t0.v)) n from b t0 order by 1
go
select t0.p, (select count(*) from a t0 where t0.p in (select t0.v union all select t0.q)) n from b t0 order by 1
go

-- ## subqueries 18
create table t(id int primary key, v int)
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete set null select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete set null if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete set null set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete set null begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int constraint fk foreign key references t (id) on update set default on delete cascade select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int constraint fk foreign key references t (id) on update set default on delete cascade if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int constraint fk foreign key references t (id) on update set default on delete cascade set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int constraint fk foreign key references t (id) on update set default on delete cascade begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete no action on update set null, c int select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete no action on update set null, c int if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete no action on update set null, c int set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int references t (id) on delete no action on update set null, c int begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g drop rowguidcol select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g drop rowguidcol if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g drop rowguidcol set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g drop rowguidcol begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g add rowguidcol select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g add rowguidcol if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g add rowguidcol set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column g add rowguidcol begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a drop masked select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a drop masked if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a drop masked set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a drop masked begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop constraint if exists k, column if exists c select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop constraint if exists k, column if exists c if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop constraint if exists k, column if exists c set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop constraint if exists k, column if exists c begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int not null default 1, constraint u unique nonclustered (b) with (ignore_dup_key = on) select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int not null default 1, constraint u unique nonclustered (b) with (ignore_dup_key = on) if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int not null default 1, constraint u unique nonclustered (b) with (ignore_dup_key = on) set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int not null default 1, constraint u unique nonclustered (b) with (ignore_dup_key = on) begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b as a + 1 persisted select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b as a + 1 persisted if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b as a + 1 persisted set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b as a + 1 persisted begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
drop table if exists #x
go
drop table if exists #x
go
drop table if exists #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x set (lock_escalation = disable) select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x set (lock_escalation = disable) if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x set (lock_escalation = disable) set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x set (lock_escalation = disable) begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int default (case when 1 = 1 then 2 else 3 end) select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int default (case when 1 = 1 then 2 else 3 end) if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int default (case when 1 = 1 then 2 else 3 end) set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int default (case when 1 = 1 then 2 else 3 end) begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int check (b > case a when 1 then 1 else 0 end) select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int check (b > case a when 1 then 1 else 0 end) if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int check (b > case a when 1 then 1 else 0 end) set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int check (b > case a when 1 then 1 else 0 end) begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b xml, c nvarchar(max) collate Latin1_General_BIN2 select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b xml, c nvarchar(max) collate Latin1_General_BIN2 if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b xml, c nvarchar(max) collate Latin1_General_BIN2 set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b xml, c nvarchar(max) collate Latin1_General_BIN2 begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a int sparse null select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a int sparse null if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a int sparse null set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x alter column a int sparse null begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x with check check constraint all select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x with check check constraint all if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x with check check constraint all set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x with check check constraint all begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create index ix on #x (a) include (g) where a > 0 with (online = off, drop_existing = off) on [primary] select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create index ix on #x (a) include (g) where a > 0 with (online = off, drop_existing = off) on [primary] if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create index ix on #x (a) include (g) where a > 0 with (online = off, drop_existing = off) on [primary] set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create index ix on #x (a) include (g) where a > 0 with (online = off, drop_existing = off) on [primary] begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered index ix on #x (a desc) select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered index ix on #x (a desc) if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered index ix on #x (a desc) set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered index ix on #x (a desc) begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create clustered columnstore index ix on #x select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create clustered columnstore index ix on #x if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create clustered columnstore index ix on #x set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create clustered columnstore index ix on #x begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered columnstore index ix on #x (a) select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered columnstore index ix on #x (a) if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered columnstore index ix on #x (a) set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create nonclustered columnstore index ix on #x (a) begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create unique index ix on #x (a) with ignore_dup_key select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create unique index ix on #x (a) with ignore_dup_key if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create unique index ix on #x (a) with ignore_dup_key set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) create unique index ix on #x (a) with ignore_dup_key begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int identity(5, 5) primary key select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int identity(5, 5) primary key if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int identity(5, 5) primary key set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b int identity(5, 5) primary key begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop column g select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop column g if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop column g set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x drop column g begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b date default getdate() with values select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b date default getdate() with values if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b date default getdate() with values set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x add b date default getdate() with values begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x disable trigger all select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x disable trigger all if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x disable trigger all set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x disable trigger all begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x switch to t select 'fine' drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x switch to t if 1 = 0 select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x switch to t set nocount on update t set v = 1 where id = 1 drop table if exists zzz delete t select @nope drop table #x
go
drop table if exists #x
go
create table #x (a int, g uniqueidentifier) alter table #x switch to t begin print 'x' end if 1 = 1 select 'ok' else select 'no' drop table #x
go
drop table if exists #x
go

-- ## subqueries 19 a subquery in further parentheses
create table t (id int primary key, n varchar(10)); insert t values (1, 'a'), (2, 'b'), (3, 'c'); create table u (id int); insert u values (1), (2)
go
select n from t where id in ((select id from u))
go
select n from t where id in (((select id from u)))
go
select n from t where id in ((select id from u), 3)
go
select n from t where id in ((select id from u where id = 1), 3)
go
select n from t where id not in ((select id from u))
go
select n from t where id = any ((select id from u))
go
select n from t where id > all ((select id from u))
go
select n from t where exists ((select id from u))
go
with cte as (select id from u) select n from t where id in ((select id from cte))
go
with cte as (select id from u) select n from t where id in (select id from cte)
go
select n from t where id in ((select id from u) union select 3)
go
select n from t where id in ((select id from u) union (select 3))
go
select n from t where id in ((select id from u union select 3))
go
select n from t where id in ((select top 1 id from u order by id desc))
go
select n from t where id = ((select id from u))
go
select n from t where id = ((select max(id) from u))
go
select (select count(*) from u), ((select count(*) from u))
go
delete t where id in ((select id from u))
go
select n, case when id in ((select id from u)) then 1 end from t
go
select * from ((select id from u)) x
go
select * from ((select id from u) union all (select 9)) x
go
insert u (select 5)
go
insert u ((select 6))
go
select * from u
go
declare @a int = ((select max(id) from u)); select @a
go
if exists ((select 1)) select 'y'
go
if 1 in ((select id from u)) select 'n'
go
select n from t where id in ((select id, 1 from u))
go
select n from t where id in ((select id from u order by id))
go
select n from t where id in ((select id from u), (select id from u))
go
select n from t where id in ((select id from u where id = t.id))
go
select n from t where id in ((select id from u) )  and n = 'b'
go
select n from t where id in ((select max(id) from u) + 1)
go
select n from t where id in ((select max(id) from u) + 1, 1)
go
select n from t where (id) in ((select id from u))
go
select n from t where id in (((select id from u)), 3)
go
select n from t where id in ((((select id from u))) union all select 3)
go
select n from t where id in ((select id from u) collate Latin1_General_CI_AS)
go
select count(*) from t group by n having count(*) in ((select id from u))
go
