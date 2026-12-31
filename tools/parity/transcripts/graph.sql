-- ## graph 1 node_basic
create table dbo.Person (id int primary key, name nvarchar(50)) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 2 edge_basic
create table dbo.Knows (since int) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 3 edge_nocols
create table dbo.Knows as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 4 node_nocols
create table dbo.P as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 5 node_empty_cols
create table dbo.P () as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 6 node_temp
create table #P (id int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 7 edge_temp
create table #E as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 8 node_tvar
declare @p table (id int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 9 node_lower
create table dbo.P (id int) AS NoDe;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 10 node_bad_kw
create table dbo.P (id int) as vertex;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 11 node_with_opt
create table dbo.P (id int) as node with (data_compression = page);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 12 node_on_fg
create table dbo.P (id int) as node on [primary];
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 13 node_col_named
create table dbo.P ([$node_id] int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 14 node_col_graphid
create table dbo.P (graph_id int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 15 node_col_nodeid
create table dbo.P (node_id int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 16 edge_col_from
create table dbo.E (from_id int) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 17 node_identity
create table dbo.P (id int identity, n int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 18 node_computed
create table dbo.P (a int, b as a * 2) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 19 node_temporal
create table dbo.P (id int primary key, vf datetime2 generated always as row start, vt datetime2 generated always as row end, period for system_time (vf, vt)) as node with (system_versioning = on);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 20 node_partition
create partition function pf (int) as range for values (10); create partition scheme ps as partition pf all to ([primary]); create table dbo.P (id int) as node on ps(id);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 21 node_memory
create table dbo.P (id int primary key nonclustered) as node with (memory_optimized = on);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 22 node_select_into
create table dbo.P (id int) as node; insert dbo.P values (1); select * into dbo.Q from dbo.P;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 23 node_alter_add
create table dbo.P (id int) as node; alter table dbo.P add name nvarchar(10);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 24 node_alter_drop_pseudo
create table dbo.P (id int) as node; alter table dbo.P drop column $node_id;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 25 node_alter_col_pseudo
create table dbo.P (id int) as node; alter table dbo.P alter column $node_id nvarchar(10);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 26 node_alter_drop
create table dbo.P (id int, n int) as node; alter table dbo.P drop column n;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 27 node_rename
create table dbo.P (id int) as node; exec sp_rename 'dbo.P', 'P2';
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 28 node_drop
create table dbo.P (id int) as node; drop table dbo.P;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 29 node_to_edge
create table dbo.P (id int) as node; alter table dbo.P as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 30 node_unique_idx
create table dbo.P (id int) as node; create unique index ux on dbo.P ($node_id);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 31 edge_idx_from_to
create table dbo.E as edge; create index ix on dbo.E ($from_id, $to_id);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 32 node_pk_nodeid
create table dbo.P (id int, constraint pk primary key ($node_id)) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 33 node_clustered_pk
create table dbo.P (id int primary key clustered) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 34 node_view
create table dbo.P (id int) as node; exec('create view dbo.v as select $node_id nid, id from dbo.P'); select name from sys.columns where object_id = object_id('dbo.v') order by column_id;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 35 node_schema
create schema g; create table g.P (id int) as node; insert g.P values (1); select $node_id from g.P;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 36 edge_schema
create schema g; create table g.E as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 37 node_long_name
create table dbo.[PPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPPP] (id int) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 38 node_bracket_name
create table dbo.[my node] (id int) as node; insert dbo.[my node] values (1); select $node_id from dbo.[my node];
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 39 node_quote_name
create table dbo.[a"b] (id int) as node; insert dbo.[a"b] values (1); select $node_id from dbo.[a"b];
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 40 edge_conn
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (dbo.P to dbo.P)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 41 edge_conn_unnamed
create table dbo.P (id int) as node; create table dbo.E (connection (P to P)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 42 edge_conn_multi
create table dbo.P (id int) as node; create table dbo.C (id int) as node; create table dbo.E (constraint ec connection (P to C, C to P) on delete cascade) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 43 edge_conn_missing
create table dbo.E (constraint ec connection (dbo.X to dbo.Y)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 44 edge_conn_not_node
create table dbo.X (id int); create table dbo.E (constraint ec connection (X to X)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 45 edge_conn_edge
create table dbo.F as edge; create table dbo.E (constraint ec connection (F to F)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 46 edge_conn_on_node
create table dbo.P (id int, constraint ec connection (P to P)) as node;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 47 edge_conn_on_table
create table dbo.P (id int) as node; create table dbo.X (id int, constraint ec connection (P to P));
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 48 edge_conn_dup
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P, P to P)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 49 edge_conn_alter
create table dbo.P (id int) as node; create table dbo.E as edge; alter table dbo.E add constraint ec connection (P to P);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 50 edge_conn_drop
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; alter table dbo.E drop constraint ec;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 51 edge_conn_drop_node
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; drop table dbo.P;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 52 edge_conn_trunc_node
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; truncate table dbo.P;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 53 edge_conn_set_null
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P) on delete set null) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 54 edge_conn_no_action
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P) on delete no action) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 55 edge_conn_on_update
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P) on update cascade) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 56 edge_conn_temp
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (#P to P)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 57 edge_conn_xdb
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (master.dbo.P to P)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 58 edge_conn_two
create table dbo.P (id int) as node; create table dbo.E (constraint ec1 connection (P to P), constraint ec2 connection (P to P)) as edge;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 59 edge_conn_with_existing
create table dbo.P (id int) as node; create table dbo.C (id int) as node; create table dbo.E as edge; insert dbo.P values (1); insert dbo.C values (1); insert dbo.E values ((select $node_id from dbo.P), (select $node_id from dbo.C)); alter table dbo.E add constraint ec connection (P to P);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 60 edge_conn_nocheck
create table dbo.P (id int) as node; create table dbo.C (id int) as node; create table dbo.E as edge; insert dbo.P values (1); insert dbo.C values (1); insert dbo.E values ((select $node_id from dbo.P), (select $node_id from dbo.C)); alter table dbo.E with nocheck add constraint ec connection (P to P);
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 61 ec_catalog
create table dbo.P (id int) as node; create table dbo.C (id int) as node; create table dbo.E (constraint ec connection (P to C, C to P) on delete cascade) as edge; select name, object_name(parent_object_id) parent, type, type_desc, delete_referential_action, delete_referential_action_desc, is_disabled, is_not_trusted, is_system_named from sys.edge_constraints; select object_name(from_object_id) f, object_name(to_object_id) t, edge_constraint_clause_id from sys.edge_constraint_clauses order by edge_constraint_clause_id;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 62 ec_catalog_auto
create table dbo.P (id int) as node; create table dbo.E (connection (P to P)) as edge; select left(name, 4), is_system_named from sys.edge_constraints;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 63 ec_objects
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; select name, type, type_desc from sys.objects where type in ('EC', 'U') order by name;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 64 ec_info_schema
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; select constraint_name, constraint_type from information_schema.table_constraints order by 1;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 65 ec_objprop
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; select objectproperty(object_id('ec'), 'IsConstraint'), objectpropertyex(object_id('ec'), 'BaseType'), object_name(objectproperty(object_id('ec'), 'OwnerId'));
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 66 ec_helpconstraint
create table dbo.P (id int) as node; create table dbo.E (constraint ec connection (P to P)) as edge; exec sp_helpconstraint 'dbo.E';
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 67 objprop_graph
create table dbo.P (id int) as node; create table dbo.E as edge; select objectpropertyex(object_id('dbo.P'), 'TableIsNode'), objectpropertyex(object_id('dbo.E'), 'TableIsEdge'), objectproperty(object_id('dbo.P'), 'TableIsEdge');
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 68 indexes
create table dbo.P (id int primary key) as node; create table dbo.E as edge; select object_name(object_id) t, case when name like 'GRAPH%' then left(name, 18) else left(name, 2) end n, index_id, type_desc, is_unique, is_primary_key from sys.indexes where object_id in (object_id('dbo.P'), object_id('dbo.E')) order by 1, 3;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 69 index_cols
create table dbo.P (id int) as node; select col_name(ic.object_id, ic.column_id) from sys.index_columns ic where ic.object_id = object_id('dbo.P');
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 70 sp_help_node
create table dbo.P (id int) as node; exec sp_columns 'P';
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 71 info_cols
create table dbo.P (id int) as node; create table dbo.E as edge; select table_name, left(column_name, 8), data_type from information_schema.columns where table_name in ('P', 'E') order by table_name, ordinal_position;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 72 colprop
create table dbo.P (id int) as node; select columnproperty(object_id('dbo.P'), c.name, 'IsComputed'), columnproperty(object_id('dbo.P'), c.name, 'GraphType'), column_id from sys.columns c where object_id = object_id('dbo.P') order by column_id;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 73 describe
create table dbo.P (id int) as node; create table dbo.E as edge; exec sp_describe_first_result_set N'select $node_id, id from dbo.P'; exec sp_describe_first_result_set N'select * from dbo.E';
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 74 star_node
create table dbo.P (id int, n int) as node; insert dbo.P values (1, 2); select * from dbo.P;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 75 star_edge
create table dbo.P (id int) as node; create table dbo.E (w int) as edge; insert dbo.P values (1); insert dbo.E values ((select $node_id from dbo.P), (select $node_id from dbo.P), 5); select * from dbo.E;
go
select name, is_node, is_edge from sys.tables order by name;
select object_name(object_id) t, column_id, case when name like '%[_][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F][0-9A-F]%' then left(name, charindex('_', name, 2)) else name end n, type_name(user_type_id) ty, max_length, is_nullable, is_hidden, graph_type, graph_type_desc, is_computed from sys.columns where object_id in (select object_id from sys.tables) order by 1, 2;
go

-- ## graph 76 d00
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $node_id from dbo.Person where id = 1;
go

-- ## graph 77 d01
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $node_id, $NODE_ID, Person.$node_id from dbo.Person where id = 1;
go

-- ## graph 78 d02
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.$node_id from dbo.Person p where id = 2;
go

-- ## graph 79 d03
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $edge_id, $from_id, $to_id from dbo.LivesIn order by $edge_id;
go

-- ## graph 80 d04
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select [$node_id] from dbo.Person;
go

-- ## graph 81 d05
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $edge_id from dbo.Person;
go

-- ## graph 82 d06
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $node_id from dbo.Knows;
go

-- ## graph 83 d07
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $from_id from dbo.Person;
go

-- ## graph 84 d08
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select json_value($node_id, '$.id'), json_value($node_id, '$.table'), json_value($node_id, '$.schema'), json_value($node_id, '$.type') from dbo.Person order by id;
go

-- ## graph 85 d09
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select isjson($node_id), len($node_id), datalength($node_id) from dbo.Person where id = 1;
go

-- ## graph 86 d10
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id($node_id), case when object_id_from_node_id($node_id) = object_id('dbo.Person') then 1 else 0 end from dbo.Person order by id;
go

-- ## graph 87 d11
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_edge_id($edge_id), case when object_id_from_edge_id($edge_id) = object_id('dbo.Knows') then 1 else 0 end from dbo.Knows order by 1;
go

-- ## graph 88 d12
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select node_id_from_parts(object_id('dbo.Person'), 7);
go

-- ## graph 89 d13
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select node_id_from_parts(object_id('dbo.Knows'), 7);
go

-- ## graph 90 d14
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select node_id_from_parts(12345, 7);
go

-- ## graph 91 d15
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select node_id_from_parts(null, 7), node_id_from_parts(object_id('dbo.Person'), null);
go

-- ## graph 92 d16
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select node_id_from_parts(object_id('dbo.Person'), -1);
go

-- ## graph 93 d17
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select edge_id_from_parts(object_id('dbo.Knows'), 3);
go

-- ## graph 94 d18
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select edge_id_from_parts(object_id('dbo.Person'), 3);
go

-- ## graph 95 d19
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id('{"type":"node","schema":"dbo","table":"Person","id":42}');
go

-- ## graph 96 d20
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id('{"type":"node", "schema":"dbo","table":"Person","id":42}');
go

-- ## graph 97 d21
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id('garbage'), graph_id_from_node_id(null), graph_id_from_node_id(N'');
go

-- ## graph 98 d22
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select object_id_from_node_id('{"type":"node","schema":"dbo","table":"Nope","id":1}');
go

-- ## graph 99 d23
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_edge_id('{"type":"edge","schema":"dbo","table":"Knows","id":3}'), graph_id_from_edge_id('{"type":"node","schema":"dbo","table":"Knows","id":3}');
go

-- ## graph 100 d24
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id(1);
go

-- ## graph 101 d25
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select node_id_from_parts('x', 1);
go

-- ## graph 102 d26
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id();
go

-- ## graph 103 d27
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person values (6, N'Frank', 50); select json_value($node_id, '$.id') from dbo.Person where id = 6;
go

-- ## graph 104 d28
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person ($node_id, id, name) values ('{"type":"node","schema":"dbo","table":"Person","id":100}', 6, N'F'); select json_value($node_id, '$.id') from dbo.Person where id = 6;
go

-- ## graph 105 d29
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person ($node_id, id, name) values ('{"type":"node","schema":"dbo","table":"City","id":100}', 6, N'F');
go

-- ## graph 106 d30
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person ($node_id, id, name) values ('{"type":"node","schema":"dbo","table":"Person","id":0}', 6, N'F');
go

-- ## graph 107 d31
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person ($node_id, id, name) values (null, 6, N'F');
go

-- ## graph 108 d32
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person ($node_id, id, name) values ('junk', 6, N'F');
go

-- ## graph 109 d33
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows values ((select $node_id from dbo.Person where id = 1), (select $node_id from dbo.City where id = 1), 1); select count(*) from dbo.Knows;
go

-- ## graph 110 d34
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows ($from_id, $to_id) values ((select $node_id from dbo.Person where id = 1), null);
go

-- ## graph 111 d35
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows ($from_id, $to_id) values ('junk', (select $node_id from dbo.Person where id = 1));
go

-- ## graph 112 d36
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows ($from_id, $to_id) values ('{"type":"node","schema":"dbo","table":"Person","id":999}', (select $node_id from dbo.Person where id = 1)); select count(*) from dbo.Knows;
go

-- ## graph 113 d37
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows ($from_id, $to_id) values ((select $edge_id from dbo.LivesIn where graph_id_from_edge_id($edge_id) = 0), (select $node_id from dbo.Person where id = 1));
go

-- ## graph 114 d38
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows (since) values (1);
go

-- ## graph 115 d39
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows ($to_id, $from_id, since) values ((select $node_id from dbo.Person where id = 1), (select $node_id from dbo.Person where id = 2), 7); select p.name from dbo.Knows k join dbo.Person p on p.$node_id = k.$from_id where since = 7;
go

-- ## graph 116 d40
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Knows ($edge_id, $from_id, $to_id) values ('{"type":"edge","schema":"dbo","table":"Knows","id":50}', (select $node_id from dbo.Person where id = 1), (select $node_id from dbo.Person where id = 2)); select max(graph_id_from_edge_id($edge_id)) from dbo.Knows;
go

-- ## graph 117 d41
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
update dbo.Person set $node_id = null;
go

-- ## graph 118 d42
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
update dbo.Knows set $from_id = (select $node_id from dbo.Person where id = 5) where since = 2001; select count(*) from dbo.Knows k join dbo.Person p on p.$node_id = k.$from_id where p.id = 5;
go

-- ## graph 119 d43
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
update dbo.Knows set $to_id = 'junk';
go

-- ## graph 120 d44
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
update dbo.Person set name = N'Al' where id = 1; select name from dbo.Person where id = 1;
go

-- ## graph 121 d45
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
delete dbo.Person where id = 1; select count(*) from dbo.Knows;
go

-- ## graph 122 d46
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
delete dbo.Person where $node_id = (select $node_id from dbo.Person where id = 2); select count(*) from dbo.Person;
go

-- ## graph 123 d47
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
delete dbo.Knows where $from_id = (select $node_id from dbo.Person where id = 1); select count(*) from dbo.Knows;
go

-- ## graph 124 d48
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
truncate table dbo.Knows; insert dbo.Knows values ((select $node_id from dbo.Person where id = 1), (select $node_id from dbo.Person where id = 2), 1); select graph_id_from_edge_id($edge_id) from dbo.Knows;
go

-- ## graph 125 d49
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
begin tran; insert dbo.Person values (6, N'X', 1); rollback; insert dbo.Person values (6, N'Y', 1); select graph_id_from_node_id($node_id) from dbo.Person where id = 6;
go

-- ## graph 126 d50
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person output inserted.$node_id values (6, N'Z', 1);
go

-- ## graph 127 d51
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
delete dbo.Knows output deleted.$from_id where since = 2001;
go

-- ## graph 128 d52
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
insert dbo.Person (id, name) select id + 10, name from dbo.Person; select count(*), max(graph_id_from_node_id($node_id)) from dbo.Person;
go

-- ## graph 129 d53
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select * into dbo.cp from dbo.Person; select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('dbo.cp') order by column_id;
go

-- ## graph 130 d54
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select $node_id into dbo.cp from dbo.Person; select count(*) from dbo.cp;
go

-- ## graph 131 d55
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p where p.$node_id = '{"type":"node","schema":"dbo","table":"Person","id":0}';
go

-- ## graph 132 d56
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p where p.$node_id = '{"type":"node", "schema":"dbo","table":"Person","id":0}';
go

-- ## graph 133 d57
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p where p.$node_id = node_id_from_parts(object_id('dbo.Person'), 1);
go

-- ## graph 134 d58
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select name from dbo.Person order by $node_id desc;
go

-- ## graph 135 d59
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id($node_id) g, count(*) from dbo.Person group by graph_id_from_node_id($node_id) order by g;
go

-- ## graph 136 d60
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
exec sp_rename 'dbo.Person', 'People'; select top 1 json_value($node_id, '$.table') from dbo.People; select top 1 json_value($from_id, '$.table') from dbo.Knows;
go

-- ## graph 137 d61
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
drop table dbo.City; select count(*), count($to_id) from dbo.LivesIn;
go

-- ## graph 138 d62
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select max($node_id), min($edge_id) from dbo.Person, dbo.Knows;
go

-- ## graph 139 d63
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select cast($node_id as nvarchar(30)) from dbo.Person where id = 1;
go

-- ## graph 140 d64
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select graph_id_from_node_id(p.$node_id) from dbo.Person p where p.id = 3;
go

-- ## graph 141 d68
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select sql_variant_property(graph_id_from_node_id($node_id), 'BaseType'), sql_variant_property(object_id_from_node_id($node_id), 'BaseType') from dbo.Person where id = 1;
go

-- ## graph 142 d69
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
exec sp_describe_first_result_set N'select graph_id_from_node_id($node_id) g, node_id_from_parts(1, 1) n, $node_id x from dbo.Person';
go

-- ## graph 143 d70
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select top 1 left($edge_id, 30) from dbo.Knows;
go

-- ## graph 144 ins_ok
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); select count(*) from dbo.E;
go

-- ## graph 145 ins_bad
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
insert dbo.E values ((select $node_id from dbo.C where id = 1), (select $node_id from dbo.P where id = 1));
go

-- ## graph 146 ins_bad_x
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C, C to P)) as edge;
go
insert dbo.E values ((select $node_id from dbo.X where id = 1), (select $node_id from dbo.P where id = 1));
go

-- ## graph 147 ins_two
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec1 connection (P to C), constraint ec2 connection (P to P)) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1));
go

-- ## graph 148 ins_dangling
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
insert dbo.E values ('{"type":"node","schema":"dbo","table":"P","id":99}', (select $node_id from dbo.C where id = 1));
go

-- ## graph 149 upd_bad
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C, P to P)) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); update dbo.E set $to_id = (select $node_id from dbo.X where id = 1);
go

-- ## graph 150 del_node
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); delete dbo.P where id = 1;
go

-- ## graph 151 del_node_unref
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); delete dbo.P where id = 2; select count(*) from dbo.P;
go

-- ## graph 152 del_node_cascade
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C) on delete cascade) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); delete dbo.C where id = 1; select count(*) from dbo.E;
go

-- ## graph 153 del_node_noec
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); delete dbo.C where id = 1; select count(*), count($to_id) from dbo.E;
go

-- ## graph 154 nocheck
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
alter table dbo.E nocheck constraint ec; insert dbo.E values ((select $node_id from dbo.C where id = 1), (select $node_id from dbo.P where id = 1)); select is_disabled, is_not_trusted from sys.edge_constraints;
go

-- ## graph 155 recheck
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
alter table dbo.E nocheck constraint ec; insert dbo.E values ((select $node_id from dbo.C where id = 1), (select $node_id from dbo.P where id = 1)); alter table dbo.E with check check constraint ec;
go

-- ## graph 156 check_only
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
alter table dbo.E nocheck constraint ec; alter table dbo.E check constraint ec; select is_disabled, is_not_trusted from sys.edge_constraints;
go

-- ## graph 157 nocheck_all
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
alter table dbo.E nocheck constraint all; select is_disabled from sys.edge_constraints;
go

-- ## graph 158 drop_ec_then_drop_node
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
alter table dbo.E drop constraint ec; drop table dbo.C; select count(*) from sys.edge_constraints;
go

-- ## graph 159 drop_edge_then_node
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
drop table dbo.E; drop table dbo.C; select count(*) from sys.edge_constraint_clauses;
go

-- ## graph 160 add_clause_existing
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.X where id = 1)); alter table dbo.E add constraint ec connection (P to C);
go

-- ## graph 161 add_clause_nocheck
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.X where id = 1)); alter table dbo.E with nocheck add constraint ec connection (P to C); select is_not_trusted from sys.edge_constraints;
go

-- ## graph 162 cascade_trigger
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C) on delete cascade) as edge;
go
exec('create trigger tr on dbo.E after delete as print ''fired''');insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)); delete dbo.P where id = 1; select count(*) from dbo.E;
go

-- ## graph 163 cascade_chain
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C, P to P) on delete cascade) as edge;
go
insert dbo.E values ((select $node_id from dbo.P where id = 1), (select $node_id from dbo.C where id = 1)), ((select $node_id from dbo.P where id = 2), (select $node_id from dbo.P where id = 1)); delete dbo.P where id = 1; select count(*) from dbo.E;
go

-- ## graph 164 merge_ins_bad
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
merge dbo.E t using (select (select $node_id from dbo.C where id = 1) f, (select $node_id from dbo.P where id = 1) tt) s on 1 = 0 when not matched then insert ($from_id, $to_id) values (s.f, s.tt);
go

-- ## graph 165 rename_node
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
exec sp_rename 'dbo.C', 'C2'; select object_name(to_object_id) from sys.edge_constraint_clauses;
go

-- ## graph 166 ec_name_dup
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
create table dbo.E2 (constraint ec connection (P to C)) as edge;
go

-- ## graph 167 ec_same_as_obj
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint P connection (P to C)) as edge;
go
select 1;
go

-- ## graph 168 ec_drop_missing
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E as edge;
go
alter table dbo.E drop constraint nosuch;
go

-- ## graph 169 ec_tran
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
begin tran; insert dbo.E values ((select $node_id from dbo.C where id = 1), (select $node_id from dbo.P where id = 1)); commit; select @@trancount;
go

-- ## graph 170 ec_xact_abort
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
set xact_abort on; begin tran; insert dbo.E values ((select $node_id from dbo.C where id = 1), (select $node_id from dbo.P where id = 1)); select 'after';
go

-- ## graph 171 ec_try
create table dbo.P (id int primary key) as node;
create table dbo.C (id int primary key) as node;
create table dbo.X (id int primary key) as node;
insert dbo.P values (1), (2); insert dbo.C values (1); insert dbo.X values (1);
go
create table dbo.E (constraint ec connection (P to C)) as edge;
go
begin try insert dbo.E values ((select $node_id from dbo.C where id = 1), (select $node_id from dbo.P where id = 1)); end try begin catch select error_number(), error_severity(), error_state(), error_message(); end catch
go

-- ## graph 172 m00
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) order by 1, 2;
go

-- ## graph 173 m01
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p2<-(k)-p1) order by 1, 2;
go

-- ## graph 174 m02
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, k.since, p2.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.name = N'Alice' order by 2;
go

-- ## graph 175 m03
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p3.name from dbo.Person p1, dbo.Knows k1, dbo.Person p2, dbo.Knows k2, dbo.Person p3 where match(p1-(k1)->p2-(k2)->p3) order by 1, 2;
go

-- ## graph 176 m04
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p3.name from dbo.Person p1, dbo.Knows k1, dbo.Person p2, dbo.Knows k2, dbo.Person p3 where match(p1-(k1)->p2 and p2-(k2)->p3) order by 1, 2;
go

-- ## graph 177 m05
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows k1, dbo.Person p2, dbo.Knows k2 where match(p1-(k1)->p2-(k2)->p1) order by 1, 2;
go

-- ## graph 178 m06
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows k1, dbo.Person p2, dbo.Knows k2 where match(p1-(k1)->p2<-(k2)-p1) order by 1, 2;
go

-- ## graph 179 m07
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows k1, dbo.Person p2, dbo.Knows k2 where match(p1-(k1)->p2 and p2-(k2)->p1) order by 1, 2;
go

-- ## graph 180 m08
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name, c.name from dbo.Person p, dbo.LivesIn l, dbo.City c where match(p-(l)->c) order by 1;
go

-- ## graph 181 m09
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name, c.name from dbo.Person p1, dbo.Knows k, dbo.Person p2, dbo.LivesIn l1, dbo.LivesIn l2, dbo.City c where match(p1-(k)->p2-(l2)->c<-(l1)-p1) order by 1, 2;
go

-- ## graph 182 m10
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = p2.id;
go

-- ## graph 183 m11
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select count(*) from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2);
go

-- ## graph 184 m12
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p, dbo.Knows k, dbo.Person p2 where match(p-(k)->p2) group by p.name having count(*) > 1;
go

-- ## graph 185 m13
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p where not exists (select 1 from dbo.Knows k, dbo.Person p2 where match(p-(k)->p2)) order by 1;
go

-- ## graph 186 m14
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name, (select count(*) from dbo.Knows k, dbo.Person p2 where match(p-(k)->p2)) c from dbo.Person p order by 1;
go

-- ## graph 187 m15
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) or p1.id = 5;
go

-- ## graph 188 m16
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where not match(p1-(k)->p2);
go

-- ## graph 189 m17
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1 join dbo.Knows k on 1 = 1 join dbo.Person p2 on 1 = 1 where match(p1-(k)->p2);
go

-- ## graph 190 m18
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1 join dbo.Knows k on match(p1-(k)->p1);
go

-- ## graph 191 m19
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1 cross join dbo.Knows k cross join dbo.Person p2 where match(p1-(k)->p2);
go

-- ## graph 192 m20
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k where match(p1-(k)->p1) order by 1;
go

-- ## graph 193 m21
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Person p2 where match(p1-(p2)->p1);
go

-- ## graph 194 m22
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Knows k2 where match(k-(p1)->k2);
go

-- ## graph 195 m23
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p3);
go

-- ## graph 196 m24
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)-p2);
go

-- ## graph 197 m25
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1<-(k)->p2);
go

-- ## graph 198 m26
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and match(p2-(k)->p1);
go

-- ## graph 199 m27
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match((p1-(k)->p2));
go

-- ## graph 200 m28
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2 or p2-(k)->p1);
go

-- ## graph 201 m29
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Likes k, dbo.City p2 where match(p1-(k)->p2) and k.rating > 3 order by 1;
go

-- ## graph 202 m30
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, c.name from dbo.Person p1, dbo.Knows k, dbo.City c where match(p1-(k)->c);
go

-- ## graph 203 m31
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select * from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = 1 and p2.id = 2;
go

-- ## graph 204 m32
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.$node_id, k.$edge_id, k.$from_id, k.$to_id from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = 1 and p2.id = 2;
go

-- ## graph 205 m33
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
with c as (select * from dbo.Person) select c.name, p2.name from c, dbo.Knows k, dbo.Person p2 where match(c-(k)->p2) order by 1, 2;
go

-- ## graph 206 m34
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select d.name from (select * from dbo.Person) d, dbo.Knows k, dbo.Person p2 where match(d-(k)->p2) order by 1;
go

-- ## graph 207 m35
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
create view dbo.vp as select * from dbo.Person;
go
select p1.name, p2.name from dbo.vp p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) order by 1, 2;
go

-- ## graph 208 m36
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) order by p1.name offset 1 rows fetch next 2 rows only;
go

-- ## graph 209 m37
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select distinct p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) order by 1;
go

-- ## graph 210 m38
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) union select name from dbo.City order by 1;
go

-- ## graph 211 m39
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name, c.name from dbo.Person p, dbo.Likes l, dbo.City c, dbo.LivesIn li where match(p-(l)->c and p-(li)->c) order by 1;
go

-- ## graph 212 m40
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person as p1, dbo.Knows as k, dbo.Person as p2 where match(p1-(k)->p2) and p2.name = N'Carol' order by 1;
go

-- ## graph 213 m41
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select Person.name from dbo.Person, dbo.Knows, dbo.City where match(Person-(Knows)->City);
go

-- ## graph 214 m42
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select Person.name, p2.name from dbo.Person, dbo.Knows, dbo.Person p2 where match(Person-(Knows)->p2) order by 1, 2;
go

-- ## graph 215 m43
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1 - (k) -> p2) order by 1;
go

-- ## graph 216 m44
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)-> p2) and match(p1-(k)->p2) order by 1;
go

-- ## graph 217 m45
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p where p.$node_id in (select $from_id from dbo.Knows) order by 1;
go

-- ## graph 218 m46
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p join dbo.Knows k on k.$from_id = p.$node_id order by 1;
go

-- ## graph 219 m47
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select count(*) from dbo.Knows where $from_id = $to_id;
go

-- ## graph 220 m48
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p.name from dbo.Person p, dbo.Knows k, dbo.Person p2 where match(p-(k)->p2) and p.age > p2.age order by 1;
go

-- ## graph 221 m49
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
update k set since = 1999 from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = 1; select since from dbo.Knows order by since;
go

-- ## graph 222 m50
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
delete k from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = 1; select count(*) from dbo.Knows;
go

-- ## graph 223 m51
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
delete dbo.Knows from dbo.Person p1, dbo.Knows, dbo.Person p2 where match(p1-(Knows)->p2) and p2.id = 3; select count(*) from dbo.Knows;
go

-- ## graph 224 m52
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
merge dbo.Knows using (select p1.$node_id f, p2.$node_id t from dbo.Person p1, dbo.Person p2 where p1.id = 2 and p2.id = 5) s on match(s-(Knows)->s) when not matched then insert ($from_id, $to_id) values (s.f, s.t);
go

-- ## graph 225 m53
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) for json path;
go

-- ## graph 226 m54
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1 cross apply (select p2.name from dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2)) p2 order by 1, 2;
go

-- ## graph 227 m55
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
declare @n nvarchar(50) = N'Bob'; select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p2.name = @n;
go

-- ## graph 228 m56
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
exec sp_executesql N'select p1.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p2.id = @i', N'@i int', 2;
go

-- ## graph 229 m57
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
create procedure dbo.pr as select p2.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = 1 order by 1;
go
exec dbo.pr;
go

-- ## graph 230 m58
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
create function dbo.fr(@i int) returns table as return select p2.name from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(p1-(k)->p2) and p1.id = @i;
go
select * from dbo.fr(1) order by 1;
go

-- ## graph 231 s00
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(p2.name, '->') within group (graph path) path, count(p2.id) within group (graph path) hops from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 order by 3, 2;
go

-- ## graph 232 s01
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) lastn from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 order by 2;
go

-- ## graph 233 s02
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) lastn, count(p2.id) within group (graph path) c from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2){1,2})) and p1.id = 1 order by 2;
go

-- ## graph 234 s03
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) lastn from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2){1,1})) and p1.id = 1 order by 2;
go

-- ## graph 235 s04
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) lastn from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(<-(k)-p2)+)) and p1.id = 1 order by 2;
go

-- ## graph 236 s05
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, sum(k.since) within group (graph path) s, avg(k.since) within group (graph path) a, min(p2.age) within group (graph path) mn, max(p2.age) within group (graph path) mx from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 order by 2;
go

-- ## graph 237 s06
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(cast(k.since as varchar(10)), ',') within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 2 order by 2;
go

-- ## graph 238 s07
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select count(*) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+));
go

-- ## graph 239 s08
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) lastn from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 5 order by 2;
go

-- ## graph 240 s09
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select q.n, q.lastn from (select p1.name n, last_value(p2.name) within group (graph path) lastn, count(p2.id) within group (graph path) c from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1) q where q.c = 2 order by 2;
go

-- ## graph 241 s10
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) lastn, c.name from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2, dbo.LivesIn l, dbo.City c where match(shortest_path(p1(-(k)->p2)+) and last_node(p2)-(l)->c) and p1.id = 1 order by 2;
go

-- ## graph 242 s11
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, p2.name from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1;
go

-- ## graph 243 s12
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, k.since from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+));
go

-- ## graph 244 s13
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) from dbo.Person p1, dbo.Knows k, dbo.Person p2 where match(shortest_path(p1(-(k)->p2)+));
go

-- ## graph 245 s14
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2){0,2}));
go

-- ## graph 246 s15
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2){2,3}));
go

-- ## graph 247 s16
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)*));
go

-- ## graph 248 s17
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1-(k)->p2));
go

-- ## graph 249 s18
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(p2.name, ',') within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 group by p1.name;
go

-- ## graph 250 s19
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, count(p2.id) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and count(p2.id) within group (graph path) = 1;
go

-- ## graph 251 s20
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.name) within group (graph path) l from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 order by l desc;
go

-- ## graph 252 s21
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select top 2 p1.name, last_value(p2.name) within group (graph path) l from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 order by l;
go

-- ## graph 253 s22
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(p2.$node_id) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 4 order by 2;
go

-- ## graph 254 s23
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(p2.name, '->') within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 3 order by 2;
go

-- ## graph 255 s24
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
with sp as (select p1.id, last_value(p2.id) within group (graph path) lid from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+))) select id, count(*) from sp group by id order by id;
go

-- ## graph 256 s25
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, last_value(c.name) within group (graph path) from dbo.Person p1, dbo.LivesIn for path l, dbo.City for path c where match(shortest_path(p1(-(l)->c)+)) order by 1;
go

-- ## graph 257 s26
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(p2.name, '->') within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 and last_value(p2.id) within group (graph path) = 4;
go

-- ## graph 258 s27
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, count(k.since) within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 1 order by 2;
go

-- ## graph 259 s28
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select string_agg(p2.name, '->') within group (graph path) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+)) and p1.id = 99;
go

-- ## graph 260 s29
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(p2.name, '->') from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+));
go

-- ## graph 261 s30
create table dbo.Person (id int primary key, name nvarchar(50), age int) as node;
create table dbo.City (id int primary key, name nvarchar(50)) as node;
create table dbo.Knows (since int) as edge;
create table dbo.LivesIn as edge;
create table dbo.Likes (rating int) as edge;
insert dbo.Person values (1, N'Alice', 30), (2, N'Bob', 25), (3, N'Carol', 35), (4, N'Dave', 40), (5, N'Eve', 22);
insert dbo.City values (1, N'Paris'), (2, N'Rome');
insert dbo.Knows select p1.$node_id, p2.$node_id, v.since from (values (1, 2, 2001), (2, 3, 2002), (3, 4, 2003), (1, 3, 2004), (4, 1, 2005), (5, 5, 2006)) v(a, b, since)
  join dbo.Person p1 on p1.id = v.a join dbo.Person p2 on p2.id = v.b;
insert dbo.LivesIn select p.$node_id, c.$node_id from (values (1, 1), (2, 1), (3, 2), (4, 2)) v(a, b) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
insert dbo.Likes select p.$node_id, c.$node_id, v.r from (values (1, 2, 5), (2, 2, 3), (5, 1, 4)) v(a, b, r) join dbo.Person p on p.id = v.a join dbo.City c on c.id = v.b;
go
select p1.name, string_agg(p2.name, '->') within group (order by p2.name) from dbo.Person p1, dbo.Knows for path k, dbo.Person for path p2 where match(shortest_path(p1(-(k)->p2)+));
go
