-- ## xml 1
select replace(replace(replace(cast(cast(N'<a>'+char(13)+N''+char(10)+N'</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>'+char(13)+N''+char(10)+N'</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>'+char(13)+N''+char(10)+N'	</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>'+char(13)+N''+char(10)+N'	</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>'+char(13)+N'</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>'+char(13)+N'</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>'+char(10)+N'</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>'+char(10)+N'</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>'+char(13)+N''+char(10)+N'  <b>1</b>'+char(13)+N''+char(10)+N'</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>'+char(13)+N''+char(10)+N'  <b>1</b>'+char(13)+N''+char(10)+N'</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>x'+char(13)+N''+char(10)+N'y</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>x'+char(13)+N''+char(10)+N'y</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a b=''x'+char(13)+N''+char(10)+N'y''/>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a b=''x'+char(13)+N''+char(10)+N'y''/>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>'+char(13)+N''+char(10)+N'<!--c-->'+char(13)+N''+char(10)+N'</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>'+char(13)+N''+char(10)+N'<!--c-->'+char(13)+N''+char(10)+N'</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N''+char(13)+N''+char(10)+N'<a/>'+char(13)+N''+char(10)+N'' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N''+char(13)+N''+char(10)+N'<a/>'+char(13)+N''+char(10)+N'', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a> '+char(13)+N''+char(10)+N' </a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a> '+char(13)+N''+char(10)+N' </a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(cast(N'<a>x'+char(13)+N'y</a>' as xml) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
select replace(replace(replace(cast(convert(xml, N'<a>x'+char(13)+N'y</a>', 1) as nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a
go
declare @h int, @d nvarchar(99) = N'<r><a>'+char(13)+char(10)+N'</a></r>'; exec sp_xml_preparedocument @h output, @d; select replace(replace(replace(cast(xs nvarchar(max)), char(13), '^'), char(10), '~'), char(9), '|') a from openxml(@h, '/r', 2) with (x xml '.')
go

-- ## xml 2
declare @h int; exec sp_xml_preparedocument @h output, N'<r><ř a="1" ř="2"/></r>'; select * from openxml(@h, '/r/ř') with (a int); select * from openxml(@h, N'/r/ř') with (a int, b int '@ř'); exec sp_xml_removedocument @h
go
create table [zz_ř] (id int identity, a int check (a > 0)); insert [zz_ř] values (1)
go
dbcc checkident('zz_ř', noreseed) with no_infomsgs
go
dbcc checktable('zz_ř') with no_infomsgs
go
dbcc checkident('zz_r', noreseed) with no_infomsgs
go
dbcc show_statistics('zz_ř', 'x')
go
select object_id('zz_ř'), object_id(N'zz_ř') - object_id('[zz_r]')
go
dbcc updateusage(0, 'zz_ř') with no_infomsgs
go
dbcc dbreindex('zz_ř') with no_infomsgs
go
drop table [zz_ř]
go
create xml schema collection zz_xsc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="ř" type="xsd:string"/></xsd:schema>'
go
select name, unicode(name) from sys.xml_schema_elements where xml_collection_id = (select xml_collection_id from sys.xml_schema_collections where name = 'zz_xsc')
go
drop xml schema collection zz_xsc
go
begin tran a with mark 'ř'; commit
go
select 1 a into #t; select a from #t for xml auto, root('ř')
go
select 1 a for json path, root('ř')
go
select parse('5' as int using 'ř')
go
select 1 as 'a''b', 2 as N'c''d', 3 "e'f"
go
select 1 as ''
go
select name from sys.dm_exec_describe_first_result_set(N'select 1 as ''ř中'', ''中'' = 2, 3 ''Größe''', null, 0)
go
create view zz_vlit as select 1 as 'ř中', 'Ł' = 2
go
select name from sys.columns where object_id = object_id('zz_vlit') order by column_id
go
drop view zz_vlit
go
select 1 as 'ř' order by 'ř'
go
select a as 'ř' from (select 1 a) t order by [ř]
go
select a as 'ř' from (select 1 a) t order by [r]
go
select 1 'Ł' union all select 2 order by [Ł]
go

-- ## xml 3
create table c (cid int, name varchar(9)); create table o (oid int, cid int); insert c values (1, 'a'), (2, 'b'); insert o values (10, 1), (11, 1), (12, 2)
go
select 's' as k, o.cid from c join o on o.cid = c.cid order by o.oid for json auto, root
go
select o.cid from c join o on o.cid = c.cid order by o.oid for json auto, root
go
select 's' as k from c join o on o.cid = c.cid for json auto, root
go
select 's' as k from c join o on o.cid = c.cid for json auto
go
select 's' as k, o.oid, c.cid from c join o on o.cid = c.cid order by o.oid for json auto
go
select 's' as k, o.oid, c.cid from c join o on o.cid = c.cid order by o.oid for json auto, root
go
select o.oid, 's' as k, c.cid from c join o on o.cid = c.cid order by o.oid for json auto, root
go
select 's' as k, x.cid from c as x for json auto, root
go
select x.cid from c as x for json auto, root
go
select 's' as k for json path, root
go
select getdate() - getdate() as k, y.cid from c x cross join c y where x.cid = 1 for json auto, root
go
select 's' as k, o.cid from c join o on o.cid = c.cid order by o.oid for json auto, root('r')
go
select isnull(o.cid, 1) as k, o.cid from c join o on o.cid = c.cid order by o.oid for json auto, root
go
select isnull(o.cid, 1) as k, o.cid from c join o on o.cid = c.cid order by o.oid for json auto
go
select 's' as k, o.cid from c join o on o.cid = c.cid order by o.oid for xml auto, root
go
select 's' as k, o.cid, c.name from c join o on o.cid = c.cid order by o.oid for xml auto
go
select null as b, null as b, 'x' as n for xml path, elements xsinil
go
select null as b, 'y' as b, 'x' as n for xml path, elements xsinil
go
select 'z' as b, null as b, 'x' as n for xml path, elements xsinil
go
select null as [b/c], null as [b/c], 'x' as n for xml path, elements xsinil
go
select null as b, null as b, null as b for xml path, elements xsinil
go
select null as b, null as [b/@k], 'x' as n for xml path, elements xsinil
go
with xmlnamespaces (default 'urn:x') select 1 as a, convert(xml, '<k>1</k>') for xml raw, type
go
with xmlnamespaces (default 'urn:x') select 1 as a, convert(xml, '<k>1</k>') as z for xml raw, type
go
with xmlnamespaces (default 'urn:x') select 1 as a, convert(xml, '<k>1</k>') as z for xml raw, elements
go
with xmlnamespaces (default 'urn:x') select 1 as a, convert(xml, '<k>1</k>') as z for xml path
go
with xmlnamespaces ('urn:x' as p) select 1 as a, convert(xml, '<k>1</k>') for xml raw
go
with xmlnamespaces (default 'urn:x') select cid, convert(xml, '<k>1</k>') from c for xml auto
go
with xmlnamespaces (default 'urn:x') select 1 as a, convert(xml, '<k xmlns="urn:x">1</k>') for xml raw
go
select convert(xml, '') from c for xml auto; select convert(xml, '') as z from c for xml auto; select cid, convert(xml, '') from c for xml auto; select convert(xml, '') from c for xml raw; select convert(xml, '') as z from c for xml path; select null as z from c for xml auto
go
select char(1) as z for xml raw
go
select char(1) as z for xml raw, elements
go
select char(1) as z for xml raw, elements, type
go
select char(1) as z for xml raw, type
go
select char(1) as z for xml path, type
go
select char(1) as [@z] for xml path, type
go
select char(1) as [*] for xml path, type
go
select char(1) as z for xml path
go
select char(1) as z from c for xml auto, elements, type
go
select 'a' + char(1) as [text()] for xml path('')
go
select (select ',' + name + char(1) from c for xml path(''), type).value('.', 'varchar(99)')
go

-- ## xml 4
create table c (cid int primary key, g int, x xml, nt ntext, im image, vm varchar(max), j json, v sql_variant); create table o (oid int primary key, cid int); insert c values (1, 1, '<a/>', N'n', 0x01, 'v', '{"a":1}', 1), (2, 1, '<b/>', N'm', 0x02, 'w', '{"a":2}', 2), (3, 1, '<b/>', N'm', 0x02, 'w', '{"a":2}', 2); insert o values (10, 1), (11, 1), (12, 2), (13, 3)
go
select c.g, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.x, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.nt, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.im, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.vm, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.j, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.j, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.v, o.oid from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.g, c.x, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.g, c.nt, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.g, c.vm, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.g, c.j, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select c.j, o.oid from c join o on o.cid = c.cid order by o.oid for xml auto
go
select null as r, 1 as [data()] from o for xml path('')
go
select case when oid <> 11 then oid end as r, 1 as [data()] from o for xml path('')
go
select 1 as [data()], null as [z], 2 as [data()] for xml path('')
go
select 1 as [data()], null as [text()], 2 as [data()] for xml path('')
go
select 1 as [data()], null as [comment()], 2 as [data()] for xml path('')
go
select 1 as [data()], '' as [text()], 2 as [data()] for xml path('')
go
select 1 as [data()], null as [z], 2 as [data()] for xml path('q')
go
select 1 as [data()], null as [z], 2 as [data()] for xml path(''), elements xsinil
go
select 0x01 for xml raw, elements
go
select 0x01 from c for xml auto, elements
go
select im + 0x01 from (select cast(0x02 as varbinary(9)) im) q for xml raw, elements
go
select 0x01, 2 for xml raw
go

-- ## xml 5
create table c (cid int primary key, g int, h int); create table o (oid int primary key, cid int, q int); create table l (oid int, line int); insert c values (1, 1, 5), (2, 1, 6); insert o values (10, 1, 7), (11, 1, 8), (12, 2, 9); insert l values (10, 1), (10, 2), (12, 1)
go
select c.cid, o.oid, c.g, 1 as w from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid, o.oid, c.g, 1 as w, c.h, 2 as v from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid, 1 as w, o.oid, c.g from c join o on o.cid = c.cid order by o.oid for json auto
go
select c.cid, o.oid, l.line, c.g, 1 as w from c join o on o.cid = c.cid join l on l.oid = o.oid order by o.oid, l.line for xml auto
go
select c.cid, o.oid, l.line, o.q, 1 as w from c join o on o.cid = c.cid join l on l.oid = o.oid order by o.oid, l.line for xml auto
go
select c.cid, o.oid, c.g + 1 as w, l.line, o.q + 1 as v from c join o on o.cid = c.cid join l on l.oid = o.oid order by o.oid, l.line for xml auto
go
select c.cid, o.oid, c.g, isnull(c.h, 0) as w from c join o on o.cid = c.cid order by o.oid for xml auto
go
select null as a, null as [a/b] for xml path, elements xsinil
go
select null as a, null as [a/@b], 1 as z for xml path, elements xsinil
go
select null as a, null as [a/b/@e], 1 as z for xml path, elements xsinil
go
select null as a, 1 as [a/b/@e], 1 as z for xml path, elements xsinil
go
select null as a, 1 as [a/b], 1 as z for xml path, elements xsinil
go
select null as [a/b], null as [a/c], 1 as z for xml path, elements xsinil
go
select null as [@k], null as a for xml path('a'), elements xsinil
go
select 1 as a, null as b for xml raw(''), elements xsinil, root('r')
go
with xmlnamespaces ('urn:p' as p) select 1 as a, null as b for xml raw(''), elements xsinil, root('r')
go
with xmlnamespaces ('urn:p' as p) select 1 as a, 2 as b for xml raw(''), elements, root('r')
go
select 1 as a, null as b for xml path(''), elements xsinil, root('r')
go
select 1 as a, null as b for xml raw, elements xsinil, root('r')
go
select c.g, 1 as [*] from c for xml raw(''), elements xsinil, root('r')
go

-- ## xml 6
select ',' + char(1) for xml path(''), type
go
select char(2) as [a/b] for xml path, type
go
select char(3) as [@z] for xml path, type
go
select char(4) as [x y] for xml raw, type
go
select nchar(0xD800) as a for xml raw, elements, type
go
select 1 as tag, null as parent, char(1) as [a!1!b] for xml explicit, type
go
select (select ',' + char(1) for xml path(''), type).value('.', 'varchar(9)')
go
select char(1) as z for xml path
go
select 1 as [data()], null as z, 2 as [data()] for xml path('')
go
select null as b, null as b, 'x' as n for xml path('r'), elements xsinil
go
select null as a, null as [a/b/@e], 1 as z for xml path('r'), elements xsinil
go
with xmlnamespaces (default 'urn:x') select 1 as a, convert(xml, '<k b="1"/>') as z for xml path
go
with xmlnamespaces ('urn:p' as p) select 1 as a, 2 as b for xml raw(''), elements, root('r')
go
select convert(xml, '') from (values (1), (2)) t(i) for xml auto
go

-- ## xml 7
create table j (id int, j json); insert j values (1, N'{"a":"<b>&\"x\""}')
go
select j from j for xml path('')
go
select j [@j] from j for xml path('r')
go
select j from j for xml raw
go
select j from j for xml raw, elements
go
select j from j for xml auto
go
select j [text()] from j for xml path('')
go
select j [data()] from j for xml path('')
go
select j [*] from j for xml path('')
go
select cast((select j from j for xml path(''), type) as nvarchar(max)) a
go
select cast((select cast(N'{"a":"</j><evil/>"}' as json) as j for xml path('row'), type) as nvarchar(max)) a
go
select cast(N'{"a":"</j><evil/>"}' as json) as j for xml path('row')
go
select cast(N'{"a":"</j><evil/>"}' as json) as [@j] for xml path('row')
go
select cast(j as nvarchar(max)) j from j for xml path('')
go
select j as [processing-instruction(p)], j [comment()] from j for xml path('')
go
select 1 as tag, null as parent, j as [r!1!a], j as [r!1!b!element], j as [r!1!c!xml], j as [r!1!d!cdata] from j for xml explicit
go

-- ## xml 8
create table zz(a int)
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/node()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/text()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select '[' + t + ']' from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()'); select '[' + t + ']' from openxml(@h, '/r/node()', 2) with (t nvarchar(20) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/node()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/text()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select '[' + t + ']' from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()'); select '[' + t + ']' from openxml(@h, '/r/node()', 2) with (t nvarchar(20) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/node()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/text()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[c]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[c]]></r>'; select '[' + t + ']' from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()'); select '[' + t + ']' from openxml(@h, '/r/node()', 2) with (t nvarchar(20) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r> <![CDATA[c]]> </r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/node()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r> <![CDATA[c]]> </r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/text()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r> <![CDATA[c]]> </r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r> <![CDATA[c]]> </r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r> <![CDATA[c]]> </r>'; select '[' + t + ']' from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()'); select '[' + t + ']' from openxml(@h, '/r/node()', 2) with (t nvarchar(20) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/node()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/text()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]></r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]></r>'; select '[' + t + ']' from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()'); select '[' + t + ']' from openxml(@h, '/r/node()', 2) with (t nvarchar(20) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]>b</r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/node()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]>b</r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r/text()') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]>b</r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]>b</r>'; select id, nodetype, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[  ]]>b</r>'; select '[' + t + ']' from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()'); select '[' + t + ']' from openxml(@h, '/r/node()', 2) with (t nvarchar(20) '.'); exec sp_xml_removedocument @h
go

-- ## xml 9
create table zz(a int)
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a<![CDATA[c]]></r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]></r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[ c ]]></r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>a <![CDATA[ c ]]></r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]>a</r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><![CDATA[c]]>a</r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><b/><![CDATA[c]]></r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><b/><![CDATA[c]]></r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><b y="">d</b></r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><b y="">d</b></r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a y=""/></r>'; select id, parentid, nodetype, localname, isnull(cast(text as nvarchar(max)), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a y=""/></r>'; select isnull(t, '<null>'), isnull(n, '<null>'), isnull(cast(x as nvarchar(max)), '<null>') from openxml(@h, '/r', 2) with (t nvarchar(20) 'text()', n nvarchar(20) '.', x xml '@mp:xmltext'); exec sp_xml_removedocument @h
go

-- ## xml 10
create table zz(a int)
go
declare @d nvarchar(max) = replace(N'<r>b c <b z="1" y=""> &amp;</b></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r>a <b x="1">c</b></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><b y="">d</b></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><b y="1" z="">d</b></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r') order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r>~n  é<a x=""/>~n q~n</r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '//*', 1) order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r>a~n  b~n  <![CDATA[ c ]]></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r/node()', 0) order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r> <?pi d?>  <![CDATA[  ]]> b c</r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select id, parentid, nodetype, localname, prev, isnull(replace(replace(cast(text as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '//text()', 3) order by id; exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r> <?pi d?><c> </c></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r', 3) with (c0 xml 'processing-instruction()'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><!-- c -->a</r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c1 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r', 2) with (c0 xml 'comment()', c1 nvarchar(50) 'comment()'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><a>  x </a></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c1 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c2 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r', 2) with (c0 xml 'a/text()', c1 nvarchar(50) 'a/text()', c2 xml 'a'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><b><![CDATA[  ]]></b></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c1 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c2 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r', 2) with (c0 xml 'b', c1 xml 'b/text()', c2 nvarchar(9) 'b'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r>  x <![CDATA[]]>~n </r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c1 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r', 2) with (c0 xml 'text()', c1 nvarchar(20) 'text()'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><a></a></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r/a', 2) with (c0 nvarchar(max) '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><a z="1"></a></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r/a', 2) with (c0 nvarchar(max) '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><a>~n	~n</a></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r/a', 10) with (c0 nvarchar(max) '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r><b><c xml:space="preserve"/>~n<?pi d?>~n  </b></r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '//b', 10) with (c0 nvarchar(max) '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r>a<!----><!-- c -->	</r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c1 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '//text()', 11) with (c0 nvarchar(9) '.', c1 xml '@mp:xmltext'); exec sp_xml_removedocument @h
go
declare @d nvarchar(max) = replace(N'<r>a</r>', N'~n', nchar(10)); declare @h int; exec sp_xml_preparedocument @h output, @d; select isnull(replace(replace(cast(c0 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>'), isnull(replace(replace(cast(c1 as nvarchar(max)), nchar(10), '[LF]'), nchar(9), '[TAB]'), '<null>') from openxml(@h, '/r/text()', 8) with (c0 int 'a', c1 varchar(10) '@mp:localname'); exec sp_xml_removedocument @h
go

-- ## xml 11
create table zz(a int)
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>  x <a/></r>'; select replace(isnull(cast(a as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(b as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(c as nvarchar(max)), N'<null>'), N' ', N'_') from openxml(@h, '/r', 2) with (a xml 'text()', b varchar(20) 'text()', c xml 'a'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>  x </r>'; select replace(isnull(cast(a as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(b as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(c as nvarchar(max)), N'<null>'), N' ', N'_') from openxml(@h, '/r', 2) with (a xml 'text()', b varchar(20) 'text()', c xml 'a'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>  x </a></r>'; select replace(isnull(cast(a as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(b as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(c as nvarchar(max)), N'<null>'), N' ', N'_') from openxml(@h, '/r', 2) with (a xml 'text()', b varchar(20) 'text()', c xml 'a'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>  x <a>  y </a></r>'; select replace(isnull(cast(a as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(b as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(c as nvarchar(max)), N'<null>'), N' ', N'_') from openxml(@h, '/r', 2) with (a xml 'text()', b varchar(20) 'text()', c xml 'a'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a/>  x </r>'; select replace(isnull(cast(a as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(b as nvarchar(max)), N'<null>'), N' ', N'_'), replace(isnull(cast(c as nvarchar(max)), N'<null>'), N' ', N'_') from openxml(@h, '/r', 2) with (a xml 'text()', b varchar(20) 'text()', c xml 'a'); exec sp_xml_removedocument @h
go

-- ## xml 12
drop table if exists zz_x, zz_b; create table zz_x (k int, x xml, w int); create table zz_b (k int, y xml); insert zz_x values (1, '<r><i>1</i><i>2</i></r>', 5); insert zz_b values (1, '<r><i>7</i></r>')
go
select x.k from zz_x x, zz_b b cross apply x.x.nodes('/r/i') n(i)
go
select x.k from zz_x x, zz_b b cross apply x.nodes('/r/i') n(i)
go
select x.k from zz_x x, zz_b b cross apply b.y.nodes('/r/i') n(i)
go
select x.k from zz_x x, zz_b b cross apply y.nodes('/r/i') n(i)
go
select x.k from zz_x x, b.y.nodes('/r/i') n(i)
go
select x.k from zz_x x, x.x.nodes('/r/i') n(i)
go
select x.k from zz_x x, x.nodes('/r/i') n(i)
go
select x.k from zz_x x cross apply x.nope.nodes('/r/i') n(i)
go
select x.k from zz_x x cross apply nope.nodes('/r/i') n(i)
go
select x.k from zz_x x cross apply q.x.nodes('/r/i') n(i)
go
select x.k from zz_x x cross apply x.w.nodes('/r/i') n(i)
go
select 1 from nope.nodes('/r/i') n(i)
go
select 1 from q.nope.nodes('/r/i') n(i)
go
select x.k from zz_x x, zz_b b cross apply x.x.nodes('/r/i') n(i) cross apply (select 1 one) o
go
select x.k from zz_x x, zz_b b cross apply x.x.nodes('/r/i') n(i) where n.i.value('.', 'int') = 1
go
select x.k, (select count(*) from zz_b b cross apply x.x.nodes('/r/i') n(i)) from zz_x x
go
select x.k, (select count(*) from zz_b b, zz_b c cross apply x.x.nodes('/r/i') n(i)) from zz_x x
go
drop table zz_x, zz_b
go

-- ## xml 13
create table t (id int primary key, i int, x xml); insert t values (1, 1, '<a>1</a>'), (2, 2, '<a>2</a>'), (3, 3, '<a>3</a>'), (4, 7, '<a>7</a>'), (5, 1, '<a>1</a>')
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where x.exist('/a[. = sql:variable("@v")]') = 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += x.value('(/a[. = sql:variable("@v")])[1]', 'int') from t where i < 3; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += isnull(x.value('(/a[. = sql:variable("@v")])[1]', 'int'), 100) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += x.value('sql:variable("@v")', 'int') from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += c.value('.', 'int') from t cross apply x.nodes('/a[. = sql:variable("@v")]') n(c); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, @n += 1 where x.exist('/a[. = sql:variable("@v")]') = 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, x.modify('replace value of (/a/text())[1] with sql:variable("@v")'); select string_agg(cast(x as varchar(99)), ',') within group (order by id) from t; update t set x = '<a>' + cast(i as varchar(9)) + '</a>'
go

-- ## xml 14
create table zz (a int)
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>  x  </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x   y</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>
 x
	y
</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x<b>y</b></a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x <b>y</b></a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x<b> y</b></a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x<b>y</b> </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a> <b>x</b> <b>y</b> </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a><b>x</b><b>y</b></a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>  </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>&#x20;</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>&#x20;x&#x20;</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x&#xA;y</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a><![CDATA[  x  ]]></a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a><![CDATA[ ]]></a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x<!--c--> y</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x <!--c-->y</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x <?p d?> y</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a xml:space="preserve">  x  </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r xml:space="preserve"><a> <b>x</b> </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a b="  x  "/></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a> &amp; b </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>
  <b>1</b>
  <c>2</c>
</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>&#xA0;x&#xA0;</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x	y</a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>  <![CDATA[x]]>  </a></r>'; select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v, '[' + replace(replace(replace(t, char(10), '~'), char(13), '^'), char(9), '|') + ']' t, '[' + replace(replace(replace(u, char(10), '~'), char(13), '^'), char(9), '|') + ']' u, replace(replace(d, char(10), '~'), char(13), '^') d from openxml(@h, '/r/a', 2) with (v nvarchar(50) '.', t nvarchar(50) 'text()', u nvarchar(50) '@b', d nvarchar(99) '@mp:xmltext'); select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev), ' ') within group (order by id) e from openxml(@h, '/r'); exec sp_xml_removedocument @h
go

-- ## xml 15
create table zz (a int)
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r a="1"><b>x</b><c d="2"/></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>1 <b>2</b> <b>3</b> 4</a></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x</a>tail <b>z</b></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a><![CDATA[1 ]]> <![CDATA[ 2]]></a></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r xml:space="preserve"> <a>x</a> </r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a xml:space="default"> <b> x </b> </a></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a b="1" c="2">x</a><a>y</a><a b="3"><d>z</d></a></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<?xml version="1.0"?><!-- p --><r>
  <a>1</a>
  <b c="d">e<f/>g</b>
</r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r><a>x<!--c--></a></r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r>t</r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<r a="1">t</r>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go
declare @h int; exec sp_xml_preparedocument @h output, N'<Root>
  <Customer id="1">
    <Name> Ann </Name>
    <Orders>
      <Order n="7" />
      <Order n=" 8 ">note</Order>
    </Orders>
  </Customer>
</Root>'; select string_agg(concat(id, ':', nodetype, ':', localname, '=', '[' + replace(replace(replace(cast(text as nvarchar(30)), char(10), '~'), char(13), '^'), char(9), '|') + ']', '<', prev, '^', parentid), ' ') within group (order by id) e from openxml(@h, '/'); select '[' + replace(replace(replace(v, char(10), '~'), char(13), '^'), char(9), '|') + ']' v from openxml(@h, '//*') with (v nvarchar(50) '.'); exec sp_xml_removedocument @h
go

