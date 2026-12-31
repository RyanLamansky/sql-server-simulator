-- ## json 1
create table zz_r (Id int primary key, Name nvarchar(20), AId int); create table zz_a (Id int primary key, Ints nvarchar(max), Name nvarchar(20)); insert zz_a values (1, '[1,2]', 'x'), (2, '[3]', 'y'); insert zz_r values (10, 'r', 1), (20, 's', 2)
go
select r.Id, r.Name from zz_r r inner join zz_a a on r.AId = a.Id where 2 in (select i.value from openjson(a.Ints) with (value int '$') as i)
go
select r.Id, a.Id from zz_r r inner join zz_a a on r.AId = a.Id where 2 in (select i.value from openjson(a.Ints) with (value int '$') as i)
go
select r.Id from zz_r r inner join zz_a a on r.AId = a.Id where exists (select 1 from openjson(a.Ints) with (value int '$') as i where i.value = 2)
go
SELECT [r].[Id], [r].[Name], [a].[Id], [a].[Name], [o].[Id], [o].[Name] FROM [zz_r] AS [r] INNER JOIN [zz_a] AS [a] ON [r].[AId] = [a].[Id] LEFT JOIN [zz_a] AS [o] ON [r].[AId] = [o].[Id] WHERE EXISTS (SELECT 1 FROM OPENJSON([a].[Ints]) WITH ([value] int '$') AS [i] WHERE [i].[value] = 2)
go
select r.Id from zz_r r left join zz_a a on r.AId = a.Id where 2 in (select i.value from openjson(a.Ints) with (value int '$') as i)
go
select a.Id from zz_a a where 2 in (select i.value from openjson(a.Ints) with (value int '$') as i)
go
select a.Id from zz_a a where exists (select 1 from openjson(a.Ints) with (value int '$') as i where i.value = 2)
go
select r.Id from zz_r r inner join zz_a a on r.AId = a.Id where (select count(*) from openjson(a.Ints) with (value int '$') as i) = 2
go
select r.Id from zz_r r inner join zz_a a on r.AId = a.Id where 2 in (select value from string_split(replace(replace(a.Ints, '[', ''), ']', ''), ','))
go
drop table zz_r, zz_a
go

-- ## json 2
create table zz_n (Id int primary key, CollectionAssociateId int null, [Int] int not null, Ints nvarchar(max) not null, Name nvarchar(max) not null, String nvarchar(max) not null); create table zz_a (Id int primary key, CollectionRootId int null, [Int] int not null, Ints nvarchar(max) not null, Name nvarchar(max) not null, O int null, R int not null, String nvarchar(max) not null); create table zz_r (Id int primary key, Name nvarchar(max) not null, O int null, R int not null); insert zz_n values (1, null, 8, '[1,2,3]', 'n', 's'), (2, 1, 9, '[1]', 'm', 't'); insert zz_a values (1, null, 8, '[1,2,3]', 'n', null, 1, 's'), (2, 1, 8, '[1,2,3]', 'n', 2, 1, 's'); insert zz_r values (1, 'x', null, 1), (2, 'y', 1, 2)
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints, n7.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_a a0 ON r.O = a0.Id INNER JOIN zz_n n2 ON a.R = n2.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, a0.Id, n2.Id
go
SELECT r.Id, s.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN (SELECT a1.Id, a1.CollectionRootId, a1.Ints, n5.Id AS Id2, n5.Ints AS Ints0 FROM zz_a a1 LEFT JOIN zz_n n5 ON a1.Id = n5.CollectionAssociateId) AS s ON r.Id = s.CollectionRootId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, s.Id, s.Id2
go
SELECT [r].[Id], [r].[Name], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Ints], [a0].[Ints], [n6].[Id], [n6].[Ints], [n].[Ints], [a].[Ints], [n7].[Ints], [n1].[Ints], [n2].[Ints]
FROM zz_r AS [r]
INNER JOIN zz_a AS [a] ON [r].R = [a].[Id]
LEFT JOIN zz_a AS [a0] ON [r].O = [a0].[Id]
LEFT JOIN zz_n AS [n] ON [a0].O = [n].[Id]
LEFT JOIN zz_n AS [n0] ON [a0].R = [n0].[Id]
LEFT JOIN zz_n AS [n1] ON [a].O = [n1].[Id]
INNER JOIN zz_n AS [n2] ON [a].R = [n2].[Id]
LEFT JOIN (
    SELECT [a1].[Id], [a1].[CollectionRootId], [a1].[Int], [a1].[Ints], [a1].[Name], [a1].O, [a1].R, [a1].[String], [n3].[Id] AS [Id0], [n4].[Id] AS [Id1], [n5].[Id] AS [Id2], [n5].[CollectionAssociateId], [n5].[Int] AS [Int0], [n5].[Ints] AS [Ints0], [n4].[String] AS [String2]
    FROM zz_a AS [a1]
    LEFT JOIN zz_n AS [n3] ON [a1].O = [n3].[Id]
    INNER JOIN zz_n AS [n4] ON [a1].R = [n4].[Id]
    LEFT JOIN zz_n AS [n5] ON [a1].[Id] = [n5].[CollectionAssociateId]
) AS [s] ON [r].[Id] = [s].[CollectionRootId]
LEFT JOIN zz_n AS [n6] ON [a0].[Id] = [n6].[CollectionAssociateId]
LEFT JOIN zz_n AS [n7] ON [a].[Id] = [n7].[CollectionAssociateId]
WHERE 3 IN (
    SELECT [i].[value]
    FROM OPENJSON([a].[Ints]) WITH ([value] int '$') AS [i]
)
ORDER BY [r].[Id], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Id0], [s].[Id1], [s].[Id2], [n6].[Id]
go
drop table zz_r, zz_a, zz_n
go

-- ## json 3
create table zz_n (Id int primary key, CollectionAssociateId int null, [Int] int not null, Ints nvarchar(max) not null, Name nvarchar(max) not null, String nvarchar(max) not null); create table zz_a (Id int primary key, CollectionRootId int null, [Int] int not null, Ints nvarchar(max) not null, Name nvarchar(max) not null, O int null, R int not null, String nvarchar(max) not null); create table zz_r (Id int primary key, Name nvarchar(max) not null, O int null, R int not null); insert zz_n values (1, null, 8, '[1,2,3]', 'n', 's'), (2, 1, 9, '[1]', 'm', 't'); insert zz_a values (1, null, 8, '[1,2,3]', 'n', null, 1, 's'), (2, 1, 8, '[1,2,3]', 'n', 2, 1, 's'); insert zz_r values (1, 'x', null, 1), (2, 'y', 1, 2)
go
create index i1 on zz_r (O); create unique index i2 on zz_r (R); create index i3 on zz_a (CollectionRootId); create index i4 on zz_a (O); create index i5 on zz_a (R); create index i6 on zz_n (CollectionAssociateId)
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id
go
SELECT r.Id, a.Ints, n7.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_a a0 ON r.O = a0.Id INNER JOIN zz_n n2 ON a.R = n2.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, a0.Id, n2.Id
go
SELECT r.Id, a.Ints, n7.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_a a0 ON r.O = a0.Id INNER JOIN zz_n n2 ON a.R = n2.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, a0.Id, n2.Id
go
SELECT r.Id, a.Ints, n7.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN zz_a a0 ON r.O = a0.Id INNER JOIN zz_n n2 ON a.R = n2.Id LEFT JOIN zz_n n7 ON a.Id = n7.CollectionAssociateId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, a0.Id, n2.Id
go
SELECT r.Id, s.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN (SELECT a1.Id, a1.CollectionRootId, a1.Ints, n5.Id AS Id2, n5.Ints AS Ints0 FROM zz_a a1 LEFT JOIN zz_n n5 ON a1.Id = n5.CollectionAssociateId) AS s ON r.Id = s.CollectionRootId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, s.Id, s.Id2
go
SELECT r.Id, s.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN (SELECT a1.Id, a1.CollectionRootId, a1.Ints, n5.Id AS Id2, n5.Ints AS Ints0 FROM zz_a a1 LEFT JOIN zz_n n5 ON a1.Id = n5.CollectionAssociateId) AS s ON r.Id = s.CollectionRootId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, s.Id, s.Id2
go
SELECT r.Id, s.Id, a.Ints FROM zz_r r INNER JOIN zz_a a ON r.R = a.Id LEFT JOIN (SELECT a1.Id, a1.CollectionRootId, a1.Ints, n5.Id AS Id2, n5.Ints AS Ints0 FROM zz_a a1 LEFT JOIN zz_n n5 ON a1.Id = n5.CollectionAssociateId) AS s ON r.Id = s.CollectionRootId WHERE 3 IN (SELECT i.value FROM OPENJSON(a.Ints) WITH (value int '$') AS i) ORDER BY r.Id, a.Id, s.Id, s.Id2
go
SELECT [r].[Id], [r].[Name], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Ints], [a0].[Ints], [n6].[Id], [n6].[Ints], [n].[Ints], [a].[Ints], [n7].[Ints], [n1].[Ints], [n2].[Ints]
FROM zz_r AS [r]
INNER JOIN zz_a AS [a] ON [r].R = [a].[Id]
LEFT JOIN zz_a AS [a0] ON [r].O = [a0].[Id]
LEFT JOIN zz_n AS [n] ON [a0].O = [n].[Id]
LEFT JOIN zz_n AS [n0] ON [a0].R = [n0].[Id]
LEFT JOIN zz_n AS [n1] ON [a].O = [n1].[Id]
INNER JOIN zz_n AS [n2] ON [a].R = [n2].[Id]
LEFT JOIN (
    SELECT [a1].[Id], [a1].[CollectionRootId], [a1].[Int], [a1].[Ints], [a1].[Name], [a1].O, [a1].R, [a1].[String], [n3].[Id] AS [Id0], [n4].[Id] AS [Id1], [n5].[Id] AS [Id2], [n5].[CollectionAssociateId], [n5].[Int] AS [Int0], [n5].[Ints] AS [Ints0], [n4].[String] AS [String2]
    FROM zz_a AS [a1]
    LEFT JOIN zz_n AS [n3] ON [a1].O = [n3].[Id]
    INNER JOIN zz_n AS [n4] ON [a1].R = [n4].[Id]
    LEFT JOIN zz_n AS [n5] ON [a1].[Id] = [n5].[CollectionAssociateId]
) AS [s] ON [r].[Id] = [s].[CollectionRootId]
LEFT JOIN zz_n AS [n6] ON [a0].[Id] = [n6].[CollectionAssociateId]
LEFT JOIN zz_n AS [n7] ON [a].[Id] = [n7].[CollectionAssociateId]
WHERE 3 IN (
    SELECT [i].[value]
    FROM OPENJSON([a].[Ints]) WITH ([value] int '$') AS [i]
)
ORDER BY [r].[Id], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Id0], [s].[Id1], [s].[Id2], [n6].[Id]
go
SELECT [r].[Id], [r].[Name], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Ints], [a0].[Ints], [n6].[Id], [n6].[Ints], [n].[Ints], [a].[Ints], [n7].[Ints], [n1].[Ints], [n2].[Ints]
FROM zz_r AS [r]
INNER JOIN zz_a AS [a] ON [r].R = [a].[Id]
LEFT JOIN zz_a AS [a0] ON [r].O = [a0].[Id]
LEFT JOIN zz_n AS [n] ON [a0].O = [n].[Id]
LEFT JOIN zz_n AS [n0] ON [a0].R = [n0].[Id]
LEFT JOIN zz_n AS [n1] ON [a].O = [n1].[Id]
INNER JOIN zz_n AS [n2] ON [a].R = [n2].[Id]
LEFT JOIN (
    SELECT [a1].[Id], [a1].[CollectionRootId], [a1].[Int], [a1].[Ints], [a1].[Name], [a1].O, [a1].R, [a1].[String], [n3].[Id] AS [Id0], [n4].[Id] AS [Id1], [n5].[Id] AS [Id2], [n5].[CollectionAssociateId], [n5].[Int] AS [Int0], [n5].[Ints] AS [Ints0], [n4].[String] AS [String2]
    FROM zz_a AS [a1]
    LEFT JOIN zz_n AS [n3] ON [a1].O = [n3].[Id]
    INNER JOIN zz_n AS [n4] ON [a1].R = [n4].[Id]
    LEFT JOIN zz_n AS [n5] ON [a1].[Id] = [n5].[CollectionAssociateId]
) AS [s] ON [r].[Id] = [s].[CollectionRootId]
LEFT JOIN zz_n AS [n6] ON [a0].[Id] = [n6].[CollectionAssociateId]
LEFT JOIN zz_n AS [n7] ON [a].[Id] = [n7].[CollectionAssociateId]
WHERE 3 IN (
    SELECT [i].[value]
    FROM OPENJSON([a].[Ints]) WITH ([value] int '$') AS [i]
)
ORDER BY [r].[Id], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Id0], [s].[Id1], [s].[Id2], [n6].[Id]
go
SELECT [r].[Id], [r].[Name], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Ints], [a0].[Ints], [n6].[Id], [n6].[Ints], [n].[Ints], [a].[Ints], [n7].[Ints], [n1].[Ints], [n2].[Ints]
FROM zz_r AS [r]
INNER JOIN zz_a AS [a] ON [r].R = [a].[Id]
LEFT JOIN zz_a AS [a0] ON [r].O = [a0].[Id]
LEFT JOIN zz_n AS [n] ON [a0].O = [n].[Id]
LEFT JOIN zz_n AS [n0] ON [a0].R = [n0].[Id]
LEFT JOIN zz_n AS [n1] ON [a].O = [n1].[Id]
INNER JOIN zz_n AS [n2] ON [a].R = [n2].[Id]
LEFT JOIN (
    SELECT [a1].[Id], [a1].[CollectionRootId], [a1].[Int], [a1].[Ints], [a1].[Name], [a1].O, [a1].R, [a1].[String], [n3].[Id] AS [Id0], [n4].[Id] AS [Id1], [n5].[Id] AS [Id2], [n5].[CollectionAssociateId], [n5].[Int] AS [Int0], [n5].[Ints] AS [Ints0], [n4].[String] AS [String2]
    FROM zz_a AS [a1]
    LEFT JOIN zz_n AS [n3] ON [a1].O = [n3].[Id]
    INNER JOIN zz_n AS [n4] ON [a1].R = [n4].[Id]
    LEFT JOIN zz_n AS [n5] ON [a1].[Id] = [n5].[CollectionAssociateId]
) AS [s] ON [r].[Id] = [s].[CollectionRootId]
LEFT JOIN zz_n AS [n6] ON [a0].[Id] = [n6].[CollectionAssociateId]
LEFT JOIN zz_n AS [n7] ON [a].[Id] = [n7].[CollectionAssociateId]
WHERE 3 IN (
    SELECT [i].[value]
    FROM OPENJSON([a].[Ints]) WITH ([value] int '$') AS [i]
)
ORDER BY [r].[Id], [a].[Id], [a0].[Id], [n].[Id], [n0].[Id], [n1].[Id], [n2].[Id], [s].[Id], [s].[Id0], [s].[Id1], [s].[Id2], [n6].[Id]
go
drop table zz_r, zz_a, zz_n
go

-- ## json 4
select 1 as 'ř中'
go
select 'ř中' = 1
go
select 1 'ř中'
go
select 1 as "ř中"
go
select * from (select 1 as 'ř中') t
go
select [ř中] from (select 1 as 'ř中') t
go
drop table if exists zz_lit; select 1 as 'ř中' into zz_lit; select unicode(name) from sys.columns where object_id = object_id('zz_lit'); drop table zz_lit
go
select 1 a for xml path('ř中')
go
select 1 a for xml path('x'), root('ř中')
go
select 1 a for xml raw('ř中')
go
select 1 as 'ř' for xml path('')
go
select 1 a for json path, root('ř中')
go
select 1 as 'ř.中' for json path
go
with xmlnamespaces('ř中' as x) select 1 as 'x:a' for xml path('')
go
with xmlnamespaces(default 'ř中') select 1 as a for xml path('')
go
declare @x xml = N'<ř>5</ř>'; select @x.value('(/ř)[1]', 'int'), @x.exist('/ř'), @x.query('/ř')
go
declare @x xml = N'<a b="ř"/>'; select @x.exist('/a[@b="ř"]'), t.c.value('@b', 'nvarchar(5)') from @x.nodes('/a[@b="ř"]') t(c)
go
declare @x xml = N'<a/>'; set @x.modify('insert <b>ř中</b> into (/a)[1]'); select @x
go
select json_value(N'{"ř":5}', '$."ř"'), json_value(N'{"ř":5}', '$.ř'), json_query(N'{"ř":[5]}', '$."ř"')
go
select * from openjson(N'{"ř":5}') with (a int '$."ř"')
go
select * from openjson(N'{"ř":{"b":5}}', '$."ř"')
go
select * from openjson(N'{"ř":{"b":5}}', '$."ř"') with (b int)
go
select json_modify(N'{"ř":5}', '$."ř"', 6)
go
select json_object('ř':1), json_array('ř', N'ř')
go
select 1 from sys.objects where 1 = 0 option (label = 'ř中')
go
select 'ř' collate Czech_CI_AS, unicode('ř' collate Czech_CI_AS)
go
select formatmessage('ř中 %s', 'ř'), formatmessage(N'ř中 %s', 'ř')
go
select format(5, 'ř0'), format(5, N'ř0')
go
select isjson('{"a":"ř"}'), string_escape('ř', 'json'), quotename('ř')
go
select parsename('ř.中', 1), object_id('ř'), concat('ř', N'中')
go
create synonym zz_syn for [ř中]; select base_object_name from sys.synonyms where name = 'zz_syn'; drop synonym zz_syn
go
select datename(month, cast('2020-01-01' as date)), convert(nvarchar(5), 'ř'), cast('ř' as nvarchar(5))
go
declare @t table (a nvarchar(5) default 'ř', b nvarchar(5) default N'ř'); insert @t default values; select a, b from @t
go
select * from (values ('ř', N'ř')) v(a, b)
go
select 1 where N'ř' = 'ř'
go
select 1 where N'r' = 'ř'
go
select 1 where N'ř' in ('ř', 'x')
go
select 1 where N'ř' like 'ř'
go
select case when N'ř' = 'x' then N'a' else 'ř' end, isnull(cast(null as nvarchar(5)), 'ř'), coalesce(null, 'ř', N'x')
go
select N'a' + 'ř', concat(N'a', 'ř'), replace(N'ř', 'ř', 'x')
go

-- ## json 5
create table c (cid int primary key, g int); create table o (oid int primary key, cid int); insert c values (1, 1), (2, 1); insert o values (10, 1), (11, 1), (12, 2)
go
create view v as select cid, g from c
go
select v.cid, o.oid * 2 as w, o.oid from v join o on o.cid = v.cid order by o.oid for json auto
go
with q as (select cid, g from c) select q.cid, o.oid * 2 as w, o.oid from q join o on o.cid = q.cid order by o.oid for json auto
go
declare @c table (cid int primary key, g int); insert @c values (1, 1); select c.cid, o.oid * 2 as w, o.oid from @c c join o on o.cid = c.cid order by o.oid for json auto
go
create table #c (cid int primary key, g int); insert #c values (1, 1); select c.cid, o.oid * 2 as w, o.oid from #c c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid, c.cid as again, o.oid * 2 as w, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go

-- ## json 6
create table a (id int primary key, g int); create table b (id int primary key, aid int); insert a values (1, 1), (2, 1); insert b values (10, 1), (11, 2)
go
create view va as select id, g from a
go
select d.id from a join (select id, aid from b) d on d.aid = a.id order by d.id for json auto, root
go
select a.id from a join (select id, aid from b) d on d.aid = a.id order by d.id for json auto, root
go
select a.id from (select id, aid from b) d join a on d.aid = a.id order by d.id for json auto, root
go
select d.id from (select id, aid from b) d join a on d.aid = a.id order by d.id for json auto, root
go
with q as (select id, aid from b) select q.id from a join q on q.aid = a.id order by q.id for json auto, root
go
with q as (select id, aid from b) select a.id from q join a on q.aid = a.id order by q.id for json auto, root
go
select v.id from b join va v on v.id = b.aid order by b.id for json auto, root
go
select b.id from va v join b on v.id = b.aid order by b.id for json auto, root
go
select q.id from a cross apply (select b.id from b where b.aid = a.id) q order by q.id for json auto, root
go
select 1 as z from a join (select id, aid from b) d on d.aid = a.id for json auto, root
go
select 1 as z, d.id from a join (select id, aid from b) d on d.aid = a.id order by d.id for json auto, root
go
select b.id from a join b on b.aid = a.id order by b.id for json auto, root
go
select y.id from a x join a y on y.id = x.id order by y.id for json auto, root
go
select b.id from a, b where b.aid = a.id order by b.id for json auto, root
go
select d.id from (select id from a) c join (select id, aid from b) d on d.aid = c.id order by d.id for json auto, root
go
select b.id from b where exists (select 1 from a) order by b.id for json auto, root
go
select b.id from (values (1), (2)) v(i) join b on b.aid = v.i order by b.id for json auto, root
go
select b.id from b right join a on b.aid = a.id order by b.id for json auto, root
go
select a.id from b right join a on b.aid = a.id order by b.id for json auto, root
go

-- ## json 7
create table a (id int primary key, g int); insert a values (1, 1)
go
create function fi (@x int) returns table as return select @x + 10 as id
go
create function fm (@x int) returns @t table (id int) as begin insert @t values (@x); return end
go
select t.id from a cross apply dbo.fi(a.id) t for json auto, root
go
select a.id from a cross apply dbo.fi(a.id) t for json auto, root
go
select a.id from a cross apply dbo.fm(a.id) t for json auto, root
go
select a.id from a cross join (values (1)) v(i) for json auto, root
go
select a.id from a cross join (select top 1 id from a) z for json auto, root
go
select a.id from a cross join (select 1 q) z cross join (select 2 r) y for json auto, root
go
select a.id from a cross join string_split('a,b', ',') s for json auto, root
go
select z.id from a join (select id from a union all select 3) z on z.id = a.id for json auto, root
go
create table e1 (a int)
go
alter table e1 add b int not null default 1/0
go
alter table e1 add b1 int null default 1/0
go
alter table e1 add b2 int not null default cast('z' as int)
go
alter table e1 add b3 datetime not null default convert(datetime, '0001-01-01')
go
alter table e1 add b4 int not null default 'z' + 'y'
go
alter table e1 add b5 int not null default -'z'
go
alter table e1 add b6 varchar(2) not null default left('abc', -1)
go
create table e2 (b int not null default 1/0)
go
create table e3 (b int not null default cast('z' as int))
go
alter table e1 add constraint d1 default 1/0 for a
go
select name from sys.columns where object_id = object_id('e1') order by column_id
go

-- ## json 8
declare @j nvarchar(max) = N'["-1","ab",12,null,"abcdefgh",""]'; select o.a, datalength(o.a) la, o.b, datalength(o.b) lb, datalength(o.c) lc from openjson(@j) with (a nchar(4) '$', b char(4) '$', c nchar(4) '$') o
go
declare @j nvarchar(max) = N'["AQ==","AQIDBAUG",null,""]'; select o.a, datalength(o.a) la, datalength(o.b) lb from openjson(@j) with (a binary(4) '$', b varbinary(4) '$') o
go
declare @j nvarchar(max) = N'["-1","ab"]'; select o.a into #x from openjson(@j) with (a nchar(4) '$') o; select '[' + a + ']', datalength(a) from #x
go
declare @j nvarchar(max) = N'["-1","ab"]'; select '[' + o.a + ']', len(o.a), datalength(o.a + 'x'), case when o.a like 'ab' then 1 else 0 end, case when o.a like 'ab  ' then 1 else 0 end from openjson(@j) with (a nchar(4) '$') o
go
declare @j nvarchar(max) = N'["-1","ab"]'; select '[' + o.a + ']', len(o.a), datalength(o.a + 'x'), case when o.a like 'ab' then 1 else 0 end from openjson(@j) with (a char(4) '$') o
go
declare @j nvarchar(max) = N'{"\u0061":1,"b":{"\u0061":2}}'; select json_value(@j, '$.a'), json_value(@j, '$.b.a'), json_query(@j, '$.a')
go
declare @j nvarchar(max) = N'{"\u0061":{"x":1},"b":{"\u0061":{"y":2}}}'; select json_value(@j, '$.a.x'), json_query(@j, '$.a'), json_query(@j, '$.b.a'), json_value(@j, '$.b.a.y')
go
declare @j nvarchar(max) = N'{"\u0061":{"x":1},"b":{"\u0061":{"y":2}}}'; select * from openjson(@j, '$.a') union all select * from openjson(@j, '$.b.a')
go
declare @j nvarchar(max) = N'{"":[],"\u0061":{}}'; select json_query(@j, 'lax $.a'), json_query(@j, 'strict $.a')
go
declare @j nvarchar(max) = N'{"\u0061":{}}'; select json_query(@j, 'lax $.a'), json_query(@j, '$.a')
go
declare @j nvarchar(max) = N'{"\u0061":[]}'; select json_query(@j, 'lax $.a'), json_query(@j, '$.a')
go
declare @j nvarchar(max) = N'{"q":1,"\u0061":[]}'; select json_query(@j, 'lax $.a'), json_value(@j, '$.a')
go
declare @j nvarchar(max) = N'{"q":1,"\u0061":5}'; select json_value(@j, 'lax $.a')
go
declare @j nvarchar(max) = N'{"":[],"\u0061":5}'; select json_value(@j, 'lax $.a')
go
declare @j nvarchar(max) = N'{"":[],"a":5}'; select json_value(@j, 'lax $.a')
go
declare @j nvarchar(max) = N'{"":[],"a":{}}'; select json_query(@j, 'lax $.a')
go
select * from openjson(N'{"b":1}') with (c int 'strict $')
go
select * from openjson(N'{"b":1}') with (c nvarchar(9) 'strict $')
go
select * from openjson(N'[1,2]') with (c int 'strict $')
go
select * from openjson(N'[{"a":1}]') with (c int 'strict $')
go
select * from openjson(N'[[1]]') with (c int 'strict $')
go
select * from openjson(N'{"b":{"c":1}}') with (c int 'strict $.b')
go
select * from openjson(N'{"b":[1]}') with (c int 'strict $.b')
go
select * from openjson(N'{"b":1}') with (c nvarchar(max) 'strict $' as json)
go
select * from openjson(N'{}') with (c int 'strict $')
go

-- ## json 9
declare @j nvarchar(max) = N'{"Gr\u00F6\u00DFe":5,"b\"c":6,"d\\e":7,"f\/g":8,"h\ti":9}'; select json_value(@j, N'$.Größe'), json_value(@j, N'$."Größe"'), json_value(@j, N'$."Gr\u00F6\u00DFe"'), json_value(@j, N'$."b\"c"'), json_value(@j, N'$."d\\e"'), json_value(@j, N'$."f/g"'), json_value(@j, N'$."f\/g"'), json_value(@j, N'$."h\ti"')
go
declare @j nvarchar(max) = N'{"Gr\u00F6\u00DFe":5}'; select json_value(@j, N'$."Gr\u00f6\u00dfe"'), json_path_exists(@j, N'$.Größe'), json_path_exists(@j, N'$."Gr\u00F6\u00DFe"')
go
declare @j nvarchar(max) = N'{"Gr\u00F6\u00DFe":5}'; select json_modify(@j, N'$.Größe', 9), json_modify(@j, N'$."Gr\u00F6\u00DFe"', 9)
go
declare @j nvarchar(max) = N'{"Gr\u00F6\u00DFe":5}'; select * from openjson(@j)
go
declare @j nvarchar(max) = N'{"Gr\u00F6\u00DFe":5}'; select * from openjson(@j) with ([Größe] int)
go
declare @j nvarchar(max) = N'{"Gr\u00F6\u00DFe":5}'; select * from openjson(@j) with (x int N'$.Größe', y int N'$."Gr\u00F6\u00DFe"')
go
declare @j nvarchar(max) = N'{"Größe":5}'; select json_value(@j, N'$.Größe'), json_value(@j, N'$."Gr\u00F6\u00DFe"')
go
declare @j nvarchar(max) = N'{"a":1,"\u0061":2,"a":3}'; select json_value(@j, N'$.a'), json_value(@j, N'$."\u0061"'), json_modify(@j, '$.a', null), json_modify(@j, '$."\u0061"', 9)
go
declare @j json = N'{"Gr\u00F6\u00DFe":5,"b\"c":6,"f\/g":8}'; select json_value(@j, N'$.Größe'), json_value(@j, N'$."b\"c"'), json_value(@j, N'$."f/g"'), cast(@j as nvarchar(max)), json_value(@j, N'$."Gr\u00F6\u00DFe"')
go
declare @j json = N'{"\u0061":5}'; select json_value(@j, '$.a'), json_query(@j, '$'), json_modify(@j, '$.a', 6), json_path_exists(@j, '$.a')
go
declare @j json = N'{"\u0061":{"b":1}}'; select o.b from openjson(@j, '$.a') with (b int) o
go
select json_value(N'{"a\u0062":1}', '$.ab'), json_value(N'{"\u0062":{"c":1}}', '$.b.c'), json_value(N'{"b":[{"\u0063":1}]}', '$.b[0].c')
go
select [key], value from openjson(N'{"\u0061":1,"\u0061":2}')
go
select json_value(N'{"A":1,"a":2}', '$.a'), json_value(N'{"a ":1}', '$.a'), json_value(N'{"a ":1}', '$."a "')
go
declare @j nvarchar(max) = N'["AQ==","AQIDBAUG",""]'; select convert(varchar(20), a, 1) a, convert(varchar(20), b, 1) b from openjson(@j) with (a binary(8) '$', b varbinary(8) '$')
go
declare @j nvarchar(max) = N'["AQIDBAUG"]'; select a from openjson(@j) with (a binary(4) '$')
go
create table t (a nchar(4), b binary(4)); insert t select * from openjson(N'[{"a":"x","b":"AQ=="}]') with (a nchar(4), b binary(4)); select '[' + a + ']', convert(varchar(20), b, 1) from t
go
select isjson(N'{"a":1,"\u0061":2}'), json_query(N'{"a":{"b":"\u0062"}}', '$.a'), json_value(N'{"a":"\u0062"}', '$.a')
go

-- ## json 10
select try_cast((select json_value(N'{"ab":1}', N'$.ab')) as int), try_cast((select json_value(N'{"ab":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"ab":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"ab":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"ab":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"ab":1}', N'$. ab')) as int), try_cast((select json_value(N'{"ab":1}', N'lax $.ab')) as int), json_path_exists(N'{"ab":1}', N'strict $.ab'), json_path_exists(N'{"ab":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"a\u0062":1}', N'$.ab')) as int), try_cast((select json_value(N'{"a\u0062":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"a\u0062":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"a\u0062":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"a\u0062":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"a\u0062":1}', N'$. ab')) as int), try_cast((select json_value(N'{"a\u0062":1}', N'lax $.ab')) as int), json_path_exists(N'{"a\u0062":1}', N'strict $.ab'), json_path_exists(N'{"a\u0062":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"\u0061b":1}', N'$.ab')) as int), try_cast((select json_value(N'{"\u0061b":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"\u0061b":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"\u0061b":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"\u0061b":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"\u0061b":1}', N'$. ab')) as int), try_cast((select json_value(N'{"\u0061b":1}', N'lax $.ab')) as int), json_path_exists(N'{"\u0061b":1}', N'strict $.ab'), json_path_exists(N'{"\u0061b":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"\u0061\u0062":1}', N'$.ab')) as int), try_cast((select json_value(N'{"\u0061\u0062":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"\u0061\u0062":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"\u0061\u0062":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"\u0061\u0062":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"\u0061\u0062":1}', N'$. ab')) as int), try_cast((select json_value(N'{"\u0061\u0062":1}', N'lax $.ab')) as int), json_path_exists(N'{"\u0061\u0062":1}', N'strict $.ab'), json_path_exists(N'{"\u0061\u0062":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'$.ab')) as int), try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'$. ab')) as int), try_cast((select json_value(N'{"\u0061\u0062 ":1}', N'lax $.ab')) as int), json_path_exists(N'{"\u0061\u0062 ":1}', N'strict $.ab'), json_path_exists(N'{"\u0061\u0062 ":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'$.ab')) as int), try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'$."ab"')) as int), try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'$. ab')) as int), try_cast((select json_value(N'{"ab":1,"a\u0062":2}', N'lax $.ab')) as int), json_path_exists(N'{"ab":1,"a\u0062":2}', N'strict $.ab'), json_path_exists(N'{"ab":1,"a\u0062":2}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'$.ab')) as int), try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'$. ab')) as int), try_cast((select json_value(N'{"a\u0062":2,"ab":1}', N'lax $.ab')) as int), json_path_exists(N'{"a\u0062":2,"ab":1}', N'strict $.ab'), json_path_exists(N'{"a\u0062":2,"ab":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'$.ab')) as int), try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'$."ab"')) as int), try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'$. ab')) as int), try_cast((select json_value(N'{"\u0061b":2,"a\u0062":3}', N'lax $.ab')) as int), json_path_exists(N'{"\u0061b":2,"a\u0062":3}', N'strict $.ab'), json_path_exists(N'{"\u0061b":2,"a\u0062":3}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'$.ab')) as int), try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'$. ab')) as int), try_cast((select json_value(N'{"x":0,"a\u0062":1}', N'lax $.ab')) as int), json_path_exists(N'{"x":0,"a\u0062":1}', N'strict $.ab'), json_path_exists(N'{"x":0,"a\u0062":1}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'$.ab')) as int), try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'$."ab"')) as int), try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'$. ab')) as int), try_cast((select json_value(N'{"a\u0062":1,"x":0}', N'lax $.ab')) as int), json_path_exists(N'{"a\u0062":1,"x":0}', N'strict $.ab'), json_path_exists(N'{"a\u0062":1,"x":0}', N'strict $."ab"')
go
select try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'$.ab')) as int), try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'$."ab"')) as int), try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'$."a\u0062"')) as int), try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'$."\u0061b"')) as int), try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'$."\u0061\u0062"')) as int), try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'$. ab')) as int), try_cast((select json_value(N'{"abc":7,"a\u0062":1}', N'lax $.ab')) as int), json_path_exists(N'{"abc":7,"a\u0062":1}', N'strict $.ab'), json_path_exists(N'{"abc":7,"a\u0062":1}', N'strict $."ab"')
go
select json_value(N'{"q":{"a\u0062":1}}', N'$.q.ab'), json_value(N'{"q":{"a\u0062":1}}', N'$.q."ab"'), json_value(N'{"q":{"a\u0062":1}}', N'$.q."a\u0062"')
go
select json_value(N'{"q":[{"a\u0062":1}]}', N'$.q[0].ab'), json_value(N'{"q":[{"a\u0062":1}]}', N'$.q[0]."ab"'), json_value(N'{"q":[{"a\u0062":1}]}', N'$.q[0]."a\u0062"')
go
select json_value(N'[{"a\u0062":1}]', N'$[0].ab'), json_value(N'[{"a\u0062":1}]', N'$[0]."ab"'), json_value(N'[{"a\u0062":1}]', N'$[0]."a\u0062"')
go
select json_query(N'{"a\u0062":[1]}', N'$.ab'), json_query(N'{"a\u0062":[1]}', N'$."ab"'), json_query(N'{"a\u0062":[1]}', N'$."a\u0062"'), json_query(N'{"a\u0062":[1]}', N'$."\u0061b"')
go
select json_modify(N'{"a\u0062":1}', N'$.ab', 9), json_modify(N'{"a\u0062":1}', N'$."ab"', 9), json_modify(N'{"a\u0062":1}', N'$."a\u0062"', 9), json_modify(N'{"a\u0062":1}', N'$."\u0061b"', 9)
go
select (select max(value) from openjson(N'{"a\u0062":[5]}', N'$.ab')), (select max(value) from openjson(N'{"a\u0062":[5]}', N'$."ab"')), (select max(value) from openjson(N'{"a\u0062":[5]}', N'$."a\u0062"')), (select max(value) from openjson(N'{"a\u0062":[5]}', N'$."\u0061b"'))
go
select (select max(x) from openjson(N'{"a\u0062":5}') with (x int N'$.ab') o), (select max(x) from openjson(N'{"a\u0062":5}') with (x int N'$."ab"') o), (select max(x) from openjson(N'{"a\u0062":5}') with (x int N'$."a\u0062"') o), (select max(x) from openjson(N'{"a\u0062":5}') with (x int N'$."\u0061b"') o)
go
select json_value(cast(N'{"a\u0062":1}' as json), N'$.ab'), json_value(cast(N'{"a\u0062":1}' as json), N'$."ab"'), json_value(cast(N'{"a\u0062":1}' as json), N'$."a\u0062"'), json_value(cast(N'{"a\u0062":1}' as json), N'$."\u0061b"')
go
select json_path_exists(cast(N'{"a\u0062":1}' as json), N'$.ab'), json_path_exists(cast(N'{"a\u0062":1}' as json), N'$."ab"'), json_path_exists(cast(N'{"a\u0062":1}' as json), N'$."a\u0062"'), json_path_exists(cast(N'{"a\u0062":1}' as json), N'$."\u0061b"')
go
select cast(json_modify(cast(N'{"a\u0062":1}' as json), N'$.ab', 9) as nvarchar(99)), cast(json_modify(cast(N'{"a\u0062":1}' as json), N'$."ab"', 9) as nvarchar(99)), cast(json_modify(cast(N'{"a\u0062":1}' as json), N'$."a\u0062"', 9) as nvarchar(99)), cast(json_modify(cast(N'{"a\u0062":1}' as json), N'$."\u0061b"', 9) as nvarchar(99))
go
select * from openjson(N'{"a\u0062":5,"\u0061c":6,"ad":7}') with (ab int, ac int, [ad] int)
go
select * from openjson(N'{"a b\u0062":5}') with ([a bb] int)
go

-- ## json 11
select json_value('{"aA":3}', '$."a\u0041"'), json_value('{"a\u0041":3}', '$."aA"'), json_value('{"a\u0041":3}', '$."a\u0041"'), json_value('{"a\/b":3}', '$."a\/b"'), json_value('{"a/b":3}', '$."a\/b"'), json_value('{"a\u000ab":3}', '$."a\nb"')
go
select json_value(N'{"aA":3}', N'$."a\u0041"'), json_value(N'{"a\u0041":3}', N'$."aA"'), json_value(N'{"ab":3}', '$."a\u0062"'), json_value('{"ab":3}', '$."a\u0062"')
go
select json_modify(json_modify(json_modify('{}', '$."a/b"', 1), '$."a\/b"', 2), '$."a\u0041"', 3)
go
select len('$."a\u0041"'), ascii(substring('$."a\u0041"', 5, 1))
go

-- ## json 12
select * from openjson(N'{"b\"c":5,"d\\e":6,"f/g":7,"h\/i":8}') with ([b"c] int, [d\e] int, [f/g] int, [h/i] int, [h\/i] int)
go
select * from openjson(N'{"b\"c":5,"d\\e":6}') with ([b\"c] int, [d\\e] int)
go
select * from openjson(N'{"a\u0062":5}') with ([a\u0062] int)
go

-- ## json 13
declare @j json = N'{"a":1}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":-7}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":-0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":300}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":70000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":12345678901}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":12345678901234567890}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1.50}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":2.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":-1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":0.1000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":0.1234567890123456789}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":99999.995}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1e3}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1E-2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":2.5e+2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":-1.5E10}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1e20}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1e40}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1e308}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":true}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":false}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(10) '$.a')) 
go
declare @j json = N'{"a":1}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":-7}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":-0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":300}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":70000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":12345678901}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":12345678901234567890}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1.50}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":2.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":-1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":0.1000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":0.1234567890123456789}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":99999.995}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1e3}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1E-2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":2.5e+2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":-1.5E10}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1e20}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1e40}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1e308}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":true}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":false}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x nvarchar(30) '$.a')) 
go
declare @j json = N'{"a":1}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":-7}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":-0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":300}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":70000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":12345678901}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":12345678901234567890}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1.50}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":2.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":-1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":0.1000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":0.1234567890123456789}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":99999.995}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1e3}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1E-2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":2.5e+2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":-1.5E10}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1e20}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1e40}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1e308}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":true}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":false}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x int '$.a')) 
go
declare @j json = N'{"a":1}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":-7}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":-0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":300}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":70000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":12345678901}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":12345678901234567890}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1.50}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":2.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":-1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":0.1000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":0.1234567890123456789}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":99999.995}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1e3}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1E-2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":2.5e+2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":-1.5E10}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1e20}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1e40}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1e308}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":true}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":false}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x decimal(9,2) '$.a')) 
go
declare @j json = N'{"a":1}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":-7}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":-0}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":300}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":70000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":12345678901}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":12345678901234567890}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1.50}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":2.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":-1.5}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":0.1000}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":0.1234567890123456789}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":99999.995}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1e3}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1E-2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":2.5e+2}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":-1.5E10}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1e20}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1e40}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":1e308}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":true}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go
declare @j json = N'{"a":false}'; select json_value(@j, '$.a'), cast(json_value(@j, '$.a') as nvarchar(50)), (select value from openjson(@j)), (select x from openjson(@j) with (x float '$.a')) 
go

-- ## json 14
select x from openjson(cast(N'[1]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x int 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x int 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x bigint 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x bigint 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x smallint 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x smallint 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x tinyint 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x tinyint 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x bit 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x bit 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x decimal(9,2) 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x decimal(9,2) 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x money 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x money 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x money 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[300]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901234567890]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1.5]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[99999.995]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e3]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[-1.5E10]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e20]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e40]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[true]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12"]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["1.5"]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["x"]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12345678901"]' as json)) with (x float 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[300]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901234567890]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1.5]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[99999.995]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e3]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[-1.5E10]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e20]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e40]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[true]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12"]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["1.5"]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["x"]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12345678901"]' as json)) with (x float 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[300]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901234567890]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1.5]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[99999.995]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e3]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[-1.5E10]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e20]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e40]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[true]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12"]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["1.5"]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["x"]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12345678901"]' as json)) with (x real 'lax $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[300]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[12345678901234567890]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1.5]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[99999.995]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e3]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[-1.5E10]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e20]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[1e40]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'[true]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12"]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["1.5"]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["x"]' as json)) with (x real 'strict $')
go
select convert(varchar(40),x,2) from openjson(cast(N'["12345678901"]' as json)) with (x real 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x date 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x date 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x datetime 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x datetime 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x uniqueidentifier 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x uniqueidentifier 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x uniqueidentifier 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[300]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901234567890]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1.5]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[99999.995]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e3]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[-1.5E10]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e20]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e40]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[true]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12"]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["1.5"]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["x"]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12345678901"]' as json)) with (x varbinary(8) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[300]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901234567890]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1.5]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[99999.995]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e3]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[-1.5E10]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e20]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e40]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[true]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12"]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["1.5"]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["x"]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12345678901"]' as json)) with (x varbinary(8) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[300]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901234567890]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1.5]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[99999.995]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e3]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[-1.5E10]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e20]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e40]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[true]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12"]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["1.5"]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["x"]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12345678901"]' as json)) with (x binary(4) 'lax $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[300]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[12345678901234567890]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1.5]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[99999.995]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e3]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[-1.5E10]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e20]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[1e40]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'[true]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12"]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["1.5"]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["x"]' as json)) with (x binary(4) 'strict $')
go
select convert(varchar(40),x,1) from openjson(cast(N'["12345678901"]' as json)) with (x binary(4) 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x varchar(5) 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x varchar(5) 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x nvarchar(5) 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x nvarchar(5) 'strict $')
go
select x from openjson(cast(N'[1]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[300]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[true]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'["12"]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'["x"]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x sysname 'lax $')
go
select x from openjson(cast(N'[1]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[300]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[12345678901]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[12345678901234567890]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[1.5]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[99999.995]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[1e3]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[-1.5E10]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[1e20]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[1e40]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'[true]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'["12"]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'["1.5"]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'["x"]' as json)) with (x sysname 'strict $')
go
select x from openjson(cast(N'["12345678901"]' as json)) with (x sysname 'strict $')
go

-- ## json 15
select x from openjson(cast(N'[999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[1000]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[1000]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[1000]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[9999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[9999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[9999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[99999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[99999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[99999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[123456]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[123456]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[123456]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[999999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[999999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[999999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[1000000]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[1000000]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[1000000]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[8388608]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[8388608]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[8388608]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[16777216]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[16777216]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[16777216]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[99999999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[99999999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[99999999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[268435456]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[268435456]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[268435456]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[536870911]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[536870911]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[536870911]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[536870912]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[536870912]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[536870912]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[999999999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[999999999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[999999999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[1000000000]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[1000000000]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[1000000000]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[1073741823]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[1073741823]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[1073741823]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[1073741824]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[1073741824]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[1073741824]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[2147483646]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[2147483646]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[2147483646]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[2147483647]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[2147483647]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[2147483647]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[2147483648]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[2147483648]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[2147483648]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[-1000]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[-1000]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[-1000]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[-99999]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[-99999]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[-99999]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[-1000000000]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[-1000000000]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[-1000000000]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[-1073741824]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[-1073741824]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[-1073741824]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[-2147483647]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[-2147483647]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[-2147483647]' as json)) with (x tinyint '$')
go
select x from openjson(cast(N'[-2147483648]' as json)) with (x varchar(3) '$')
go
select x from openjson(cast(N'[[-2147483648]]' as json)) with (x varchar(3) '$[0]')
go
select x from openjson(cast(N'[-2147483648]' as json)) with (x tinyint '$')
go

-- ## json 16
select string_agg(concat([key], '=', value), ',') v from openjson('{"a":1,"b":2}')
go
select string_agg([key] + '=' + value, ',') v from openjson('{"a":1,"b":2}')
go
select string_agg([key], ',') v from openjson('{"a":1,"b":2}')
go
select string_agg([key], value) v from openjson('{"a":1,"b":2}')
go
select string_agg(concat([key], value), ',') within group (order by [key]) v from openjson('{"a":1,"b":2}')
go
select string_agg(concat([key], value), ',') within group (order by concat([key], value)) v from openjson('{"a":1,"b":2}')
go
select concat([key], value) v into #t from openjson('{"a":1,"b":2}')
go
select concat([key], '=', value) v from openjson('{"a":1,"b":2}') order by v
go
select upper(concat([key], value)) v from openjson('{"a":1,"b":2}')
go
select len(concat([key], value)) v from openjson('{"a":1,"b":2}')
go
create table c (x varchar(9) collate Latin1_General_BIN2, y varchar(9)); insert c values ('a', 'b'), ('c', 'd')
go
select string_agg(concat(x, y), ',') v from c
go
select string_agg(x + y, ',') v from c
go
select string_agg(concat(x, '|', y), ',') within group (order by x) v from c
go
select string_agg(concat(x, y), ',') within group (order by y) v, max(x) m from c
go
select max(concat(x, y)) v from c
go
select min(x + y) v from c
go
select count(distinct concat(x, y)) v from c
go
select concat(x, y) v, count(*) n from c group by concat(x, y)
go
select replace(concat(x, y), 'a', 'z') v from c
go
select collation_name from sys.dm_exec_describe_first_result_set(N'select [key] k, value v, concat([key], value) c from openjson(''{}'')', null, 0)
go

-- ## json 17
create table c (x nvarchar(9) collate Latin1_General_BIN2, y nvarchar(9) collate French_CI_AS); insert c values ('a', 'b')
go
select x + j.value v from c cross apply openjson('["q"]') j
go
select x + j.v v from c cross apply openjson('["q"]') with (v nvarchar(9) '$') j
go
select x + j.v v from c cross apply openjson('["q"]') with (v nvarchar(9) collate French_CI_AS '$') j
go
select x + s.value v from c cross apply string_split(N'q', ',') s
go
select x + s.value v from c cross apply string_split(y, ',') s
go
select x + n.v v from c cross apply (select cast('<a>q</a>' as xml).value('/a[1]', 'nvarchar(9)') v) n
go
select x + t.v v from c cross apply (values (N'q')) t (v)
go
select x + t.v v from c cross apply (select N'q' v) t
go
select x + t.v v from c cross apply (select cast(1 as nvarchar(9)) v) t
go
select [key] + value v from openjson('{"a":1}') where [key] = value
go
select [key] v from openjson('{"a":"a"}') where value = [key]
go
select case when [key] = 'A' then 1 else 0 end v from openjson('{"a":"a"}')
go
select value v from openjson('{"a":"a"}') where value = 'A'
go
select [key] v from openjson('{"a":"a"}') union select N'b'
go
select x v from c union select value from openjson('["q"]')
go
select x v from c where x in (select value from openjson('["a"]'))
go
select x v from c join openjson('["a"]') j on j.value = c.x
go
select c.x v from c join openjson('["a"]') with (v nvarchar(9) '$') j on j.v = c.x
go
select c.x v from c join string_split(N'a,b', ',') s on s.value = c.x
go
select name collate database_default v from sys.objects where name = (select value from openjson('["c"]'))
go
select max(value) v, max([key]) k from openjson('["c"]')
go
insert c select value, [key] from openjson('["zz"]')
go
select isnull(value, [key]) v, coalesce(value, [key]) w from openjson('["zz"]')
go

-- ## json 18
create table c (x nvarchar(9) collate Latin1_General_BIN2, y nvarchar(9) collate French_CI_AS); insert c values ('a', '["a"]')
go
select x + j.value v from c cross apply openjson(y) j
go
select x + j.v v from c cross apply openjson(y) with (v nvarchar(9) '$') j
go
select y + j.value v from c cross apply openjson(y) j
go
select name, collation_name from sys.dm_exec_describe_first_result_set(N'select j.value v from c cross apply openjson(y) j', null, 0)
go
select name, collation_name from sys.dm_exec_describe_first_result_set(N'select j.v v from c cross apply openjson(y) with (v nvarchar(9) ''$'') j', null, 0)
go
declare @j nvarchar(max) = N'["a"]'; select x from c where x in (select value from openjson(@j))
go
declare @j nvarchar(max) = N'["a"]'; select x from c where x in (select v from openjson(@j) with (v nvarchar(9) '$'))
go
declare @j nvarchar(max) = N'["a"]'; select x from c join openjson(@j) with (v nvarchar(9) '$') j on j.v = c.x
go
select x from c where x = json_value(y, '$[0]')
go
select x from c where x = json_value(N'["a"]', '$[0]')
go
select x + json_value(y, '$[0]') v from c
go
select x + json_query(y, '$') v from c
go
select x from c cross apply openjson(y) j where j.value = x
go
select x from c cross apply openjson(y) j where j.[key] = x
go
select x from c cross apply openjson(y) with (v nvarchar(9) '$') j where j.v = x
go
declare @t table (y nvarchar(20)); insert @t values ('["a"]'); select c.x from c, @t t cross apply openjson(t.y) j where j.value = c.x
go
declare @t table (y nvarchar(20)); insert @t values ('["a"]'); select c.x from c, @t t cross apply openjson(t.y) with (v nvarchar(9) '$') j where j.v = c.x
go
select x from c where x in (select value from string_split(N'a,b', N','))
go
select x from c join string_split(N'a,b', N',') s on s.value = x
go
declare @s nvarchar(9) = N'a,b'; select x from c join string_split(@s, N',') s on s.value = x
go

-- ## json 19
select json_array(cast(1.1 as real), cast(0.1 as real), cast(123456.7 as real), cast(1e10 as real), cast(1e-5 as real), cast(-2.5 as real), 1.1e0, 1e-7, 1e20, 0.1e0) v
go
select json_object('a':cast(1.1 as real), 'b':1.1e0) v
go
select json_modify('{}', '$.a', cast(1.1 as real)) v, json_modify('{}', '$.a', 1.1e0) w
go
select cast(1.1 as real) a, 1.1e0 b for json path
go
select b from openjson('{"a":1,"b":{"c":2}}') with (b nvarchar(max) '$' as json)
go
select b, c from openjson('{"a":1,"id":"s"}') with (b nvarchar(max) '$' as json, c varchar(20) '$.id')
go
select b, c from openjson('{"a":1,"id":"s"}') with (b nvarchar(max) '$' as json, c varchar(20) '$.a.b')
go
select a, b, c from openjson('{"a":1,"id":"s"}') with (a bit, b nvarchar(max) '$' as json, c varchar(20) '$.a.b')
go
select a, b from openjson('{"b":1,"id":"s"}') with (a bit, b nvarchar(max) '$' as json)
go
select a, b from openjson('{"0":{"b":1}}') with (a bit, b nvarchar(max) '$' as json)
go
select b, c from openjson('{"0":{"b":1}}') with (b nvarchar(max) '$' as json, c int '$.a.b')
go
select b from openjson('[{"a":1},{"a":2}]') with (b nvarchar(max) '$' as json)
go
select b, c from openjson('[{"a":1},{"a":{"b":3}}]') with (b nvarchar(max) '$' as json, c int '$.a.b')
go

-- ## json 20
select b from openjson('{"x":{"a":1}}', '$.x') with (b nvarchar(max) '$' as json)
go
select b from openjson('{"x":[{"a":1}]}', '$.x') with (b nvarchar(max) '$' as json)
go
select b from openjson('{"x":[[1],[2]]}', '$.x') with (b nvarchar(max) '$' as json)
go
select b from openjson('{"a":1}') with (b nvarchar(max) 'strict $' as json)
go
select b from openjson(cast('{"a":1}' as json)) with (b nvarchar(max) '$' as json)
go
select b from openjson('{"a":1}') with (b json '$')
go
select b from openjson('{"a":1}') with (b nvarchar(max) 'lax $' as json)
go
select b from openjson('[1]') with (b nvarchar(max) '$' as json)
go
select b from openjson('[1]') with (b nvarchar(max) '$')
go
select * from openjson('[]', 'strict $')
go
select * from openjson('{}', 'strict $')
go
select * from openjson('{"items":[]}', 'strict $.items')
go
select * from openjson('{"items":{}}', 'strict $.items')
go
select * from openjson('{"items":[1]}', 'strict $.items')
go
select a from openjson('{"items":[]}', 'strict $.items') with (a int)
go
select a from openjson('{"items":[]}', '$.items') with (a int)
go
select a from openjson('{"items":[{}]}', 'strict $.items') with (a int)
go
select json_path_exists('[]', '$[*]') a, json_path_exists('[1]', '$[*]') b, json_path_exists('{"a":[]}', '$.a[*]') c, json_path_exists('{"a":[]}', '$.a') d, json_path_exists('[]', '$[0 to 1]') e, json_path_exists('[]', '$[last]') f, json_path_exists('[[]]', '$[*][*]') g, json_path_exists('{}', '$.*') h, json_path_exists('5', '$[*]') i
go
select * from openjson('[1,2]', '$[0 to 1]')
go
select * from openjson('[1,2]', '$[0,1]')
go
select * from openjson('[1,2]', '$[*]')
go
select * from openjson('{"a":[1,2]}', '$.a[last]')
go
select * from openjson('[1,2]') with (a int '$[0 to 1]')
go
select * from openjson('[1,2]') with (a int '$[*]')
go
select * from openjson('[[1,2]]') with (a int '$[last]')
go
select json_path_exists(N'[]', '$[*]') a, json_path_exists(N'{}', '$.*') b, json_path_exists(N'[1]', '$[*]') c, json_path_exists(N'{"a":[]}', '$.a[*]') d, json_path_exists(cast(N'{}' as json), '$.*') e, json_path_exists(N'[1]', '$[0 to 5]') f, json_path_exists(N'[]', '$[0 to 5]') g
go
select * from openjson(cast('[1,2]' as json), '$[0 to 1]')
go
select * from openjson(cast('[1,2]' as json), '$[0 to 0]')
go
select * from openjson('[[1],2]', '$[0 to 0]')
go
select * from openjson(cast('[]' as json), 'strict $')
go
select * from openjson(cast('5' as json), 'strict $')
go
select a from openjson(cast('{}' as json), 'strict $') with (a int)
go
select b from openjson(cast('{"a":1}' as json)) with (b nvarchar(max) 'strict $' as json)
go
select a, b from openjson('{"a":1}') with (a int, b nvarchar(max) '$' as json) where b is null
go

-- ## json 21
select json_value('{"a":1,"b":{"x":2}}', 'strict $.*.x')
go
select json_value('{"b":{"x":2},"a":1}', 'strict $.*.x')
go
select json_value('{"a":1,"b":[7]}', 'strict $.*[0]')
go
select json_value('[1,{"x":2}]', 'strict $[*].x')
go
select json_value('[{"y":1},{"x":2}]', 'strict $[*].x')
go
select json_value('[{"y":1},{"z":2}]', 'strict $[*].x')
go
select json_value('[]', 'strict $[*].x')
go
select json_value('5', 'strict $.*')
go
select json_value('{"a":1}', 'strict $.*[0]')
go
select json_value('{"a":[]}', 'strict $.*[0]')
go
select json_query('{"a":{"b":1},"c":{"d":[1]}}', 'strict $.*.d')
go
select json_query('[1,{"x":2}]', 'strict $[*].x' with wrapper)
go
select json_query('[{"x":1},{"x":2}]', 'strict $[*].x' with wrapper)
go
select json_query('[{"y":1},{"x":2}]', 'strict $[*].x' with wrapper)
go
select json_value('[[1],[2,3]]', 'strict $[*][1]')
go
select json_value('[1,2,3]', 'strict $[0,7]')
go
select json_value('[1,2,3]', 'strict $[7,0]')
go
select json_value('[1,2,3]', 'strict $[2 to 9]')
go
select json_value('[[1],[2,3]]', 'strict $[0 to 1][1]')
go
select json_value('[[1],[2,3]]', 'strict $[0,1][1]')
go

-- ## json 22
declare @j nvarchar(max) = '{"a":1,"b":{"x":2}}'; select json_value(@j,'strict $.*.x')
go
declare @j nvarchar(max) = '{"a":1,"b":{"x":2}}'; select json_query(@j,'strict $.*.x')
go
declare @j nvarchar(max) = '{"a":1,"b":{"x":2}}'; select json_query(@j,'strict $.*.x' with array wrapper)
go
declare @j nvarchar(max) = '{"a":1,"b":{"x":2}}'; select json_path_exists(@j,'strict $.*.x')
go
declare @j nvarchar(200) = '{"a":1,"b":{"x":2}}'; select json_value(@j,'strict $.*.x')
go
declare @j nvarchar(200) = '{"a":1,"b":{"x":2}}'; select json_query(@j,'strict $.*.x')
go
declare @j nvarchar(200) = '{"a":1,"b":{"x":2}}'; select json_query(@j,'strict $.*.x' with array wrapper)
go
declare @j nvarchar(200) = '{"a":1,"b":{"x":2}}'; select json_path_exists(@j,'strict $.*.x')
go
declare @j json = '{"a":1,"b":{"x":2}}'; select json_value(@j,'strict $.*.x')
go
declare @j json = '{"a":1,"b":{"x":2}}'; select json_query(@j,'strict $.*.x')
go
declare @j json = '{"a":1,"b":{"x":2}}'; select json_query(@j,'strict $.*.x' with array wrapper)
go
declare @j json = '{"a":1,"b":{"x":2}}'; select json_path_exists(@j,'strict $.*.x')
go
select * from openjson('{"a":1,"b":{"x":2}}') with (v int 'strict $.*.x')
go
select * from openjson('{"a":1,"b":{"x":2}}', 'strict $.*.x')
go
declare @j nvarchar(max) = '[{"y":1},{"x":2}]'; select json_value(@j,'strict $[*].x')
go
declare @j nvarchar(max) = '[{"y":1},{"x":2}]'; select json_query(@j,'strict $[*].x')
go
declare @j nvarchar(max) = '[{"y":1},{"x":2}]'; select json_query(@j,'strict $[*].x' with array wrapper)
go
declare @j nvarchar(max) = '[{"y":1},{"x":2}]'; select json_path_exists(@j,'strict $[*].x')
go
declare @j nvarchar(200) = '[{"y":1},{"x":2}]'; select json_value(@j,'strict $[*].x')
go
declare @j nvarchar(200) = '[{"y":1},{"x":2}]'; select json_query(@j,'strict $[*].x')
go
declare @j nvarchar(200) = '[{"y":1},{"x":2}]'; select json_query(@j,'strict $[*].x' with array wrapper)
go
declare @j nvarchar(200) = '[{"y":1},{"x":2}]'; select json_path_exists(@j,'strict $[*].x')
go
declare @j json = '[{"y":1},{"x":2}]'; select json_value(@j,'strict $[*].x')
go
declare @j json = '[{"y":1},{"x":2}]'; select json_query(@j,'strict $[*].x')
go
declare @j json = '[{"y":1},{"x":2}]'; select json_query(@j,'strict $[*].x' with array wrapper)
go
declare @j json = '[{"y":1},{"x":2}]'; select json_path_exists(@j,'strict $[*].x')
go
select * from openjson('[{"y":1},{"x":2}]') with (v int 'strict $[*].x')
go
select * from openjson('[{"y":1},{"x":2}]', 'strict $[*].x')
go
declare @j nvarchar(max) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_value(@j,'strict $.*.d')
go
declare @j nvarchar(max) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_query(@j,'strict $.*.d')
go
declare @j nvarchar(max) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_query(@j,'strict $.*.d' with array wrapper)
go
declare @j nvarchar(max) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_path_exists(@j,'strict $.*.d')
go
declare @j nvarchar(200) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_value(@j,'strict $.*.d')
go
declare @j nvarchar(200) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_query(@j,'strict $.*.d')
go
declare @j nvarchar(200) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_query(@j,'strict $.*.d' with array wrapper)
go
declare @j nvarchar(200) = '{"a":{"b":1},"c":{"d":[1]}}'; select json_path_exists(@j,'strict $.*.d')
go
declare @j json = '{"a":{"b":1},"c":{"d":[1]}}'; select json_value(@j,'strict $.*.d')
go
declare @j json = '{"a":{"b":1},"c":{"d":[1]}}'; select json_query(@j,'strict $.*.d')
go
declare @j json = '{"a":{"b":1},"c":{"d":[1]}}'; select json_query(@j,'strict $.*.d' with array wrapper)
go
declare @j json = '{"a":{"b":1},"c":{"d":[1]}}'; select json_path_exists(@j,'strict $.*.d')
go
select * from openjson('{"a":{"b":1},"c":{"d":[1]}}') with (v int 'strict $.*.d')
go
select * from openjson('{"a":{"b":1},"c":{"d":[1]}}', 'strict $.*.d')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_value(@j,'strict $[*][1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][1]' with array wrapper)
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[*][1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_value(@j,'strict $[*][1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][1]' with array wrapper)
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[*][1]')
go
declare @j json = '[[1],[2,3]]'; select json_value(@j,'strict $[*][1]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[*][1]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[*][1]' with array wrapper)
go
declare @j json = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[*][1]')
go
select * from openjson('[[1],[2,3]]') with (v int 'strict $[*][1]')
go
select * from openjson('[[1],[2,3]]', 'strict $[*][1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_value(@j,'strict $[*][0 to 1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][0 to 1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][0 to 1]' with array wrapper)
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[*][0 to 1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_value(@j,'strict $[*][0 to 1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][0 to 1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[*][0 to 1]' with array wrapper)
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[*][0 to 1]')
go
declare @j json = '[[1],[2,3]]'; select json_value(@j,'strict $[*][0 to 1]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[*][0 to 1]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[*][0 to 1]' with array wrapper)
go
declare @j json = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[*][0 to 1]')
go
select * from openjson('[[1],[2,3]]') with (v int 'strict $[*][0 to 1]')
go
select * from openjson('[[1],[2,3]]', 'strict $[*][0 to 1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_value(@j,'strict $[0 to 1][1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 1][1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 1][1]' with array wrapper)
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[0 to 1][1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_value(@j,'strict $[0 to 1][1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 1][1]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 1][1]' with array wrapper)
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[0 to 1][1]')
go
declare @j json = '[[1],[2,3]]'; select json_value(@j,'strict $[0 to 1][1]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 1][1]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 1][1]' with array wrapper)
go
declare @j json = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[0 to 1][1]')
go
select * from openjson('[[1],[2,3]]') with (v int 'strict $[0 to 1][1]')
go
select * from openjson('[[1],[2,3]]', 'strict $[0 to 1][1]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_value(@j,'strict $[0 to 5][0]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 5][0]')
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 5][0]' with array wrapper)
go
declare @j nvarchar(max) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[0 to 5][0]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_value(@j,'strict $[0 to 5][0]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 5][0]')
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 5][0]' with array wrapper)
go
declare @j nvarchar(200) = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[0 to 5][0]')
go
declare @j json = '[[1],[2,3]]'; select json_value(@j,'strict $[0 to 5][0]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 5][0]')
go
declare @j json = '[[1],[2,3]]'; select json_query(@j,'strict $[0 to 5][0]' with array wrapper)
go
declare @j json = '[[1],[2,3]]'; select json_path_exists(@j,'strict $[0 to 5][0]')
go
select * from openjson('[[1],[2,3]]') with (v int 'strict $[0 to 5][0]')
go
select * from openjson('[[1],[2,3]]', 'strict $[0 to 5][0]')
go

