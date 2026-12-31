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

