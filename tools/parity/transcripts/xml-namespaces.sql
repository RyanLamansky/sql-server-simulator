-- ## xml-namespaces 1 a selected element
declare @x xml = '<r xmlns:a="u" xmlns:c="v"><a:x/></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:c="v" xmlns:a="u" xmlns:b="w"><a:x/></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:c="v" xmlns:a="v" xmlns:b="w"><a:x/><b:y/></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:b="w" xmlns:c="v" xmlns:a="v"><a:x/><b:y/></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:b="w" xmlns:c="v" xmlns:a="v" a:q="1" c:z="2"><a:x/><b:y/></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:b="w"><s xmlns:c="w" xmlns:b="z"><c:t/><b:u/></s></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:b="w"><s xmlns:c="w"><c:t/><b:u/></s></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:b="w"><s xmlns:c="w"><c:t/><b:u/></s></r>'; select @x.query('/r/s')
go
declare @x xml = '<r xmlns:c="w" xmlns="w"><c:t/><u/></r>'; select @x.query('/*')
go
declare @x xml = '<c:r xmlns:c="w" xmlns="w"><c:t c:a="1"/><u/></c:r>'; select @x.query('/*')
go
declare @x xml = '<r xmlns="w" xmlns:c="w"><c:t c:a="1"/><u/></r>'; select @x.query('/*')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; select @x.query('.')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; select t.c.query('.') from @x.nodes('/r') t(c)
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; set @x.modify('insert <k/> into (/r)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; set @x.modify('insert attribute z {"1"} into (/r)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; select @x.query('declare namespace b="u"; /r')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><b:x/></r>'; select @x.query('declare namespace b="u"; /r/b:x')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u" xmlns:d="u"><d:x/><b:y/></r>'; select @x.query('/r')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="u"><s xmlns:a="u"><a:x/></s><s xmlns:b="u"><b:x/></s></r>'; select @x.query('/r')
go
select cast('<r xmlns:a="u" xmlns:b="u"><b:x/></r>' as xml).query('/r') for xml path
go

-- ## xml-namespaces 2 constructors
declare @x xml = '<r m="1" xmlns:a="u" n="2" a:o="3"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r m="1" xmlns:a="u" n="2" a:o="3"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns:a="u" n="2" a:o="3"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns:a="u" n="2" a:o="3"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" m="1"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" m="1"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" m="1"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" m="1"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns:b="v" xmlns:a="u"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r m="1" xmlns:b="v" xmlns:a="u"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns:b="v" xmlns:a="u"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns:b="v" xmlns:a="u"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" m="1"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r xmlns:a="u" m="1"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" m="1"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" m="1"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" m="1" n="2"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r xmlns:a="u" m="1" n="2"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" m="1" n="2"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" m="1" n="2"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" n="2" o="3"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r m="1" n="2" o="3"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" n="2" o="3"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" n="2" o="3"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" xmlns:c="w" m="1" n="2"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" xmlns:c="w" m="1" n="2"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" xmlns:c="w" m="1" n="2"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:a="u" xmlns:b="v" xmlns:c="w" m="1" n="2"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns="u"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r m="1" xmlns="u"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns="u"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r m="1" xmlns="u"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:b="u" xmlns="u" m="1"/>'; select @x, @x.query('/*')
go
declare @x xml = '<r xmlns:b="u" xmlns="u" m="1"/>'; set @x.modify('insert attribute z {"1"} into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:b="u" xmlns="u" m="1"/>'; set @x.modify('insert (attribute z {"1"}, attribute y {"1"}, attribute w {"1"}) into (/*)[1]'); select @x
go
declare @x xml = '<r xmlns:b="u" xmlns="u" m="1"/>'; set @x.modify('insert <k/> into (/*)[1]'); select @x
go
declare @x xml = '<r/>'; select @x.query('<a xmlns:p="1" xmlns:q="2"/>')
go
declare @x xml = '<r/>'; set @x.modify('insert <a xmlns:p="1" xmlns:q="2"/> into (/r)[1]'); select @x
go
declare @x xml = '<r/>'; select @x.query('<a xmlns:q="2" xmlns:p="1"><p:b/><q:c/></a>')
go
declare @x xml = '<r/>'; set @x.modify('insert <a xmlns:q="2" xmlns:p="1"><p:b/><q:c/></a> into (/r)[1]'); select @x
go
declare @x xml = '<r/>'; select @x.query('<a xmlns:q="2" m="1" xmlns:p="1"><p:b/></a>')
go
declare @x xml = '<r/>'; set @x.modify('insert <a xmlns:q="2" m="1" xmlns:p="1"><p:b/></a> into (/r)[1]'); select @x
go
declare @x xml = '<r/>'; select @x.query('<a xmlns:q="2"><b xmlns:p="1" xmlns:r="3"/></a>')
go
declare @x xml = '<r/>'; set @x.modify('insert <a xmlns:q="2"><b xmlns:p="1" xmlns:r="3"/></a> into (/r)[1]'); select @x
go
declare @x xml = '<r/>'; select @x.query('<a xmlns:q="2" xmlns:p="2"><p:b/></a>')
go
declare @x xml = '<r/>'; set @x.modify('insert <a xmlns:q="2" xmlns:p="2"><p:b/></a> into (/r)[1]'); select @x
go
declare @x xml = '<r/>'; select @x.query('<a xmlns:q="2" xmlns="2"><q:b/><c/></a>')
go
declare @x xml = '<r/>'; set @x.modify('insert <a xmlns:q="2" xmlns="2"><q:b/><c/></a> into (/r)[1]'); select @x
go

-- ## xml-namespaces 3 URIs with quotes and entities, renames onto constraint names
create table n1 (id int) as node; create table n2 (id int) as node
go
create table ed (q int, constraint ec connection (n1 to n2)) as edge
go
exec sp_rename 'ec', 'ec2'
go
alter table ed add constraint ec2 connection (n2 to n1)
go
create table ec2 (a int)
go
create procedure ec2 as select 1
go
exec sp_rename 'n1', 'ec2'
go
select name, type from sys.objects where name in ('ec', 'ec2') or type = 'EC'
go
declare @x xml = '<r/>'; select cast(@x.query('declare namespace p="a""b;c"; <p:a/>') as nvarchar(max)), cast(@x.query('declare namespace p="a''''b"; <p:a/>') as nvarchar(max)), cast(@x.query('declare namespace p="a&amp;b&lt;"; <p:a p:z="1"/>') as nvarchar(max)), cast(@x.query('<p:a xmlns:p="a""b"/>') as nvarchar(max))
go
create table kt (a int constraint pk_kt primary key, b int constraint df_kt default 1, c int constraint ck_kt check (c > 0))
go
exec sp_rename 'n1', 'pk_kt'
go
exec sp_rename 'n1', 'df_kt'
go
exec sp_rename 'kt', 'ck_kt'
go
create view vw as select 1 a
go
exec sp_rename 'vw', 'pk_kt'
go
exec sp_rename 'vw', 'pk_KT', 'object'
go
declare @x xml = '<r xmlns:q="a&amp;b&quot;c"><q:z/></r>'; select @x.value('declare namespace p="a&amp;b""c"; count(//p:z)', 'int'), @x.value('declare namespace p="a&amp;b&quot;c"; count(//p:z)', 'int'), cast(@x.query('declare default element namespace "a&amp;b""c"; <k>{count(//z)}</k>') as nvarchar(max)), cast(@x.query('<k xmlns:p="a&amp;b""c">{count(//p:z)}</k>') as nvarchar(max))
go
declare @x xml = '<r/>'; select cast(@x.query('<k a="1""2" b=''3""4''/>') as nvarchar(max)), cast(@x.query('<k a="&#65;&lt;" xmlns:p="&#65;"><p:z/></k>') as nvarchar(max))
go
declare @x xml = '<r/>'; select @x.query('declare namespace p="a&b"; <p:z/>')
go
declare @x xml = '<r/>'; select @x.query('declare namespace p="a&nosuch;b"; <p:z/>')
go
declare @x xml = '<r/>'; set @x.modify('declare namespace p="a&amp;b""c"; insert <p:k p:l="1"/> into (/r)[1]'); select cast(@x as nvarchar(max)); set @x.modify('declare namespace p="a&amp;b""c"; insert attribute p:m {"2"} into (//p:k)[1]'); select cast(@x as nvarchar(max))
go
declare @x xml = '<r/>'; select cast(@x.query('element {xs:QName("k")} {1}') as nvarchar(max))
go
