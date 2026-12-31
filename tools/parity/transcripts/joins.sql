-- ## joins 1
create table t (id int primary key, g int, v int, s varchar(9)); insert t select value, value % 3, value % 7, concat('s', value % 3) from generate_series(1, 30)
go
create sequence sq
go
create function tm (@x int, @s varchar(9)) returns @r table (a int, b varchar(20)) as begin insert @r select id, concat(@s, id) from t where g = @x and id < 10; if @x = 1 insert @r values (null, null); return end
go
create function ti (@x int) returns table as return select top 2 id a, v b from t where g = @x order by id
go
select t.id, x.a, x.b from t cross apply dbo.tm(t.g, t.s) x where t.id < 8 order by 1, 2
go
select t.id, x.a, x.b from t outer apply dbo.tm(nullif(t.g, 2), t.s) x where t.id < 8 order by 1, 2
go
select t.id, x.a, x.b from t cross apply dbo.ti(t.g) x order by 1, 2
go
select top 5 t.id, x.a from t cross apply dbo.ti(t.g) x order by t.id, x.a
go
select t.id, x.n from t cross apply (select count(*) n from t u where u.v > t.g) x order by 1
go
select t.id, x.c from t outer apply (select max(u.id) c from t u where u.s = t.s and u.v < t.v) x order by 1
go
select t.id, x.n, y.n from t cross apply (select count(*) n from t u where u.v > t.g) x cross apply (select count(*) n from t w where w.v > x.n - 20) y order by 1
go
select id from t where exists (select 1 from t u where u.v > t.g * 3) order by 1
go
select id from t where not exists (select 1 from t u where u.v > t.g * 3) order by 1
go
select id from t where v in (select u.v from t u where u.g < t.g) order by 1
go
select id from t where v not in (select u.v from t u where u.g < t.g) order by 1
go
select id from t where nullif(v, 3) not in (select nullif(u.v, 5) from t u where u.g < t.g) order by 1
go
select id, case when nullif(v, 3) in (select nullif(u.v, 5) from t u where u.g < t.g) then 1 when nullif(v, 3) not in (select nullif(u.v, 5) from t u where u.g < t.g) then 0 end from t order by 1
go
select id from t where s in (select upper(u.s) from t u where u.g <= t.g) order by 1
go
select id from t where s = any (select u.s from t u where u.g > t.g) order by 1
go
with r as (select 1 n, 0 g union all select n + 1, (n + 1) % 3 from r where n < 9) select r.n, x.a from r cross apply dbo.ti(r.g) x order by 1, 2
go
with r as (select id, g, 1 l from t where id < 3 union all select x.a, x.b % 3, r.l + 1 from r cross apply dbo.ti(r.g) x where r.l < 4) select l, count(*), sum(id) from r group by l order by l
go
with r as (select id, g, 1 l from t where id < 3 union all select x.id, x.g, r.l + 1 from r cross apply (select top 2 u.id, u.g from t u where u.g = r.g order by u.id) x where r.l < 4) select l, count(*), sum(id) from r group by l order by l
go
update t set v = x.b from t cross apply dbo.ti(t.g) x where x.a < 3; select id, v from t order by id
go
delete t from t cross apply (select max(u.id) m from t u where u.g = t.g) x where t.id = x.m; select count(*), sum(id) from t
go
insert t select t.id + 100, x.a, 0, 'n' from t cross apply dbo.ti(t.g) x where x.a = 3; select count(*), sum(id) from t
go
set transaction isolation level serializable; begin tran; select count(*) from t cross apply dbo.tm(t.g, t.s) x; commit
go
declare c cursor for select t.id, x.a from t cross apply dbo.ti(t.g) x order by 1, 2; open c; fetch c; fetch c; fetch c; close c; deallocate c
go
select t.id, x.value from t cross apply string_split(t.s, 's') x where t.id < 5 order by 1, 2
go
select t.id, x.[key], x.value from t cross apply openjson(concat('[', t.g, ',', t.v, ']')) x where t.id < 5 order by 1, 2
go
select t.id, x.g from t cross apply (select t.g union all select u.g from t u where u.id = t.g) x where t.id < 6 order by 1, 2
go
select t.id, x.d from t cross apply (select cast(sysdatetime() as date) d) x where x.d < '2000-01-01'
go
select t.id, x.r from t cross apply (select 1 / (t.g - 1) r) x where t.g <> 1 order by 1
go
select t.id, x.r from t cross apply (select top 1 1 / (u.g - 1) r from t u where u.g = t.g) x order by 1
go

-- ## joins 2
select t.i, c.* from (values (1, 'ab'), (2, null), (3, 'cd'), (4, ''), (5, 'ef')) t(i, v) cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 1, enable_chunk_set_id = 1) c order by t.i, c.chunk_order
go
select t.i, c.* from (values (1, 'ab'), (2, null), (3, 'cd'), (4, ''), (5, 'ef')) t(i, v) outer apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 1, enable_chunk_set_id = 1) c order by t.i, c.chunk_order
go
select a.chunk_set_id, b.chunk_set_id from ai_generate_chunks(source = 'ab', chunk_type = fixed, chunk_size = 2, enable_chunk_set_id = 1) a cross join ai_generate_chunks(source = 'cd', chunk_type = fixed, chunk_size = 1, enable_chunk_set_id = 1) b
go
select t.i, (select max(chunk_set_id) from ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 1, enable_chunk_set_id = 1)) from (values (1, 'ab'), (2, 'x'), (3, 'cd')) t(i, v)
go
select c.chunk from ai_generate_chunks(source = 'ab', chunk_type = fixed, chunk_size = 2) as c where c.chunk = 'ab'
go
select chunk from ai_generate_chunks(source = 'ab', chunk_type = fixed, chunk_size = 2) with (nolock)
go
create function zz_chunk (@s nvarchar(max)) returns table as return select chunk, chunk_order from ai_generate_chunks(source = @s, chunk_type = fixed, chunk_size = 2)
go
select * from zz_chunk(N'hello')
go
create view zz_chv as select t.i, c.chunk from (values (1, 'abc')) t(i, v) cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = 2) c
go
select * from zz_chv
go
select name, type_name(user_type_id), max_length, is_nullable from sys.columns where object_id in (object_id('zz_chv'), object_id('zz_chunk')) order by object_id, column_id
go
drop view zz_chv; drop function zz_chunk
go
declare @p varchar(20) = 'abcdef'; select chunk from ai_generate_chunks(source = upper(@p), chunk_type = fixed, chunk_size = len(@p) / 2)
go
select chunk from ai_generate_chunks(source = nosuch, chunk_type = fixed, chunk_size = 2)
go
select t.v, c.chunk from (values ('abcd', 2), ('abcd', 3)) t(v, n) cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = t.n) c
go
select t.v, c.chunk from (values ('abcd', 2), ('abcd', 0)) t(v, n) cross apply ai_generate_chunks(source = t.v, chunk_type = fixed, chunk_size = t.n) c
go
declare @o float = 10; select chunk from ai_generate_chunks(source = 'ab', chunk_type = fixed, chunk_size = 2, overlap = @o)
go
declare @o varchar(3) = '10'; select chunk from ai_generate_chunks(source = 'ab', chunk_type = fixed, chunk_size = 2, overlap = @o)
go

-- ## joins 3
select p, databaseproperty(db_name(), p), sql_variant_property(databaseproperty(db_name(), p), 'BaseType') from (values ('IsAnsiNullDefault'), ('IsAnsiNullsEnabled'), ('IsAnsiWarningsEnabled'), ('IsAutoClose'), ('IsAutoCreateStatistics'), ('IsAutoShrink'), ('IsAutoUpdateStatistics'), ('IsBulkCopy'), ('IsCloseCursorsOnCommitEnabled'), ('IsDboOnly'), ('IsDetached'), ('IsEmergencyMode'), ('IsFulltextEnabled'), ('IsInLoad'), ('IsInRecovery'), ('IsInStandBy'), ('IsLocalCursorsDefault'), ('IsNotRecovered'), ('IsNullConcat'), ('IsOffline'), ('IsParameterizationForced'), ('IsQuotedIdentifiersEnabled'), ('IsReadOnly'), ('IsRecursiveTriggersEnabled'), ('IsShutDown'), ('IsSingleUser'), ('IsSuspect'), ('IsTruncLog'), ('Version'), ('Collation'), ('Recovery'), ('Status'), ('Updateability'), ('UserAccess'), ('isautoclose'), ('nosuch'), ('IsAnsiPaddingEnabled'), ('IsArithmeticAbortEnabled'), ('IsNumericRoundAbortEnabled'), ('IsTornPageDetectionEnabled'), ('SQLSortOrder'), ('IsPublished'), ('IsSubscribed'), ('IsMergePublished'), ('IsSyncWithBackup'), ('ComparisonStyle'), ('LCID')) v(p)
go
select databaseproperty('nosuchdb', 'IsAutoClose'), databaseproperty(null, 'IsAutoClose'), databaseproperty(db_name(), null), databaseproperty('tempdb', 'Version'), databaseproperty('master', 'IsTruncLog'), databaseproperty('tempdb', 'IsTruncLog')
go
select databaseproperty(db_name())
go
select databaseproperty(db_name(), 'Version', 1)
go
select databaseproperty(1, 'Version')
go
select databaseproperty(N'TEMPDB', N'isreadonly') as x into #x
go
select c.name, t.name, c.max_length, c.is_nullable from tempdb.sys.columns c join sys.types t on t.user_type_id = c.user_type_id where object_id = object_id('tempdb..#x')
go
select databaseproperty('tempdb ', ' IsReadOnly'), databaseproperty('tempdb', 'IsReadOnly ')
go

-- ## joins 4
create table t (s varchar(20), i int); insert t values ('abc', null)
go
with x as (select s, null n from t) select count(*) from x where s = n
go
with x as (select s, cast(null as int) n from t) select case when s = n then 1 else 2 end from x
go
select case when t.s = x.n then 1 else 2 end from t cross join (select null n union all select null) x
go
select case when t.s = x.n then 1 else 2 end from t cross join (select cast(null as int) n union all select null) x
go
select case when t.s = x.n then 1 else 2 end from t cross join (values (null)) x(n)
go
select case when t.s = x.n then 1 else 2 end from t cross join (values (null), (cast(null as int))) x(n)
go
select count(*) from t join (select null n) x on t.s = x.n
go
select case when t.s = x.n then 1 else 2 end from t left join (select 1 n where 1 = 0) x on 1 = 1
go
select case when t.s = x.n then 1 else 2 end from t left join (select 1 n) x on 1 = 0
go
select case when s = (select null) then 1 else 2 end from t
go
select case when s = (select i from t) then 1 else 2 end from t
go
select case when s = (select i from t where 1 = 0) then 1 else 2 end from t
go
create view v as select s, null n from t
go
select count(*) from v where s = n
go
select case when s = n then 1 else 2 end from v
go
select s + n from v
go
select s + null, s + i from t
go
select s + cast(null as int) from t
go
select s - null from t
go
select s - cast(null as int) from t
go
select s - i from t
go
select i + s from t
go
select s + (select null) from t
go
declare @i int; select s + @i from t
go
select sum(case when s = i then 1 end) from t
go
select max(i) from t having max(i) = max(s)
go
select count(*) from t a left join t b on a.s = b.i
go
select count(*) from t a join t b on a.s = b.i
go

-- ## joins 5
create table c (cid int primary key, g int, u int not null unique, x xml, nt ntext, j json, ge geography); create table o (oid int primary key, cid int); create table h (cid int, x xml); create table k2 (a int, b int, x xml, primary key (a, b)); insert c values (1, 1, 1, '<a/>', N'n', '{"a":1}', geography::Point(1, 1, 4326)), (2, 1, 2, '<a/>', N'n', '{"a":1}', null); insert o values (10, 1), (11, 1), (12, 2); insert h values (1, '<a/>'); insert k2 values (1, 1, '<a/>')
go
select c.cid, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.x, o.oid, c.cid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.u, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.cid, c.nt, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.cid, c.j, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select h.cid, h.x, o.oid from h join o on o.cid = h.cid order by o.oid for json auto
go
select k2.a, k2.x, o.oid from k2 join o on o.cid = k2.a order by o.oid for json auto
go
select k2.a, k2.b, k2.x, o.oid from k2 join o on o.cid = k2.a order by o.oid for json auto
go
select c.cid as q, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid + 0 as cid, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select d.cid, d.x, o.oid from (select cid, x from c) d join o on o.cid = d.cid order by o.oid for json auto
go
select c.cid, convert(xml, '<z/>') as z, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.ge, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go

-- ## joins 6
create table c (cid int primary key, g int, x xml); create table o (oid int primary key, cid int); create table h (cid int not null unique, g int); insert c values (1, 1, '<a/>'), (2, 1, '<a/>'); insert o values (10, 1), (11, 1), (12, 2); insert h values (1, 1), (2, 1)
go
select c.cid, o.oid * 2 as w, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, o.oid * 2 as w, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select h.cid, o.oid * 2 as w, o.oid from h join o on o.cid = h.cid order by o.oid for json auto
go
select c.cid, o.oid * 2 as w, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.cid, o.oid * 2 as w, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid, d.g, d.cid as z, o.oid from c join c d on d.cid <= c.cid join o on o.cid = c.cid order by c.cid, d.cid, o.oid for json auto
go
select c.cid, c.g, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go

-- ## joins 7
create table a (id int not null primary key, n int); create table u (id int not null primary key, n int)
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = a.id and (b.id = @s or b.n = 1)
go

-- ## joins 8
create table a (id int, n int); create table u (id int not null unique, n int); create table p (id int not null primary key, n int); create table w (id int unique, n int); create table ah (id int not null primary key); insert ah values (1)
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join u b on b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join p b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join p b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join p b on b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join w b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select count(*) from a left join w b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select * from a left join u b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select * from a left join p b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select * from ah a left join p b on b.id = a.id and b.id = @s
go
declare @s varchar(9) = 'abc'; select * from ah a left join p b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select * from a left join p b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select a.id from a left join p b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select a.id from a left join p b on b.id = a.id and b.n = @s where b.n is null
go
declare @s varchar(9) = 'abc'; select a.id from a left join p b on b.id = a.id and b.n = @s order by b.n
go
declare @s varchar(9) = 'abc'; select a.id from ah a left join p b on b.id = a.id and b.n = @s
go
declare @s varchar(9) = 'abc'; select a.id from a left join p b on b.id = a.id and a.n = @s
go
declare @s varchar(9) = 'abc'; select a.id from a left join p b on b.id = a.id and @s = 5
go

-- ## joins 9
create table a (id int primary key, bid int, n int); create table b (id int primary key, ix int, v int, cid int); create table c (id int primary key, w int); insert a values (1, 1, 1), (2, 2, 2), (3, null, 3), (4, 9, 4); insert b values (1, 1, 10, 1), (2, 2, 20, 9), (3, 2, 30, null); insert c values (1, 100)
go
select a.id from a left join b on b.id = a.bid order by a.id; select a.id, b.v from a left join b on b.id = a.bid order by a.id; select count(*) from a left join b on b.ix = a.bid; select distinct a.id from a left join b on b.ix = a.bid order by a.id; select max(a.n), min(a.id) from a left join b on b.ix = a.bid
go
select count(*), max(a.n) from a left join b on b.ix = a.bid; select sum(a.n) from a left join b on b.ix = a.bid; select a.bid, max(a.n) from a left join b on b.ix = a.bid group by a.bid order by 1; select a.bid, count(*) from a left join b on b.ix = a.bid group by a.bid order by 1
go
select a.id, c.w from a left join b on b.id = a.bid left join c on c.id = b.cid order by a.id; select a.id from a left join b on b.id = a.bid left join c on c.id = b.cid order by a.id; select a.id, b.v from a left join b on b.id = a.bid left join c on c.id = b.cid order by a.id; select a.id, c.w from a left join b on b.id = a.bid left join c on c.id = a.bid order by a.id
go
select a.id from b right join a on b.id = a.bid order by a.id; select a.id, c.w from b right join a on b.id = a.bid left join c on c.id = a.id order by a.id; select a.id from b right join a on b.ix = a.bid order by a.id; select b.id from b right join a on b.id = a.bid order by b.id
go
select a.id from a outer apply (select top 1 v from b where b.ix = a.bid order by v) d order by a.id; select a.id from a outer apply (select v from b where b.ix = a.bid) d order by a.id; select a.id, d.v from a outer apply (select top 1 v from b where b.ix = a.bid order by v) d order by a.id; select a.id from a cross apply (select count(*) n from b where b.ix = a.bid) d order by a.id; select a.id from a cross apply (select max(v) m from b where b.ix = a.bid having max(v) > 0) d order by a.id; select a.id from a cross apply (select 1 x where a.id > 2) d order by a.id
go
select a.id from a where exists (select * from b left join c on c.id = b.cid where b.id = a.bid) order by a.id; select a.id from a where exists (select c.w from b left join c on c.id = b.cid where b.id = a.bid and c.w > 0) order by a.id; select a.id from a where not exists (select 1 from b left join c on c.w = b.cid where b.id = a.bid) order by a.id
go
create view v as select a.id, a.n, b.v, c.w from a left join b on b.id = a.bid left join c on c.id = b.cid
go
select id from v order by id; select id, w from v order by id; select count(*) from v; select id from v where v = 10; select id from v where n > 1 order by v desc; select x.id from v x join v y on y.id = x.id where y.w is null order by x.id
go
with q as (select id, v, w from v) select id from q order by id
go
with q as (select id, v from v) select q.id, r.v from q join q r on r.id = q.id order by q.id
go
update a set n = n + 1 from a left join b on b.ix = a.bid; select id, n from a order by id
go
update a set n = b.v output inserted.id, inserted.n, b.id from a left join b on b.id = a.bid
go
update a set n = 1 output inserted.id, b.v from a left join b on b.id = a.bid
go
delete a output deleted.id from a left join b on b.id = a.bid left join c on c.id = b.cid where a.id > 3; select count(*) from a
go
delete a from b left join a on a.bid = b.id where b.id = 2; select id from a order by id
go
select a.id, row_number() over (order by a.id) from a left join b on b.id = a.bid order by 1; select a.id, count(*) over () from a left join b on b.ix = a.bid order by 1
go
select a.id from a left join b on b.id = a.bid where b.id is null order by a.id; select a.id from a left join b on b.id = a.bid and b.v > 5 order by a.id; select a.id from a left join b on b.id = a.bid and 1 = 0 order by a.id
go
select top 3 a.id from a left join b on b.ix = a.bid order by a.id; select a.id from a left join b on b.id = a.bid order by a.id offset 1 rows fetch next 1 rows only; select distinct top 2 a.n from a left join b on b.ix = a.bid order by a.n
go
declare @s varchar(9) = 'abc'; select count(*) from a left join b on b.id = a.bid and b.v = @s
go
declare @s varchar(9) = 'abc'; select a.id, b.v from a left join b on b.id = a.bid and b.v = @s
go
select a.id from a left join b on b.id = a.bid for json auto
go
select a.id from a left join b on b.id = a.bid for xml auto
go
select a.id into #q from a left join b on b.id = a.bid; select count(*) from #q
go
select a.id from a left join (select ix, count(*) n from b group by ix) d on d.ix = a.bid order by a.id; select a.id from a left join (select distinct ix from b) d on d.ix = a.bid order by a.id; select a.id from a left join (select ix from b) d on d.ix = a.bid order by a.id; select a.id from a left join (select id, 1/0 z from b) d on d.id = a.bid order by a.id
go
create table t (id int primary key, bid int, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)) with (system_versioning = on); insert t (id, bid) values (1, 1); update t set bid = 2; update t set bid = 3
go
select count(*) from a left join t for system_time all x on x.id = a.id where a.id = 1
go

-- ## joins 10
create table z0 (y int not null unique, z int not null unique)
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z0') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z0', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z0', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z1 (x int not null, y int not null, constraint ua_1 unique (y), constraint ub_1 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z1') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z1', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z1', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z2 (x int not null, y int not null, constraint ub_2 unique (y), constraint ua_2 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z2') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z2', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z2', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z3 (x int not null, y int not null, constraint p_3 primary key nonclustered (y), constraint u_3 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z3') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z3', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z3', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z4 (x int not null, y int not null, constraint u_4 unique (x), constraint p_4 primary key nonclustered (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z4') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z4', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z4', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z5 (x int not null, y int not null, constraint p_5 primary key (y), constraint u_5 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z5') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z5', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z5', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z6 (x int not null, y int not null, constraint p_6 primary key nonclustered (y), constraint u_6 unique clustered (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z6') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z6', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z6', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z7 (x int null, y int not null, constraint p_7 primary key nonclustered (y), constraint u_7 unique clustered (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z7') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z7', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z7', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z8 (x int not null, y int not null, w int not null, constraint a_8 unique (x, y), constraint b_8 unique (w))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z8') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z8', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z8', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z9 (x int not null, y int not null, w int not null, constraint a_9 unique (w), constraint b_9 unique (x, y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z9') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z9', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z9', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z10 (x int null, y int not null, constraint a_10 unique (x), constraint b_10 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z10') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z10', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z10', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z11 (x int null, y int not null, constraint a_11 unique (y), constraint b_11 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z11') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z11', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z11', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z12 (x int null, y int null, constraint a_12 unique (y), constraint b_12 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z12') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z12', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z12', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z13 (x bigint not null, y tinyint not null, constraint a_13 unique (y), constraint b_13 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z13') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z13', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z13', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z14 (x tinyint not null, y bigint not null, constraint a_14 unique (y), constraint b_14 unique (x))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z14') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z14', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z14', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z15 (x int not null, y int not null, index i1 unique (x), constraint b_15 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z15') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z15', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z15', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z16 (x int not null, y int not null, index i1 unique (x), index i2 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z16') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z16', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z16', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z17 (x int not null, y int not null, index i1 unique clustered (x), index i2 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z17') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z17', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z17', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z18 (x int not null, y int not null, index i1 clustered (x), constraint i2_18 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z18') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z18', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z18', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z19 (x int not null, y int not null, index i1 clustered (x), constraint i2_19 primary key nonclustered (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z19') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z19', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z19', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z20 (x int not null, y int not null, w rowversion, index i1 unique (x), constraint i2_20 primary key nonclustered (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z20') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z20', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z20', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z21 (x int null, y int null, z as concat(x, 'a'), constraint a_21 unique (x), constraint b_21 unique (z))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z21') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z21', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z21', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z22 (x int null, y int not null, index i1 unique (x), constraint b_22 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z22') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z22', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z22', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go
create table z23 (x int not null, y int null, index i1 unique (x), constraint b_23 unique (y))
go
select concat(i.index_id, ':', c.name, case when is_primary_key = 1 then ' P' else '' end, case when i.type = 1 then ' C' else '' end) from sys.indexes i join sys.index_columns k on k.object_id = i.object_id and k.index_id = i.index_id join sys.columns c on c.object_id = k.object_id and c.column_id = k.column_id where i.object_id = object_id('z23') order by i.index_id, k.key_ordinal; select concat('B ', name) from sys.dm_exec_describe_first_result_set(N'select * from z23', null, 1) where is_part_of_unique_key = 1 order by column_ordinal; select concat('C ', name) from sys.dm_exec_describe_first_result_set(N'select * from z23', null, 2) where is_part_of_unique_key = 1 order by column_ordinal
go

-- ## joins 11
create table p (id int identity(10, 5) not null primary key, a int); create table q (qid int identity primary key, b int)
go
create function f1 (@x int) returns table as return select @x + 1 y
go
create function f2 (@x int) returns table as return select b from q where qid = @x
go
create function f3 (@x int) returns @r table (y int) as begin insert @r values (1); return end
go
create view v01 as select p.id from p cross apply (select 1 one) c
go
create view v02 as select p.id from p cross apply (select b from q where qid = p.id) c
go
create view v03 as select p.id from p cross apply (values (1), (2)) c(x)
go
create view v04 as select p.id from p cross apply string_split('a,b', ',') c
go
create view v05 as select p.id from p cross apply (select max(b) m from q) c
go
create view v06 as select p.id from p outer apply (select 1 one) c
go
create view v07 as select p.id from p cross join (select 1 one) c
go
create view v08 as select p.id from p cross apply f1(p.a) c
go
create view v09 as select p.id from p cross apply f2(p.a) c
go
create view v10 as select p.id from p cross apply f3(p.a) c
go
create view v11 as select p.id from p cross apply (select p.a + 1 z) c
go
create view v12 as select p.id, c.z from p cross apply (select p.a + 1 z) c
go
create view v13 as select p.id from p cross apply (select top 1 b from q) c
go
create view v14 as select p.id from p outer apply (select b from q where qid = p.id) c
go
create view v15 as select p.id from p cross apply openjson('[1]') c
go
create view v16 as select p.id from p cross apply (select 1 one where 1 = 1) c
go
create view v17 as select p.id from p cross apply (select 1 one union all select 2) c
go
create view v18 as select p.id from p, (select 1 x) c
go
create view v20 as select p.id from p join q on q.qid = p.id
go
create view v21 as select q.qid as id from p cross apply (select 1 one) c cross join q
go
create view v22 as select d.id from (select id from p) d cross apply (select 1 one) c
go
create view v23 as select p.id from (values (1)) c(x) cross join p
go
create view v24 as select p.id from p cross apply (select 1 one from sys.objects where object_id = 1) c
go
create view v25 as select p.id from p left join (select 1 one) c on c.one = p.a
go
create view v26 as select p.id from p join (values (1), (2)) c(x) on c.x = p.a
go
create view v27 as select p.id from p full join (values (1), (2)) c(x) on c.x = p.a
go
create view v28 as select p.id from p cross apply generate_series(1, 2) c
go
create view v29 as select p.id from (select 1 x) c left join p on p.a = c.x
go
create view v30 as with c as (select 1 x) select p.id from p cross join c
go
select o.name, c.is_identity from sys.columns c join sys.views o on o.object_id = c.object_id where c.name = 'id' order by o.name
go
select p.id into iv01 from p cross apply (select 1 one) c
go
select p.id into iv02 from p cross apply (select b from q where qid = p.id) c
go
select p.id into iv03 from p cross apply (values (1), (2)) c(x)
go
select p.id into iv04 from p cross apply string_split('a,b', ',') c
go
select p.id into iv05 from p cross apply (select max(b) m from q) c
go
select p.id into iv06 from p outer apply (select 1 one) c
go
select p.id into iv07 from p cross join (select 1 one) c
go
select p.id into iv08 from p cross apply f1(p.a) c
go
select p.id into iv09 from p cross apply f2(p.a) c
go
select p.id into iv10 from p cross apply f3(p.a) c
go
select p.id into iv11 from p cross apply (select p.a + 1 z) c
go
select p.id, c.z into iv12 from p cross apply (select p.a + 1 z) c
go
select p.id into iv13 from p cross apply (select top 1 b from q) c
go
select p.id into iv14 from p outer apply (select b from q where qid = p.id) c
go
select p.id into iv15 from p cross apply openjson('[1]') c
go
select p.id into iv16 from p cross apply (select 1 one where 1 = 1) c
go
select p.id into iv17 from p cross apply (select 1 one union all select 2) c
go
select p.id into iv18 from p, (select 1 x) c
go
select p.id into iv20 from p join q on q.qid = p.id
go
select q.qid as id into iv21 from p cross apply (select 1 one) c cross join q
go
select d.id into iv22 from (select id from p) d cross apply (select 1 one) c
go
select p.id into iv23 from (values (1)) c(x) cross join p
go
select p.id into iv24 from p cross apply (select 1 one from sys.objects where object_id = 1) c
go
select p.id into iv25 from p left join (select 1 one) c on c.one = p.a
go
select p.id into iv26 from p join (values (1), (2)) c(x) on c.x = p.a
go
select p.id into iv27 from p full join (values (1), (2)) c(x) on c.x = p.a
go
select p.id into iv28 from p cross apply generate_series(1, 2) c
go
select p.id into iv29 from (select 1 x) c left join p on p.a = c.x
go
with c as (select 1 x) select p.id into iv30 from p cross join c
go
select o.name, c.is_identity from sys.columns c join sys.tables o on o.object_id = c.object_id where c.name = 'id' and o.name like 'iv%' order by o.name
go

-- ## joins 12
create table t (id int primary key, doc nvarchar(max), kind varchar(9), s varchar(50)); insert t values (1, N'[1,"x",{"a":5},[2]]', 'json', '1,2,x'), (2, N'not json', 'text', 'a,b'), (3, N'{"a":{"b":7},"c":1}', 'json', '5,6'), (4, null, 'json', null); create table n (k int primary key, v varchar(9)); insert n values (1, 'one'), (5, 'five'), (7, 'seven')
go
select t.id, o.[key] from t cross apply openjson(t.doc) o where isjson(t.doc) = 1 order by 1, 2
go
select t.id, o.[key] from t outer apply openjson(t.doc) o where isjson(t.doc) = 1 order by 1, 2
go
select t.id, count(*) c from t cross apply openjson(t.doc) o where isjson(t.doc) = 1 group by t.id order by 1
go
select t.id, o.[key] from t cross apply openjson(t.doc) o where t.kind = 'json' and o.type = 2 order by 1, 2
go
select t.id, o.[key] from t cross apply openjson(t.doc) o where t.id <> 2 and o.type = 2 order by 1, 2
go
select t.id, n.v from t cross apply openjson(t.doc) o join n on n.k = o.value where t.id <> 2 and o.type = 2 order by 1, 2
go
select t.id, n.v from t cross apply openjson(t.doc) o left join n on n.k = o.value where t.id <> 2 and o.type = 2 order by 1, 2
go
select t.id, n.v from t cross apply openjson(t.doc) o join n on n.k = o.value where t.id <> 2 and isnumeric(o.value) = 1 order by 1, 2
go
select t.id, n.v from t cross apply openjson(t.doc) o, n where t.id <> 2 and n.k = o.value and o.type = 2 order by 1, 2
go
select t.id, x.value from t cross apply string_split(t.s, ',') x join n on n.k = x.value where isnumeric(x.value) = 1 order by 1, 2
go
select t.id, x.value from t cross apply string_split(t.s, ',') x where isnumeric(x.value) = 1 and cast(x.value as int) > 1 order by 1, 2
go
select t.id, x.value from t cross apply string_split(t.s, ',') x where cast(x.value as int) > 1 and isnumeric(x.value) = 1 order by 1, 2
go
select t.id, i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and o.type > 3 order by 1, 2
go
select t.id, i.value from t cross apply openjson(t.doc) o outer apply openjson(o.value) i where t.id <> 2 and o.type in (4, 5) order by 1, 2
go
select t.id, i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and (o.type = 4 or o.type = 5) order by 1, 2
go
select t.id, i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and i.type = 2 and o.type >= 4 order by 1, 2
go
select t.id, i.value from t cross apply (select value, type from openjson(t.doc)) o cross apply openjson(o.value) i where t.id <> 2 and o.type >= 4 order by 1, 2
go
select t.id, i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and o.type >= t.id order by 1, 2
go
update t set s = i.value from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and o.type = 4
go
delete t from t cross apply openjson(t.doc) o cross apply openjson(o.value) i where t.id <> 2 and o.type = 5 and i.value = '7'
go
select id, s from t order by id
go
select t.id from t where exists (select 1 from openjson(t.doc) o cross apply openjson(o.value) i where o.type >= 4) and t.id = 1
go
select t.id from t cross apply (select top 1 o.value from openjson(t.doc) o where isjson(t.doc) = 1) q where t.id > 0 order by 1
go
select t.id, o.[key] from t cross apply openjson(t.doc) o right join n on n.k = o.value where o.type = 2 and t.id <> 2 order by 1
go
with q as (select t.id, o.value, o.type from t cross apply openjson(t.doc) o where isjson(t.doc) = 1) select q.id, i.value from q cross apply openjson(q.value) i where q.type = 4 order by 1, 2
go
create view vq as select t.id, o.value, o.type from t cross apply openjson(t.doc) o where isjson(t.doc) = 1
go
select vq.id, i.value from vq cross apply openjson(vq.value) i where vq.type = 4 order by 1, 2
go
select t.id, x.c.value('.', 'int') from (select id, cast('<a>' + replace(s, ',', '</a><a>') + '</a>' as xml) d from t) t cross apply t.d.nodes('/a') x(c) where x.c.value('.', 'varchar(9)') not in ('x', 'a', 'b') order by 1, 2
go

-- ## joins 13
create table t (id int primary key, s varchar(20), kind char(1), d varchar(20)); insert t values (1, '1', 'n', '2024-01-02'), (2, 'x', 't', 'nope'), (3, '5', 'n', '2024-05-06'), (4, null, 't', null), (5, '1,5', 't', '20240101'); create table n (k int primary key, v varchar(9), at date); insert n values (1, 'one', '2024-01-02'), (5, 'five', '2024-05-06'), (7, 'seven', null)
go
select t.id, n.v from t join n on n.k = cast(t.s as int) where isnumeric(t.s) = 1 and t.s not like '%,%' order by 1
go
select t.id, n.v from t join n on n.k = t.s where t.s not like '%[^0-9]%' order by 1
go
select t.id, n.v from t join n on n.k = t.s where t.kind = 'n' order by 1
go
select t.id, n.v from t join n on n.k = t.s where t.kind + '' = 'n' order by 1
go
select t.id, n.v from t join n on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, n.v from t join n on n.k = cast(t.s as int) where t.kind in ('n', 'm') order by 1
go
select t.id, n.v from t join n on n.k = cast(t.s as int) where t.kind = 'n' or t.id = 3 order by 1
go
select t.id, n.v from t left join n on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, n.v from n join t on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, n.v from n left join t on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, n.v from t, n where n.k = cast(t.s as int) and upper(t.kind) = 'N' order by 1
go
select t.id, n.v from t join n on n.at = cast(t.d as date) where isdate(t.d) = 1 order by 1
go
select t.id from t where isnumeric(t.s) = 1 and t.s not like '%,%' and exists (select 1 from n where n.k = cast(t.s as int)) order by 1
go
select t.id, (select v from n where n.k = cast(t.s as int)) from t where upper(t.kind) = 'N' order by 1
go
select q.id, n.v from (select id, s from t where upper(kind) = 'N') q join n on n.k = cast(q.s as int) order by 1
go
select q.id, n.v from (select id, cast(s as int) i from t where upper(kind) = 'N') q join n on n.k = q.i order by 1
go
select t.id, a.id from t join t a on cast(a.s as int) = cast(t.s as int) + 4 where upper(t.kind) = 'N' and upper(a.kind) = 'N' order by 1
go
select count(*) from t join n on n.k = cast(t.s as int) where len(t.s) = 1 and t.s <> 'x'
go
update t set s = n.v from t join n on n.k = cast(t.s as int) where upper(t.kind) = 'N'
go
select id, s from t order by id
go
delete t; insert t values (1, '1', 'n', '2024-01-02'), (2, 'x', 't', 'nope'), (3, '5', 'n', '2024-05-06'), (4, null, 't', null), (5, '1,5', 't', '20240101')
go
select t.id, n.v from t left join n on n.k = cast(t.s as int) and upper(t.kind) = 'N' where t.id <> 9 order by 1
go
select t.id, n.v from n left join t on upper(t.kind) = 'N' and n.k = cast(t.s as int) order by n.k
go
select t.id, n.v from n left join t on n.k = cast(t.s as int) and upper(t.kind) = 'N' order by n.k
go
select t.id, n.v from n join t on n.k = cast(t.s as int) and upper(t.kind) = 'N' order by n.k
go
select t.id, n.v from t join n on upper(t.kind) = 'N' and n.k = cast(t.s as int) order by n.k
go
select t.id, n.v from n right join t on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, n.v from t full join n on n.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, n.v, m.v from t join n on n.k = cast(t.s as int) join n m on m.k = cast(t.s as int) where upper(t.kind) = 'N' order by 1
go
select t.id, a.id, n.v from t join t a on a.id = t.id join n on n.k = cast(a.s as int) where upper(a.kind) = 'N' order by 1
go
select t.id, n.v from t join n on n.k = 10 / (t.id - 2) where t.id <> 2 order by 1
go
select t.id, n.v from t join n on n.k > 10 / (t.id - 2) where t.id <> 2 order by 1, 2
go
select t.id, n.v from n join t on n.k > 10 / (t.id - 2) where t.id <> 2 order by 1, 2
go
select t.id, n.v from n join t on n.k = 10 / (t.id - 2) where t.id % 2 = 1 order by 1, 2
go
select t.id, n.v from t join n on n.k = t.s or n.v = t.s where upper(t.kind) = 'N' order by 1, 2
go
select t.id, n.v from n join t on n.k = t.s or n.v = t.s where upper(t.kind) = 'N' order by 1, 2
go
select t.id, n.v from n join t on t.s = n.k where len(t.s) = 1 and t.s < 'a' order by 1, 2
go
select t.id, n.v from n join t on t.s = n.k and len(t.s) = 1 and t.s < 'a' order by 1, 2
go
select t.id, n.v from n cross join t where t.s = n.k and len(t.s) = 1 and t.s < 'a' order by 1, 2
go
merge n using t on n.k = cast(t.s as int) and upper(t.kind) = 'N' when matched then update set v = 'm';
go
select k, v from n order by k
go
select t.id from t join n on n.k = cast(t.s as int) where exists (select 1 from n m where m.k = cast(t.s as int)) and upper(t.kind) = 'N' order by 1
go
delete t from n join t on n.k = cast(t.s as int) where upper(t.kind) = 'N'
go
select id from t order by id
go

-- ## joins 14
create table t (id int primary key, s varchar(20), kind char(1), d varchar(20)); insert t values (1, '1', 'n', '2024-01-02'), (2, 'x', 't', 'nope'), (3, '5', 'n', '2024-05-06'), (4, null, 't', null), (5, '1,5', 't', '20240101'); create table n (k int primary key, v varchar(9), at date); insert n values (1, 'one', '2024-01-02'), (5, 'five', '2024-05-06'), (7, 'seven', null)
go
select n.k from n join t on n.k = 10 / (t.id - 2) where t.id % 2 = 1 order by 1
go
select n.k, t.id from n join t on n.k > 10 / (t.id - 2) where t.id <> 2 order by 1, 2
go
select n.k, t.id from n left join t on n.k = cast(t.s as int) where t.kind = 'n' order by 1
go
select n.k, t.id from n left join t on n.k = cast(t.s as int) where t.id % 2 = 1 and t.id < 5 order by 1
go
select n.k, t.id from n full join t on n.k = cast(t.s as int) where t.id % 2 = 1 and t.id < 5 order by 2
go
select n.k, t.id from t full join n on n.k = cast(t.s as int) where t.kind + 'x' = 'nx' order by 2
go
select n.k, a.id from n full join (select id, try_cast(s as int) i, kind from t) a on n.k = a.i + 0 where a.id is null or n.k is null order by a.id, n.k
go
select t.id, n.k from t left join n on n.k = try_cast(t.s as int) + 0 where n.k is null and t.id > 2 order by 1
go
select t.id, n.k from t right join n on n.k = try_cast(t.s as int) + 0 where t.id is null or n.k = 1 order by n.k
go

-- ## joins 15
create table zz_ic (id int identity(5, 1), g uniqueidentifier rowguidcol default '00000000-0000-0000-0000-000000000001', v int); insert zz_ic (v) values (1), (2)
go
select identitycol, v from zz_ic
go
select IDENTITYCOL, ROWGUIDCOL from zz_ic
go
select $identity, $rowguid from zz_ic
go
select t.identitycol from zz_ic t where identitycol = 5
go
select v from zz_ic order by identitycol desc
go
select max(identitycol) m, count(rowguidcol) c from zz_ic
go
select identitycol + 1 as x from zz_ic
go
select zz_ic.identitycol, t2.rowguidcol from zz_ic join zz_ic t2 on zz_ic.identitycol = t2.identitycol
go
update zz_ic set v = 9 where identitycol = 5; select v from zz_ic
go
delete zz_ic where identitycol = 6; select count(*) from zz_ic
go
select identitycol as a into #q from zz_ic; select name, is_identity from tempdb.sys.columns where object_id = object_id('tempdb..#q')
go
select identitycol from sys.objects
go
select [identitycol] from zz_ic
go
select identitycol from (select v from zz_ic) t
go
select identitycol from (select id, v from zz_ic) t
go
select x.identitycol from zz_ic a cross apply (select 1 b) x
go
create view zz_icv as select id, v from zz_ic
go
select identitycol from zz_icv
go
drop view zz_icv; drop table zz_ic
go

-- ## joins 16
create table c (x nvarchar(9) collate Latin1_General_BIN2); insert c values ('a'); create table d (y nvarchar(20), z varchar(20), f nvarchar(20) collate French_CI_AS); insert d values ('["a"]', 'a,b', '["a"]')
go
select x from c, d cross apply openjson(d.y) j where j.value = x
go
select x from c, d cross apply openjson(d.y) with (v nvarchar(9) '$') j where j.v = x
go
select x from c, d cross apply openjson(d.f) j where j.value = x
go
select x from c, d cross apply openjson(d.f collate database_default) j where j.value = x
go
select x from c, d cross apply openjson(d.y collate French_CI_AS) j where j.value = x
go
select x from c, d cross apply openjson(N'["a"]' collate French_CI_AS) j where j.value = x
go
select x from c, d cross apply string_split(d.z, ',') s where s.value = x
go
select x from c, d cross apply string_split(d.z collate French_CI_AS, ',') s where s.value = x
go
select x from c, d cross apply string_split(d.z collate database_default, ',') s where s.value = x
go
select x from c, d where x = json_value(d.y, '$[0]')
go
select x from c, d where x = json_value(d.f, '$[0]')
go
select x from c, d where x = left(d.z, 1)
go
select x from c, d where x = d.z
go
select f + j.value v from d cross apply openjson(d.y) j
go
select f + j.value v from d cross apply openjson(d.f) j
go
select y + j.value v from d cross apply openjson(d.f) j
go
select x from c join string_split(N'a,b', N',') s on s.value = c.x where s.value in (select value from openjson('["a"]'))
go
select collation_name from sys.dm_exec_describe_first_result_set(N'select s.value, j.value, k.v from string_split(N''a'', N'','') s, openjson(''[]'') j, openjson(''[]'') with (v varchar(5)) k', null, 0)
go
select s.name from sys.objects s cross apply string_split(s.name, 'x') t where t.value = 'c' and s.name = t.value
go
select value v into #q from string_split(N'a', N',')
go
select collation_name from tempdb.sys.columns where object_id = object_id('tempdb..#q')
go

-- ## joins 17
create table a(id int primary key, k int, s varchar(10), n nvarchar(10), v binary(2), d date, dt datetime, f float, big bigint)
insert a values(1,1,'a','a',0x01,'2020-01-01','2020-01-01',1,9007199254740993),(2,2,'e','e',0x02,'2020-01-02','2020-01-02 00:00:00.003',2,2),(3,3,N'x ','x',0x03,null,null,null,null)
create table vk(k varchar(10) primary key, x int)
insert vk values('1',1),('01',2),(' 1',3),('2',4),('2.0',5) 
create table cs(k varchar(10) collate Latin1_General_CS_AS not null unique, x int)
insert cs values('a',1),('A',2),('e',3),('é',4),('x',5)
create table ci(k varchar(10) primary key, x int)
insert ci values('a',1),('e',2),('é',3),('x',4)
create table vb(k varbinary(4) primary key, x int)
insert vb values(0x01,1),(0x02,3)
create table bi(k bigint primary key, x int)
insert bi values(9007199254740992,1),(9007199254740993,2),(2,3)
create table dt2(k datetime2(7) primary key, x int)
insert dt2 values('2020-01-02 00:00:00.0030000',1),('2020-01-02 00:00:00.0033333',2),('2020-01-02 00:00:00.0026000',3)
create table dt1(k datetime primary key, x int)
insert dt1 values('2020-01-01',1),('2020-01-02 00:00:00.003',2)
create table ck(k1 int, k2 int, x int, primary key(k1,k2))
insert ck values(1,1,1),(1,2,2),(2,1,3)
create table nu(k int null unique, x int)
insert nu values(1,1),(null,2)
create table fu(k int, x int)
create unique index ux on fu(k) where x > 0
insert fu values(1,1),(1,0),(2,0),(2,0)
create table du(k int, x int)
create unique index ux on du(k)
alter index ux on du disable
insert du values(1,1),(1,2)
create table ig(k int unique with (ignore_dup_key = on), x int)
insert ig values(1,1),(1,2),(2,3)
create table cc(a int, k as a % 2 persisted, x int)
insert cc values(1,1),(3,2)
create table cu(a int not null, k as a * 1 persisted not null unique, x int)
insert cu values(1,1),(2,2)
create table tm(id int primary key, x int, s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time(s,e)) with (system_versioning = on (history_table = dbo.th))
insert tm(id,x) values(1,1),(2,2)
waitfor delay '00:00:00.050'
update tm set x = x + 10
waitfor delay '00:00:00.050'
update tm set x = x + 10
waitfor delay '00:00:00.050'
go
create view vu as select k, x from vk union all select k, x from ci
go
create view vd as select distinct k1 from ck
go
create view vg as select k1, count(*) c from ck group by k1
go
create view vt as select id, x from tm
go
create function f(@p int) returns table as return select k1, k2 from ck where k1 = @p
go
select a.id from a left join vk b on b.k = a.k order by a.id
go
select count(*) from a left join vk b on b.k = a.k
go
select a.id from vk b right join a on b.k = a.k order by a.id
go
select a.id from a left join vk b on a.k = b.k order by a.id
go
select count(*) from a left join vk b on a.k = b.k
go
select a.id from vk b right join a on a.k = b.k order by a.id
go
select a.id from a left join vk b on b.k = 1 order by a.id
go
select count(*) from a left join vk b on b.k = 1
go
select a.id from vk b right join a on b.k = 1 order by a.id
go
select a.id from a left join vk b on b.k = a.id order by a.id
go
select count(*) from a left join vk b on b.k = a.id
go
select a.id from vk b right join a on b.k = a.id order by a.id
go
select a.id from a left join cs b on b.k = a.s order by a.id
go
select count(*) from a left join cs b on b.k = a.s
go
select a.id from cs b right join a on b.k = a.s order by a.id
go
select a.id from a left join cs b on b.k = a.s collate Latin1_General_CI_AS order by a.id
go
select count(*) from a left join cs b on b.k = a.s collate Latin1_General_CI_AS
go
select a.id from cs b right join a on b.k = a.s collate Latin1_General_CI_AS order by a.id
go
select a.id from a left join cs b on b.k collate Latin1_General_CI_AS = a.s order by a.id
go
select count(*) from a left join cs b on b.k collate Latin1_General_CI_AS = a.s
go
select a.id from cs b right join a on b.k collate Latin1_General_CI_AS = a.s order by a.id
go
select a.id from a left join cs b on b.k = a.n order by a.id
go
select count(*) from a left join cs b on b.k = a.n
go
select a.id from cs b right join a on b.k = a.n order by a.id
go
select a.id from a left join cs b on b.k = a.s collate database_default order by a.id
go
select count(*) from a left join cs b on b.k = a.s collate database_default
go
select a.id from cs b right join a on b.k = a.s collate database_default order by a.id
go
select a.id from a left join ci b on b.k = a.s collate Latin1_General_CI_AI order by a.id
go
select count(*) from a left join ci b on b.k = a.s collate Latin1_General_CI_AI
go
select a.id from ci b right join a on b.k = a.s collate Latin1_General_CI_AI order by a.id
go
select a.id from a left join ci b on b.k = a.s order by a.id
go
select count(*) from a left join ci b on b.k = a.s
go
select a.id from ci b right join a on b.k = a.s order by a.id
go
select a.id from a left join ci b on b.k = a.n collate Latin1_General_CI_AI order by a.id
go
select count(*) from a left join ci b on b.k = a.n collate Latin1_General_CI_AI
go
select a.id from ci b right join a on b.k = a.n collate Latin1_General_CI_AI order by a.id
go
select a.id from a left join vb b on b.k = a.v order by a.id
go
select count(*) from a left join vb b on b.k = a.v
go
select a.id from vb b right join a on b.k = a.v order by a.id
go
select a.id from a left join vb b on b.k = 0x01 order by a.id
go
select count(*) from a left join vb b on b.k = 0x01
go
select a.id from vb b right join a on b.k = 0x01 order by a.id
go
select a.id from a left join vb b on b.k = cast(0x01 as binary(2)) order by a.id
go
select count(*) from a left join vb b on b.k = cast(0x01 as binary(2))
go
select a.id from vb b right join a on b.k = cast(0x01 as binary(2)) order by a.id
go
select a.id from a left join bi b on b.k = a.f order by a.id
go
select count(*) from a left join bi b on b.k = a.f
go
select a.id from bi b right join a on b.k = a.f order by a.id
go
select a.id from a left join bi b on b.k = cast(a.big as float) order by a.id
go
select count(*) from a left join bi b on b.k = cast(a.big as float)
go
select a.id from bi b right join a on b.k = cast(a.big as float) order by a.id
go
select a.id from a left join bi b on b.k = a.big order by a.id
go
select count(*) from a left join bi b on b.k = a.big
go
select a.id from bi b right join a on b.k = a.big order by a.id
go
select a.id from a left join dt2 b on b.k = a.dt order by a.id
go
select count(*) from a left join dt2 b on b.k = a.dt
go
select a.id from dt2 b right join a on b.k = a.dt order by a.id
go
select a.id from a left join dt1 b on b.k = a.d order by a.id
go
select count(*) from a left join dt1 b on b.k = a.d
go
select a.id from dt1 b right join a on b.k = a.d order by a.id
go
select a.id from a left join dt1 b on b.k = cast(a.dt as datetime2(0)) order by a.id
go
select count(*) from a left join dt1 b on b.k = cast(a.dt as datetime2(0))
go
select a.id from dt1 b right join a on b.k = cast(a.dt as datetime2(0)) order by a.id
go
select a.id from a left join ck b on b.k1 = a.k order by a.id
go
select count(*) from a left join ck b on b.k1 = a.k
go
select a.id from ck b right join a on b.k1 = a.k order by a.id
go
select a.id from a left join ck b on b.k1 = a.k and b.k2 = 1 order by a.id
go
select count(*) from a left join ck b on b.k1 = a.k and b.k2 = 1
go
select a.id from ck b right join a on b.k1 = a.k and b.k2 = 1 order by a.id
go
select a.id from a left join ck b on b.k1 = a.k and (b.k2 = 1 or b.k2 = 2) order by a.id
go
select count(*) from a left join ck b on b.k1 = a.k and (b.k2 = 1 or b.k2 = 2)
go
select a.id from ck b right join a on b.k1 = a.k and (b.k2 = 1 or b.k2 = 2) order by a.id
go
select a.id from a left join nu b on b.k = a.k order by a.id
go
select count(*) from a left join nu b on b.k = a.k
go
select a.id from nu b right join a on b.k = a.k order by a.id
go
select a.id from a left join fu b on b.k = a.k order by a.id
go
select count(*) from a left join fu b on b.k = a.k
go
select a.id from fu b right join a on b.k = a.k order by a.id
go
select a.id from a left join du b on b.k = a.k order by a.id
go
select count(*) from a left join du b on b.k = a.k
go
select a.id from du b right join a on b.k = a.k order by a.id
go
select a.id from a left join ig b on b.k = a.k order by a.id
go
select count(*) from a left join ig b on b.k = a.k
go
select a.id from ig b right join a on b.k = a.k order by a.id
go
select a.id from a left join cc b on b.k = a.k order by a.id
go
select count(*) from a left join cc b on b.k = a.k
go
select a.id from cc b right join a on b.k = a.k order by a.id
go
select a.id from a left join cu b on b.k = a.k order by a.id
go
select count(*) from a left join cu b on b.k = a.k
go
select a.id from cu b right join a on b.k = a.k order by a.id
go
select a.id from a left join tm b on b.id = a.id order by a.id
go
select count(*) from a left join tm b on b.id = a.id
go
select a.id from tm b right join a on b.id = a.id order by a.id
go
select a.id from a left join tm for system_time all b on b.id = a.id order by a.id
go
select count(*) from a left join tm for system_time all b on b.id = a.id
go
select a.id from tm for system_time all b right join a on b.id = a.id order by a.id
go
select a.id from a left join tm for system_time between '2000-01-01' and '9999-01-01' b on b.id = a.id order by a.id
go
select count(*) from a left join tm for system_time between '2000-01-01' and '9999-01-01' b on b.id = a.id
go
select a.id from tm for system_time between '2000-01-01' and '9999-01-01' b right join a on b.id = a.id order by a.id
go
select a.id from a left join vt b on b.id = a.id order by a.id
go
select count(*) from a left join vt b on b.id = a.id
go
select a.id from vt b right join a on b.id = a.id order by a.id
go
select a.id from a left join vt for system_time all b on b.id = a.id order by a.id
go
select count(*) from a left join vt for system_time all b on b.id = a.id
go
select a.id from vt for system_time all b right join a on b.id = a.id order by a.id
go
select a.id from a left join vu b on b.k = a.s order by a.id
go
select count(*) from a left join vu b on b.k = a.s
go
select a.id from vu b right join a on b.k = a.s order by a.id
go
select a.id from a left join vd b on b.k1 = a.k order by a.id
go
select count(*) from a left join vd b on b.k1 = a.k
go
select a.id from vd b right join a on b.k1 = a.k order by a.id
go
select a.id from a left join vg b on b.k1 = a.k order by a.id
go
select count(*) from a left join vg b on b.k1 = a.k
go
select a.id from vg b right join a on b.k1 = a.k order by a.id
go
select a.id from a left join (select distinct x from du) b on b.x = a.k order by a.id
go
select count(*) from a left join (select distinct x from du) b on b.x = a.k
go
select a.id from (select distinct x from du) b right join a on b.x = a.k order by a.id
go
select a.id from a left join (select k from vk group by k) b on b.k = a.k order by a.id
go
select count(*) from a left join (select k from vk group by k) b on b.k = a.k
go
select a.id from (select k from vk group by k) b right join a on b.k = a.k order by a.id
go
select a.id from a left join (select k1, k2 from ck group by k1, k2) b on b.k1 = a.k order by a.id
go
select count(*) from a left join (select k1, k2 from ck group by k1, k2) b on b.k1 = a.k
go
select a.id from (select k1, k2 from ck group by k1, k2) b right join a on b.k1 = a.k order by a.id
go
select a.id from a left join (select top 1 k1 from ck) b on b.k1 = a.k order by a.id
go
select count(*) from a left join (select top 1 k1 from ck) b on b.k1 = a.k
go
select a.id from (select top 1 k1 from ck) b right join a on b.k1 = a.k order by a.id
go
select a.id from a left join (values(1),(2))  b(v1) on b.v1 = a.k order by a.id
go
select count(*) from a left join (values(1),(2))  b(v1) on b.v1 = a.k
go
select a.id from (values(1),(2))  b(v1) right join a on b.v1 = a.k order by a.id
go
select a.id from a left join (values('a'),('á'))  b(v1) on b.v1 = a.s collate Latin1_General_CI_AI order by a.id
go
select count(*) from a left join (values('a'),('á'))  b(v1) on b.v1 = a.s collate Latin1_General_CI_AI
go
select a.id from (values('a'),('á'))  b(v1) right join a on b.v1 = a.s collate Latin1_General_CI_AI order by a.id
go
select a.id from a left join (values('1'),('01'))  b(v1) on b.v1 = a.k order by a.id
go
select count(*) from a left join (values('1'),('01'))  b(v1) on b.v1 = a.k
go
select a.id from (values('1'),('01'))  b(v1) right join a on b.v1 = a.k order by a.id
go
select a.id from a left join (select k1 from ck where k2 = 1) b on b.k1 = a.k order by a.id
go
select count(*) from a left join (select k1 from ck where k2 = 1) b on b.k1 = a.k
go
select a.id from (select k1 from ck where k2 = 1) b right join a on b.k1 = a.k order by a.id
go
select a.id from a left join (select k, x from vk union select k, x from ci) b on b.k = a.s order by a.id
go
select count(*) from a left join (select k, x from vk union select k, x from ci) b on b.k = a.s
go
select a.id from (select k, x from vk union select k, x from ci) b right join a on b.k = a.s order by a.id
go
select a.id from a cross apply (select count(*) c from ck where ck.k1 = a.k) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck where ck.k1 = a.k) t
go
select a.id from a outer apply (select count(*) c from ck where ck.k1 = a.k) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck where ck.k1 = a.k) t
go
select a.id from a cross apply (select count(*) c from ck where ck.k1 = a.k having count(*) > 1) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck where ck.k1 = a.k having count(*) > 1) t
go
select a.id from a outer apply (select count(*) c from ck where ck.k1 = a.k having count(*) > 1) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck where ck.k1 = a.k having count(*) > 1) t
go
select a.id from a cross apply (select max(x) c from ck where ck.k1 = a.k group by ()) t order by a.id
go
select count(*) from a cross apply (select max(x) c from ck where ck.k1 = a.k group by ()) t
go
select a.id from a outer apply (select max(x) c from ck where ck.k1 = a.k group by ()) t order by a.id
go
select count(*) from a outer apply (select max(x) c from ck where ck.k1 = a.k group by ()) t
go
select a.id from a cross apply (select count(*) c from ck group by k1) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck group by k1) t
go
select a.id from a outer apply (select count(*) c from ck group by k1) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck group by k1) t
go
select a.id from a cross join (select count(*) c from ck group by k1) t order by a.id
go
select a.id from a cross apply (select top 1 x from ck where ck.k1 = a.k order by x) t order by a.id
go
select count(*) from a cross apply (select top 1 x from ck where ck.k1 = a.k order by x) t
go
select a.id from a outer apply (select top 1 x from ck where ck.k1 = a.k order by x) t order by a.id
go
select count(*) from a outer apply (select top 1 x from ck where ck.k1 = a.k order by x) t
go
select a.id from a cross apply (select top 1 with ties x from ck order by k1) t order by a.id
go
select count(*) from a cross apply (select top 1 with ties x from ck order by k1) t
go
select a.id from a outer apply (select top 1 with ties x from ck order by k1) t order by a.id
go
select count(*) from a outer apply (select top 1 with ties x from ck order by k1) t
go
select a.id from a cross join (select top 1 with ties x from ck order by k1) t order by a.id
go
select a.id from a cross apply (select 1 x union all select 2) t order by a.id
go
select count(*) from a cross apply (select 1 x union all select 2) t
go
select a.id from a outer apply (select 1 x union all select 2) t order by a.id
go
select count(*) from a outer apply (select 1 x union all select 2) t
go
select a.id from a cross join (select 1 x union all select 2) t order by a.id
go
select a.id from a cross apply (select 1 x union select 2) t order by a.id
go
select count(*) from a cross apply (select 1 x union select 2) t
go
select a.id from a outer apply (select 1 x union select 2) t order by a.id
go
select count(*) from a outer apply (select 1 x union select 2) t
go
select a.id from a cross join (select 1 x union select 2) t order by a.id
go
select a.id from a cross apply (select 1 x where a.k = 1) t order by a.id
go
select count(*) from a cross apply (select 1 x where a.k = 1) t
go
select a.id from a outer apply (select 1 x where a.k = 1) t order by a.id
go
select count(*) from a outer apply (select 1 x where a.k = 1) t
go
select a.id from a cross apply (select 1 x where 1 = 1 having 1 = 0) t order by a.id
go
select count(*) from a cross apply (select 1 x where 1 = 1 having 1 = 0) t
go
select a.id from a outer apply (select 1 x where 1 = 1 having 1 = 0) t order by a.id
go
select count(*) from a outer apply (select 1 x where 1 = 1 having 1 = 0) t
go
select a.id from a cross join (select 1 x where 1 = 1 having 1 = 0) t order by a.id
go
select a.id from a cross apply (select count(*) x where a.k = 1) t order by a.id
go
select count(*) from a cross apply (select count(*) x where a.k = 1) t
go
select a.id from a outer apply (select count(*) x where a.k = 1) t order by a.id
go
select count(*) from a outer apply (select count(*) x where a.k = 1) t
go
select a.id from a cross apply (select 1 x) t order by a.id
go
select count(*) from a cross apply (select 1 x) t
go
select a.id from a outer apply (select 1 x) t order by a.id
go
select count(*) from a outer apply (select 1 x) t
go
select a.id from a cross join (select 1 x) t order by a.id
go
select a.id from a cross apply (select x from ck where k1 = a.k and k2 = 1) t order by a.id
go
select count(*) from a cross apply (select x from ck where k1 = a.k and k2 = 1) t
go
select a.id from a outer apply (select x from ck where k1 = a.k and k2 = 1) t order by a.id
go
select count(*) from a outer apply (select x from ck where k1 = a.k and k2 = 1) t
go
select a.id from a cross apply (select x from ck where k1 = a.k) t order by a.id
go
select count(*) from a cross apply (select x from ck where k1 = a.k) t
go
select a.id from a outer apply (select x from ck where k1 = a.k) t order by a.id
go
select count(*) from a outer apply (select x from ck where k1 = a.k) t
go
select a.id from a cross apply (select count(*) c from ck having 1 = 0) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck having 1 = 0) t
go
select a.id from a outer apply (select count(*) c from ck having 1 = 0) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck having 1 = 0) t
go
select a.id from a cross join (select count(*) c from ck having 1 = 0) t order by a.id
go
select a.id from a cross apply (select x from ci where ci.k = a.s) t order by a.id
go
select count(*) from a cross apply (select x from ci where ci.k = a.s) t
go
select a.id from a outer apply (select x from ci where ci.k = a.s) t order by a.id
go
select count(*) from a outer apply (select x from ci where ci.k = a.s) t
go
select a.id from a cross apply (select x from vk where vk.k = a.k) t order by a.id
go
select count(*) from a cross apply (select x from vk where vk.k = a.k) t
go
select a.id from a outer apply (select x from vk where vk.k = a.k) t order by a.id
go
select count(*) from a outer apply (select x from vk where vk.k = a.k) t
go
select a.id from a cross apply (values(1),(2)) t(v1) order by a.id
go
select count(*) from a cross apply (values(1),(2)) t(v1)
go
select a.id from a outer apply (values(1),(2)) t(v1) order by a.id
go
select count(*) from a outer apply (values(1),(2)) t(v1)
go
select a.id from a cross join (values(1),(2)) t(v1) order by a.id
go
select a.id from a cross apply (values(1)) t(v1) order by a.id
go
select count(*) from a cross apply (values(1)) t(v1)
go
select a.id from a outer apply (values(1)) t(v1) order by a.id
go
select count(*) from a outer apply (values(1)) t(v1)
go
select a.id from a cross join (values(1)) t(v1) order by a.id
go
select a.id from a cross apply (select x from cs where cs.k = a.s collate Latin1_General_CI_AS) t order by a.id
go
select count(*) from a cross apply (select x from cs where cs.k = a.s collate Latin1_General_CI_AS) t
go
select a.id from a outer apply (select x from cs where cs.k = a.s collate Latin1_General_CI_AS) t order by a.id
go
select count(*) from a outer apply (select x from cs where cs.k = a.s collate Latin1_General_CI_AS) t
go
select a.id from a cross apply f(a.k) t order by a.id
go
select count(*) from a cross apply f(a.k) t
go
select a.id from a outer apply f(a.k) t order by a.id
go
select count(*) from a outer apply f(a.k) t
go
select a.id from a cross apply (select sum(x) over () s from ck) t order by a.id
go
select count(*) from a cross apply (select sum(x) over () s from ck) t
go
select a.id from a outer apply (select sum(x) over () s from ck) t order by a.id
go
select count(*) from a outer apply (select sum(x) over () s from ck) t
go
select a.id from a cross join (select sum(x) over () s from ck) t order by a.id
go
select a.id from a cross apply (select count(*) c from ck union all select 1) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck union all select 1) t
go
select a.id from a outer apply (select count(*) c from ck union all select 1) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck union all select 1) t
go
select a.id from a cross join (select count(*) c from ck union all select 1) t order by a.id
go
select a.id from a cross apply (select count(*) c from ck intersect select 3) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck intersect select 3) t
go
select a.id from a outer apply (select count(*) c from ck intersect select 3) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck intersect select 3) t
go
select a.id from a cross join (select count(*) c from ck intersect select 3) t order by a.id
go
select a.id from a cross apply (select count(*) c from ck except select 3) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck except select 3) t
go
select a.id from a outer apply (select count(*) c from ck except select 3) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck except select 3) t
go
select a.id from a cross join (select count(*) c from ck except select 3) t order by a.id
go
select a.id from a cross apply string_split('p,q', ',') t order by a.id
go
select count(*) from a cross apply string_split('p,q', ',') t
go
select a.id from a outer apply string_split('p,q', ',') t order by a.id
go
select count(*) from a outer apply string_split('p,q', ',') t
go
select a.id from a cross apply openjson('[1,2]') t order by a.id
go
select count(*) from a cross apply openjson('[1,2]') t
go
select a.id from a outer apply openjson('[1,2]') t order by a.id
go
select count(*) from a outer apply openjson('[1,2]') t
go
select a.id from a cross apply (select top 0 x from ck) t order by a.id
go
select count(*) from a cross apply (select top 0 x from ck) t
go
select a.id from a outer apply (select top 0 x from ck) t order by a.id
go
select count(*) from a outer apply (select top 0 x from ck) t
go
select a.id from a cross join (select top 0 x from ck) t order by a.id
go
select a.id from a cross apply (select x from ck order by x offset 0 rows fetch next 1 rows only) t order by a.id
go
select count(*) from a cross apply (select x from ck order by x offset 0 rows fetch next 1 rows only) t
go
select a.id from a outer apply (select x from ck order by x offset 0 rows fetch next 1 rows only) t order by a.id
go
select count(*) from a outer apply (select x from ck order by x offset 0 rows fetch next 1 rows only) t
go
select a.id from a cross join (select x from ck order by x offset 0 rows fetch next 1 rows only) t order by a.id
go
select a.id from a cross apply (select 1 x order by 1 offset 1 rows) t order by a.id
go
select count(*) from a cross apply (select 1 x order by 1 offset 1 rows) t
go
select a.id from a outer apply (select 1 x order by 1 offset 1 rows) t order by a.id
go
select count(*) from a outer apply (select 1 x order by 1 offset 1 rows) t
go
select a.id from a cross join (select 1 x order by 1 offset 1 rows) t order by a.id
go
select a.id from a cross apply (select min(x) m from ck where 1 = 0 having min(x) is not null) t order by a.id
go
select count(*) from a cross apply (select min(x) m from ck where 1 = 0 having min(x) is not null) t
go
select a.id from a outer apply (select min(x) m from ck where 1 = 0 having min(x) is not null) t order by a.id
go
select count(*) from a outer apply (select min(x) m from ck where 1 = 0 having min(x) is not null) t
go
select a.id from a cross join (select min(x) m from ck where 1 = 0 having min(x) is not null) t order by a.id
go
select a.id from a cross apply (select count(*) c from ck where 1=0 group by k1) t order by a.id
go
select count(*) from a cross apply (select count(*) c from ck where 1=0 group by k1) t
go
select a.id from a outer apply (select count(*) c from ck where 1=0 group by k1) t order by a.id
go
select count(*) from a outer apply (select count(*) c from ck where 1=0 group by k1) t
go
select a.id from a cross join (select count(*) c from ck where 1=0 group by k1) t order by a.id
go
select a.id from a cross apply (select 1 x from ck where 1 = 0) t order by a.id
go
select count(*) from a cross apply (select 1 x from ck where 1 = 0) t
go
select a.id from a outer apply (select 1 x from ck where 1 = 0) t order by a.id
go
select count(*) from a outer apply (select 1 x from ck where 1 = 0) t
go
select a.id from a cross join (select 1 x from ck where 1 = 0) t order by a.id
go
select a.id from a cross apply (select top 1 x from ck where 1=0) t order by a.id
go
select count(*) from a cross apply (select top 1 x from ck where 1=0) t
go
select a.id from a outer apply (select top 1 x from ck where 1=0) t order by a.id
go
select count(*) from a outer apply (select top 1 x from ck where 1=0) t
go
select a.id from a cross join (select top 1 x from ck where 1=0) t order by a.id
go
select distinct a.id from a left join ck b on b.k1 = a.k order by a.id
go
select distinct a.id from a left join ci b on b.k = a.s order by a.id
go
select distinct top 2 a.id from a left join ck b on b.k1 = a.k order by a.id
go
select distinct top 2 a.id from a left join ci b on b.k = a.s order by a.id
go
select a.id from a left join ck b on b.k1 = a.k group by a.id order by a.id
go
select a.id from a left join ci b on b.k = a.s group by a.id order by a.id
go
select a.id, min(a.k) from a left join ck b on b.k1 = a.k group by a.id order by a.id
go
select a.id, min(a.k) from a left join ci b on b.k = a.s group by a.id order by a.id
go
select a.id, count(*) from a left join ck b on b.k1 = a.k group by a.id order by a.id
go
select a.id, count(*) from a left join ci b on b.k = a.s group by a.id order by a.id
go
select a.id, sum(a.k) from a left join ck b on b.k1 = a.k group by a.id order by a.id
go
select a.id, sum(a.k) from a left join ci b on b.k = a.s group by a.id order by a.id
go
select max(a.id) from a left join ck b on b.k1 = a.k
go
select max(a.id) from a left join ci b on b.k = a.s
go
select min(a.id), max(a.k) from a left join ck b on b.k1 = a.k
go
select min(a.id), max(a.k) from a left join ci b on b.k = a.s
go
select avg(a.id) from a left join ck b on b.k1 = a.k
go
select avg(a.id) from a left join ci b on b.k = a.s
go
select count(distinct a.id) from a left join ck b on b.k1 = a.k
go
select count(distinct a.id) from a left join ci b on b.k = a.s
go
select a.id from a left join ck b on b.k1 = a.k group by a.id having count(*) > 1 order by a.id
go
select a.id from a left join ci b on b.k = a.s group by a.id having count(*) > 1 order by a.id
go
select a.id from a left join ck b on b.k1 = a.k group by grouping sets ((a.id),()) order by a.id
go
select a.id from a left join ci b on b.k = a.s group by grouping sets ((a.id),()) order by a.id
go
select distinct a.id, row_number() over (order by a.id) from a left join ck b on b.k1 = a.k order by 1,2
go
select distinct a.id, row_number() over (order by a.id) from a left join ci b on b.k = a.s order by 1,2
go
select distinct a.id, count(*) over () from a left join ck b on b.k1 = a.k order by 1
go
select distinct a.id, count(*) over () from a left join ci b on b.k = a.s order by 1
go
select id from a where exists (select 1 from a left join ck b on b.k1 = a.k where a.id = 1)
go
select id from a where exists (select 1 from a left join ci b on b.k = a.s where a.id = 1)
go
select x.id from a x where exists (select top 1 a.id from a left join ck b on b.k1 = a.k) order by x.id
go
select x.id from a x where exists (select top 1 a.id from a left join ci b on b.k = a.s) order by x.id
go
select case when exists (select a.id from a left join ck b on b.k1 = a.k group by a.id having count(*) > 1) then 1 else 0 end
go
select case when exists (select a.id from a left join ci b on b.k = a.s group by a.id having count(*) > 1) then 1 else 0 end
go
select case when exists (select a.id from a left join ck b on b.k1 = a.k order by a.id offset 3 rows) then 1 else 0 end
go
select case when exists (select a.id from a left join ci b on b.k = a.s order by a.id offset 3 rows) then 1 else 0 end
go
select case when exists (select top 0 a.id from a left join ck b on b.k1 = a.k) then 1 else 0 end
go
select case when exists (select top 0 a.id from a left join ci b on b.k = a.s) then 1 else 0 end
go
select x.id from a x where x.id in (select a.id from a left join ck b on b.k1 = a.k) order by x.id
go
select x.id from a x where x.id in (select a.id from a left join ci b on b.k = a.s) order by x.id
go
select (select count(*) from (select a.id from a left join ck b on b.k1 = a.k) d)
go
select (select count(*) from (select a.id from a left join ci b on b.k = a.s) d)
go
select count(*) from (select distinct a.id from a left join ck b on b.k1 = a.k) d
go
select count(*) from (select distinct a.id from a left join ci b on b.k = a.s) d
go
with c as (select a.id from a left join ck b on b.k1 = a.k) select (select count(*) from c) u, (select count(*) from c c2) v
go
with c as (select a.id from a left join ci b on b.k = a.s) select (select count(*) from c) u, (select count(*) from c c2) v
go
select id from (select a.id from a left join ck b on b.k1 = a.k union all select 9) u order by id
go
select id from (select a.id from a left join ci b on b.k = a.s union all select 9) u order by id
go
select a.id from a left join ck b on b.k1 = a.k union select 9 order by 1
go
select a.id from a left join ci b on b.k = a.s union select 9 order by 1
go
select a.id from a left join ck b on b.k1 = a.k intersect select a.id from a left join ck b on b.k1 = a.k order by 1
go
select a.id from a left join ci b on b.k = a.s intersect select a.id from a left join ci b on b.k = a.s order by 1
go
select a.id from a left join ck b on b.k1 = a.k except select 1 order by 1
go
select a.id from a left join ci b on b.k = a.s except select 1 order by 1
go
select a.id from a left join ck b on b.k1 = a.k order by a.id offset 2 rows fetch next 3 rows only
go
select a.id from a left join ci b on b.k = a.s order by a.id offset 2 rows fetch next 3 rows only
go
select a.id, row_number() over (order by a.id) from a left join ck b on b.k1 = a.k order by 1,2
go
select a.id, row_number() over (order by a.id) from a left join ci b on b.k = a.s order by 1,2
go
declare @t table(x int) insert @t select a.id from a left join ck b on b.k1 = a.k select x from @t order by x
go
declare @t table(x int) insert @t select a.id from a left join ci b on b.k = a.s select x from @t order by x
go
select a.id into #z from a left join ck b on b.k1 = a.k; select count(*) from #z; drop table #z
go
select a.id into #z from a left join ci b on b.k = a.s; select count(*) from #z; drop table #z
go
select a.id from a left join ck b on b.k1 = a.k for xml path
go
select a.id from a left join ci b on b.k = a.s for xml path
go
select a.id, b.x from a left join ck b on b.k1 = a.k order by a.id, b.x
go
select a.id, b.x from a left join ci b on b.k = a.s order by a.id, b.x
go
select distinct a.id from a left join ck b on b.k1 = a.k left join vk c on c.x = b.x order by a.id
go
select a.id from a left join ck b on b.k1 = a.k left join vk c on c.x = b.x order by a.id
go
select a.id from a left join ci b on b.k = a.s left join ck c on c.k1 = b.x order by a.id
go
select a.id from a left join ci b on b.k = a.s left join ci c on c.k = b.k order by a.id
go
select a.id from a join ck b on b.k1 = a.k left join ci c on c.k = a.s order by a.id
go
select a.id from a left join (ck b join vk c on c.x = b.x) on b.k1 = a.k order by a.id
go
select a.id from a full join ci b on b.k = a.s order by a.id
go
select a.id from a left join ci b on b.k = a.s right join ck c on c.k1 = a.k order by a.id
go

-- ## joins 18
create table a(id int primary key, k int, s varchar(10), dec decimal(38,0), flt float, dt datetime, d date)
insert a values(1,1,'1',9007199254740993,9007199254740992,'2020-01-02 00:00:00.003','2020-01-02'),(2,2,'a',2,2,'2020-01-01','2020-01-01')
create table vs(k varchar(10) primary key, x int)
insert vs values('1',1),('01',2),('2',3)
create table sv(k sql_variant primary key, x int)
insert sv values(cast(1 as int),1),(cast(2 as int),3)
create table dc(k decimal(38,0) primary key, x int)
insert dc values(9007199254740992,1),(9007199254740993,2),(2,3)
create table mn(k money primary key, x int)
insert mn values(900719925474.0993,1),(900719925474.0992,2),(2,3)
create table rl(k float primary key, x int)
insert rl values(1,1),(1.0000001,2),(2,3)
create table nc(k nvarchar(10) primary key, x int)
insert nc values(N'1',1),(N'01',2),(N'a',3)
create table cp(k varchar(10) collate Latin1_General_BIN2 not null primary key, x int)
insert cp values('a',1),('A',2),('1',3)
create table tm(id int primary key, x int, s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time(s,e)) with (system_versioning = on (history_table = dbo.th))
insert tm(id,x) values(1,1),(2,2)
waitfor delay '00:00:00.050'
update tm set x = x + 10
waitfor delay '00:00:00.050'
update tm set x = x + 10
waitfor delay '00:00:00.050'
go
create view vt as select id, x from tm
go
create view vt2 as select id, x from vt
go
create view vh as select id from tm for system_time all
go
create view vu as select distinct s from a
go
create view vga as select id, count(*) c from tm group by id
go
select a.id from a left join vt for system_time all b on b.id = a.id order by a.id
go
select a.id from a left join vt2 for system_time all b on b.id = a.id order by a.id
go
select a.id from a left join vh b on b.id = a.id order by a.id
go
select a.id from a left join (select id from tm for system_time all) b on b.id = a.id order by a.id
go
select a.id from a left join (select id from vt for system_time all) b on b.id = a.id order by a.id
go
select a.id from a left join (select distinct id from tm for system_time all) b on b.id = a.id order by a.id
go
select a.id from a left join (select id, count(*) c from tm for system_time all group by id) b on b.id = a.id order by a.id
go
select a.id from a left join vga for system_time all b on b.id = a.id order by a.id
go
select a.id from a left join vt for system_time all b on b.id = a.id order by a.id
go
select a.id from a left join (select top 100 percent id from tm for system_time all order by id) b on b.id = a.id order by a.id
go
select a.id from a left join vt for system_time from '2000-01-01' to '9999-01-01' b on b.id = a.id order by a.id
go
select a.id from a left join vt for system_time contained in ('2000-01-01','9999-01-01') b on b.id = a.id order by a.id
go
with c as (select id from tm for system_time all) select a.id from a left join c b on b.id = a.id order by a.id
go
select a.id from a outer apply (select id from vt for system_time all where id = a.id) b order by a.id
go
select a.id from a outer apply (select id from tm for system_time all where id = a.id) b order by a.id
go
select a.id from a left join vs b on b.k = a.k order by a.id
go
select a.id from a left join vs b on b.k = a.id order by a.id
go
select a.id from a left join sv b on b.k = a.k order by a.id
go
select a.id from a left join sv b on b.k = a.s order by a.id
go
select a.id from a left join dc b on b.k = a.flt order by a.id
go
select a.id from a left join dc b on b.k = a.dec order by a.id
go
select a.id from a left join mn b on b.k = a.flt order by a.id
go
select a.id from a left join rl b on b.k = a.dec order by a.id
go
select a.id from a left join rl b on b.k = cast(1 as real) order by a.id
go
select a.id from a left join nc b on b.k = a.k order by a.id
go
select a.id from a left join cp b on b.k = a.s order by a.id
go
select a.id from a left join cp b on b.k = a.s collate Latin1_General_CI_AS order by a.id
go
select a.id from a left join cp b on b.k collate Latin1_General_CI_AS = a.s order by a.id
go
select a.id from a left join vs b on b.k collate Latin1_General_CI_AS = a.s order by a.id
go
select a.id from a left join vs b on b.k = cast(a.k as money) order by a.id
go
select a.id from a left join (select k from cp)  b on b.k = a.s collate Latin1_General_CI_AS order by a.id
go
select a.id from a left join (select distinct k from vs)  b on b.k = a.k order by a.id
go
select a.id from a left join vu b on b.s = a.id order by a.id
go
select a.id from a left join vs b on b.k = a.k + 0.0 order by a.id
go
declare @i int = 1 select a.id from a left join vs b on b.k = @i order by a.id
go

-- ## joins 19
create table a(id int primary key, k int, s varchar(10))
insert a values(1,1,'a'),(2,2,'b')
create table vs(k varchar(10) primary key)
insert vs values('1'),('01'),('2')
create table cp(k varchar(10) collate Latin1_General_BIN2 not null primary key)
insert cp values('a'),('A')
create table t(id int primary key, x int, s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time(s,e)) with (system_versioning = on (history_table = dbo.th))
insert t(id,x) values(1,1),(2,2)
update t set x = 3
go
create view vt as select id, x from t
go
select a.id from a left join vt for system_time all b on b.id = a.id order by a.id
go
select a.id from a left join (select id from t for system_time all) b on b.id = a.id order by a.id
go
select a.id from a left join vs b on b.k = a.k order by a.id
go
select a.id from a left join cp b on b.k = a.s collate Latin1_General_CI_AS order by a.id
go

-- ## joins 20
drop table if exists zz_a, zz_b; create table zz_a (k int, w int); create table zz_b (k int, v int); insert zz_a values (1, 10), (2, 20); insert zz_b values (1, 100), (2, 200)
go
select a.k, o.v from zz_a a, zz_b b cross apply (select a.w + b.v v) o order by 1, 2
go
select a.k, o.v from zz_a a, zz_b b outer apply (select a.w + b.v v) o order by 1, 2
go
select a.k, o.v from zz_a a, zz_b b cross apply (select b.v + 1 v) o order by 1, 2
go
select a.k, o.v from zz_a a cross apply (select a.w + 1 v) o, zz_b b order by 1, 2
go
select a.k, o.v from zz_a a, (select 1 z) d cross apply (values (a.w)) o(v) order by 1, 2
go
select a.k, o.value from zz_a a, zz_b b cross apply generate_series(1, a.k) o order by 1, 2
go
select a.k, o.value from zz_a a, generate_series(1, a.k) o order by 1, 2
go
select a.k, o.value from zz_a a, string_split('a,b', ',') s cross apply string_split(cast(a.w as varchar(9)), '0') o order by 1, 2
go
select a.k, o.value from zz_a a, openjson(concat('[', a.w, ']')) o order by 1
go
select a.k, o.v from zz_a a, zz_b b cross apply (select w v from zz_a c where c.k = b.k) o order by 1, 2
go
select a.k, o.v from zz_a a, zz_b b cross apply (select w v from zz_a c where c.k = a.k) o order by 1, 2
go
select a.k, o.v from zz_a a, zz_b b cross apply (select w v from zz_b c where c.k = b.k) o order by 1, 2
go
select a.k from zz_a a, zz_b b join zz_a c on c.k = a.k order by 1
go
select a.k from zz_a a, zz_b b join zz_a c on c.k = b.k and exists (select 1 where a.k = 1) order by 1
go
select a.k from zz_a a where exists (select 1 from zz_b b cross apply (select a.w + b.v v) o where o.v > 0) order by 1
go
select a.k from zz_a a where exists (select 1 from zz_a b, zz_b c cross apply (select a.w + c.v v) o where o.v > 0) order by 1
go
select a.k, (select top 1 o.v from zz_a b, zz_b c cross apply (select w v) o) from zz_a a order by 1
go
select a.k, o.v from zz_a a, zz_b b cross apply (select w v) o order by 1, 2
go
select a.k, o.c from zz_a a, (select cast('<r><i>1</i></r>' as xml) x) d cross apply d.x.nodes('/r/i') n(i) cross apply (select n.i.value('.', 'int') c) o order by 1
go
select a.k, o.c from (select 1 k, cast('<r><i>1</i></r>' as xml) x) a, zz_b b cross apply a.x.nodes('/r/i') n(i) cross apply (select n.i.value('.', 'int') c) o order by 1
go
update a set w = o.v from zz_a a, zz_b b cross apply (select a.w + b.v v) o
go
delete a from zz_a a, zz_b b cross apply (select a.w + b.v v) o where 1 = 0
go
select a.k, o.v, p.q from zz_a a cross apply (select a.w v) o cross apply (select o.v + a.k q) p, zz_b b cross apply (select b.v z) r order by 1, 2, 3
go
select a.k, o.v from zz_a a, zz_b b, zz_a c cross apply (select b.v v) o order by 1, 2
go
select a.k from zz_a a, zz_b b join (zz_a c cross apply (select b.v v) o) on o.v = b.v order by 1
go
select a.k from zz_a a join (zz_b c cross apply (select a.w v) o) on o.v = a.w order by 1
go
drop table zz_a, zz_b
go

-- ## joins 21
drop table if exists zz_a, zz_b; drop function if exists zz_mt; create table zz_a (k int, w int); create table zz_b (k int, v int); insert zz_a values (1, 10), (2, 20); insert zz_b values (1, 100), (2, 200)
go
create function zz_mt (@a int) returns @t table (q int) as begin insert @t values (@a), (@a + 1); return end
go
select x.k, w.q from zz_a x, zz_b z cross apply dbo.zz_mt(x.k) w order by 1, 2
go
select x.k, w.q from zz_a x, zz_b z cross apply dbo.zz_mt(z.k) w order by 1, 2
go
select x.k, w.q from zz_a x cross apply (select 1 one) y, zz_b z cross apply dbo.zz_mt(x.k) w order by 1, 2
go
select x.k, w.q from zz_a x, dbo.zz_mt(x.k) w order by 1, 2
go
select x.k, w.q from zz_a x cross apply dbo.zz_mt(x.k) w order by 1, 2
go
drop function zz_mt; drop table zz_a, zz_b
go

-- ## joins 22
drop table if exists zz_a, zz_b; drop function if exists zz_mt, zz_il; create table zz_a (k int, w int, doc nvarchar(100)); create table zz_b (k int, v int); insert zz_a values (1, 10, '[1]'), (2, 20, '[2]'); insert zz_b values (1, 100), (2, 200)
go
create function zz_mt (@a int) returns @t table (q int) as begin insert @t values (@a), (@a + 1); return end
go
create function zz_il (@a int) returns table as return select @a q
go
select x.k from zz_a x, zz_b z cross apply openjson(x.doc) w order by 1
go
select x.k from zz_a x, zz_b z cross apply openjson(doc) w order by 1
go
select x.k from zz_a x, zz_b z cross apply openjson('[1]', x.doc) w order by 1
go
select x.k from zz_a x cross apply openjson(x.nope) w order by 1
go
select x.k from zz_a x cross apply openjson(nope) w order by 1
go
select x.k from zz_a x cross apply openjson(y.doc) w order by 1
go
select x.k from zz_a x cross apply openjson('[1]', x.nope) w order by 1
go
select x.k from zz_a x cross apply openjson('[1]', '$', x.doc) w order by 1
go
select * from openjson(nope) w
go
select * from openjson(a.nope) w
go
select * from openjson('[1]', nope) w
go
select * from dbo.zz_mt(nope) w
go
select * from dbo.zz_mt(a.nope) w
go
select * from dbo.zz_il(nope) w
go
select * from dbo.zz_il(a.nope) w
go
select x.k from zz_a x cross apply dbo.zz_mt(x.nope) w order by 1
go
select x.k from zz_a x cross apply dbo.zz_mt(nope) w order by 1
go
select x.k from zz_a x cross apply dbo.zz_il(x.nope) w order by 1
go
select x.k from zz_a x cross apply dbo.zz_mt(k + nope) w order by 1
go
select x.k from zz_a x where 1 = 0 and exists (select 1 from dbo.zz_mt(x.nope) w)
go
select x.k from zz_a x where exists (select 1 from dbo.zz_mt(x.k) w where w.q = 3)
go
select x.k from zz_a x where exists (select 1 from dbo.zz_mt(k) w where w.q = 3)
go
select x.k from zz_a x, zz_b z cross apply dbo.zz_il(x.k) w order by 1
go
select x.k, w.q from zz_a x, zz_b z cross apply dbo.zz_mt(v) w order by 1, 2
go
select x.k, w.q from zz_a x, zz_b z cross apply dbo.zz_mt(w) w order by 1, 2
go
select x.k, w.q from zz_a x join zz_b z on z.k = x.k cross apply dbo.zz_mt(k) w order by 1, 2
go
if 1 = 0 select * from dbo.zz_mt(a.nope) w
go
create procedure zz_p as select * from dbo.zz_mt(a.nope) w
go
create procedure zz_p2 as select x.k from zz_a x cross apply openjson(x.nope) w
go
drop procedure if exists zz_p, zz_p2; drop function zz_mt, zz_il; drop table zz_a, zz_b
go

-- ## joins 23
create table p (id int primary key, v varchar(9), qty int); insert p values (1, '5', 2), (2, 'n/a', 0), (3, '1', 7); create table d (id int primary key, w varchar(9)); insert d values (1, '7'), (2, 'q'), (3, '0')
go
select p.id from p join d on d.id = p.id and isnumeric(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id and cast(p.v as int) > 1 where isnumeric(p.v) = 1
go
select p.id from p join d on d.id = p.id and p.qty <> 0 where 100 / p.qty > 20
go
select p.id from p join d on d.id = p.id and 100 / p.qty > 20 where p.qty <> 0
go
select p.id from d join p on d.id = p.id and isnumeric(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from d join p on d.id = p.id and cast(p.v as int) > 1 where isnumeric(p.v) = 1
go
select p.id from d join p on d.id = p.id and p.qty <> 0 where 100 / p.qty > 20
go
select p.id from d join p on d.id = p.id and 100 / p.qty > 20 where p.qty <> 0
go
select p.id from p left join d on d.id = p.id and isnumeric(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from d left join p on d.id = p.id and isnumeric(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from d left join p on d.id = p.id and p.qty <> 0 where 100 / p.qty > 20
go
select p.id from d right join p on d.id = p.id and isnumeric(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id where isnumeric(p.v) = 1 and cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id where cast(p.v as int) > 1 and isnumeric(p.v) = 1
go
select p.id from p join d on d.id = p.id and isnumeric(p.v) = 1 and cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id and cast(p.v as int) > 1 and isnumeric(p.v) = 1
go
select p.id from p join d on d.id = p.id and isnumeric(d.w) = 1 where cast(d.w as int) > 1
go
select p.id from p join d on d.id = p.id and isnumeric(p.v) = 1 join d e on e.id = d.id and cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id and cast(p.v as int) > 1 join d e on e.id = d.id and isnumeric(p.v) = 1
go
select p.id from p join d on d.id = p.id and isnumeric(p.v) = 1 join d e on e.id = cast(p.v as int)
go
select p.id from p join d on d.id = cast(p.v as int) join d e on e.id = p.id and isnumeric(p.v) = 1
go
select p.id from p join d on d.id = p.id join d e on e.id = p.id and isnumeric(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from p, d where d.id = p.id and isnumeric(p.v) = 1 and cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id and p.v like '[0-9]' where cast(p.v as int) > 1
go
select p.id from p join d on d.id = p.id and p.v like '[0-9]' where p.v > 1
go
select p.id from p join d on d.id = p.id and p.v <> 'n/a' where cast(p.v as int) > 1 order by p.id
go
select count(*) from p join d on d.id = p.id and p.v <> 'n/a' where cast(p.v as int) > 1
go
update p set qty = 1 from p join d on d.id = p.id and p.v <> 'n/a' where cast(p.v as int) > 1
go

-- ## joins 24
create table t (id int primary key, s varchar(20), kind char(1), d varchar(20)); insert t values (1, '1', 'n', '2024-01-02'), (2, 'x', 't', 'nope'), (3, '5', 'n', '2024-05-06'), (4, null, 't', null), (5, '1,5', 't', '20240101'); create table n (k int primary key, v varchar(9), at date); insert n values (1, 'one', '2024-01-02'), (5, 'five', '2024-05-06'), (7, 'seven', null)
go
select t.id from t join n on n.k = 1 and t.s < 'a' and len(t.s) = 1 where cast(t.s as int) > 0 order by 1
go
select t.id from n join t on n.k = 1 and t.s < 'a' and len(t.s) = 1 where cast(t.s as int) > 0 order by 1
go
select t.id from t join n on n.k = 1 and isnumeric(t.s) = 1 where cast(t.s as int) > 0 and t.id < 5 order by 1
go
select t.id from t join n on n.k = 1 and t.id <> 2 where 100 / (t.id - 2) > 40 order by 1
go
select t.id from t join n on n.k = 1 join n m on m.k = 5 and t.id <> 2 where 100 / (t.id - 2) > 40 order by 1
go
select t.id from t join n on n.k = cast(t.s as int) join n m on m.k = 1 and upper(t.kind) = 'N' order by 1
go
select t.id from t join n on n.k = 1 and cast(t.s as int) > 1 where t.s like '[0-9]' order by 1
go
select t.id from t join n on n.k = 1 and cast(t.s as int) > 1 where isnumeric(t.s) = 1 order by 1
go
select t.id from t left join n on n.k = 1 and isnumeric(t.s) = 1 where cast(t.s as int) > 0 order by 1
go

-- ## joins 25
create table jua (id int primary key, x int, y int, s varchar(5)); create table jub (id int primary key, x int unique, y int, z int); create table juc (p int, q int, v int, primary key (p, q)); create table jud (k int, w int); create unique index dk on jud (k) where w > 0; create index dw on jud (w)
go
insert jua select value, nullif(value % 7, 3), value % 4, char(97 + value % 5) from generate_series(1, 14); insert jub select value, nullif(value + 1, 5), value % 3, value * 2 from generate_series(0, 6); insert juc select a.value, b.value, a.value * b.value from generate_series(1, 4) a cross join generate_series(0, 2) b; insert jud values (1, 1), (1, 0), (2, 5), (3, 0), (3, -1), (null, null), (4, 2)
go
create view ju1 as select a.id, a.x, a.y, b.y b2, b.z from jua a left join jub b on b.id = a.x
go
create view ju2 as select c.p, c.q, c.v, a.s, b.z from juc c left join jua a on a.id = c.p left join jub b on b.x = a.y
go
create view ju3 as select y, count(*) n, max(id) m from jua group by y
go
select * from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 order by 1
go
select * from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 order by 1, 3
go
select * from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 where t4.q is not null order by 1, 3
go
select * from (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 order by 1, 2
go
select * from (select t1.c1 c0, count(*) over (partition by t1.c0) c1 from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 left join (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 on t5.c0 = t1.c1 where t4.q is not null) t0 order by 1, 2
go
select * from (select t1.c1 c0, count(*) over (partition by t1.c0) c1 from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 left join (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 on t5.c0 = t1.c1 where t4.q is not null) t0 join jua t9 on t9.id = t0.c0 and t9.id > 0 order by 1, 2
go
select t0.*, t10.* from (select t1.c1 c0, count(*) over (partition by t1.c0) c1 from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 left join (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 on t5.c0 = t1.c1 where t4.q is not null) t0 cross apply (select t11.id c0, min(t11.z) c1 from jub t11 left join jub t12 on t12.y = t11.z and t12.x = t11.id where t11.x = t0.c1 group by t11.id) t10 order by 1, 2, 3
go
select t0.c0, sum(t0.c0) from (select t1.c1 c0, count(*) over (partition by t1.c0) c1 from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 left join (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 on t5.c0 = t1.c1 where t4.q is not null) t0 join jua t9 on t9.id = t0.c0 and t9.id > 0 cross apply (select t11.id c0, min(t11.z) c1 from jub t11 left join jub t12 on t12.y = t11.z and t12.x = t11.id where t11.x = t0.c1 group by t11.id) t10 group by t0.c0
go
select t0.*, t10.* from (select t1.c1 c0, count(*) over (partition by t1.c0) c1 from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 left join (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 on t5.c0 = t1.c1 where t4.q is not null) t0 cross apply (select t11.id c0, min(t11.z) c1 from jub t11 left join jub t12 on t12.y = t11.z and t12.x = t11.id left join (select t14.m c0, t14.n c1, t14.n c2 from ju3 t14 left join jua t15 on t15.id = t14.m and t15.x = t14.n left join ju2 t16 on t16.q = t15.y and t16.q = 2 left join jud t17 on t17.k = t14.n) t13 on t13.c0 = t12.id and t12.z is not null where t11.x = t0.c1 group by t11.id) t10 order by 1, 2, 3
go
select t0.c0, sum(t0.c0) from (select t1.c1 c0, count(*) over (partition by t1.c0) c1 from (select t3.p c0, sum(t3.p) c1 from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) t1 left join juc t4 on t4.q = t1.c1 and t4.q = 2 left join (select t6.m c0, t6.n c1 from ju3 t6 full join ju1 t7 on t7.y = t6.y and t7.x = t6.n full join jub t8 on t8.x = t6.y) t5 on t5.c0 = t1.c1 where t4.q is not null) t0 join jua t9 on t9.id = t0.c0 and t9.id > 0 cross apply (select t11.id c0, min(t11.z) c1 from jub t11 left join jub t12 on t12.y = t11.z and t12.x = t11.id left join (select t14.m c0, t14.n c1, t14.n c2 from ju3 t14 left join jua t15 on t15.id = t14.m and t15.x = t14.n left join ju2 t16 on t16.q = t15.y and t16.q = 2 left join jud t17 on t17.k = t14.n) t13 on t13.c0 = t12.id and t12.z is not null where t11.x = t0.c1 group by t11.id) t10 group by t0.c0
go

-- ## joins 26
create table a (id int primary key, x int); insert a values (1, 1), (2, null), (3, 3); create table c (p int, q int, primary key (p, q)); insert c values (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (2, 2); create table h (p int, q int); insert h select p, q from c
go
create view v as select c.p, c.q, a.x from c left join a on a.id = c.p
go
select c.p, sum(c.p) from a right join c on c.q = a.id and c.q = 1 group by c.p
go
select c.p, c.q, a.id from a right join c on c.q = a.id and c.q = 1 order by 1, 2
go
select h.p, sum(h.p) from a right join h on h.q = a.id and h.q = 1 group by h.p
go
select h.p, h.q, a.id from a right join h on h.q = a.id and h.q = 1 order by 1, 2
go
select v.p, sum(v.p) from a right join v on v.q = a.id and v.q = 1 group by v.p
go
select v.p, v.q, a.id from a right join v on v.q = a.id and v.q = 1 order by 1, 2
go
select v.p, v.q, a.id from a right join v on v.q = a.id and v.q = 1 and a.x is not null order by 1, 2
go
select v.p, v.q, a.id from v left join a on v.q = a.id and v.q = 1 order by 1, 2
go
select v.p, v.q, a.id from a full join v on v.q = a.id and v.q = 1 order by 1, 2
go
select d.p, d.q, a.id from a right join (select p, q from c) d on d.q = a.id and d.q = 1 order by 1, 2
go
select d.p, d.q, a.id from a right join (select p, q from c left join a on a.id = c.p) d on d.q = a.id and d.q = 1 order by 1, 2
go
select d.p, d.q, a.id from a right join (select p, q from c join a on a.id = c.p) d on d.q = a.id and d.q = 1 order by 1, 2
go
select d.p, d.q, a.id from a right join (select p, q from c group by p, q) d on d.q = a.id and d.q = 1 order by 1, 2
go
select d.p, d.q, a.id from a right join (select distinct p, q from c) d on d.q = a.id and d.q in (1, 2) order by 1, 2
go
select d.p, d.q, a.id from a right join (select p, q from c union all select 9, 9) d on d.q = a.id and d.q > 0 order by 1, 2
go
with d as (select p, q from c left join a on a.id = c.p) select d.p, d.q, a.id from a right join d on d.q = a.id and d.q = 1 order by 1, 2
go
select d.p, d.q, a.id from a left join (select p, q from c left join a on a.id = c.p) d on d.q = a.id and a.id = 1 order by 1, 2, 3
go
select d.p, d.q, a.id from a full join (select p, q from c left join a on a.id = c.p) d on d.q = a.id and a.id = 1 order by 1, 2, 3
go

-- ## joins 27
create table jua (id int primary key, x int, y int, s varchar(5)); create table jub (id int primary key, x int unique, y int, z int); create table juc (p int, q int, v int, primary key (p, q)); create table jud (k int, w int); create unique index dk on jud (k) where w > 0; create index dw on jud (w)
go
insert jua select value, nullif(value % 7, 3), value % 4, char(97 + value % 5) from generate_series(1, 14); insert jub select value, nullif(value + 1, 5), value % 3, value * 2 from generate_series(0, 6); insert juc select a.value, b.value, a.value * b.value from generate_series(1, 4) a cross join generate_series(0, 2) b; insert jud values (1, 1), (1, 0), (2, 5), (3, 0), (3, -1), (null, null), (4, 2)
go
create view ju1 as select a.id, a.x, a.y, b.y b2, b.z from jua a left join jub b on b.id = a.x
go
create view ju2 as select c.p, c.q, c.v, a.s, b.z from juc c left join jua a on a.id = c.p left join jub b on b.x = a.y
go
create view ju3 as select y, count(*) n, max(id) m from jua group by y
go
select t3.p, sum(t3.p) from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p
go
select t3.p, sum(t3.p) from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 group by t3.p
go
select * from (select t3.p, sum(t3.p) c from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 group by t3.p) x order by 1
go
select * from (select t3.p, count(*) c from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 group by t3.p) x order by 1
go
select * from (select t3.p, count(*) c from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) x order by 1
go
select * from (select t3.p, count(*) c from jua t2 right join juc t3 on t3.q = t2.id and t3.q = 1 and t2.x is not null group by t3.p) x order by 1
go
select * from (select t3.p from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1) x order by 1
go
select * from (select t3.p, t3.q from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1) x order by 1, 2
go
select t3.p from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1 order by 1
go
select t3.p from jua t2 right join juc t3 on t3.q = t2.id and t3.q = 1 order by 1
go
select t3.p from jua t2 right join juc t3 on t3.q = t2.id and t3.q in (1, 2) order by 1
go
select t3.p from jua t2 right join juc t3 on t3.p = t2.id and t3.p = 1 order by 1
go
select t3.p from jua t2 right join juc t3 on t3.p = t2.id and t3.p > 1 order by 1
go
select t3.p from jua t2 right join juc t3 on t3.p = t2.id and t3.v > 1 order by 1
go
select t3.p from jua t2 right join juc t3 on t3.p = t2.id and t2.x = 1 order by 1
go
select t3.p from juc t3 left join jua t2 on t3.p = t2.id and t3.p = 1 order by 1
go
select sum(t3.p) from jua t2 right join juc t3 on t3.q = t2.id and t3.q = 1
go
select count(t3.p) from jua t2 right join ju2 t3 on t3.q = t2.id and t3.q = 1
go

-- ## joins 28
create table a (id int primary key, x int); insert a values (1, 1), (2, null), (3, 3); create table c (p int, q int, primary key (p, q)); insert c values (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (2, 2)
go
select * from (select c.p, sum(c.p) s from a right join c on c.q = a.id and c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, sum(c.p) s from c left join a on a.id = c.q and c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, sum(c.q) s from c full join a on a.id = c.q and c.q = 1 where c.p > 0 group by c.p) x order by 1
go
select * from (select a.id, sum(c.p) s from c left join a on a.id = c.p group by a.id) x order by 1
go
select * from (select c.p, sum(c.p) s from c join a on a.id = c.q and c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, sum(c.p) s from c left join a on a.id = c.q where c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, c.q, sum(c.p) s from c left join a on a.id = c.q group by c.p, c.q) x where q = 1 order by 1
go
select p, count(*) from (select distinct c.p, a.x from c left join a on a.id = c.q and c.q = 1) x group by p order by 1
go

-- ## joins 29
create table a (p int, q int, primary key (p, q)); insert a values (0, 0), (1, 0), (1, 1); create table b (p int primary key, v int); insert b values (0, 5), (1, null), (7, 1); create table d (p int); insert d values (0), (9)
go
select t0.p, t2.c, t2.s from a t0 left join (select p, v, count(distinct p) c, sum(p) s from b group by p, v) t2 on t2.p = t0.q and t2.v = 5 order by 1, 2
go
select t0.p, t2.c from a t0 left join (select p, v, count(distinct p) c from b group by p, v) t2 on t2.p = t0.q + 5 order by 1, 2
go
select x.p, x.c from (select t0.p, t2.c from a t0 left join (select p, v, count(distinct p) c from b group by p, v) t2 on t2.p = t0.q + 5) x order by 1, 2
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, v, count(distinct p) c from b group by p, v) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d left join (select t0.p, t2.c from a t0 left join (select p, v, count(distinct p) c from b group by p, v) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d join (select t0.p, t2.c from a t0 left join (select p, count(*) c from b group by p) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, count(*) c from b group by p) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, count(p) c from b group by p) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, isnull(v, 3) c from b) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, 3 c from b) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, max(isnull(v, 3)) c from b group by p) t2 on t2.p = t0.q + 5) x on x.p = d.p order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 left join (select p, count(distinct v) c from b group by p) t2 on t2.p = t0.q + 5 and t2.p = 1) x on x.p = d.p and x.p = 1 order by 1, 2, 3
go
select d.p, x.p, x.c from d full join (select t0.p, t2.c from a t0 full join a t1 on t1.q = 2 left join (select v p, p q, count(distinct p) c from b group by v, p) t2 on t2.p = t0.q and t2.q = t1.q and t2.p = 1 where t1.p >= 0) x on x.p = d.p order by 1, 2, 3
go
select t0.p, t2.c from a t0 full join a t1 on t1.q = 2 left join (select v p, p q, count(distinct p) c from b group by v, p) t2 on t2.p = t0.q and t2.q = t1.q and t2.p = 1 where t1.p >= 0 order by 1, 2
go
select x.p, x.c from (select t0.p, t2.c from a t0 full join a t1 on t1.q = 2 left join (select v p, p q, count(distinct p) c from b group by v, p) t2 on t2.p = t0.q and t2.q = t1.q and t2.p = 1 where t1.p >= 0) x order by 1, 2
go

-- ## joins 30
create table a (p int, q int, primary key (p, q)); insert a values (0, 0), (1, 0), (1, 1); create table b (p int primary key, v int, s varchar(9)); insert b values (0, 5, 'x'), (1, null, null), (7, 1, 'z'); create table d (p int); insert d values (0), (1), (9)
go
create view bv as select p, isnull(v, 3) c, v + 1 e, case when v is null then 'none' else 'some' end t, 7 k, coalesce(s, '-') s, concat(s, '!') u, s + '?' w from b
go
create view av as select a.p, a.q, bv.c, bv.e, bv.t, bv.k, bv.s, bv.u, bv.w from a left join bv on bv.p = a.q + 5
go
select * from av order by p, q
go
select d.p, av.c, av.e, av.t, av.k, av.s, av.u, av.w from d left join av on av.p = d.p order by 1
go
select av.p, av.c, av.t from av where av.c = 3
go
select av.p, av.c, av.t from av where av.c is null order by 1
go
select count(av.c), count(av.t), count(av.k), count(av.e) from av
go
select x.c from (select av.p, av.c from av) x where x.p = 1
go
select x.c + 1, x.k from (select av.p, av.c, av.k from av) x where x.p = 1
go
select d.p, x.n from d left join (select a.p, bv.c + 1 n from a left join bv on bv.p = a.q + 5) x on x.p = d.p order by 1
go
select d.p, x.n from d left join (select a.p, isnull(bv.c, 8) n from a left join bv on bv.p = a.q + 5) x on x.p = d.p order by 1
go
select d.p, x.n from d outer apply (select a.p, bv.c n from a left join bv on bv.p = a.q + 5 where a.p = d.p) x order by 1
go
select d.p, x.n from d outer apply (select a.p, y.n from a outer apply (select isnull(b.v, 3) n from b where b.p = a.q + 5) y where a.p = d.p) x order by 1
go
select x.p, x.n from (select a.p, y.n from a outer apply (select isnull(b.v, 3) n from b where b.p = a.q + 5) y) x order by 1
go
select x.p, x.c from (select a.p, bv.c from bv right join a on bv.p = a.q + 5) x order by 1
go
select x.p, x.c from (select a.p, bv.c from bv full join a on bv.p = a.q + 5) x order by 1, 2
go
with w as (select a.p, bv.c, bv.k from a left join bv on bv.p = a.q + 5) select d.p, w.c, w.k from d left join w on w.p = d.p order by 1
go
select x.c, count(*) from (select a.p, bv.c from a left join bv on bv.p = a.q + 5) x group by x.c
go
select sum(x.c), max(x.t) from (select a.p, bv.c, bv.t from a left join bv on bv.p = a.q + 5) x
go
create table m (p int primary key, c int); insert m values (0, 100), (1, 100); update m set c = av.c from m join av on av.p = m.p and av.q = 0; select * from m order by p
go
insert m select 10 + p + q, c from av; select * from m order by p
go
merge m using (select p, c from av where q = 0) s on s.p = m.p when matched then update set c = isnull(s.c, -1); select * from m order by p
go
select p, c into m2 from av; select * from m2 order by p
go
select (select max(x.c) from (select bv.c from a left join bv on bv.p = a.q + 5 where a.p = d.p) x) from d order by d.p
go
select row_number() over (order by x.p, x.q), x.c from (select a.p, a.q, bv.c from a left join bv on bv.p = a.q + 5) x
go

-- ## joins 31
create table a (id int primary key, x int); insert a values (1, 1), (2, null), (3, 3); create table c (p int, q int, primary key (p, q)); insert c values (1, 0), (1, 1), (1, 2), (2, 0), (2, 1), (2, 2); create table b (p int primary key, v int, s varchar(9)); insert b values (0, 5, 'x'), (1, null, null), (7, 1, 'z')
go
create view bv as select p, isnull(v, 3) c, v + 1 e, case when v is null then 'none' else 'some' end t, 7 k, concat(s, '!') u from b
go
create view cv as select c.p, c.q, bv.c, bv.e, bv.t, bv.k, bv.u from c left join bv on bv.p = c.q + 5
go
select * from (select c.p, sum(c.p) s from a right join c on c.q = a.id and c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, sum(c.p) s from c left join a on a.id = c.q and c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, sum(c.q) s from c full join a on a.id = c.q and c.q = 1 where c.p > 0 group by c.p) x order by 1
go
select * from (select a.id, sum(c.p) s from c left join a on a.id = c.p group by a.id) x order by 1
go
select * from (select c.p, sum(c.p) s from c join a on a.id = c.q and c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, sum(c.p) s from c left join a on a.id = c.q where c.q = 1 group by c.p) x order by 1
go
select * from (select c.p, c.q, sum(c.p) s from c left join a on a.id = c.q group by c.p, c.q) x where q = 1 order by 1
go
select p, count(*) from (select distinct c.p, a.x from c left join a on a.id = c.q and c.q = 1) x group by p order by 1
go
select a.id, cv.c, cv.e, cv.t, cv.k, cv.u from a left join cv on cv.p = a.id and cv.q = 0 order by 1
go
select a.id, cv.c, cv.e, cv.t, cv.k, cv.u from a left join cv on cv.p = a.id and cv.q = 2 order by 1
go
select p, q from cv where c is null order by 1, 2
go
select p, q from cv where c = 3
go
select count(c), count(t), count(k), count(*) from cv
go
select sum(c), max(t) from cv where q < 2
go
select x.c + 1, x.k from (select p, q, c, k from cv) x where x.p = 1 and x.q = 1
go
select c, count(*) from cv group by c order by 1
go
select x.p, x.n from (select c.p, c.q, y.n from c outer apply (select isnull(b.v, 3) n from b where b.p = c.q + 5) y) x where x.q > 0 order by x.p, x.q
go
select x.p, x.n from (select c.p, c.q, y.n from c left join (select p, count(v) n from b group by p) y on y.p = c.q + 5) x where x.q > 0 order by x.p, x.q
go
select x.p, x.n from (select c.p, c.q, isnull(bv.c, 8) n from c left join bv on bv.p = c.q + 5) x where x.q > 0 order by x.p, x.q
go

-- ## joins 32
create table t (id int primary key, x xml, h hierarchyid, sv sql_variant, s varchar(9))
go
insert t (id, x, h, sv, s) values (1, '<a>1</a>', '/1/', cast(1 as int), '1')
go
insert t (id, x, h, sv, s) values (2, '<a>x</a>', '/2/', 'x', 'x')
go
insert t (id) values (3)
go
insert t (id, x, h, sv, s) values (4, '<a>5</a>', '/1/5/', cast(5 as bigint), '5')
go
create table n (k int primary key, h hierarchyid, v varchar(9)); insert n values (1, '/1/', 'one'), (5, '/1/5/', 'five'), (9, '/9/', 'nine')
go
select t.id, n.k from t join n on n.k = t.x.value('(/a)[1]', 'int') where t.x.exist('/a[. castable as xs:int]') = 1 order by 1
go
select t.id, n.k from t join n on n.k = t.x.value('(/a)[1]', 'int') where isnumeric(t.x.value('(/a)[1]', 'varchar(9)')) = 1 order by 1
go
select t.id, n.k from t join n on n.h = t.h where t.h.GetLevel() = 1 order by 1
go
select t.id, n.k from t join n on n.h.IsDescendantOf(t.h) = 1 where t.s <> 'x' order by 1, 2
go
select t.id, n.k from t join n on n.k = cast(t.sv as int) where sql_variant_property(t.sv, 'BaseType') in ('int', 'bigint') order by 1
go
select t.id, n.k from t left join n on n.k = cast(t.sv as int) where sql_variant_property(t.sv, 'BaseType') <> 'varchar' order by 1
go
select t.id, n.k from t join n on n.h = hierarchyid::Parse('/' + t.s + '/') where t.s not like '%[^0-9]%' order by 1
go
select t.id, y.c from t outer apply (select isnull(n.v, '-') c from n where n.h = t.h) y order by 1
go
select x.id, x.c from (select t.id, y.c from t outer apply (select isnull(n.v, '-') c from n where n.h = t.h) y) x order by 1
go
select x.id, x.c from (select t.id, y.c from t left join (select h, n.h.ToString() + '!' c, h.GetLevel() l from n) y on y.h = t.h) x order by 1
go
select x.id, x.l, x.d from (select t.id, y.l, y.d from t left join (select h, h.GetLevel() l, isnull(h.GetAncestor(9).ToString(), 'none') d from n) y on y.h = t.h) x order by 1
go

-- ## joins 33
create table a (p int, q int, v int); insert a values (1, 1, 5), (1, 2, null), (2, 1, 7)
go
select distinct t.p, t2.c from a t cross apply (select isnull(t.v, 2) c where t.p > 0) t2
go
select x.c, count(*) n from (select distinct t2.c, t2.k from a t cross apply (select isnull(t.v, 2) c, t.q k where t.p > 0) t2) x group by x.c
go
select x.c from (select distinct t2.c, t2.k from a t cross apply (select isnull(t.v, 2) c, t.q k where t.p > 0) t2) x order by 1
go
select x.k from (select distinct t2.c, t2.k from a t cross apply (select isnull(t.v, 2) c, t.q k where t.p > 0) t2) x order by 1
go
select x.k from (select distinct t2.c, t2.k from a t cross apply (select t.v + 1 c, t.q k where t.p > 0) t2) x order by 1
go
select x.k from (select distinct t2.c, t2.k from a t cross apply (select t.v c, t.q k where t.p > 0) t2) x order by 1
go
select x.k from (select distinct t2.k, t2.c from a t cross apply (select t.v + 1 c, t.q k) t2) x order by 1
go
select x.k from (select distinct t2.k, t2.c from a t outer apply (select t.v + 1 c, t.q k where t.p = 1) t2) x order by 1
go
select x.k from (select t2.k, t2.c from a t cross apply (select t.v + 1 c, t.q k where t.p > 0) t2 group by t2.k, t2.c) x order by 1
go
select x.k, count(*) from (select distinct t2.k, t2.c from a t cross apply (values (t.v + 1, t.q)) t2(c, k)) x group by x.k order by 1
go
select count(*) from (select distinct t2.k, t2.c from a t cross apply (select t.v + 1 c, t.q k where t.p > 0) t2) x
go

-- ## joins 34
create table a (id int primary key, k int, s varchar(9)); insert a values (1, 1, '1'), (2, null, 'x'), (3, 3, '3'), (4, 1, null); create table b (id int primary key, k int, w int); insert b values (1, 1, 5), (2, 1, 6), (3, null, 7), (4, 9, 8); create table c (id int primary key, w int); insert c values (1, 5), (2, 6), (3, null)
go
select a.id, b.id, c.id from a join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id from a left join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id from a right join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id from a full join b on b.w > 5 join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id from a join b on b.w > 5 left join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id from a join b on b.w > 5 right join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id from a join b on b.w > 5 full join c on a.k = b.k order by 1, 2, 3
go
select a.id, b.id, c.id, d.id from a join b on b.w > 5 right join c on c.id = b.id join a d on a.k = b.k order by 1, 2, 3, 4
go
select a.id, b.id, c.id, d.id from a join b on b.w > 5 left join c on c.id = b.id join a d on a.k = b.k order by 1, 2, 3, 4
go
select a.id, b.id, c.id, d.id from a join b on b.w > 5 join c on c.w > 1 join a d on a.k = b.k and c.w = b.w order by 1, 2, 3, 4
go
select a.id, b.id from a join b on b.w > 5 where a.k = b.k order by 1, 2
go
select a.id, b.id from a left join b on b.w > 5 where a.k = b.k order by 1, 2
go
select a.id, b.id from a join b on b.w > a.id where a.k = b.k and a.s = '1' order by 1, 2
go
select a.id, b.id from a join b on b.w > 5 where a.s = b.k and isnumeric(a.s) = 1 order by 1, 2
go
select a.id, b.id, c.id from a join b on b.w > 5 join c on a.k = b.k where a.id = 1 order by b.id
go
select a.id, x.n from a join b on b.w > 5 cross apply (select count(*) n from c where c.w = b.w) x where a.k = b.k order by 1, 2
go
select a.id, d.id from a join (select id, k, count(*) over () n from b) d on d.n > 1 where a.k = d.k order by 1, 2
go
update a set k = b.w from a join b on b.w > 5 where a.k = b.k and a.id = 1; select id, k from a order by id
go

-- ## joins 35
create table t (id int not null primary key nonclustered, x varchar(20), y int)
go
create nonclustered columnstore index ix on t (x, id)
go
select ic.index_column_id, ic.key_ordinal, ic.is_included_column, c.name, ic.column_store_order_ordinal from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id where i.name = 'ix' order by ic.index_column_id
go
select c.name from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id where i.name = 'ix' order by ic.key_ordinal
go
drop index ix on t; create nonclustered columnstore index ix on t (id, x)
go
select ic.index_column_id, ic.key_ordinal, ic.is_included_column, c.name from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id where i.name = 'ix' order by ic.index_column_id
go
select c.name from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id where i.name = 'ix' order by ic.key_ordinal
go

-- ## joins 36
create table t (id int, x varchar(20), y int)
go
create nonclustered columnstore index idx_xid on t (x, id); create index idx_y on t (y)
go
select ind_col.index_id, col.name, ind_col.is_included_column from sys.columns as col join sys.tables as tab on tab.object_id = col.object_id join sys.index_columns as ind_col on ind_col.column_id = col.column_id and ind_col.object_id = tab.object_id join sys.schemas as sch on sch.schema_id = tab.schema_id where tab.name = 't' and sch.name = 'dbo'
go
declare @t sysname = 't', @s sysname = 'dbo'; select ind_col.index_id, col.name, ind_col.is_included_column from sys.columns as col join sys.tables as tab on tab.object_id = col.object_id join sys.index_columns as ind_col on ind_col.column_id = col.column_id and ind_col.object_id = tab.object_id join sys.schemas as sch on sch.schema_id = tab.schema_id where tab.name = @t and sch.name = @s order by ind_col.index_id, ind_col.key_ordinal
go

-- ## joins 37
create table a (id int primary key, k int, v int); insert a values (1, 1, 7), (2, 2, 8), (3, 3, 9); create table b (id int primary key, k int); insert b values (1, 9), (2, 5); create table c (id int, k int); insert c values (1, 1), (5, 2), (6, null)
go
create view w as select a.id, a.k from a left join (select id from b) v on v.id = a.id
go
create view w2 as select id, k from w
go
create view wr as select a.id, a.k from (select id from b) v right join a on v.id = a.id
go
create view wb as select id, k from b
go
create view wv as select a.id, a.k from a left join wb on wb.id = a.id
go
select a.id, c.id from a, b join c on c.id > 0 where c.k = a.k order by 1, 2
go
create procedure p as select a.id, c.id from a, b join c on c.id > 0 where c.k = a.k order by 1, 2
go
exec p
go
select a.id, b.id, c.id from a, b join c on c.id > 0 join a d on d.id = c.k where c.k = a.k and b.id = d.id order by 1, 2, 3
go
update w set k = 55 where id = 1; select id, k from a order by id
go
update w2 set k = k + 1 where id = 1; select id, k from a order by id
go
update wr set k = 57 where id = 3; select id, k from a order by id
go
update wv set k = 58 where id = 3; select id, k from a order by id
go
with q as (select a.id, a.k from a left join (select id from b) v on v.id = a.id) update q set k = 59 where id = 2; select id, k from a order by id
go
update q set k = 60 from (select a.id, a.k from a left join (select id from b) v on v.id = a.id) q where q.id = 2; select id, k from a order by id
go
merge w using (select 1 id) s on s.id = w.id when matched then update set k = 61; select id, k from a order by id
go
update w set k = 62 output inserted.id, deleted.k, inserted.k where id = 1
go
insert w (id, k) values (9, 9); select id, k from a order by id
go
delete w where id = 9
go
declare c cursor for select id, k from w for update; open c; fetch next from c; update w set k = 63 where current of c; close c; deallocate c; select id, k from a order by id
go
declare c cursor local keyset for select a.id, a.k from a left join (select id, k from b) v on v.id = a.id order by a.id; open c; fetch next from c; select @@cursor_rows; delete from b where id = 2; fetch next from c; select @@fetch_status; fetch next from c; select @@fetch_status; close c
go
declare c cursor local for select a.id, a.k from a left join (select id, k from b) v on v.id = a.id order by a.id; open c; fetch next from c; update b set k = 99 where current of c; close c; select * from b
go
create table p1 (id int, q int, s varchar(5)); create table d1 (id int); create table e1 (id int); insert p1 values (1, 2, '5'), (2, 0, 'x'); insert d1 values (1), (2); insert e1 values (1), (2)
go
select p.id from d1 d join p1 p on p.id = d.id and 10 / p.q > 0 join e1 e on e.id = d.id and exists (select 1 from d1 z where z.id = e.id) where isnumeric(p.s) = 1
go
select p.id from d1 d join p1 p on p.id = d.id and 10 / p.q > 0 join e1 e on e.id = d.id and exists (select 1 from d1 z where z.id = e.id) where len(p.s) = 1 and p.s <> 'x'
go

-- ## joins 38
create table a (id int primary key, k int, s varchar(9)); insert a values (1, 1, '1'), (2, null, 'x'), (3, 3, '3'), (4, 1, null); create table b (id int primary key, k int, w int); insert b values (1, 1, 5), (2, 1, 6), (3, null, 7), (4, 9, 8); create table c (id int primary key, w int); insert c values (1, 5), (2, 6), (3, null)
go
select a.id, c.id from a, b join c on c.id > 0 where c.w = a.k + 4 and c.id = a.id order by 1, 2
go
select a.id, b.id, c.id from a, b join c on c.id > 0 where c.id = a.id and b.id < 3 order by 1, 2
go
create table t (id int primary key, s varchar(20), kind char(1)); insert t values (1, '1', 'n'), (2, 'x', 't'), (3, '5', 'n'), (4, null, 't'), (5, '1,5', 't'); create table n (k int primary key, v varchar(9)); insert n values (1, 'one'), (5, 'five'), (7, 'seven')
go
select t.id from n join t on n.k = 1 and 100 / (t.id - 2) > 0 join n m on m.k = 5 and exists (select 1 from n z where z.k = m.k) where upper(t.kind) = 'N' order by 1
go

-- ## joins 39
create table a (p int, q int, v int); insert a values (1, 1, 1), (2, 1, 5), (3, 2, 3); create table b (p int, v int); insert b values (1, 7), (2, 8)
go
select t3.p from (select p, v from b) t0 cross apply (select p from (select v from a t9 where t9.p in (select t9.v)) z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select p from (select v from a) z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select t0.p from (select v from a) z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select t0.p from a z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select t0.p + z.v p from a z) t3 order by 1
go
select t3.p, t0.p from (select p, v from b) t0 cross apply (select t0.p from a z) t3 order by 1
go
select t3.p, t3.v from (select p, v from b) t0 cross apply (select t0.p, z.v from a z) t3 order by 1, 2
go
select t3.p from (select p + 1 p, v from b) t0 cross apply (select t0.p from a z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select t0.p) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (values (t0.p)) t3(p) order by 1
go
select t3.p from (select p, v from b) t0 outer apply (select t0.p from a z where z.p = t0.p) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select top 1 t0.p from a z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select max(t0.p + z.p) p from a z) t3 order by 1
go
select t3.p from (select p, v from b) t0 cross apply (select z.p from a z where z.p = t0.p) t3 order by 1
go
create view bw as select p, v from b
go
select t3.p from bw t0 cross apply (select t0.p from a z) t3 order by 1
go
with c as (select p, v from b) select t3.p from c t0 cross apply (select t0.p from a z) t3 order by 1
go

-- ## joins 40
create table a (p int, q int, v int); insert a values (1, 1, 1), (2, 1, 5), (3, 2, 3); create table b (p int, v int, u int); insert b values (1, 7, 3), (2, 8, 4); create table c (k int, u int); insert c values (10, 100), (11, 200)
go
create function f (@x int) returns table as return select @x p, @x + 1 r
go
create function m (@x int) returns @t table (p int, r int) as begin insert @t values (@x, @x + 1); return end
go
select t3.p from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 order by 1
go
select t3.u from (select p, u from b) t0 cross apply (select u from (select v from a) z where v = p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply dbo.f(p) t3 order by 1
go
select t3.p, t3.r from (select p, u from b) t0 cross apply dbo.f(p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply dbo.m(p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply (values (p)) t3(p) order by 1
go
select t3.p from (select p, u from b) t0 cross apply (values (p), (u)) t3(p) order by 1
go
select t3.p from (select p, u from b) t0 cross apply (select p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply (select p union all select u) t3 order by 1
go
select t3.value from (select p, concat(u, ',', u) value from b) t0 cross apply string_split(value, ',') t3 order by 1
go
select t3.value from (select p, u value from b) t0 cross apply generate_series(value, value + 1) t3 order by 1
go
select t3.value from (select p, concat('[', u, ']') value from b) t0 cross apply openjson(value) t3 order by 1
go
select t0.p, (select max(d.x) from (select a.v + u x from a) d join c on c.k = d.x + 2) m from (select p, u from b) t0 order by 1
go
select t0.p, (select max(d.x) from (select a.v + u x from a) d cross join c) m from (select p, u from b) t0 order by 1
go
select t0.p from (select p, u from b) t0 where exists (select 1 from (select a.v + u x from a) d cross join c where d.x = 4) order by 1
go
select t4.u from (select p, u from b) t0 cross apply (select p + 1 g from (select 1 o) y) t1 cross apply (select u from (select v from a where v = g) z) t4 order by 1
go
select t4.g from (select p, u from b) t0 cross apply (select p + 1 g from (select 1 o) y) t1 outer apply (select g from (select v from a where v = 1) z) t4 order by 1
go
create view bz as select p, u from b
go
select t3.p from bz t0 cross apply (select p from (select v from a) z) t3 order by 1
go
with w as (select p, u from b) select t3.p from w t0 cross apply (select p from (select v from a) z) t3 order by 1
go
update t0 set u = t3.p from bz t0 cross apply (select p from (select v from a where v = 1) z) t3; select p, u from b order by 1
go
select distinct t3.p from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 order by 1
go
select t3.p, count(*) from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 group by t3.p order by 1
go
select t0.p from b t0 where exists (select 1 from c cross join (select a.v + t0.u x from a) d where d.x = 4) order by 1
go
select t0.p, (select max(e.v) from c join (select a.v + t0.u x from a) d on d.x > 0 join a e on e.v = d.x) m from b t0 order by 1
go
select t0.p, (select count(*) from (select a.v + t0.u x from a) d join a e on e.v = d.x where d.x = 5) m from b t0 order by 1
go
select t0.p, (select count(*) from a e join (select a.v + t0.u x from a) d on e.v = d.x) m from b t0 order by 1
go

-- ## joins 41
create table a (p int, q int, v int); insert a values (1, 1, 1), (2, 1, 5), (3, 2, 3); create table b (p int, v int, u int); insert b values (1, 7, 3), (2, 8, 4); create table c (k int, u int); insert c values (10, 100), (11, 200)
go
create function f (@x int) returns table as return select @x p, @x + 1 r
go
create function m (@x int) returns @t table (p int, r int) as begin insert @t values (@x, @x + 1); return end
go
create view bz as select p, u from b
go
select t3.p from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 order by 1
go
select t3.u from (select p, u from b) t0 cross apply (select u from (select v from a) z where v = p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply dbo.f(p) t3 order by 1
go
select t3.p, t3.r from (select p, u from b) t0 cross apply dbo.f(p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply dbo.m(p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply (values (p)) t3(p) order by 1
go
select t3.p from (select p, u from b) t0 cross apply (values (p), (u)) t3(p) order by 1
go
select t3.p from (select p, u from b) t0 cross apply (select p) t3 order by 1
go
select t3.p from (select p, u from b) t0 cross apply (select p union all select u) t3 order by 1
go
select t3.value from (select p, concat(u, ',', u) value from b) t0 cross apply string_split(value, ',') t3 order by 1
go
select t3.value from (select p, u value from b) t0 cross apply generate_series(value, value + 1) t3 order by 1
go
select t3.value from (select p, concat('[', u, ']') value from b) t0 cross apply openjson(value) t3 order by 1
go
select t0.p, (select max(d.x) from (select a.v + u x from a) d join c on c.k = d.x + 2) m from (select p, u from b) t0 order by 1
go
select t0.p, (select max(d.x) from (select a.v + u x from a) d cross join c) m from (select p, u from b) t0 order by 1
go
select t0.p from (select p, u from b) t0 where exists (select 1 from (select a.v + u x from a) d cross join c where d.x = 4) order by 1
go
select t4.u from (select p, u from b) t0 cross apply (select p + 1 g from (select 1 o) y) t1 cross apply (select u from (select v from a where v = g) z) t4 order by 1
go
select t4.g from (select p, u from b) t0 cross apply (select p + 1 g from (select 1 o) y) t1 outer apply (select g from (select v from a where v = 1) z) t4 order by 1
go
select t3.p from bz t0 cross apply (select p from (select v from a) z) t3 order by 1
go
with w as (select p, u from b) select t3.p from w t0 cross apply (select p from (select v from a) z) t3 order by 1
go
select distinct t3.p from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 order by 1
go
select t3.p, count(*) from (select p, u from b) t0 cross apply (select p from (select v from a) z) t3 group by t3.p order by 1
go
select t0.p from b t0 where exists (select 1 from c cross join (select a.v + t0.u x from a) d where d.x = 4) order by 1
go
select t0.p, (select max(e.v) from c join (select a.v + t0.u x from a) d on d.x > 0 join a e on e.v = d.x) m from b t0 order by 1
go
select t0.p, (select count(*) from (select a.v + t0.u x from a) d join a e on e.v = d.x where d.x = 5) m from b t0 order by 1
go
select t0.p, (select count(*) from a e join (select a.v + t0.u x from a) d on e.v = d.x) m from b t0 order by 1
go

-- ## joins 42
create table k (p int primary key, v int); insert k values (0, 5), (1, 1), (2, 0)
go
select t3.p from (select p, v from k) t0 cross apply (select p from (select v from k t0 where t0.p in (select t0.v)) z) t3 order by 1
go
select t3.p from (select p, v from k) t0 cross apply (select p from (select v from k t0 where t0.p >= (select t0.v)) z) t3 order by 1
go
select t0.p, (select count(*) from k t0 where t0.p in (select t0.v)) n from (select p, v from k) t0 order by 1
go

-- ## joins 43
create table a (p int, q int, v int); insert a values (0, 0, 1), (1, 1, 2), (2, 0, 3), (2, 2, 4); create table b (p int primary key, q int); insert b values (0, 5), (1, null), (2, 6)
go
select t0.p, t1.p, t3.n from a t0 join a t1 on t0.p = 2 cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = t0.q) t3 order by 1, 2, 3
go
select t1.p, t3.n from a t1 cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = 2) t3 order by 1, 2
go
select t0.p, t1.p, t3.n from a t0 join a t1 on t0.p = 2 join b t2 on t2.p = t1.v cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = t0.q) t3 order by 1, 2, 3
go
select x.n, x.k from (select t3.n, t2.p k from a t0 join a t1 on t0.p = 2 join b t2 on t2.p = t1.v cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = t0.q) t3) x where x.k = 1 order by 1, 2
go
select x.n, x.k from (select t3.n, t2.p k from a t0 join a t1 on t0.p = 2 join b t2 on t2.p = t1.v cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = t0.q) t3) x where x.k = 2 order by 1, 2
go
select x.n, x.k from (select t3.n, t2.p k from a t1 join b t2 on t2.p = t1.v cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = 1) t3) x where x.k = 2 order by 1, 2
go
select t3.n, t2.p k from a t1 join b t2 on t2.p = t1.v cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = 1) t3 where t2.p = 2 order by 1, 2
go
select t3.n, t2.p k from a t1 join b t2 on t2.p = t1.v cross apply (select count(z.q) n from (select t1.p, q from b) z where z.p = 1) t3 order by 1, 2
go
select t3.n, t2.p k from a t1 join b t2 on t2.p = t1.v cross apply (select count(*) n from (select t1.p, q from b) z where z.p = 1) t3 where t2.p = 2 order by 1, 2
go
select t3.p, t2.p k from a t1 join b t2 on t2.p = t1.v cross apply (select z.p from (select t1.p, q from b) z) t3 where t2.p = 2 order by 1, 2
go

-- ## joins 44
create table kg_a (p int, q int, v int, w int, primary key (p, q))
go
create table kg_b (p int primary key, q int, v int, w int)
go
create table kg_c (p int, q int not null, v int, w int, unique (q, p))
go
create table kg_d (p int, q int, v int, w int)
go
insert kg_a select a.value, b.value, nullif(a.value * b.value % 5, 2), a.value - b.value from generate_series(0, 3) a cross join generate_series(0, 2) b
go
insert kg_b select value, value % 3, nullif(value % 4, 3), value from generate_series(0, 5)
go
insert kg_c select nullif(a.value, 3), b.value, a.value + b.value, nullif(b.value, 1) from generate_series(0, 3) a cross join generate_series(0, 2) b
go
insert kg_d values (0, 0, 1, 1), (0, 0, 2, 2), (1, 0, null, 3), (1, 1, 4, null), (null, 1, 5, 5), (2, null, 6, 6)
go
create view kg_v as select a.p, a.q, b.v, a.w from kg_a a left join kg_b b on b.p = a.q
go
with w0 as (select t0.q p, q, t0.q v from kg_c t0) select x.w from kg_a b join (select t3.q p, t2.p q, max (t0.v) w from w0 t0 join w0 t1 on t0.p = 2 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = t0.q) t3 group by t3.q, t2.p) x on x.p = b.p and x.q = 1
go
with w0 as (select t0.q p, q, t0.q v from kg_c t0) select t3.q p, t2.p q, max (t0.v) w from w0 t0 join w0 t1 on t0.p = 2 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = t0.q) t3 group by t3.q, t2.p order by 1, 2
go
with w0 as (select t0.q p, q, t0.q v from kg_c t0) select t3.q p, t2.p q, max (t0.v) w from w0 t0 join w0 t1 on t0.p = 2 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = t0.q) t3 where t2.p = 1 group by t3.q, t2.p order by 1, 2
go
with w0 as (select t0.q p, q, t0.q v from kg_c t0) select t3.q p, t2.p q, t1.p r, t0.q s from w0 t0 join w0 t1 on t0.p = 2 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = t0.q) t3 where t2.p = 1 order by 1, 2, 3, 4
go
with w0 as (select t0.q p, q, t0.q v from kg_c t0) select distinct t3.q p, t2.p q, t1.p r from w0 t1 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = 2) t3 where t2.p = 1 order by 1, 2, 3
go
with w0 as (select t0.q p, q, t0.q v from kg_c t0) select distinct t3.q p, t2.p q, t1.p r from w0 t1 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = 2) t3 order by 1, 2, 3
go
select distinct t3.q p, t2.p q, t1.q r from kg_c t1 join kg_a t2 on t2.p = t1.q cross apply (select count (z.q) q from (select t1.q p, q from kg_b) z where z.p = 2) t3 where t2.p = 1 order by 1, 2, 3
go
select distinct t3.q p, t2.p q, t1.p r from (select q p, q v from kg_c) t1 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = 2) t3 where t2.p = 1 order by 1, 2, 3
go
select distinct t3.q p, t2.p q, t1.p r from (select q p, q v from kg_c) t1 join kg_a t2 on t2.p = t1.v cross apply (select count (*) q from kg_b z where t1.p = 2) t3 where t2.p = 1 order by 1, 2, 3
go
select distinct t3.q p, t2.p q from (select q p, q v from kg_c) t1 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = 2) t3 where t2.p = 1 order by 1, 2
go
select distinct t3.q p, t2.p q from (select q p, q v from kg_c) t1 join kg_a t2 on t2.p = t1.v cross apply (select count (z.q) q from (select t1.p, q from kg_b) z where z.p = 1) t3 where t2.p = 1 order by 1, 2
go

-- ## joins 45
create table a (k int, n int); create table b (k int, y int); create table c (k int, z int); insert a values (1, 1), (2, 2); insert b values (9, 20), (9, 30), (2, 40); insert c values (9, 7), (2, 8), (2, 9)
go
select p.y from (select k + 0 as k from a) v cross apply (select top (k) y from b order by y) p order by 1
go
select v.k, p.y from (select k + 0 as k from a) v cross apply (select y from b order by y offset k rows fetch next k rows only) p order by 1, 2
go
select v.n, (select max(y) from (select top (k) y from b order by y) q) m from (select k + 0 as k, n from a) v order by 1
go
select top (k) y from b
go
select p.y from (select k + 0 as k, n from a) v cross apply (select top (n) y from b order by y) p order by 1
go
select a.k, b.y, c.z from a cross apply (b join c on c.k = b.k) order by 1, 2, 3
go
select a.k, b.y, c.z from a outer apply (b join c on c.k = b.k) order by 1, 2, 3
go
select a.k, b.y, c.z from a cross apply (b join c on c.k = a.k) order by 1, 2, 3
go
select a.k, b.y, x.z from a cross apply (b cross apply (select z from c where c.k = b.k) x) order by 1, 2, 3
go
select a.k, b.y, x.z from a cross apply (b cross apply (select z from c where c.k = a.k) x) order by 1, 2, 3
go
select a.k, x.y from a cross apply ((select y from b where b.k = a.k) x cross join c) order by 1, 2
go
select a.k, b.y from a cross apply (b) order by 1, 2
go
select a.k, b.y, c.z from a cross apply (b left join c on c.k = b.k) join a d on d.k = a.k order by 1, 2, 3
go
select a.k, b.y, c.z from a outer apply (b join c on c.k = b.k and c.z > 100) order by 1, 2, 3
go

-- ## joins 46
create table a (p int, q int, v int); insert a values (0, 0, 1), (1, 1, 2), (2, 2, 3); create table c (p int, q int); insert c values (0, 0), (0, 1), (1, 0); create table d (p int, q int); insert d values (0, 0), (1, 1)
go
select t2.p, t3.w from d t0 join (values (2, 1)) t1 (p, q) on t1.q = 2 right join c t2 on t0.q = 2 cross apply (select sum(z.v) v, count(*) w from a z where z.p = t1.p) t3 order by 1, 2
go
select t2.p, t3.w from d t0 join (values (2, 1)) t1 (p, q) on t1.q = 2 right join c t2 on t0.q = 2 cross apply (select sum(z.v) v, count(*) w from a z where z.p = t1.p) t3 where t3.w in (t2.p) order by 1, 2
go
select t2.p, t3.w from d t0 join (values (2, 1)) t1 (p, q) on t1.q = 2 right join c t2 on t0.q = 2 cross apply (select sum(z.v) v, count(*) w from a z where z.p = t1.p) t3 where t3.w + 0 = t2.p order by 1, 2
go

-- ## joins 47
create table t (a int, b int); insert t values (1, 1), (2, 5)
go
create table u (a int, b int, c int); insert u values (7, 8, 9)
go
create function tf (@x int) returns table as return select @x + 1 a, @x b
go
create function tm (@x int) returns @r table (a int, b int) as begin insert @r values (@x + 1, @x) return end
go
select (select max(s.a) from u cross apply dbo.tf(s.a) s) from t s
go
select (select max(s.a) from u cross apply dbo.tm(s.a) s) from t s
go
select (select max(s.a) from u cross apply (select s.a + 10 a) s) from t s
go
select (select max(s.a) from u cross apply (select s.a + 10 a from t z where z.a = s.b) s) from t s
go
select (select max(s.value) from u cross apply string_split(cast(s.a as varchar(9)), ',') s) from t s
go
select (select max(s.value) from u cross apply generate_series(s.a, s.a + 3) s) from t s
go
select (select max(s.value) from u cross apply openjson(concat('[', s.a, ']')) s) from t s
go
select (select max(s.a) from u cross apply (values (s.a), (s.b)) s(a)) from t s
go
select (select max(s.a) from u outer apply dbo.tf(s.a) s join t v on v.a = 1) from t s
go
select (select max(v.a) from u outer apply dbo.tf(v.a) s join t v on v.a = 1) from t v
go
select (select max(z.a) from u cross apply dbo.tf(v.a) z cross join t v) from t v
go
select (select max(z.a) from u cross apply dbo.tf(v.a) z cross apply dbo.tf(z.a) v) from t v
go
select (select max(z.a) from u cross apply dbo.tf(v.b) z full join t v on 1 = 0) from t v
go
select (select max(z.a) from u cross apply (select v.b a) z right join t v on v.a = z.a) from t v
go
select (select max(s.a) from dbo.tf(s.a) s join dbo.tf(s.b) x on 1 = 1) from t s
go
select (select max(x.a) from dbo.tf(s.a) x join t s on 1 = 1) from t s
go
select (select max(x.a) from dbo.tf(c) x join t s on 1 = 1) from u
go
select (select max(x.a) from dbo.tf(a) x join t s on 1 = 1) from u
go
select (select max(x.a) from dbo.tf(s.nosuch) x join t s on 1 = 1) from u s
go
select (select max(x.a) from dbo.tf(s.c) x join t s on 1 = 1) from u s
go
select (select max(x.a) from (select s.c a) x join t s on 1 = 1) from u s
go
select x.a from dbo.tf(s.a) x join t s on 1 = 1
go
select s.a from dbo.tf(s.a) s
go
select (select max(s.a) from dbo.tf(s.a) s where s.b = 1) from t s
go
select (select max(q.a) from (select s.a from dbo.tf(s.a) s) q) from t s
go
select x.a from t s cross apply (select s.a from dbo.tf(s.b) s join dbo.tf(s.a) z on z.b = 2 or 1 = 1) x
go
delete s from t s where exists (select 1 from dbo.tf(s.a) s where s.a = 9)
go
merge t using (select x.a from t s cross apply (select s.a from dbo.tf(s.b) s) x) q on 1 = 0 when matched then delete; 
go
select (select sum(s.n) from s.x.nodes('/a') s(n)) from (select 1 x) s
go
select (select count(*) from x.nodes('/a') s(n)) from (select cast('<a/><a/>' as xml) x) s
go
select (select count(*) from s.x.nodes('/a') s(n)) from (select cast('<a/><a/>' as xml) x) s
go
create table v (a int primary key, k int, b int); insert v values (7, 1, 70), (1, 1, 10), (2, 2, 20)
go
select (select max(z.a) from u cross apply dbo.tf(v.a) z join v on v.a = u.a where v.k = 1) from t v
go
select (select max(z.a) from u cross apply dbo.tm(v.a) z join v on v.a = u.a where v.k = 1) from t v
go
select (select max(z.a) from u cross apply (select v.a + 1 a from t w where w.a = v.a) z join v on v.a = u.a where v.k = 1) from t v
go
select (select max(z.a) from t v, u cross apply dbo.tf(v.b) z) from t v
go
select (select max(z.a) from t v, u cross apply dbo.tf(u.b) z) from t v
go
select (select max(z.a) from t w, u cross apply dbo.tf(w.b) z) from t v
go
select (select max(z.a) from v cross apply dbo.tf(v.b) z) from t v
go
select (select max(x.a) from u cross apply dbo.tf(a) x) from t
go
select (select max(x.a) from u cross apply dbo.tf(c) x) from t
go
select (select max(x.a) from dbo.tf(a) x) from t
go
select (select max(x.a) from dbo.tf(b) x, v) from t
go
select z.a, (select count(*) from t s cross apply dbo.tf(s.a) z cross apply dbo.tf(z.a) y where y.b = z.a) from t z
go
select z.a from t z where exists (select 1 from u outer apply (select * from dbo.tf(z.a) z where z.b = 1) q where q.a = 2)
go
declare c cursor static for select (select max(s.a) from u cross apply dbo.tf(s.a) s) from t s; open c; fetch c; fetch c; close c; deallocate c
go
declare c cursor keyset for select s.a from t s where exists (select 1 from u cross apply dbo.tf(s.a) s where s.a = 2); open c; fetch c; fetch c; close c; deallocate c
go
update s set b = (select max(s.a) from u cross apply dbo.tf(s.a) s) from t s; select * from t
go
select s.a, x.n from t s cross apply (select count(*) n from u left join (select s.a k) s on s.k = u.a - 6) x
go
select s.a from t s where exists (select s.a from (values (s.a)) s(a) where s.a = 2)
go
select s.a from t s where exists (select s.a from u join (values (s.a)) s(a) on s.a = u.a - 6)
go

-- ## joins 48
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

