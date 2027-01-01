-- ## queries 1
create database zz_own_ain collate French_CI_AI
go
use zz_own_ain; create table [Employés] (id int primary key, [prénom] nvarchar(20), [Größe] int); insert [Employés] values (1, N'Zoë', 3)
go
use zz_own_ain; select prenom from Employes
go
use zz_own_ain; select e.PRENOM, e.id from dbo.EMPLOYES e where e.prenom = N'zoe'
go
use zz_own_ain; select x.prenom from (select [prénom] from [Employés]) x
go
use zz_own_ain; select [âge] from (select 1 as age) x
go
use zz_own_ain; insert Employes (id, prenom, [Größe]) values (2, N'Anaïs', 4); update Employes set prenom = N'Léa' where id = 2; delete Employes where [prenom] = N'lea'; select count(*) from [EMPLOYÉS]
go
use zz_own_ain; create table t2 (a int, [é] int, e int)
go
use zz_own_ain; select id as [é] from Employes order by e
go
use zz_own_ain; declare @prénom int = 5; select @prenom
go
use zz_own_ain; select [Grösse] from Employes
go
use zz_own_ain; with [été] as (select 1 as a) select a from ete
go
use zz_own_ain; select [né].id from Employes ne
go
use zz_own_ain; create procedure [procé] @paramètre int = 1 as select @parametre
go
use zz_own_ain; exec proce @parametre = 3
go
use zz_own_ain; select column_name from information_schema.columns where table_name = 'employes' order by ordinal_position
go
use zz_own_ain; alter table Employes add [téléphone] int; alter table employes drop column telephone; select col_length('employes', 'prenom'), object_id('dbo.employes') - object_id('dbo.[employés]')
go

-- ## queries 2
select * from ai_generate_chunks(source = 'The quick brown fox jumps', chunk_type = fixed, chunk_size = 10) c
go
select * from ai_generate_chunks(source = N'The quick brown fox jumps', chunk_type = FIXED, chunk_size = 10, overlap = 20) c
go
select * from ai_generate_chunks(source = 'The quick brown fox jumps', chunk_type = fixed, chunk_size = 10, overlap = 20, enable_chunk_set_id = 1) c
go
select c.chunk, c.chunk_order, c.chunk_offset, c.chunk_length from (values ('abcdefghij'), ('xyz')) t(v) cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 4) c
go
select t.v, c.* from (values ('abcdefghij'), ('xyz')) t(v) cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 4, enable_chunk_set_id = 1) c
go
select * from ai_generate_chunks(source = null, chunk_type = fixed, chunk_size = 4)
go
select * from ai_generate_chunks(source = cast(null as varchar(10)), chunk_type = fixed, chunk_size = 4)
go
select * from ai_generate_chunks(source = '', chunk_type = fixed, chunk_size = 4)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = 0)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = -1)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = sentence, chunk_size = 2)
go
select * from ai_generate_chunks(source = 'abc', chunk_size = 2, chunk_type = fixed)
go
select * from ai_generate_chunks('abc', fixed, 2)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = 5, overlap = 50)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = 5, overlap = 51)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = 5, overlap = -1)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = 5, overlap = null)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = null)
go
declare @s nvarchar(max) = N'abcdefghij', @n int = 3, @o int = 34; select * from ai_generate_chunks(source = @s, chunk_type = fixed, chunk_size = @n, overlap = @o)
go
select * from ai_generate_chunks(source = 123, chunk_type = fixed, chunk_size = 5)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = '2')
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = 2.5)
go

-- ## queries 3
create table t1 (x int, c as case when x > 1 then x else 0 end, constraint k primary key (c))
go
create table t2 (x int not null, c as case when x > 1 then x else 0 end, constraint k2 primary key (c))
go
create table t3 (x int not null, c as x primary key)
go
create table t4 (x int not null, c as (x) primary key, d as abs(x))
go
create table t5 (x int not null, y int not null, c as x + y primary key)
go
create table t6 (x varchar(9) not null, c as upper(x) primary key)
go
create table t7 (x varchar(9) not null, y varchar(9), c as concat(x, y) primary key)
go
create table t8 (x varchar(9) not null, c as x + 'a' primary key)
go

-- ## queries 4
select $ 5
go
select $ -5
go
select $- 5
go
select $+
go
select $ + 1
go
select $ +a from (select 1 a) t
go
select $-5, $+5, $ -5.5, $ +
go
select -$5, - $ 5, -$-5
go
select $5 + 1, $5 +1, $ 5 + 1
go
select 1 +$+ 1
go
select $,1
go
select £ - 5
go
select $ - $5
go
select ($)-1, $*2, $/1, $-1
go
select $.5, $ .5, $- .5, $1.
go
select $ as a, $ b
go
select $
5
go

-- ## queries 5
create table g (i int, s varchar(9), d date, n int not null); insert g values (null, null, null, 1); create table e (i int, s varchar(9), d date, n int not null); create table ix (i int primary key, v int); create table h (i int, v int); insert h values (1, 1), (2, null)
go
select 1 from e where i = 'x'
go
select 1 from e where i = 'x' and n = 1
go
select 1 from e where n = 1 and i = 'x'
go
select 1 from e where n = 1 or i = 'x'
go
select 1 from g where n = 1 or i = 'x'
go
select 1 from g where n = 2 and i = 'x'
go
select 1 from g where i = 'x' and 1 = 0
go
select top 0 1 from g where i = 'x'
go
select 1 from ix where i = 'x'
go
select 1 from ix where v = 'x'
go
select case when i = 'x' then 1 else 0 end from e
go
select 1 from e where case when i = 'x' then 1 else 0 end = 1
go
select 1 from g where case when i = 'x' then 1 else 0 end = 0
go
select i + 'x' from g
go
select i + 'x' from e
go
select 1 from e where i + 'x' = 1
go
select 1 from g where i + 'x' = 1
go
select count(*) from e where i = 'x'
go
select 1 from e join g on e.i = g.i where g.i = 'x'
go
select 1 from g join e on e.i = 'x'
go
select 1 from e left join g on g.i = 'x'
go
select 1 from g where exists (select 1 from e where e.i = 'x')
go
select 1 from e where exists (select 1 from g where g.i = 'x')
go
select 1 from g where i in (select v from h where v = 'x')
go
update e set n = 2 where i = 'x'
go
delete e where i = 'x'
go
update g set n = 2 where i = 'x'
go
declare @s varchar(9) = 'x'; select 1 from e where i = @s
go
declare @s varchar(9) = 'x'; select 1 from g where i = @s
go
declare @s varchar(9) = 'x'; select 1 from ix where i = @s
go
select 1 from g where i = s
go
select 1 from g where i = 'x' or s = 'a'
go
select 1 from e where i between 1 and 'x'
go
select 1 from g where i between 1 and 'x'
go
select 1 from e where i not in (1, 'x')
go
select 1 from g where i <> 'x'
go
select 1 from g where not i = 'x'
go
select 1 from g where i = '5000000000'
go
select 1 from g where d = '20201301'
go
select 1 from g where d < 'x' and n = 5
go
select 1 from e group by i having i = 'x'
go
select 1 from e group by i having max(i) = 'x'
go
select 1 from g group by i having max(i) = 'x'
go
select nullif(i, 'x') from g
go
select isnull(i, 'x') from g
go
select coalesce(i, 'x') from g
go
select coalesce(n, 'x') from g
go
select isnull(n, 'x') from g
go
select isnull(i, 'x') from e
go
select iif(1 = 0, 'x', i) from g
go
select case i when 'x' then 1 end from g
go
select 1 from g where i = convert(int, 'x')
go
select 1 from e where i = convert(int, 'x')
go
select convert(int, 'x') from e
go
select 1 from g where i = 1 / 0
go
select 1 from e where i = 1 / 0
go
select 1 / 0 from e
go
select 1 from e where n = 1 / 0
go
select i / 0 from g
go
select i / 0 from e
go
select null / 0
go
select i % 0 from g
go
select 1 from (select i from g where i = 'x') q
go
with c as (select i from e where i = 'x') select 1 from c
go
select 1 from g where i = 'x' option (recompile)
go
select 1 from g where i like 'x'
go
select sum(case when i = 'x' then 1 else 0 end) from g
go
select 1 from h where i = 1 and v = 'x'
go
select 1 from h where i = 2 and v = 'x'
go
select 1 from h where v = 'x'
go
if exists (select 1 from e where i = 'x') select 1 else select 2
go
select 1 from g order by case when i = 'x' then 1 end
go
select 1 from g where i = 0x01 and i = 'x'
go
select 1 from g where i = 'x' and i = 5
go
insert e (n) select 1 from g where i = 'x'
go
merge e using g on e.i = 'x' when matched then delete;
go

-- ## queries 6
select 'a\
b', len('a\
b')
go
select 'a\
b', len('a\
b')
go
select N'a\
b', len(N'a\
b')
go
select len('a\\
b'), len('a\\
b')
go
select len('a\

b'), len('a\
\
b')
go
select len('a\ 
b')
go
select len('a\
b')
go
select len('\
'), len('a\
')
go
select len('a\
''b')
go
select len('a''\
b')
go
select 0x12\
34
go
select 0x12\
34, 0x1\
2
go
select 0x12\
 34
go
select 0x\
12
go
select [a\
b] from (select 1 as [a\
b]) t
go
select name, len(name) from sys.dm_exec_describe_first_result_set('select 1 as [a\
b]', null, 0)
go
select len(name) from sys.dm_exec_describe_first_result_set('select 1 as [a' + char(92) + char(10) + 'b]', null, 0)
go
select len(name) from sys.dm_exec_describe_first_result_set('select 1 as "a' + char(92) + char(10) + 'b"', null, 0)
go
select 1 -- x\
, 2
go
select 12\
34
go
set quoted_identifier off; select "a\
b", len("a\
b")
go
print 'a\
b'
go
exec('select len(''a\
b'')')
go
exec('select len(''a' + '\
b'')')
go
exec('select len(''a' + '\' + '
b'')')
go
declare @s varchar(100) = 'select len(''a' + char(92) + char(10) + 'b'')'; exec(@s)
go
declare @s varchar(100) = 'select len(''a' + char(92) + char(13) + char(10) + 'b'')'; exec(@s)
go
raiserror('a\
b', 16, 1)
go
select 'a
b\
c'; select 1/0
go
drop procedure if exists zz_lc
go
create procedure zz_lc as select 'a\
b'
go
select len(definition) from sys.sql_modules where object_id = object_id('zz_lc'); exec zz_lc
go
drop procedure zz_lc
go
select iif('ab' = 'a\
b', 1, 0), 'x' + '\
y'
go
select 1 where 'a\
b' like 'a_'
go
select '\'
go
select 'c:\temp\
x'
go

-- ## queries 7
select v 'x' from (values (2), (1), (3)) t(v) order by 'x'
go
select v 'x' from (values (2), (1), (3)) t(v) order by 'x' desc
go
select v as 'x' from (values (2), (1), (3)) t(v) order by 'x' desc
go
select v as x from (values (2), (1), (3)) t(v) order by 'x' desc
go
select v as [x] from (values (2), (1), (3)) t(v) order by 'x'
go
select v 'my col' from (values (2), (1), (3)) t(v) order by 'my col' desc
go
select v 'x' from (values (2), (1), (3)) t(v) order by 'X' desc
go
select v 'x' from (values (2), (1), (3)) t(v) order by N'x' desc
go
select v 'x' from (values (2), (1), (3)) t(v) order by 'y'
go
select 'x' = v from (values (2), (1), (3)) t(v) order by 'x' desc
go
select v 'x', w from (values (2, 1), (1, 1), (3, 0)) t(v, w) order by w, 'x' desc
go
select v 'x' from (values (2), (1), (3)) t(v) order by 'x' + ''
go
select v 'x' from (values (2), (1), (3)) t(v) order by ('x')
go
select top 1 v 'x' from (values (2), (1), (3)) t(v) order by 'x' desc
go
select v 'x' from (values (2), (1), (3)) t(v) union all select 9 order by 'x' desc
go
select v 'x', count(*) from (values (2), (1), (3)) t(v) group by v order by 'x' desc
go
select 1 'v' from (values (2), (1), (3)) t(v) order by 'v' desc
go
select v 'x' from (values (2), (1), (3)) t(v) group by 'x'
go
select row_number() over (order by 'x') 'x' from (values (2), (1), (3)) t(v)
go
select coalesce from missing
go
select coalesce from missing, zz_t
go
select coalesce, 1 from missing
go
select case from missing
go
select 1 + from missing
go
select nullif(1) from missing
go
select convert(int) from missing
go
select cast(1) from missing
go
select iif(1) from missing
go
select left from missing
go
select a from missing where a =
go
select a from missing where coalesce
go
select a from missing order by nullif
go
delete zz_t from missing zz_t
go
update zz_t set a = 1 from missing zz_t
go
update zz_t set a = 1 output inserted.a from missing zz_t
go

-- ## queries 8
create table #o (v int, w varchar(9)); insert #o values (2, 'b'), (1, 'c'), (3, 'a')
go
select v from #o order by 'v' desc
go
select v, w from #o order by 'w'
go
select * from #o order by 'w'
go
select v from #o order by 'w'
go
select o.v from #o o order by 'o.v'
go
select o.v from #o o order by 'v' desc
go
select v 'x', w 'x' from #o order by 'x'
go
select v 'x', v 'x' from #o order by 'x'
go
select v 'w', w 'v' from #o order by 'v'
go
select distinct v 'x' from #o order by 'x' desc
go
select v 'x' from #o order by 'x ' desc
go
select v 'x' from #o order by ' x' desc
go
select v 'x' from #o order by 'x' collate Latin1_General_CI_AS desc
go
select v 'x' from #o order by (('x')) desc
go
select v 'x' from #o order by 'x' offset 1 rows fetch next 1 rows only
go
select v 'x' from #o order by 'x', 'x'
go
select v 'x' from #o order by 'x', v
go
select v 'x' from #o order by v, 'x'
go
select v 'x' from #o union select 0 order by 'x' desc
go
select v 'x' from #o union select 0 order by 'y' desc
go
select (select top 1 v 'x' from #o order by 'x' desc) q
go
select * from (select top 2 v 'x' from #o order by 'x' desc) d order by 'x'
go
with c as (select top 2 v 'x' from #o order by 'x' desc) select * from c order by 'x'
go
select v + 1 'x' from #o order by 'x' desc
go
select v 'x' from #o order by 'x' desc for xml path('')
go
select sum(v) 'Total', w from #o group by w order by 'Total' desc
go
select sum(v) as 'Total', w from #o group by w having sum(v) > 1 order by 'Total'
go
select v 'x' from #o order by {d'2020-01-01'}
go
select v '1' from #o order by '1' desc
go
select v 'x' from #o order by 0x78
go
select v 'x' from #o order by 1.0
go
select v '' from #o order by ''
go
select v from #o order by ''
go
select v as 'x' into #p from #o order by 'x' desc; select x from #p
go
declare c cursor for select v 'x' from #o order by 'x' desc; declare @i int; open c; fetch c into @i; select @i; close c; deallocate c
go
declare @s nvarchar(99) = N'select v ''x'' from #o order by ''x'' desc'; exec (@s)
go
select v as "x y" from #o order by "x y" desc
go
select v 'x' from #o order by case when 1 = 1 then 'x' end
go
select v 'x' from #o order by 'x' + 'y'
go
declare @t table (i int); insert @t select v 'x' from #o order by 'x' desc; select * from @t
go
select row_number() over (order by v) 'rn', v from #o order by 'rn' desc
go
drop table #o
go

-- ## queries 9
create table zz(a int)
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go
if db_id('zz_own_rv') is not null drop database zz_own_rv; select 1
go

-- ## queries 10
select 1 as 𠮷
go
select 1 as a𠮷b
go
select 1 as a😀
go
select 1 as 😀
go
select 1 as 𝐀𝟏
go
select 1 as #a, 2 as [नाम]
go
select नाम from (select 1 as नाम) t
go
select ユーザー・ID from (select 1 as ユーザー・ID) t
go
declare @नाम int = 5, @・ int = 6, @1 int = 7, @$ int = 8, @_ int = 9, @# int = 10, @@@ int = 11; select @नाम, @・, @1, @$, @_, @#, @@@
go
select \5, ￥5, ¤5, \
go
create table #नाम (Ⅷ int, ＿ int); select Ⅷ, ＿ from #नाम
go
select 1 as ·a
go
select 1 as a·b
go
select 1 as a·
go
select -\5, \-5, \+5, \.5
go
goto ना; select 1; ना: select 2
go

-- ## queries 11
create database zz_own_trn collate Turkish_CI_AS
go
use zz_own_trn; create table t (id int primary key, Isim nvarchar(20), [Şehir] int); insert t values (1, N'a', 3)
go
use zz_own_trn; select ID from t
go
use zz_own_trn; select id, isim from t
go
use zz_own_trn; select [ıd], ISIM from t
go
use zz_own_trn; select Isim, [şehir] from T
go
use zz_own_trn; create table u (I int, i int)
go
use zz_own_trn; select x.ID from (select id from t) x
go
use zz_own_trn; insert t (ID, Isim) values (2, N'b')
go
use zz_own_trn; select count(*) from sys.TABLES where name = 'T'
go
use zz_own_trn; select name from sys.COLUMNS where object_id = object_id('t') order by COLUMN_ID
go
use zz_own_trn; declare @id int = 3; select @ID
go
use zz_own_trn; select object_id('T') - object_id('t'), COL_LENGTH('t', 'ID'), COL_LENGTH('t', 'id')
go
use zz_own_trn; select Id from T as Tablo where TABLO.id = 1
go
use zz_own_trn; select IDENTITYCOL from t
go
use zz_own_trn; select ı.id from t [I] cross join t i
go

-- ## queries 12
create table t (i int, d decimal(18, 4)); insert t values (1, 3)
go
create view v as select i, cast(d as decimal(18, 4)) d from t
go
create function m (@x int) returns @r table (d decimal(18, 4)) as begin insert @r values (3) return end
go
select d / nullif(4, 0) x from dbo.m(1)
go
select d / 4 x from dbo.m(1)
go
select t0.d / nullif(4, 0) x from dbo.m(1) t0
go
select d / nullif(4, 0) x from t
go
select d / 4 x from t
go
select d / nullif(4, 0) x from v
go
select d / nullif(40, 0) x from t
go
select d / isnull(4, 0) x from t
go
select d / coalesce(4, 0) x from t
go
select d / case when i = 1 then 4 end x from t
go
select d / case when i = 1 then 4 else 100 end x from t
go
select d / iif(i = 1, 4, 5) x from t
go
select d / nullif(4, i) x from t
go
select d / nullif(400, i) x from t
go
select d / nullif(40000, 0) x from t
go
select d / 40000 x from t
go
select d * nullif(4, 0) x from t
go
select d + nullif(4, 0) x from t
go
select d / nullif(i, 0) x from t
go
select d / (4) x from t
go
select d / -4 x from t
go
select d / nullif(-4, 0) x from t
go
select d / (2 + 2) x from t
go
select d / abs(4) x from t
go
select d / choose(1, 4) x from t
go
select nullif(4, 0) / d x from t
go
select 4 / d x from t
go

-- ## queries 13
create table t (i int, d decimal(18, 4)); insert t values (1, 3)
go
select d / 4 x from t
go
select d / nullif(4, 0) x from t
go
select d / nullif(4, i) x from t
go
select d / nullif(i, 4) x from t
go
select d / nullif(4, 4000) x from t
go
select d / nullif(400, 0) x from t
go
select d / nullif(400, 4) x from t
go
select d / nullif(4, 0) + 0 x from t
go
select d / nullif(4, null) x from t
go
select d / nullif(4, 0.5) x from t
go
select d / nullif(4, '0') x from t
go
select d / nullif((4), 0) x from t
go
select d / nullif(4, 1 - 1) x from t
go
select d / nullif(2 + 2, 0) x from t
go
select d / nullif(4, abs(0)) x from t
go
select d / nullif(nullif(4, 0), 1) x from t
go
declare @v int = 9; select d / nullif(@v, 0) x from t
go
declare @v int = 9; select d / nullif(4, @v) x from t
go
select d / coalesce(4, 0) x from t
go
select d / coalesce(4, 400) x from t
go
select d / coalesce(4, i) x from t
go
select d / coalesce(i, 4) x from t
go
select d / coalesce(null, 4) x from t
go
select d / coalesce(null, 4, 400) x from t
go
select d / coalesce(nullif(4, 0), 1) x from t
go
select d / coalesce(nullif(4, 0), i) x from t
go
select d / isnull(4, 0) x from t
go
select d / isnull(nullif(4, 0), 1) x from t
go
select d / isnull(null, 4) x from t
go
select d / isnull(i, 4) x from t
go
select d / case when 1 = 1 then 4 end x from t
go
select d / case when i = 1 then 4 end x from t
go
select d / case when i = 1 then 4 else 0 end x from t
go
select d / case when i = 1 then 4 else 400 end x from t
go
select d / case when i = 1 then 4 else i end x from t
go
select d / case when i = 1 then 4 else null end x from t
go
select d / case when i = 1 then nullif(4, 0) end x from t
go
select d / case i when 1 then 4 when 2 then 40 end x from t
go
select d / iif(1 = 1, 4, 5) x from t
go
select d / iif(i = 1, 4, 500) x from t
go
select d / iif(i = 1, 4, null) x from t
go
select d / choose(1, 4, 50) x from t
go
select d / choose(i, 4, 50) x from t
go
select d / (select 4) x from t
go
select max(d) / max(4) x from t
go
select d / abs(4) x from t
go
select d / -4 x from t
go
select d / +4 x from t
go
select d / ~4 x from t
go
select d / 4 % 5 x from t
go
select d / cast(4 as int) x from t
go
select d / sign(4) x from t
go
select d / least(4, 5) x from t
go
select d / greatest(4, 50) x from t
go
select d / coalesce(4, 2.5) x from t
go
select d / coalesce(4, '5') x from t
go
select d / iif(1 = 1, 4, 2.5) x from t
go
select d / iif(1 = 1, 4, '5') x from t
go
select d / nullif(4, 4) x from t
go
select d / coalesce(4, cast(9 as bigint)) x from t
go
select d / iif(1 = 0, i, 4) x from t
go
select d / case 1 when 1 then 4 else i end x from t
go
select d / case when 1 = 0 then i end x from t
go
select d / case when 1 = 1 then i else 4 end x from t
go
select iif(i = 1, coalesce(4, 0), 1.5) x from t
go
select iif(i = 1, nullif(4, 0), 1.5) x from t
go
select coalesce(4, 0) / 3 x from t
go
select nullif(4, 0) / d x from t
go
select coalesce(4, 0) * d x from t
go
select d - iif(1 = 1, 4, 5) x from t
go
select 1.5 / coalesce(4, 0) x from t
go
select 1.5 / nullif(4, 0) x from t
go
select d / -coalesce(4, 0) x from t
go
select d / -nullif(4, 0) x from t
go
select d / (coalesce(4, 0)) x from t
go
select sum(d / nullif(100, 0)) over () x from t
go
select round(d / nullif(100, 0), 2) x from t
go
select d / nullif(100.0, 0) x from t
go
select d * 100 / nullif(100, 0) x from t
go
select coalesce(4, 0) x union all select 1.5
go
select nullif(4, 0) x union all select 1.5
go
select * from (values (coalesce(4, 0)), (1.5)) v(x)
go

-- ## queries 14 ordering a set operation by what its first branch selects
create table t (a varchar(10) collate Latin1_General_CI_AS, n int); insert t values ('b', 1), ('A', 2), ('a', 3), ('B', 4), ('_', 5)
go
select a, n from t union all select 'c', 9 order by a collate Latin1_General_BIN, n
go
select a, n from t union all select 'c', 9 order by a collate database_default, n
go
select a collate Latin1_General_CS_AS a, n from t union all select 'c', 9 order by a collate Latin1_General_BIN desc, n
go
select a as x, n from t union select 'c', 9 order by x collate Latin1_General_BIN, n
go
select a as x, n from t union select 'c', 9 order by a collate Latin1_General_BIN, n
go
select a as x, n from t union all select 'c', 9 order by (x) collate Latin1_General_BIN, n
go
select a as x, n from t union all select 'c', 9 order by (x), n
go
select a as x, n from t union all select 'c', 9 order by 1 collate Latin1_General_BIN
go
select a as x, n from t union all select 'c', 9 order by n collate Latin1_General_BIN
go
select a as x, n from t union all select 'c', 9 order by t.a collate Latin1_General_BIN
go
select a as x, n from t union all select 'c', 9 order by x + '' collate Latin1_General_BIN
go
select a as x, n from t union all select 'c', 9 order by x collate nosuch
go
select a as x, n from t except select 'b', 1 order by x collate Latin1_General_BIN offset 1 rows fetch next 2 rows only
go
select top 2 a as x, n from t order by x collate Latin1_General_BIN
go
select distinct a as x from t order by x collate Latin1_General_BIN
go
select distinct a as x from t order by a collate Latin1_General_BIN
go
select distinct a collate Latin1_General_BIN as x from t order by a collate Latin1_General_BIN
go
select distinct a from t order by a collate Latin1_General_CI_AS
go
with c as (select a as x, n from t union all select 'c', 9) select top 3 x from c order by x collate Latin1_General_BIN
go
select x from (select top 3 a as x, n from t union all select 'c', 9 order by x collate Latin1_General_BIN) d
go
select * from (select a as x from t union all select 'c' order by x collate Latin1_General_BIN offset 0 rows) d
go
declare c cursor for select a as x from t union all select 'c' order by x collate Latin1_General_BIN; open c; fetch c; deallocate c
go
select a as x, n from t union all select 'c', 9 order by x collate Latin1_General_BIN for json path
go
select a as x, n from t union all select 'c', 9 order by x collate Latin1_General_BIN collate Latin1_General_CI_AS
go
select a as x, n from t union all select 'c', 9 order by y collate Latin1_General_BIN
go
-- ## queries 15 the expressions, and the operators
create table t (a varchar(10) collate Latin1_General_CI_AS, n int); insert t values ('b', 1), ('A', 2), ('a', 3), ('B', 4), ('_', 5); create table u (a varchar(10) collate Latin1_General_CI_AS, n int, x int); insert u values ('z', 7, 1)
go
select a collate Latin1_General_BIN as a, n from t union all select 'c', 9 order by a collate Latin1_General_BIN, n
go
select a collate Latin1_General_BIN as y, n from t union all select 'c', 9 order by a collate Latin1_General_BIN desc, n
go
select n + 1 as y from t union all select 9 order by n + 1
go
select n + 1 as y from t union all select 9 order by n + 1 desc
go
select n + 1 as y from t union all select 9 order by 1 + n
go
select n + 1 as y from t union all select 9 order by (n + 1)
go
select n + 1 as y from t union all select 9 order by y + 1
go
select n as y from t union all select n + 1 from u order by n + 1
go
select n as y from t union all select n + 1 from u order by n
go
select n as y from t union all select x from u order by x
go
select n as y from t union all select x from u order by t.n
go
select t.n as y from t union all select x from u order by t.n desc
go
select t.n as y from t union all select x from u order by n desc
go
select upper(a) as y from t union select 'Q' order by upper(a)
go
select upper(a) as y from t union select 'Q' order by UPPER( a ) desc
go
select upper(a) as y from t union select 'Q' order by lower(a)
go
select case when n > 2 then 1 else 0 end as y, n from t union select 5, 5 order by case when n > 2 then 1 else 0 end, n
go
select (select max(n) from u) as y from t union select 1 order by (select max(n) from u)
go
select n as y from t union all select 3 order by (n)
go
select n as y from t union all select 3 order by (y)
go
select n as y from t union all select 3 order by ((y)) desc
go
select n as y from t union all select 3 order by +y
go
select n as y from t union all select 3 order by -y
go
select distinct a from t order by a collate database_default
go
select distinct a as y from t order by (y)
go
select distinct a as y from t order by (a)
go
select sum(n) as y from t group by a union all select 3 order by sum(n)
go
select a, sum(n) as y from t group by a union all select 'q', 3 order by sum(n), a
go
select a, sum(n) as y from t group by a union all select 'q', 3 order by sum(n) desc, 1
go
select n + 1 as y from t intersect select 3 order by n + 1
go
(select n + 1 as y from t) union all select 9 order by n + 1
go
select n + 1 as y from t union all select 9 from u union all select 8 order by n + 1
go
select n + 1 as n from t union all select 9 order by n + 1
go
select n + 1 as n from t union all select 9 order by n
go
select n as y, n as z from t union all select 9, 9 order by n desc
go
declare @i int = 1; select n + @i as y from t union all select 9 order by n + @i
go
select row_number() over (order by n desc) as y, n from t union all select 9, 9 order by row_number() over (order by n desc)
go
select n + 1 as y from t union all select 9 order by n + 1 offset 2 rows fetch next 2 rows only
go
select cast(n as varchar(5)) as y from t union all select '9' order by cast(n as varchar(5)) desc
go
select cast(n as varchar(5)) as y from t union all select '9' order by convert(varchar(5), n)
go
select n + 1 as y from t except select 3 order by n + 1
go
select n + 1 as y from t except select 3 order by (y) desc
go
select n + 1 as y from t intersect select 3 union all select 7 order by n + 1
go
select n + 1 as y from t union all select 7 intersect select 7 order by n + 1
go
select n + 1 as y from t except select 3 except select 4 order by n + 1
go
select a from t intersect select 'a' order by (a)
go
select * from (select n + 1 as y from t union all select 9 order by n + 1 offset 0 rows) d
go
insert u (n) select n + 1 as y from t union all select 9 order by n + 1; select count(*) from u
go
with c as (select n + 1 as y from t) select y * 2 as z from c union all select 9 order by y * 2
go
select x.n + 1 as y from t x join u on u.n = x.n + 7 union all select 9 order by x.n + 1
go
select x.n + 1 as y from t x union all select 9 order by n + 1
go
select count(*) as y from t union all select 9 order by count(*)
go
select count(*) as y from t group by a union all select 9 order by count(*) desc
go
select count(*) as y from t union all select 9 order by sum(n)
go
select a from t group by a union all select 'z' order by count(*)
go
select n, n + 1 from t union all select 9, 8 order by n + 1, n
go
-- ## queries 16 the names an INTERSECT leaves in scope
create table t (a varchar(10), n int); insert t values ('b', 1), ('A', 2); create table u (n int, x int); insert u values (1, 1), (2, 3)
go
select n as y from t intersect select n from u order by n
go
select n as y from t intersect select n from u order by y
go
select n as y from t intersect select n from u order by t.n
go
select n as y from t intersect select n from u order by (y)
go
select n from t intersect select n from u order by t.n
go
select n from t intersect select n from u order by n
go
select n as y from t intersect select n from u union select 3 order by n
go
select n as y from t union select n from u intersect select 3 order by n
go
select n as y from t intersect (select n from u union select 3) order by n
go
(select n as y from t intersect select n from u) union select 3 order by n
go
(select n as y from t union select n from u) intersect select 3 order by n
go
select n as y from t except select n + 7 from u order by n
go
select n as y from t intersect select n from u order by nosuch
go
select n as y from t intersect select n from u order by z.n
go
-- ## queries 17 one expression written two ways
create table t (n int, m int not null, s varchar(10), d datetime); insert t values (1, 1, '1', '20240102'), (2, 5, '2', '20240203'), (null, 7, '33', null)
go
select case n when 1 then 'x' else 'y' end from t group by case when n = 1 then 'x' else 'y' end
go
select case when n = 1 then 'x' else 'y' end from t group by case n when 1 then 'x' else 'y' end
go
select case when n = 1 then 'x' when n = 2 then 'y' end from t group by choose(n, 'x', 'y')
go
select case when n between 1 and 2 then 1 end from t group by case when n >= 1 and n <= 2 then 1 end
go
select case when n >= 1 and n <= 2 then 1 end from t group by case when n between 1 and 2 then 1 end
go
select case when n <> 1 then 1 end from t group by case when n != 1 then 1 end
go
select case when n != 1 then 1 end from t group by case when n <> 1 then 1 end
go
select case when not (n = 1) then 1 end from t group by case when n <> 1 then 1 end
go
select case when n <> 1 then 1 end from t group by case when not (n = 1) then 1 end
go
select case when n = 1 or n = 2 then 1 end from t group by case when n in (1, 2) then 1 end
go
select case when n = 1 then 1 end from t group by case when n = 1 then 1 else null end
go
select case when n = 1 then 1 else null end from t group by case when n = 1 then 1 end
go
select coalesce(n, m, 0) from t group by case when n is not null then n when m is not null then m else 0 end
go
select case when n is not null then n when m is not null then m else 0 end from t group by coalesce(n, m, 0)
go
select isnull(n, 0) from t group by coalesce(n, 0)
go
select convert(date, d) from t group by cast(d as date)
go
select cast(d as date) from t group by convert(date, d)
go
select convert(varchar(10), d, 120) from t group by cast(d as varchar(10))
go
select cast(d as varchar(10)) from t group by convert(varchar(10), d, 120)
go
select convert(varchar(10), d, 120) from t group by convert(varchar(10), d, 121)
go
select convert(varchar(10), d, 121) from t group by convert(varchar(10), d, 120)
go
select convert(varchar(10), d, 120) from t group by convert(char(10), d, 120)
go
select convert(char(10), d, 120) from t group by convert(varchar(10), d, 120)
go
select convert(datetime2, d) from t group by cast(d as datetime2(7))
go
select cast(d as datetime2(7)) from t group by convert(datetime2, d)
go
select cast(n as decimal) from t group by cast(n as decimal(18, 0))
go
select cast(n as decimal(18, 0)) from t group by cast(n as decimal)
go
select cast(n as decimal(18)) from t group by cast(n as numeric(18, 0))
go
select cast(n as numeric(18, 0)) from t group by cast(n as decimal(18))
go
select cast(n as varchar) from t group by cast(n as varchar(30))
go
select cast(n as varchar(30)) from t group by cast(n as varchar)
go
select cast(n as integer) from t group by cast(n as int)
go
select cast(n as int) from t group by cast(n as integer)
go
select cast(n as float) from t group by cast(n as float(53))
go
select cast(n as float(53)) from t group by cast(n as float)
go
select cast(n as real) from t group by cast(n as float(24))
go
select cast(n as float(24)) from t group by cast(n as real)
go
select left(s, 2) from t group by substring(s, 1, 2)
go
select substring(s, 1, 2) from t group by left(s, 2)
go
select right(s, 2) from t group by substring(s, len(s) - 1, 2)
go
select substring(s, len(s) - 1, 2) from t group by right(s, 2)
go
select year(d) from t group by datepart(year, d)
go
select datepart(year, d) from t group by year(d)
go
select month(d) from t group by datepart(mm, d)
go
select datepart(mm, d) from t group by month(d)
go
select day(d) from t group by datepart(dd, d)
go
select datepart(dd, d) from t group by day(d)
go
select dateadd(dd, 1, d) from t group by dateadd(day, 1, d)
go
select dateadd(day, 1, d) from t group by dateadd(dd, 1, d)
go
select datediff(day, 0, d) from t group by datediff(dd, 0, d)
go
select datediff(dd, 0, d) from t group by datediff(day, 0, d)
go
select datename(dw, d) from t group by datename(weekday, d)
go
select datename(weekday, d) from t group by datename(dw, d)
go
select s + 'x' from t group by concat(s, 'x')
go
select concat(s, 'x') from t group by s + 'x'
go
select upper(s) from t group by UPPER(s)
go
select UPPER(s) from t group by upper(s)
go
select ltrim(rtrim(s)) from t group by trim(s)
go
select trim(s) from t group by ltrim(rtrim(s))
go
select n * 2 from t group by 2 * n
go
select 2 * n from t group by n * 2
go
select n + m + 1 from t group by n + (m + 1)
go
select n + (m + 1) from t group by n + m + 1
go
select (n + m) + 1 from t group by n + m + 1
go
select n + m + 1 from t group by (n + m) + 1
go
select -n from t group by 0 - n
go
select 0 - n from t group by -n
go
select -n from t group by -(n)
go
select -(n) from t group by -n
go
select +n from t group by n
go
select n from t group by +n
go
select n % 2 from t group by n%2
go
select n%2 from t group by n % 2
go
select n / 2.0 from t group by n / 2.00
go
select n / 2.00 from t group by n / 2.0
go
select n + 1 from t group by n + 1.0
go
select n + 1.0 from t group by n + 1
go
select n + 1 from t group by n + 01
go
select n + 01 from t group by n + 1
go
select s + N'x' from t group by s + 'x'
go
select s + 'x' from t group by s + N'x'
go
select nullif(n, 0) from t group by case when n = 0 then null else n end
go
select case when n = 0 then null else n end from t group by nullif(n, 0)
go
select case when n <> 0 then n end from t group by nullif(n, 0)
go
select iif(n = 1, 1, null) from t group by case when n = 1 then 1 end
go
select case when n = 1 then 1 end from t group by iif(n = 1, 1, null)
go
select cast(n as int) from t group by n
go
select cast(m as int) from t group by m
go
select m from t group by cast(m as int)
go
select cast(n as bigint) from t group by convert(bigint, n)
go
select convert(bigint, n) from t group by cast(n as bigint)
go
select try_cast(s as int) from t group by try_convert(int, s)
go
select try_convert(int, s) from t group by try_cast(s as int)
go
select try_cast(s as int) from t group by cast(s as int)
go
select cast(s as int) from t group by try_cast(s as int)
go
select isnull(n, 0) + 1 from t group by 1 + isnull(n, 0)
go
select 1 + isnull(n, 0) from t group by isnull(n, 0) + 1
go
select s collate Latin1_General_BIN from t group by s collate Latin1_General_BIN
go
select s collate Latin1_General_BIN from t group by s collate Latin1_General_BIN
go
select len(s) from t group by len((s))
go
select len((s)) from t group by len(s)
go
select abs(n) from t group by ABS( n )
go
select ABS( n ) from t group by abs(n)
go
select cast(d as time) from t group by convert(time(7), d)
go
select convert(time(7), d) from t group by cast(d as time)
go
select parse(s as int) from t group by cast(s as int)
go
select cast(s as int) from t group by parse(s as int)
go
select dateadd(month, datediff(month, 0, d), 0) from t group by DATEADD(mm, DATEDIFF(mm, 0, d), 0)
go
select DATEADD(mm, DATEDIFF(mm, 0, d), 0) from t group by dateadd(month, datediff(month, 0, d), 0)
go
select dateadd(month, datediff(month, 0, d), 0) from t group by dateadd(month, datediff(month, '19000101', d), '19000101')
go
select dateadd(month, datediff(month, '19000101', d), '19000101') from t group by dateadd(month, datediff(month, 0, d), 0)
go
select case when n is null then 0 else n end from t group by isnull(n, 0)
go
select isnull(n, 0) from t group by case when n is null then 0 else n end
go
select case when n is null then 0 else n end from t group by coalesce(n, 0)
go
select greatest(n, 1) from t group by case when n > 1 then n else 1 end
go
select case when n > 1 then n else 1 end from t group by greatest(n, 1)
go
select sign(n) from t group by SIGN(n)
go
select SIGN(n) from t group by sign(n)
go
select current_timestamp from t group by getdate()
go
select getdate() from t group by current_timestamp
go
select case when not (n > 1) then 1 end from t group by case when n <= 1 then 1 end
go
select case when n <= 1 then 1 end from t group by case when not (n > 1) then 1 end
go
select case when not (n >= 1) then 1 end from t group by case when n < 1 then 1 end
go
select case when n < 1 then 1 end from t group by case when not (n >= 1) then 1 end
go
select case when not (n < 1) then 1 end from t group by case when n >= 1 then 1 end
go
select case when n >= 1 then 1 end from t group by case when not (n < 1) then 1 end
go
select case when not (n <= 1) then 1 end from t group by case when n > 1 then 1 end
go
select case when n > 1 then 1 end from t group by case when not (n <= 1) then 1 end
go
select case when not (n = 1) then 1 end from t group by case when n <> 1 then 1 end
go
select case when n <> 1 then 1 end from t group by case when not (n = 1) then 1 end
go
select case when n not between 1 and 2 then 1 end from t group by case when n < 1 or n > 2 then 1 end
go
select case when n < 1 or n > 2 then 1 end from t group by case when n not between 1 and 2 then 1 end
go
select case when not (n between 1 and 2) then 1 end from t group by case when n not between 1 and 2 then 1 end
go
select case when n not between 1 and 2 then 1 end from t group by case when not (n between 1 and 2) then 1 end
go
select case when not (n is null) then 1 end from t group by case when n is not null then 1 end
go
select case when n is not null then 1 end from t group by case when not (n is null) then 1 end
go
select case when not (n in (1, 2)) then 1 end from t group by case when n not in (1, 2) then 1 end
go
select case when n not in (1, 2) then 1 end from t group by case when not (n in (1, 2)) then 1 end
go
select case when not (s like 'a%') then 1 end from t group by case when s not like 'a%' then 1 end
go
select case when s not like 'a%' then 1 end from t group by case when not (s like 'a%') then 1 end
go
select case when not (not (n = 1)) then 1 end from t group by case when n = 1 then 1 end
go
select case when n = 1 then 1 end from t group by case when not (not (n = 1)) then 1 end
go
select case when not (n = 1 and m = 1) then 1 end from t group by case when n <> 1 or m <> 1 then 1 end
go
select case when n <> 1 or m <> 1 then 1 end from t group by case when not (n = 1 and m = 1) then 1 end
go
select case when n > 1 and m = 1 then 1 end from t group by case when m = 1 and n > 1 then 1 end
go
select case when m = 1 and n > 1 then 1 end from t group by case when n > 1 and m = 1 then 1 end
go
select case when n > 1 and m = 1 and n < 9 then 1 end from t group by case when n > 1 and (m = 1 and n < 9) then 1 end
go
select case when n > 1 and (m = 1 and n < 9) then 1 end from t group by case when n > 1 and m = 1 and n < 9 then 1 end
go
select case when n = 1 then 1 end from t group by case when 1 = n then 1 end
go
select case when 1 = n then 1 end from t group by case when n = 1 then 1 end
go
select case when n > 1 then 1 end from t group by case when 1 < n then 1 end
go
select case when 1 < n then 1 end from t group by case when n > 1 then 1 end
go
select case when n in (1) then 1 end from t group by case when n = 1 then 1 end
go
select case when n = 1 then 1 end from t group by case when n in (1) then 1 end
go
select coalesce(n, 0) * 2 from t group by case when n is not null then n else 0 end * 2
go
select case when n is not null then n else 0 end * 2 from t group by coalesce(n, 0) * 2
go
select sum(m) + coalesce(n, 0) from t group by case when n is not null then n else 0 end
go
select grouping(coalesce(n, 0)) from t group by rollup(case when n is not null then n else 0 end)
go
select row_number() over (order by iif(n = 1, 1, 0)) from t group by case when n = 1 then 1 else 0 end
go
select nullif(s, '') from t group by case when s = '' then null else s end
go
select case when s = '' then null else s end from t group by nullif(s, '')
go
select nullif(1, n) from t group by case when 1 = n then null else 1 end
go
select case when 1 = n then null else 1 end from t group by nullif(1, n)
go
select coalesce(s, 'abc') from t group by case when s is not null then s else 'abc' end
go
select case when s is not null then s else 'abc' end from t group by coalesce(s, 'abc')
go
select iif(s = 'A', 1, 0) from t group by case when s = 'a' then 1 else 0 end
go
select case when s = 'a' then 1 else 0 end from t group by iif(s = 'A', 1, 0)
go
select case s when 'A' then 1 else 0 end from t group by iif(s = 'A', 1, 0)
go
select iif(s = 'A', 1, 0) from t group by case s when 'A' then 1 else 0 end
go
select case when n = 1 then null else null end from t group by n
go
select n from t group by case when n = 1 then null else null end
go
select left(s, n) from t group by substring(s, 1, n)
go
select substring(s, 1, n) from t group by left(s, n)
go
select left(s, 2 + 1) from t group by substring(s, 1, 3)
go
select substring(s, 1, 3) from t group by left(s, 2 + 1)
go
select left(s, 2) from t group by substring(s, 1, 2.0)
go
select substring(s, 1, 2.0) from t group by left(s, 2)
go
select convert(varchar(10), d) from t group by convert(varchar(10), d, 0)
go
select convert(varchar(10), d, 0) from t group by convert(varchar(10), d)
go
select convert(varchar(10), d, null) from t group by cast(d as varchar(10))
go
select cast(d as varchar(10)) from t group by convert(varchar(10), d, null)
go
select convert(varchar(10), d, 100 + 20) from t group by convert(varchar(10), d, 120)
go
select convert(varchar(10), d, 120) from t group by convert(varchar(10), d, 100 + 20)
go
select try_convert(date, s, 120) from t group by try_cast(s as date)
go
select try_cast(s as date) from t group by try_convert(date, s, 120)
go
-- ## queries 18 a grouped query's page by a parameter
create table accounts (id int identity primary key, firm_id int, credit int); insert accounts values (6, 1), (6, 2), (1, 3), (2, 4), (null, 5), (9, 6)
go
exec sp_executesql N'SELECT COUNT(DISTINCT [accounts].[id]) AS [count_id], [accounts].[firm_id] AS [accounts_firm_id] FROM [accounts] GROUP BY [accounts].[firm_id] ORDER BY 1 DESC OFFSET 0 ROWS FETCH NEXT @0 ROWS ONLY', N'@0 int', @0 = 1
go
exec sp_executesql N'SELECT COUNT([accounts].[id]) AS [count_id], [accounts].[firm_id] AS [accounts_firm_id] FROM [accounts] GROUP BY [accounts].[firm_id] ORDER BY 1 DESC OFFSET 0 ROWS FETCH NEXT @0 ROWS ONLY', N'@0 int', @0 = 1
go
exec sp_executesql N'SELECT COUNT(DISTINCT [accounts].[id]) AS [count_id], [accounts].[firm_id] AS [accounts_firm_id] FROM [accounts] GROUP BY [accounts].[firm_id] ORDER BY 1 DESC OFFSET 0 ROWS FETCH NEXT @0 ROWS ONLY', N'@0 int', @0 = 3
go
SELECT COUNT(DISTINCT id) c, firm_id FROM accounts GROUP BY firm_id ORDER BY 1 DESC OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY
go
SELECT COUNT(DISTINCT id) c, firm_id FROM accounts GROUP BY firm_id ORDER BY 1 DESC OFFSET 2 ROWS
go
SELECT TOP (1) COUNT(DISTINCT id) c, firm_id FROM accounts GROUP BY firm_id ORDER BY 1 DESC
go
SELECT COUNT(DISTINCT id) c, firm_id FROM accounts GROUP BY firm_id ORDER BY c DESC OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY
go
SELECT SUM(credit) c, firm_id FROM accounts GROUP BY firm_id ORDER BY 1 DESC OFFSET 0 ROWS FETCH NEXT 1 ROWS ONLY
go
-- ## queries 19 ISNULL's second argument, unread
create table t (id int not null primary key, v int null, w int not null); insert t values (1, 2, 5), (2, 1, 6)
go
create table e (id int not null, v int null)
go
select isnull(id, cast('x' as int)) y from t
go
select isnull(id, 1/0) y from t
go
select isnull(v, 1/0) y from t
go
select isnull(w, 1/0) y from t
go
select isnull(id + 1, 1/0) y from t
go
select isnull(id + v, 1/0) y from t
go
select coalesce(id, 1/0) y from t
go
select coalesce(v, 1/0) y from t
go
select isnull(id, 1/0) y from e
go
select isnull(v, 1/0) y from e
go
select isnull(count(*), 1/0) y from t
go
select isnull(sum(id), 1/0) y from t
go
select id from t where isnull(id, 1/0) = 1
go
select id from t where isnull(w, 1/0) = 5
go
select id from t where isnull(v, 1/0) = 1
go
select isnull(t.id, 1/0) from e left join t on t.id = e.id
go
select isnull(t.id, 1/0) from t left join e on t.id = e.id
go
select isnull(e.id, 1/0) from t left join e on t.id = e.id
go
select isnull(1, 1/0) y from t
go
select isnull(null, 1/0) y from t
go
select isnull(x.id, 1/0) y from (select id from t) x
go
select isnull(nullif(id, 1), 1/0) y from t
go
select case when id is null then 1/0 else 1 end y from t
go
select case when id is not null then 1 else 1/0 end y from t
go
select iif(1 = 1, id, 1/0) y from t
go
update t set v = isnull(id, 1/0)
go
declare @v int = 5; select isnull(@v, 1/0) y from t
go
declare @v int = 5; select isnull(@v, 1/0) y
go
select isnull(getdate(), cast('x' as datetime)) y from e
go
select isnull(rtrim(s), cast('x' as int)) y from (select cast(id as varchar(5)) s from t) q
go
-- ## queries 20 the same over expressions and in writes
create table t (id int not null primary key, v int null, w int not null); insert t values (1, 2, 5), (2, 1, 6)
go
select isnull(sum(v), 1/0) y from t
go
select isnull(max(v) + 1, 1/0) y from t group by w
go
select isnull(row_number() over (order by id), 1/0) y from t
go
select isnull(sum(v) over (), 1/0) y from t
go
select isnull(v, isnull(id, 1/0)) y from t
go
select isnull(isnull(v, id), 1/0) y from t
go
select isnull(cast(id as varchar(5)), cast(1/0 as varchar(5))) y from t
go
select isnull(-id, 1/0) y from t
go
select isnull(abs(id), 1/0) y from t
go
select isnull(case when id = 1 then 1 else 2 end, 1/0) y from t
go
select isnull(coalesce(v, 1), 1/0) y from t
go
select isnull('a' + 'b', cast(1/0 as varchar(5))) y from t
go
declare @v int; select isnull(@v, 1/0) y from t
go
select isnull(@@rowcount, 1/0) y from t
go
select isnull((select max(id) from t), 1/0) y from t
go
update t set v = isnull(w, 1/0) where isnull(id, 1/0) = 1
go
update t set v = isnull(v, 1/0) where id = 99
go
delete t where isnull(id, 1/0) = 9
go
select id from t order by isnull(id, 1/0)
go
select a.id from t a join t b on isnull(a.id, 1/0) = b.id
go
insert t (id, v, w) select isnull(id, 1/0) + 10, 1, 1 from t
go
select isnull(v, 1/0) y from t where 1 = 0
go
select isnull(v, 0) y, id from t
go
-- ## queries 21 the same over aggregates and functions
create table t (id int not null primary key, v int null, w int not null); insert t values (1, 2, 5), (2, 1, 6)
go
select isnull(max(v), 1/0) y from t group by w
go
select isnull(max(id), 1/0) y from t group by w
go
select isnull(count(*), 1/0) y from t group by w
go
select isnull(w, 1/0) y from t group by w
go
select isnull(max(v) + 1, 1/0) y from t
go
select isnull(sum(v), 1/0) + 1 y from t
go
select isnull(max(v), 1/0) y from t having max(v) > 0
go
select isnull(count(*) over (), 1/0) y from t
go
select isnull(rank() over (order by v), 1/0) y from t
go
select isnull(isnull(id, v), 1/0) y from t
go
select isnull(iif(id = 1, 1, 2), 1/0) y from t
go
select isnull(nullif(id, 5), 1/0) y from t
go
select isnull(convert(varchar(9), id), cast(1/0 as varchar)) y from t
go
select isnull(id * 2, 1/0) y from t
go
select isnull(len('abc'), 1/0) y from t
go
select isnull(newid(), cast('x' as uniqueidentifier)) y from t where id = 0
go
select isnull(user_name(), cast(1/0 as sysname)) y from t
go
select isnull(choose(id, 1, 2), 1/0) y from t
go
select isnull(max(v), 1/0) y from t where id = 99
go
-- ## queries 22 the same over a variable and a column
create table t (id int not null primary key, v int null, w int not null); insert t values (1, 2, 5), (2, 1, 6)
go
declare @v int; select isnull(@v, v), isnull(@v, v + 0), isnull(null, v), isnull(@v, (select max(id) from t)) from t
go
declare @v int = 3; select isnull(@v, v + 1/0), isnull(@v, v) from t
go
declare @v int; select isnull(@v, v + 1/0) from t
go
declare @v int; select isnull(@v, v + 1/0) from t where id = 99 and w = 1
go
declare @v int; select v from t where id = isnull(@v, id) and v = isnull(@v, v)
go
select isnull(1/0, v) from t
go
select isnull(1/0, v) from t where w = 99
go
declare @v int; update t set v = isnull(@v, v), w = isnull(@v, w)
go
declare @v int = 7; update t set v = isnull(@v, v) where id = isnull(@v, 1)
go
declare @v int; select isnull(isnull(@v, id), 1/0) from t
go
declare @v int; select isnull(@v, isnull(v, 1/0)) from t
go
declare @v int; select isnull(@v, isnull(w, 1/0)) from t
go
declare @v int = 3; select isnull(@v, isnull(v, 1/0)) from t
go
-- ## queries 23 ISNULL over functions, and no rows
create table e (a int not null, b int null); create table t (a int not null, b int null); insert t values (1, null), (2, 5)
go
select isnull(sqrt(-1), 1) from e
go
select isnull(1/0, sqrt(4)) from e
go
update e set b = isnull(1/0, sqrt(1))
go
select isnull(convert(int,'x'), sqrt(1)) from e
go
declare @r int; set @r = (select isnull(1/0, rand()) from e)
go
declare @v int; select isnull(@v, sqrt(-1)) from e
go
declare @v int = 1; select isnull(@v, sqrt(-1)) from e
go
declare @v int; select isnull(@v, power(2, 40)) from e
go
declare @v int = 1; select isnull(@v, power(2, 40)) from t
go
select isnull(pi(), 1/0) from t
go
select isnull(datepart(year, getdate()) * 0, 1/0) from t
go
select isnull(sign(-3), 1/0), isnull(floor(2.5), 1/0), isnull(round(2.5, 0), 1/0) from t
go
select isnull(exp(1000), 1) from e
go
select isnull(log(0), 1) from e
go
select a from e order by isnull(1/0, sqrt(1))
go
select a from e where isnull(1/0, sqrt(1)) = 1
go
select a from e where a = isnull(sqrt(-1), 1)
go
select isnull(cast(null as int), sqrt(-1)) from e
go
select isnull(nullif(1, 1), 1/0) from e
go
select isnull(nullif(1, 2), 1/0) from e
go
select isnull(case when 1 = 1 then null else 1 end, 1/0) from e
go
select isnull(case when 1 = 1 then 3 else 1 end, 1/0) from t
go
select isnull(coalesce(null, 3), 1/0) from t
go
select isnull(object_id('e'), 1/0) * 0 from t
go
select isnull(object_id('nosuch'), 1/0) from e
go
select isnull(@@rowcount, 1/0) * 0 from t
go
select isnull(rand(1), 1/0) from t
go
select isnull(rand(1/0), 1) from e
go
create sequence sq start with 1
go
select isnull(next value for sq, 1) from t
go
select isnull(newid(), cast('z' as uniqueidentifier)) from e
go
declare @x int = 1; select isnull(@x + rand(), 1/0) from e
go
select isnull(rand(1), 1/0) from e
go
select isnull(rand(), 1/0) * 0 from t
go
select isnull(newid(), cast('z' as uniqueidentifier)) from t where a = 99
go
create table o (v int, w int)
go
insert t (a) output inserted.a, inserted.a into o (v, v) values (9)
go
