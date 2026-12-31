-- ## edges 1 stuff-concat
select stuff((select ',' + v from (values ('a'), ('b'), ('c')) t(v) for xml path('')), 1, 1, '');
go

-- ## edges 2 stuff-concat-entities
select stuff((select ',' + v from (values ('a&b'), ('<c>')) t(v) for xml path('')), 1, 1, '');
go

-- ## edges 3 stuff-concat-type
select stuff((select ',' + v from (values ('a&b'), ('<c>')) t(v) for xml path(''), type).value('.', 'nvarchar(max)'), 1, 1, '');
go

-- ## edges 4 openjson-with
select * from openjson('[{"id":1,"name":"a","tags":["x"]},{"id":2,"name":"b"}]') with (id int, name varchar(10), tags nvarchar(max) as json);
go

-- ## edges 5 openjson-path
select * from openjson('{"a":{"b":[10,20]}}', '$.a.b');
go

-- ## edges 6 for-json-nested
select 1 id, (select 2 x for json path) sub for json path;
go

-- ## edges 7 for-json-root-nulls
select 1 a, null b for json path, root('r'), include_null_values;
go

-- ## edges 8 for-xml-raw-root
select 1 a, 'x' b for xml raw('item'), root('items'), elements;
go

-- ## edges 9 for-xml-path-attr
select 1 as '@id', 'x' as 'name' for xml path('row');
go

-- ## edges 10 merge-upsert-output
create table t (id int primary key, v int); insert t values (1, 1); merge t as tgt using (values (1, 10), (2, 20)) as src(id, v) on tgt.id = src.id when matched then update set v = src.v when not matched then insert (id, v) values (src.id, src.v); select * from t order by id;
go

-- ## edges 11 merge-delete-by-source
create table t (id int primary key); insert t values (1), (2); merge t using (values (1)) s(id) on t.id = s.id when not matched by source then delete; select * from t;
go

-- ## edges 12 merge-condition
create table t (id int primary key, v int); insert t values (1, 1), (2, 2); merge t using (values (1, 5), (2, 6)) s(id, v) on t.id = s.id when matched and s.v > 5 then update set v = s.v; select v from t order by id;
go

-- ## edges 13 cte-recursive-hier
with h(id, parent, lvl) as (select 1, null, 0 union all select c.id, c.parent, h.lvl + 1 from (values (2, 1), (3, 2)) c(id, parent) join h on c.parent = h.id) select id, lvl from h order by id;
go

-- ## edges 14 cte-multi
with a as (select 1 x), b as (select x + 1 y from a) select * from a cross join b;
go

-- ## edges 15 paging
select v from (values (5), (3), (1), (4), (2)) t(v) order by v offset 1 rows fetch next 2 rows only;
go

-- ## edges 16 paging-rownum
select v from (select v, row_number() over (order by v) rn from (values (5), (3), (1)) t(v)) x where rn between 2 and 3 order by v;
go

-- ## edges 17 running-total
select v, sum(v) over (order by v) from (values (1), (2), (2), (3)) t(v) order by v;
go

-- ## edges 18 lag-partition
select k, v, lag(v) over (partition by k order by v) from (values ('a', 1), ('a', 2), ('b', 3)) t(k, v) order by k, v;
go

-- ## edges 19 string-split-apply
select t.id, s.value from (values (1, 'a,b'), (2, 'c')) t(id, csv) cross apply string_split(t.csv, ',') s order by t.id, s.value;
go

-- ## edges 20 try-convert
select try_convert(int, 'x'), try_convert(date, '2024-13-01'), try_convert(decimal(5, 2), '123.456'), try_parse('12/31/2024' as date using 'en-US');
go

-- ## edges 21 try-cast-overflow
select try_cast(300 as tinyint), try_cast('9999999999' as int);
go

-- ## edges 22 iif-nested
select iif(1 > 2, 'a', iif(2 > 1, 'b', 'c'));
go

-- ## edges 23 case-simple-null
select case null when null then 'eq' else 'ne' end;
go

-- ## edges 24 exec-proc-results
create proc p as begin select 1 a; select 2 b; end;
go
exec p;
go

-- ## edges 25 exec-proc-rowcount
create proc p as begin set nocount on; create table #x (a int); insert #x values (1); select count(*) from #x; end;
go
exec p;
go

-- ## edges 26 trigger-after-insert
create table t (a int); create table log (a int);
go
create trigger tr on t after insert as insert log select a from inserted;
go
insert t values (1), (2); select count(*) from log;
go

-- ## edges 27 trigger-instead-of
create table t (a int);
go
create view v as select a from t;
go
create trigger tr on v instead of insert as insert t select a * 10 from inserted;
go
insert v values (1); select a from t;
go

-- ## edges 28 trigger-rollback
create table t (a int);
go
create trigger tr on t after insert as if exists (select 1 from inserted where a < 0) begin rollback; raiserror('neg', 16, 1); end;
go
insert t values (-1); select count(*) from t;
go

-- ## edges 29 output-deleted-into
create table t (a int); insert t values (1), (2); declare @d table (a int); delete t output deleted.a into @d where a = 1; select * from @d;
go

-- ## edges 30 identity-output
create table t (id int identity(1, 1), v char(1)); insert t (v) output inserted.id values ('a'), ('b');
go

-- ## edges 31 sequence-default
create sequence s start with 100; create table t (id int default next value for s, v int); insert t (v) values (1), (2); select id from t order by id;
go

-- ## edges 32 computed-index
create table t (a int, b as a * 2); create index ix on t (b); insert t (a) values (5); select a from t where b = 10;
go

-- ## edges 33 unique-filtered
create table t (a int); create unique index ux on t (a) where a is not null; insert t values (null), (null), (1); insert t values (1);
go

-- ## edges 34 check-udf
create function f (@x int) returns bit as begin return case when @x > 0 then 1 else 0 end end;
go
create table t (a int check (dbo.f(a) = 1)); insert t values (1); insert t values (-1);
go

-- ## edges 35 fk-self
create table t (id int primary key, parent int references t(id)); insert t values (1, null), (2, 1); delete t where id = 1;
go

-- ## edges 36 fk-set-null
create table p (id int primary key); create table c (pid int null references p(id) on delete set null); insert p values (1); insert c values (1); delete p; select pid from c;
go

-- ## edges 37 dt-conversion-style
select convert(datetime, '17.05.2024', 104), convert(date, '20240517', 112), convert(varchar, getdate(), 23) like '____-__-__';
go

-- ## edges 38 dt-at-edges
select cast('1753-01-01' as datetime), cast('9999-12-31 23:59:59.997' as datetime), cast('0001-01-01' as datetime2);
go

-- ## edges 39 dt-before-1753
select cast('1752-12-31' as datetime);
go

-- ## edges 40 numeric-str-sci
select cast('1e2' as decimal(5, 0));
go

-- ## edges 41 numeric-str-sci-float
select cast(cast('1e2' as float) as decimal(5, 0)), cast('1.5e1' as real);
go

-- ## edges 42 newsequentialid-select
select newsequentialid();
go

-- ## edges 43 rand-seed
select rand(1), rand(1);
go

-- ## edges 44 checksum-agg
select checksum_agg(v) from (values (1), (2), (3)) t(v);
go

-- ## edges 45 approx-count
select approx_count_distinct(v) from (values (1), (1), (2)) t(v);
go

-- ## edges 46 greatest-least
select greatest(1, 5, 3), least('b', 'a', 'c'), greatest(1, null, 2);
go

-- ## edges 47 generate-series
select value from generate_series(1, 5, 2);
go

-- ## edges 48 trim-both
select trim(both 'x' from 'xxaxx'), ltrim('xxa', 'x'), rtrim('axx', 'x');
go

-- ## edges 49 datetrunc-iso
select datetrunc(iso_week, cast('2024-05-17' as date));
go

-- ## edges 50 string-agg-order-distinct
select string_agg(v, ',') within group (order by v) from (select distinct v from (values ('b'), ('a'), ('b')) t(v)) x;
go

-- ## edges 51 json-object-agg
select json_objectagg(k: v) from (values ('a', 1), ('b', 2)) t(k, v);
go

-- ## edges 52 json-array-agg
select json_arrayagg(v order by v desc) from (values (1), (2)) t(v);
go

-- ## edges 53 regexp-like
select case when regexp_like('abc123', '^[a-z]+\d+$') then 1 else 0 end, regexp_replace('a1b2', '\d', '#'), regexp_substr('a1b22', '\d+', 1, 2);
go

-- ## edges 54 edit-distance
select edit_distance('kitten', 'sitting');
go

-- ## edges 55 product-agg
select product(v) from (values (2), (3)) t(v);
go

-- ## edges 56 is-distinct
select case when null is distinct from null then 1 else 0 end, case when 1 is not distinct from 1 then 1 else 0 end, case when null is not distinct from 1 then 1 else 0 end;
go

-- ## edges 57 approx-percentile
select approx_percentile_cont(0.5) within group (order by v), approx_percentile_disc(0.5) within group (order by v) from (values (1), (2), (3), (4)) t(v);
go

-- ## edges 58 bit-funcs
select left_shift(1, 3), right_shift(16, 2), bit_count(255), get_bit(5, 0), set_bit(0, 2);
go

-- ## edges 59 bit-shift-ops
select 1 << 3, 16 >> 2;
go

-- ## edges 60 base64
select base64_encode(0x48656c6c6f), base64_decode('SGVsbG8=');
go

-- ## edges 61 unistr
select unistr(N'\00e9t\00e9');
go

-- ## edges 62 substring-no-len
select substring('abcdef', 3);
go

-- ## edges 63 current-date
select case when current_date = cast(getdate() as date) then 1 end;
go

-- ## edges 64 json-contains
select json_contains('{"a":[1,2,3]}', 2, '$.a[*]');
go

-- ## edges 65 vector-basic
declare @v vector(3) = '[1,2,3]'; select @v, vector_distance('cosine', @v, cast('[1,2,3]' as vector(3)));
go

-- ## edges 66 vector-norm
select vector_norm(cast('[3,4]' as vector(2)), 'norm2');
go

-- ## edges 67 date-bucket-origin
select date_bucket(day, 7, cast('2024-05-17' as date), cast('2024-05-01' as date));
go

-- ## edges 68 datetrunc-types
select datetrunc(hour, cast('2024-05-17 13:45:12.123' as datetime)), datetrunc(minute, cast('13:45:12' as time));
go

-- ## edges 69 json-object-nested
select json_object('a': json_object('b': 1), 'c': json_array(1, 2));
go

-- ## edges 70 json-modify-array
select json_modify('{"a":[1,2]}', '$.a[0]', 5);
go

-- ## edges 71 json-value-types
select json_value('{"a":true}', '$.a'), json_value('{"a":1.50}', '$.a'), json_value('{"a":"x\"y"}', '$.a');
go

-- ## edges 72 openjson-default-types
select [key], type from openjson('[1, "a", true, null, {}, []]');
go

-- ## edges 73 string-split-ordinal-null
select value, ordinal from string_split('a,,b', ',', 1) where value = '';
go

-- ## edges 74 trim-leading
select trim(leading '0' from '000123'), trim(trailing '0' from '12300');
go

-- ## edges 75 edit-distance-sim
select edit_distance_similarity('kitten', 'sitting'), jaro_winkler_distance('martha', 'marhta');
go

-- ## edges 76 regexp-count
select regexp_count('a1b22c333', '\d+'), regexp_instr('abc123', '\d');
go

-- ## edges 77 regexp-split
select value from regexp_split_to_table('a1b22c', '\d+');
go

-- ## edges 78 regexp-matches
select match_value from regexp_matches('a1b22', '\d+');
go

-- ## edges 79 ai-functions
select 1 where 1=0;
go

-- ## edges 80 ef-contains-openjson
declare @ids nvarchar(max) = N'[1,3]'; select v from (values (1), (2), (3)) t(v) where v in (select value from openjson(@ids) with (value int '$')) order by v;
go

-- ## edges 81 ef-merge-output
create table t (id int identity primary key, n nvarchar(10)); declare @inserted table (id int, _Position int); merge t using (values (N'a', 0), (N'b', 1)) as i (n, _Position) on 1 = 0 when not matched then insert (n) values (i.n) output inserted.id, i._Position into @inserted; select _Position from @inserted order by _Position;
go

-- ## edges 82 ef-insert-output
create table t (id int identity primary key, n nvarchar(10), rv rowversion); insert into t (n) output inserted.id, inserted.rv values (N'x');
go

-- ## edges 83 ef-update-rowcount
create table t (id int primary key, n nvarchar(10)); insert t values (1, N'a'); set nocount on; update t set n = N'b' where id = 1; select @@rowcount;
go

-- ## edges 84 ef-concurrency
create table t (id int primary key, n nvarchar(10), rv rowversion); insert t (id, n) values (1, N'a'); declare @rv binary(8) = (select rv from t); update t set n = N'b' output 1 where id = 1 and rv = @rv;
go

-- ## edges 85 ef-paging-split
select v from (values (1), (2), (3)) t(v) order by (select 1) offset 1 rows fetch next 1 rows only;
go

-- ## edges 86 ef-exists
select case when exists (select 1 from (values (1)) t(v) where v = 1) then cast(1 as bit) else cast(0 as bit) end;
go

-- ## edges 87 ef-count-big
select count_big(*) from (values (1)) t(v);
go

-- ## edges 88 ef-string-contains
select v from (values ('abc'), ('xyz')) t(v) where v like N'%b%';
go

-- ## edges 89 ef-string-contains-escape
declare @p nvarchar(10) = N'%a_%'; select v from (values ('a_c'), ('abc')) t(v) where charindex(@p, v) > 0 or v like N'%' + replace(replace(@p, N'%', N'[%]'), N'_', N'[_]') + N'%';
go

-- ## edges 90 ef-datepart
select datepart(year, cast('2024-05-17' as datetime2)), dateadd(day, cast(1.9 as int), cast('2024-05-17' as date));
go

-- ## edges 91 ef-cast-decimal
select cast(1.5 as decimal(18, 2)), cast(cast(1.555 as float) as decimal(18, 2));
go

-- ## edges 92 ef-left-join-null
select a.v, b.w from (values (1), (2)) a(v) left join (values (1, 'x')) b(k, w) on a.v = b.k order by a.v;
go

-- ## edges 93 ef-group-by-anon
select k, count(*) as c, sum(v) as s, max(v) as m from (values ('a', 1), ('a', 2), ('b', 3)) t(k, v) group by k order by k;
go

-- ## edges 94 ef-split-query
select v from (values (1), (2)) t(v) order by v; select w from (values (1)) u(w) order by w;
go

-- ## edges 95 ef-json-value-col
select json_value(j, '$.a') from (values (N'{"a":"x"}'), (N'{"b":1}')) t(j);
go

-- ## edges 96 ef-json-query-col
select json_query(j, '$.o') from (values (N'{"o":{"x":1}}')) t(j);
go

-- ## edges 97 ef-openjson-json-col
select o.[key], o.value from (values (N'{"a":1,"b":[1,2]}')) t(j) cross apply openjson(j) o order by o.[key];
go

-- ## edges 98 ef-temporal-query
create table t (id int primary key, v int, vf datetime2 generated always as row start, vt datetime2 generated always as row end, period for system_time (vf, vt)) with (system_versioning = on (history_table = dbo.th)); insert t (id, v) values (1, 1); select count(*) from t for system_time all;
go

-- ## edges 99 ef-hierarchyid
select cast('/1/' as hierarchyid).GetDescendant(null, null).ToString();
go

-- ## edges 100 ef-spatial
select geography::STGeomFromText('POINT(-122.34 47.65)', 4326).Lat;
go

-- ## edges 101 ef-seq
create sequence s as int start with 1; select next value for s, next value for s;
go

-- ## edges 102 ef-row-number-paging
select * from (select v, row_number() over (order by v) as rn from (values (3), (1), (2)) t(v)) x where x.rn > 1 order by x.rn;
go

-- ## edges 103 ef-case-null
select case when v is null then N'' else v end from (values (cast(null as nvarchar(5))), (N'a')) t(v);
go

-- ## edges 104 ef-coalesce-types
select coalesce(cast(null as int), cast(1.5 as decimal(5, 1)));
go

-- ## edges 105 ef-sp-executesql
exec sp_executesql N'select @p0 + 1', N'@p0 int', @p0 = 41;
go

-- ## edges 106 ef-sp-executesql-nvarchar-max
exec sp_executesql N'select len(@p0)', N'@p0 nvarchar(max)', @p0 = N'abc';
go

-- ## edges 107 ef-savepoint
create table t (a int); begin tran; save tran __EFSavePoint; insert t values (1); rollback tran __EFSavePoint; commit; select count(*) from t;
go

-- ## edges 108 ef-applock
declare @r int; exec @r = sp_getapplock @Resource = '__EFMigrationsLock', @LockOwner = 'Session', @LockMode = 'Exclusive'; select @r; exec sp_releaseapplock @Resource = '__EFMigrationsLock', @LockOwner = 'Session';
go

-- ## edges 109 ef-migrations-history
create table [__EFMigrationsHistory] ([MigrationId] nvarchar(150) not null, [ProductVersion] nvarchar(32) not null, constraint [PK___EFMigrationsHistory] primary key ([MigrationId])); select object_id(N'[__EFMigrationsHistory]') is not null;
go

-- ## edges 110 ef-ensure-created-check
select 1 from sys.objects where type = 'U' and name <> '__EFMigrationsHistory' having count(*) = 0;
go

-- ## edges 111 cat-columns-types
create table t (a int identity(5, 2) primary key, b nvarchar(20) not null default N'x', c decimal(9, 3), d datetime2(4), e varbinary(max), f as a * 2 persisted, g uniqueidentifier rowguidcol default newsequentialid()); select c.name, t.name, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed, c.is_rowguidcol from sys.columns c join sys.types t on t.user_type_id = c.user_type_id where c.object_id = object_id('t') order by c.column_id;
go

-- ## edges 112 cat-identity-cols
create table t (a int identity(5, 2)); insert t default values; select seed_value, increment_value, last_value from sys.identity_columns where object_id = object_id('t');
go

-- ## edges 113 cat-default-constraints
create table t (a int constraint df_a default 5, b int default (getdate())); select name, definition from sys.default_constraints where parent_object_id = object_id('t') and name = 'df_a';
go

-- ## edges 114 cat-check-constraints
create table t (a int constraint ck_a check (a > 0)); select name, definition, is_disabled from sys.check_constraints where parent_object_id = object_id('t');
go

-- ## edges 115 cat-fk
create table p (id int primary key); create table c (pid int constraint fk_c foreign key references p(id) on delete cascade); select name, delete_referential_action_desc, update_referential_action_desc from sys.foreign_keys where name = 'fk_c';
go

-- ## edges 116 cat-fk-cols
create table p (a int, b int, primary key (a, b)); create table c (x int, y int, constraint fk2 foreign key (x, y) references p(a, b)); select constraint_column_id, col_name(parent_object_id, parent_column_id), col_name(referenced_object_id, referenced_column_id) from sys.foreign_key_columns order by constraint_column_id;
go

-- ## edges 117 cat-index-cols
create table t (a int, b int, c int); create index ix on t (b desc, a) include (c); select ic.key_ordinal, col_name(ic.object_id, ic.column_id), ic.is_descending_key, ic.is_included_column from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id where i.name = 'ix' order by ic.index_column_id;
go

-- ## edges 118 cat-key-constraints
create table t (a int constraint pk_t primary key, b int constraint uq_b unique); select name, type, is_system_named from sys.key_constraints where parent_object_id = object_id('t') order by name;
go

-- ## edges 119 cat-schemas
create schema s1; select name from sys.schemas where name in ('dbo', 's1', 'guest', 'sys') order by name;
go

-- ## edges 120 cat-sql-modules
create view v as select 1 a;
go
select definition, uses_ansi_nulls, uses_quoted_identifier, is_schema_bound from sys.sql_modules where object_id = object_id('v');
go

-- ## edges 121 cat-parameters
create proc p @a int, @b nvarchar(10) = 'x' output as select 1;
go
select name, parameter_id, type_name(user_type_id), max_length, is_output, has_default_value from sys.parameters where object_id = object_id('p') order by parameter_id;
go

-- ## edges 122 cat-info-schema-routines
create function f () returns int as begin return 1 end;
go
select routine_name, routine_type, data_type from information_schema.routines where routine_name = 'f';
go

-- ## edges 123 cat-info-schema-table-constraints
create table t (a int primary key, b int unique, c int check (c > 0)); select constraint_type from information_schema.table_constraints where table_name = 't' order by constraint_type;
go

-- ## edges 124 cat-info-schema-views
create view v as select 1 a;
go
select table_name, check_option, is_updatable from information_schema.views where table_name = 'v';
go

-- ## edges 125 cat-objectproperty
create table t (a int primary key);
go
select objectproperty(object_id('t'), 'TableHasPrimaryKey'), objectproperty(object_id('t'), 'TableHasIdentity'), objectpropertyex(object_id('t'), 'BaseType'), objectproperty(object_id('t'), 'IsMSShipped');
go

-- ## edges 126 cat-columnproperty
create table t (a int identity, b as a + 1);
go
select columnproperty(object_id('t'), 'a', 'IsIdentity'), columnproperty(object_id('t'), 'b', 'IsComputed'), columnproperty(object_id('t'), 'a', 'Precision'), columnproperty(object_id('t'), 'b', 'IsDeterministic');
go

-- ## edges 127 cat-typeproperty
select typeproperty('decimal', 'Precision'), typeproperty('nvarchar', 'Precision'), typeproperty('int', 'Scale');
go

-- ## edges 128 cat-databasepropertyex
select databasepropertyex(db_name(), 'Collation'), databasepropertyex(db_name(), 'IsAutoShrink'), databasepropertyex(db_name(), 'Recovery') is not null;
go

-- ## edges 129 cat-sys-tables-temporal
create table t (id int primary key, vf datetime2 generated always as row start, vt datetime2 generated always as row end, period for system_time (vf, vt)) with (system_versioning = on (history_table = dbo.th)); select name, temporal_type_desc from sys.tables where name in ('t', 'th') order by name;
go

-- ## edges 130 cat-sp-columns
create table t (a int not null, b varchar(10)); exec sp_columns 't';
go

-- ## edges 131 cat-sp-help-short
create table t (a int); exec sp_help 't';
go

-- ## edges 132 cat-sys-sequences
create sequence s as bigint start with 10 increment by 5 minvalue 0 maxvalue 1000 cycle; select start_value, increment, minimum_value, maximum_value, is_cycling, current_value from sys.sequences where name = 's';
go

-- ## edges 133 cat-sysobjects-legacy
create table t (a int); select xtype, type from sysobjects where name = 't';
go

-- ## edges 134 cat-syscolumns-legacy
create table t (a int, b varchar(5)); select name, xtype, length from syscolumns where id = object_id('t') order by colid;
go

-- ## edges 135 bracket-escape
select 1 as [a]]b], 2 as "c""d", 3 'e''f';
go

-- ## edges 136 string-as-alias
select 'a' 'b';
go

-- ## edges 137 numeric-literal-1e
select 1e;
go

-- ## edges 138 numeric-literal-1eplus
select 1e+;
go

-- ## edges 139 numeric-literal-dot-e
select .e1;
go

-- ## edges 140 numeric-literal-1dot-e2
select 1.e2, 1., .5, 0.;
go

-- ## edges 141 money-bare
select $;
go

-- ## edges 142 money-literals
select $1.5, -$5, $-5, $.5, £3, ¥4;
go

-- ## edges 143 binary-literals
select 0x, 0x1, 0xABC, 0X0a;
go

-- ## edges 144 binary-bad
select 0xG;
go

-- ## edges 145 number-then-alias
select 1a, 1d, 1.5x, 0xFFz;
go

-- ## edges 146 from-glued
select 1from (select 1 a)x;
go

-- ## edges 147 no-spaces
select*from(values(1))v(a)where(a)=1;
go

-- ## edges 148 many-semicolons
select 1;;;select 2;;
go

-- ## edges 149 nested-comments
/* outer /* inner */ still comment */ select 1;
go

-- ## edges 150 unterminated-comment
select 1 /* never closed
go

-- ## edges 151 unterminated-string
select 'abc
go

-- ## edges 152 unterminated-bracket
select 1 as [abc
go

-- ## edges 153 line-comment-no-newline
select 1 --tail
go

-- ## edges 154 nprefix-lower
select n'x', N'y' + 'z';
go

-- ## edges 155 quoted-ident-on-double
select "abc";
go

-- ## edges 156 quoted-ident-off
set quoted_identifier off; select "a""b", "it's";
go

-- ## edges 157 reserved-as-bracket
select [select], [from] from (select 1 [select], 2 [from]) x;
go

-- ## edges 158 reserved-as-alias
select 1 as select;
go

-- ## edges 159 keyword-as-alias-nonreserved
select 1 as name, 2 as type, 3 as value, 4 as date, 5 as text;
go

-- ## edges 160 unary-chains
select ~1, -~1, ~~1, - -1, - - - 1, 1+-+-1, +'a';
go

-- ## edges 161 unary-on-string
select -'1';
go

-- ## edges 162 modulo-signs
select 5 % -3, -5 % 3, 5.5 % 2, -5.5 % 2, 5 % 2.5;
go

-- ## edges 163 int-division
select 7/2, 7/2.0, -7/2, 7/-2, -7%2;
go

-- ## edges 164 int-overflow-add
select 2147483647 + 1;
go

-- ## edges 165 int-min-literal
select -2147483648, -9223372036854775808;
go

-- ## edges 166 int-min-times-neg1
select -2147483648 * -1;
go

-- ## edges 167 bigint-overflow
select 9223372036854775807 + 1;
go

-- ## edges 168 bigint-literal-too-big
select 9223372036854775808, 99999999999999999999999999999999999999;
go

-- ## edges 169 decimal-literal-39-digits
select 999999999999999999999999999999999999999;
go

-- ## edges 170 equals-in-select
select 1 = 1;
go

-- ## edges 171 not-predicates
select 1 where 1 !< 0 and 1 !> 2 and 1 != 2 and not not 1=1;
go

-- ## edges 172 null-eq-null
select 1 where null = null;
go

-- ## edges 173 ansi-nulls-off
set ansi_nulls off; select 1 where null = null; declare @x int; select 2 where @x = null;
go

-- ## edges 174 trailing-space-eq
select case when 'a' = 'a  ' then 1 else 0 end, case when 'a' like 'a  ' then 1 else 0 end, case when 'a  ' like 'a' then 1 else 0 end, case when N'a' = N'a ' then 1 else 0 end;
go

-- ## edges 175 leading-space-eq
select case when ' a' = 'a' then 1 else 0 end;
go

-- ## edges 176 in-empty
select 1 where 1 in ();
go

-- ## edges 177 in-null
select 1 where 1 in (null), 2 where 1 not in (2, null);
go

-- ## edges 178 not-in-null
select 1 where 1 not in (2, null);
go

-- ## edges 179 exists-no-eval
select 1 where exists (select 1/0);
go

-- ## edges 180 between-reversed
select 1 where 1 between 2 and 0; select 2 where 1 between null and 5; select 3 where 1 not between null and 0;
go

-- ## edges 181 like-escape
select case when 'a%b' like 'a!%b' escape '!' then 1 else 0 end, case when 'a_b' like 'a[_]b' then 1 else 0 end, case when 'a]b' like 'a]b' then 1 else 0 end, case when 'a[b' like 'a[[]b' then 1 else 0 end;
go

-- ## edges 182 like-escape-bad
select 1 where 'a' like 'a' escape 'xy';
go

-- ## edges 183 like-trailing-escape
select 1 where 'a!' like 'a!' escape '!';
go

-- ## edges 184 like-ranges
select case when 'b' like '[a-c]' then 1 else 0 end, case when 'b' like '[c-a]' then 1 else 0 end, case when '-' like '[a-]' then 1 else 0 end, case when 'b' like '[^a]' then 1 else 0 end, case when '^' like '[^]' then 1 else 0 end;
go

-- ## edges 185 like-null
select case when null like '%' then 1 else 0 end, case when 'a' like null then 1 else 0 end;
go

-- ## edges 186 like-int
select 1 where 123 like '1%';
go

-- ## edges 187 select-all-kw
select all 1, 2;
go

-- ## edges 188 distinct-then-top
select distinct top 1 1;
go

-- ## edges 189 top-then-distinct
select top 1 distinct 1;
go

-- ## edges 190 top-variants
select top 0 1; select top (0) 1; select top 50 percent 1; select top (1.5) 1;
go

-- ## edges 191 top-negative
select top -1 1;
go

-- ## edges 192 top-string
select top '1' 1;
go

-- ## edges 193 top-percent-over100
select top 101 percent 1;
go

-- ## edges 194 top-with-ties-no-order
select top 1 with ties 1;
go

-- ## edges 195 order-by-ordinal
select 1 a, 2 b order by 2 desc, 1;
go

-- ## edges 196 order-by-ordinal-out-of-range
select 1 order by 2;
go

-- ## edges 197 order-by-constant-string
select 1 a order by 'x';
go

-- ## edges 198 order-by-subquery
select 1 a order by (select 1);
go

-- ## edges 199 order-by-null
select 1 a order by null;
go

-- ## edges 200 order-by-ordinal-zero
select 1 a order by 0;
go

-- ## edges 201 order-by-negative-ordinal
select 1 a order by -1;
go

-- ## edges 202 order-by-expr-ordinal
select 1 a order by 1+0;
go

-- ## edges 203 dup-col-names-ok
select 1 as x, 2 as x;
go

-- ## edges 204 dup-col-derived
select * from (select 1 x, 2 x) t;
go

-- ## edges 205 no-col-name-derived
select * from (select 1) t;
go

-- ## edges 206 derived-no-alias
select * from (select 1 a);
go

-- ## edges 207 offset-fetch
select a from (values(1),(2),(3)) v(a) order by a offset 1 rows fetch next 1 row only;
go

-- ## edges 208 offset-negative
select a from (values(1)) v(a) order by a offset -1 rows;
go

-- ## edges 209 fetch-zero
select a from (values(1)) v(a) order by a offset 0 rows fetch first 0 rows only;
go

-- ## edges 210 offset-no-order
select 1 offset 0 rows;
go

-- ## edges 211 offset-with-top
select top 1 a from (values(1)) v(a) order by a offset 0 rows;
go

-- ## edges 212 str-plus-int
select 'a' + 1;
go

-- ## edges 213 numstr-plus-int
select '1' + 1, 1 + '1', '1' + '1';
go

-- ## edges 214 decstr-plus-int
select 1 + '1.5';
go

-- ## edges 215 int-plus-decstr-dec
select 1.5 + '1';
go

-- ## edges 216 empty-str-to-int
select '' + 1, cast('' as int), cast(' ' as bigint), cast('' as bit);
go

-- ## edges 217 empty-str-to-float
select cast('' as float);
go

-- ## edges 218 empty-str-to-decimal
select cast('' as decimal);
go

-- ## edges 219 empty-str-to-money
select cast('' as money);
go

-- ## edges 220 empty-str-to-date
select cast('' as datetime), cast('' as smalldatetime);
go

-- ## edges 221 empty-str-to-date2
select cast('' as date);
go

-- ## edges 222 padded-int-str
select cast(' 1 ' as int), cast('+1' as int), cast('-0' as int), cast(char(9)+'1' as int);
go

-- ## edges 223 int-str-trailing-dot
select cast('1.' as int);
go

-- ## edges 224 int-str-exponent
select cast('1e2' as int);
go

-- ## edges 225 float-str-exponent
select cast('1e2' as float), cast('1E-2' as real), cast('.5e1' as float), cast('1d2' as float);
go

-- ## edges 226 money-strs
select cast('$1' as money), cast('1,000' as money), cast('1,0,0' as money), cast('(5)' as money);
go

-- ## edges 227 money-str-euro
select cast('€5' as money);
go

-- ## edges 228 decimal-str-comma
select cast('1,000' as decimal(10,2));
go

-- ## edges 229 hexstr-to-varbinary
select cast('0x1F' as varbinary(10)), convert(varbinary(10), '0x1F', 1), convert(varbinary(10), '1F', 2);
go

-- ## edges 230 hexstr-bad-style1
select convert(varbinary(10), '1F', 1);
go

-- ## edges 231 binary-to-varchar-styles
select cast(0x41 as varchar(5)), convert(varchar(10), 0x41, 1), convert(varchar(10), 0x41, 2);
go

-- ## edges 232 bit-casts
select cast(1 as bit), cast(-1 as bit), cast(0.1 as bit), cast('true' as bit), cast('FALSE' as bit), cast(2e0 as bit);
go

-- ## edges 233 bit-bad-string
select cast('yes' as bit);
go

-- ## edges 234 bit-string-number
select cast('5' as bit), cast('-5' as bit), cast('0.0' as bit);
go

-- ## edges 235 dec-to-int-trunc
select cast(2.5 as int), cast(-2.5 as int), cast(2.9e0 as int), cast(-2.9e0 as int);
go

-- ## edges 236 dec-rescale-round
select cast(2.5 as decimal(1,0)), cast(-2.5 as decimal(1,0)), cast(1.25 as decimal(2,1)), cast(1.35 as decimal(2,1));
go

-- ## edges 237 dec-overflow
select cast(999.995 as decimal(5,2));
go

-- ## edges 238 round-family
select round(2.5,0), round(-2.5,0), round(1.2345,2,1), round(1.2355, 3), round(9.9, 0), round(99.9, -1), round(99.9, -2), round(99.9, -3);
go

-- ## edges 239 round-int
select round(15, -1), round(-15, -1), round(14, -1), round(2147483647, -1);
go

-- ## edges 240 round-float
select round(2.5e0, 0), round(0.125e0, 2), round(1e300, -300);
go

-- ## edges 241 floor-ceiling
select floor(-0.5), ceiling(-0.5), floor(-0.5e0), ceiling(-0.5e0), floor(5), ceiling($1.01);
go

-- ## edges 242 sign-abs
select sign(-0.0), sign(-2), sign(0e0), sign($-3), abs(-0.0), abs(-$1);
go

-- ## edges 243 abs-int-min
select abs(-2147483648);
go

-- ## edges 244 abs-int-min-var
declare @i int = -2147483648; select abs(@i);
go

-- ## edges 245 power
select power(2, 0.5), power(2.0, -1), power(2, -1), power(-8, 1.0/3), power(10, 10);
go

-- ## edges 246 power-float
select power(2e0, 0.5), power(0, 0), power(0e0, -1);
go

-- ## edges 247 sqrt-neg
select sqrt(-1);
go

-- ## edges 248 log-zero
select log(0);
go

-- ## edges 249 log-base
select log(8, 2), log10(1000), log(exp(1)), exp(0);
go

-- ## edges 250 exp-overflow
select exp(1000);
go

-- ## edges 251 square
select square(3), square(1e200);
go

-- ## edges 252 float-overflow
select 1e308 * 10;
go

-- ## edges 253 rand-seeded
select rand(1), rand(-1), rand(0);
go

-- ## edges 254 trig
select sin(0), cos(0), atan2(1, 1), degrees(pi()), radians(180), acos(2);
go

-- ## edges 255 money-division
select $1 / 3, cast(1 as money)/3*3, cast(10 as money) * cast(10 as money), cast(0.00005 as money), cast(0.00015 as money);
go

-- ## edges 256 money-convert-styles
select convert(varchar(30), cast(1234567.5 as money), 0), convert(varchar(30), cast(1234567.5 as money), 1), convert(varchar(30), cast(1234567.5 as money), 2);
go

-- ## edges 257 decimal-division-scales
select 1.0/3, 10/3.0, cast(1 as decimal(38,0))/3, cast(1 as decimal(38,10))/cast(3 as decimal(38,10)), 0.1+0.2;
go

-- ## edges 258 float-sum
select cast(0.1 as float)+cast(0.2 as float), cast(0.1 as real) + 0;
go

-- ## edges 259 decimal-38-37
select cast('1.23456789012345678901234567890123456789' as decimal(38,37));
go

-- ## edges 260 decimal-prec-errors
select cast(1 as decimal(39,0));
go

-- ## edges 261 decimal-scale-gt-prec
select cast(1 as decimal(2,3));
go

-- ## edges 262 decimal-zero-prec
select cast(1 as decimal(0,0));
go

-- ## edges 263 numeric-type-name
select cast(1 as numeric(5,2)), cast(1 as dec(5)), cast(1 as decimal);
go

-- ## edges 264 float-to-varchar
select cast(1e16 as varchar(30)), cast(123456.789e0 as varchar(30)), cast(0.1e0 as varchar(30)), cast(1e-5 as varchar(30)), cast(-0e0 as varchar(30));
go

-- ## edges 265 float-convert-styles
select convert(varchar(40), 1e0/3, 0), convert(varchar(40), 1e0/3, 1), convert(varchar(40), 1e0/3, 2), convert(varchar(40), 1e0/3, 3);
go

-- ## edges 266 str-func
select str(123.456, 6, 2), str(1e10), str(-1.5), str(123, 2), str(0.1, 20, 17), str(1, 0);
go

-- ## edges 267 real-display
select cast(0.1 as real), cast(1.0/3 as real), cast(16777217 as real);
go

-- ## edges 268 float-precisions
select cast(1 as float(24)), cast(1 as float(25)), cast(1 as float(53));
go

-- ## edges 269 float-bad-precision
select cast(1 as float(54));
go

-- ## edges 270 binary-concat
select 0x01 + 0x02, 0x + 0x01, cast(256 as binary(1)), cast(0x0100 as int), cast(cast(-1 as int) as varbinary(8));
go

-- ## edges 271 string-to-binary
select cast('abc' as binary(5)), cast(N'abc' as varbinary(10)), cast('abc' as varbinary(2));
go

-- ## edges 272 binary-eq-string
select 1 where 0x61 = 'a';
go

-- ## edges 273 binary-to-bigint-short
select cast(0x01 as bigint), cast(0x0102030405060708090A as bigint);
go

-- ## edges 274 int-to-binary-sizes
select cast(1 as binary(2)), cast(1 as varbinary), cast(cast(1 as tinyint) as varbinary), cast(1.5 as varbinary(20));
go

-- ## edges 275 guid-casts
select cast('6F9619FF-8B86-D011-B42D-00C04FC964FF' as uniqueidentifier), cast('{6F9619FF-8B86-D011-B42D-00C04FC964FF}' as uniqueidentifier);
go

-- ## edges 276 guid-trailing-garbage
select cast('6F9619FF-8B86-D011-B42D-00C04FC964FFxyz' as uniqueidentifier);
go

-- ## edges 277 guid-empty
select cast('' as uniqueidentifier);
go

-- ## edges 278 guid-to-binary
select cast(cast('6F9619FF-8B86-D011-B42D-00C04FC964FF' as uniqueidentifier) as binary(16));
go

-- ## edges 279 guid-compare-order
select g from (values (cast('00000000-0000-0000-0000-000000000001' as uniqueidentifier)),(cast('01000000-0000-0000-0000-000000000000' as uniqueidentifier)),(cast('00000000-0000-0000-0000-010000000000' as uniqueidentifier))) v(g) order by g;
go

-- ## edges 280 tinyint-neg
select cast(-1 as tinyint);
go

-- ## edges 281 tinyint-union-neg
select cast(1 as tinyint) union all select -1;
go

-- ## edges 282 smallint-overflow-str
select cast('40000' as smallint);
go

-- ## edges 283 int-overflow-str
select cast('3000000000' as int);
go

-- ## edges 284 bigint-overflow-str
select cast('99999999999999999999' as bigint);
go

-- ## edges 285 sql-variant
select sql_variant_property(1, 'BaseType'), sql_variant_property(1.50, 'Precision'), sql_variant_property(1.50, 'Scale'), sql_variant_property('ab', 'MaxLength'), sql_variant_property(N'ab', 'TotalBytes');
go

-- ## edges 286 sql-variant-plus
select cast(1 as sql_variant) + 1;
go

-- ## edges 287 sql-variant-cross-family-compare
select case when cast(1 as sql_variant) < cast('a' as sql_variant) then 1 else 0 end, case when cast(1 as sql_variant) = cast(1.0 as sql_variant) then 1 else 0 end, case when cast(1e0 as sql_variant) > cast(2 as sql_variant) then 1 else 0 end;
go

-- ## edges 288 iif-and-choose
select iif(null = null, 1, 2), choose(0, 'a'), choose(2.9, 'a', 'b', 'c'), choose(2, 1, 'x');
go

-- ## edges 289 iif-non-bool
select iif(1, 1, 2);
go

-- ## edges 290 coalesce-errors-0
select coalesce();
go

-- ## edges 291 coalesce-errors-1
select coalesce(null);
go

-- ## edges 292 coalesce-all-null
select coalesce(null, null);
go

-- ## edges 293 coalesce-typing
select coalesce(null, 1), coalesce(1, 'a'), coalesce('a', 1);
go

-- ## edges 294 coalesce-typing-fail
select coalesce('a', 1, 2) + 0;
go

-- ## edges 295 nullif
select nullif(1,1), nullif(null, 1), nullif(1, null), nullif('a', 'A');
go

-- ## edges 296 nullif-null-literal
select nullif(null, null);
go

-- ## edges 297 isnull-truncation
select isnull(cast(null as char(2)), 'abcdef'), isnull('abc', 'defgh'), isnull(null, 'abcdef'), isnull(null, null);
go

-- ## edges 298 isnull-typing
select isnull(cast(null as tinyint), 300);
go

-- ## edges 299 case-types
select case when 1=0 then 1 else 'a' end;
go

-- ## edges 300 case-types-ok
select case when 1=1 then 1 else 'a' end, case 1 when 1 then 'x' when 1/0 then 'y' end;
go

-- ## edges 301 case-all-null
select case when 1=1 then null end;
go

-- ## edges 302 case-short-circuit
select case when 1=1 then 1 else 1/0 end, case when 1=0 then 1/0 else 2 end;
go

-- ## edges 303 case-aggregate-not-short-circuit
select case when 1=1 then 1 else max(1/0) end;
go

-- ## edges 304 where-short-circuit
select 1 where 1=0 and 1/0=1; select 2 where 1=1 or 1/0 = 1;
go

-- ## edges 305 left-negative
select left('abc', -1);
go

-- ## edges 306 substring-edges
select substring('abc', 0, 2), substring('abc', -1, 3), substring('abc', 4, 1), substring('abc', 2, 100), substring(null, 1, 1);
go

-- ## edges 307 substring-negative-len
select substring('abc', 2, -1);
go

-- ## edges 308 replicate-space-negative
select replicate('a', -1), space(-1), replicate('', 5), replicate(null, 2);
go

-- ## edges 309 replicate-8000-cap
select len(replicate('a', 9000)), len(replicate(cast('a' as varchar(max)), 9000)), len(replicate(N'a', 5000));
go

-- ## edges 310 stuff-edges
select stuff('abc', 5, 1, 'x'), stuff('abc', 0, 1, 'x'), stuff('abc', 4, 1, 'x'), stuff('abc', 1, 100, 'x'), stuff('abc', 2, 0, 'x'), stuff('abc', 2, 1, null);
go

-- ## edges 311 charindex-edges
select charindex('', 'abc'), charindex('b', 'abc', -5), charindex('b', 'abc', 10), charindex(null, 'abc'), charindex('B', 'abc');
go

-- ## edges 312 patindex-edges
select patindex('%[]]%', 'a]b'), patindex('b', 'abc'), patindex('%', ''), patindex('', 'abc'), patindex('%b_', 'abc');
go

-- ## edges 313 len-datalength
select len(' a '), len(''), len(null), datalength(N' a '), datalength(''), datalength(cast('a' as char(10))), len(cast('a' as char(10)));
go

-- ## edges 314 trims
select '[' + ltrim('  a  ') + ']', '[' + rtrim('  a  ') + ']', trim('xy' from 'xyaxy'), '[' + trim(char(9) + ' a ') + ']';
go

-- ## edges 315 trim-leading-trailing
select trim(leading 'x' from 'xxaxx'), trim(trailing 'x' from 'xxaxx'), trim(both 'x' from 'xxaxx');
go

-- ## edges 316 ltrim-two-arg
select ltrim('xxa', 'x'), rtrim('axx', 'x');
go

-- ## edges 317 concat-arity
select concat('a');
go

-- ## edges 318 concat-nulls
select concat(null, null), concat('a', null, 1, 2.5, 0x41), concat_ws(',', null, null), concat_ws(null, 'a', 'b'), concat_ws(',', 'a', null, 'b');
go

-- ## edges 319 plus-null-concat
select 'a' + null, null + 'a';
go

-- ## edges 320 concat-null-yields-null-off
set concat_null_yields_null off; select 'a' + null;
go

-- ## edges 321 quotename
select quotename('a]b'), quotename('a', ''''), quotename('a', '"'), quotename('a', '('), quotename('a', 'x'), quotename(null);
go

-- ## edges 322 quotename-long
select quotename(replicate('a', 129));
go

-- ## edges 323 soundex-difference
select soundex('Robert'), soundex('Rupert'), soundex(''), soundex('123'), difference('Smith', 'Smyth'), soundex('Tymczak'), soundex('Pfister'), soundex('Ashcraft');
go

-- ## edges 324 char-ascii-edges
select char(256), char(-1), char(65), ascii(''), ascii(null), unicode(N''), nchar(65536), nchar(0x1F600);
go

-- ## edges 325 char-zero-in-string
select len('a' + char(0) + 'b'), datalength('a' + char(0) + 'b');
go

-- ## edges 326 upper-lower-special
select upper(N'ß'), lower(N'İ'), upper(N'ǆ'), lower(N'Σ'), upper('ÿ');
go

-- ## edges 327 translate
select translate('abc', 'ab', 'xy'), translate('abc', 'ab', 'x');
go

-- ## edges 328 replace-edges
select replace('abc', '', 'x'), replace('aaa', 'aa', 'b'), replace('ABC', 'b', 'x'), replace('ABC' collate Latin1_General_CS_AS, 'b', 'x'), replace('abc', 'b', null), replace('a  ', ' ', '_');
go

-- ## edges 329 reverse-edges
select reverse(null), reverse(''), reverse(N'a😀b');
go

-- ## edges 330 format
select format(1234.5, 'N'), format(1234.5, 'C', 'en-US'), format(123, 'X'), format(0.5, 'P'), format(1, '000'), format(cast('2024-01-02' as date), 'yyyy/MM/dd'), format(1, 'bogus-{0}');
go

-- ## edges 331 format-bad-culture
select format(1, 'N', 'xx-XX');
go

-- ## edges 332 string-split
select value from string_split('a,,b', ',') order by value; select * from string_split('a,b', ',', 1);
go

-- ## edges 333 string-split-multichar
select * from string_split('a,b', ',,');
go

-- ## edges 334 string-agg
select string_agg(x, ',') within group (order by x desc) from (values('a'),(null),('b')) v(x); select string_agg(x, ',') from (values(cast(null as varchar(10)))) v(x);
go

-- ## edges 335 string-agg-int
select string_agg(x, '-') within group (order by x) from (values(1),(2)) v(x);
go

-- ## edges 336 collate-eq
select case when 'a' = 'A' collate Latin1_General_CS_AS then 1 else 0 end, case when N'ß' = N'ss' then 1 else 0 end, case when N'æ' = N'ae' then 1 else 0 end;
go

-- ## edges 337 collate-conflict
select 'a' collate Latin1_General_CS_AS union select 'A' collate Latin1_General_CI_AS;
go

-- ## edges 338 collate-conflict-eq
select 1 where 'a' collate Latin1_General_CS_AS = 'A' collate Latin1_General_CI_AS;
go

-- ## edges 339 collate-bad-name
select 'a' collate Nonsense_CI_AS;
go

-- ## edges 340 surrogates
select len(N'😀'), len(N'😀' collate Latin1_General_100_CI_AS_SC), substring(N'😀', 1, 1), datalength(substring(N'😀' collate Latin1_General_100_CI_AS_SC, 1, 1)), unicode(N'😀');
go

-- ## edges 341 varchar-high-chars
select cast(N'€' as varchar(5)), cast(N'Ā' as varchar(5)), ascii(cast(N'€' as varchar(5))), cast(N'😀' as varchar(5));
go

-- ## edges 342 date-invalid-day
select cast('2024-02-30' as date);
go

-- ## edges 343 date-leap
select cast('20240229' as datetime), cast('2023-02-29' as date);
go

-- ## edges 344 datetime-month13
select cast('2024-13-01' as datetime2);
go

-- ## edges 345 dateadd-month-end
select dateadd(month, 1, '2024-01-31'), dateadd(year, 1, '2024-02-29'), dateadd(month, -1, '2024-03-31'), dateadd(day, 1, cast('2024-02-28' as date));
go

-- ## edges 346 dateadd-overflow
select dateadd(day, 1, '9999-12-31');
go

-- ## edges 347 dateadd-string-type
select dateadd(day, 1, '2024-01-01'), sql_variant_property(dateadd(day, 1, '2024-01-01'), 'BaseType');
go

-- ## edges 348 dateadd-decimal-number
select dateadd(day, 1.9, '2024-01-01'), dateadd(day, -1.9, '2024-01-01');
go

-- ## edges 349 datediff-boundaries
select datediff(year, '2024-12-31', '2025-01-01'), datediff(week, '2024-01-06', '2024-01-07'), datediff(month, '2024-01-31', '2024-02-01'), datediff(day, '2024-01-01 23:59', '2024-01-02 00:00'), datediff(quarter, '2024-03-31', '2024-04-01');
go

-- ## edges 350 datediff-overflow
select datediff(ns, '2000-01-01', '2024-01-01');
go

-- ## edges 351 datediff-big
select datediff_big(ns, '0001-01-01', '9999-12-31');
go

-- ## edges 352 eomonth
select eomonth('2024-02-10'), eomonth('2024-02-10', 1), eomonth('2024-01-31', -1), eomonth('9999-12-01');
go

-- ## edges 353 eomonth-overflow
select eomonth('9999-12-01', 1);
go

-- ## edges 354 datefromparts-bad
select datefromparts(2024, 2, 30);
go

-- ## edges 355 datefromparts-null
select datefromparts(2024, null, 1), datetimefromparts(2024,1,1,0,0,0,999), timefromparts(1,2,3,4,1);
go

-- ## edges 356 datetimefromparts-bad-ms
select datetimefromparts(2024,1,1,0,0,0,1000);
go

-- ## edges 357 datename
select datename(weekday, 0), datename(month, 0), datename(dayofyear, '2024-12-31'), datename(quarter, '2024-05-05'), datename(tzoffset, cast('2024-01-01 +05:30' as datetimeoffset));
go

-- ## edges 358 datepart-weeks
select datepart(iso_week, '2021-01-03'), datepart(week, '2021-01-03'), datepart(iso_week, '2020-12-31'), datepart(weekday, '2024-01-07'), datepart(dw, '2024-01-07');
go

-- ## edges 359 datepart-bad
select datepart(nanosecond, cast('2024-01-01' as date));
go

-- ## edges 360 datepart-ns-datetime
select datepart(nanosecond, cast('2024-01-01 00:00:00.123' as datetime)), datepart(microsecond, cast('00:00:00.1234567' as time));
go

-- ## edges 361 int-to-datetime
select cast(0 as datetime), cast(-1 as datetime), cast(1.5 as datetime), cast(-53690 as datetime);
go

-- ## edges 362 int-to-datetime-overflow
select cast(2958464 as datetime);
go

-- ## edges 363 int-to-datetime-underflow
select cast(-53691 as datetime);
go

-- ## edges 364 datetime-to-float
select cast(cast('1900-01-01 12:00' as datetime) as float), cast(cast('1899-12-31' as datetime) as float), cast(cast('1900-01-01 12:00' as datetime) as int), cast(cast('1900-01-01 11:59:59' as datetime) as decimal(10,5));
go

-- ## edges 365 datetime-convert-styles
declare @d datetime = '2024-01-02 03:04:05.678';
select convert(varchar(40), @d, 0), convert(varchar(40), @d, 1), convert(varchar(40), @d, 100), convert(varchar(40), @d, 101), convert(varchar(40), @d, 109), convert(varchar(40), @d, 113), convert(varchar(40), @d, 121), convert(varchar(40), @d, 126), convert(varchar(40), @d, 127), convert(varchar(40), @d, 130), convert(varchar(40), @d, 131);
go

-- ## edges 366 datetime-convert-bad-style
select convert(varchar(40), getdate(), 99);
go

-- ## edges 367 date-convert-style-dmy
select convert(datetime, '01/02/03', 3), convert(datetime, '01/02/03', 1), convert(date, '2003.02.01', 102), convert(datetime, '01 Feb 2003', 106);
go

-- ## edges 368 dateformat-dmy
set dateformat dmy; select cast('01/02/2003' as datetime), cast('2003-02-01' as datetime), cast('2003-02-01' as datetime2), cast('2003-01-02' as date);
go

-- ## edges 369 dateformat-ydm
set dateformat ydm; select cast('2003-02-01' as datetime), cast('2003-02-01' as date);
go

-- ## edges 370 datetime-hour25
select cast('2024-01-01T25:00' as datetime);
go

-- ## edges 371 time-only-to-date
select cast('12:00' as date), cast('12:00' as datetime), cast('2024-01-01' as time);
go

-- ## edges 372 datetime2-rollover
select cast('9999-12-31 23:59:59.9999999' as datetime2(0));
go

-- ## edges 373 time-rollover
select cast('23:59:59.9999999' as time(0)), cast('23:59:59.9999999' as time(6)), cast('23:59:59.999' as datetime);
go

-- ## edges 374 datetime-rounding
select cast('2024-01-01 00:00:00.001' as datetime), cast('2024-01-01 00:00:00.002' as datetime), cast('2024-01-01 00:00:00.005' as datetime), cast('2024-01-01 00:00:00.009' as datetime);
go

-- ## edges 375 smalldatetime-rounding
select cast('2024-01-01 00:00:29.998' as smalldatetime), cast('2024-01-01 00:00:29.999' as smalldatetime), cast('2079-06-06 23:59:30' as smalldatetime);
go

-- ## edges 376 date-plus-int
select cast('2024-01-01' as date) + 1;
go

-- ## edges 377 datetime-plus-int
select cast('2024-01-01' as datetime) + 1, cast('2024-01-01' as datetime) - 1.5, cast('2024-01-10' as datetime) - cast('2024-01-01' as datetime);
go

-- ## edges 378 todatetimeoffset-bad
select todatetimeoffset('2024-01-01', '+14:01');
go

-- ## edges 379 offsets
select switchoffset(cast('2024-01-01 00:00 +00:00' as datetimeoffset), '-05:00'), todatetimeoffset('2024-01-01', 60), cast('2024-01-01 +05:30' as datetimeoffset), datepart(tzoffset, '2024-01-01 +05:30');
go

-- ## edges 380 datetrunc-bucket
select datetrunc(quarter, '2024-05-05'), datetrunc(week, cast('2024-05-08' as date)), date_bucket(week, 2, cast('2024-05-05' as date)), date_bucket(day, 3, cast('2024-05-05' as datetime2), cast('2024-05-01' as datetime2));
go

-- ## edges 381 isdate
select isdate('2024-02-30'), isdate('1752-12-31'), isdate('1753-01-01'), isdate(20240101), isdate('20240101'), isdate(null), isdate('12:00'), isdate('2024');
go

-- ## edges 382 at-time-zone
select cast('2024-07-01 12:00' as datetime2) at time zone 'Pacific Standard Time', cast('2024-03-10 02:30' as datetime2) at time zone 'Pacific Standard Time';
go

-- ## edges 383 at-time-zone-bad
select cast('2024-07-01' as datetime2) at time zone 'Mars Standard Time';
go

-- ## edges 384 year-only-string
select cast('2024' as datetime), cast('202401' as datetime);
go

-- ## edges 385 datetime-two-digit-year
select cast('01/01/49' as datetime), cast('01/01/50' as datetime), cast('1/1/0' as date);
go

-- ## edges 386 month-names
select cast('Jan 5 2024' as datetime), cast('5 January 2024' as date), cast('2024 Jan 5' as datetime), cast('January 2024' as date);
go

-- ## edges 387 datetime-am-pm
select cast('2024-01-01 12:00 AM' as datetime), cast('2024-01-01 12:00PM' as datetime), cast('2024-01-01 13:00 PM' as datetime);
go

-- ## edges 388 sum-null-warning
select sum(x) from (values(cast(null as int))) v(x);
go

-- ## edges 389 count-null-warning
select count(*), count(x), count(distinct x) from (values(1),(null),(1)) v(x);
go

-- ## edges 390 ansi-warnings-off-agg
set ansi_warnings off; select sum(x) from (values(cast(null as int)),(1)) v(x);
go

-- ## edges 391 avg-int-trunc
select avg(x), avg(x * 1.0), avg(cast(x as float)) from (values(1),(2)) v(x);
go

-- ## edges 392 avg-overflow
select avg(x) from (values(2147483647),(2147483647)) v(x);
go

-- ## edges 393 sum-int-overflow
select sum(x) from (values(2147483647),(1)) v(x);
go

-- ## edges 394 min-max-strings
select max('a'), min(N''), max(x), min(x) from (values('b'),('B'),('a ')) v(x);
go

-- ## edges 395 count-distinct-multi
select count(distinct x, y) from (values(1,2)) v(x,y);
go

-- ## edges 396 count-all
select count(all x) from (values(1),(null)) v(x);
go

-- ## edges 397 stdev-single
select stdev(x), stdevp(x), var(x), varp(x) from (values(1e0)) v(x);
go

-- ## edges 398 agg-empty
select sum(1), count(*), max(1), avg(1), string_agg('a', ',') where 1=0;
go

-- ## edges 399 group-by-empty
select count(*) from (values(1)) v(a) where 1=0 group by ();
go

-- ## edges 400 group-by-empty-all
select count(*) from (values(1)) v(a) where 1=0 group by a;
go

-- ## edges 401 having-no-group
select 1 having 1=1; select count(*) having count(*) > 5;
go

-- ## edges 402 group-by-ordinal
select a from (values(1)) v(a) group by 1;
go

-- ## edges 403 group-by-dup
select a from (values(1)) v(a) group by a, a;
go

-- ## edges 404 group-by-expr
select a+1 from (values(1),(1)) v(a) group by a+1; select a+1 from (values(1)) v(a) group by a;
go

-- ## edges 405 group-by-expr-mismatch
select a+2 from (values(1)) v(a) group by a+1;
go

-- ## edges 406 group-by-constant
select count(*) from (values(1),(2)) v(a) group by 'x';
go

-- ## edges 407 rollup-cube
select a, b, sum(c), grouping(a), grouping_id(a, b) from (values(1,1,10),(1,2,20),(2,1,30)) v(a,b,c) group by rollup(a, b) order by grouping_id(a,b), a, b;
go

-- ## edges 408 cube
select a, b, count(*) from (values(1,1),(2,2)) v(a,b) group by cube(a, b) order by a, b;
go

-- ## edges 409 grouping-sets-empty
select a, count(*) from (values(1),(1)) v(a) group by grouping sets ((a), ()) order by a;
go

-- ## edges 410 with-rollup-legacy
select a, count(*) from (values(1),(2)) v(a) group by a with rollup order by a;
go

-- ## edges 411 distinct-order-by-not-selected
select distinct a from (values(1,2)) v(a,b) order by b;
go

-- ## edges 412 order-by-alias-expr
select a as x from (values(1),(2)) v(a) order by x + 0;
go

-- ## edges 413 order-by-alias-in-case
select a as x from (values(1),(2)) v(a) order by case when x = 1 then 0 else 1 end;
go

-- ## edges 414 where-alias
select a as x from (values(1)) v(a) where x = 1;
go

-- ## edges 415 row-number-no-order
select row_number() over () from (values(1)) v(a);
go

-- ## edges 416 row-number-select-null
select row_number() over (order by (select null)), rank() over (order by (select 1)) from (values(1)) v(a);
go

-- ## edges 417 running-sum
select a, sum(a) over (order by a rows unbounded preceding), sum(a) over (order by a), count(*) over () from (values(1),(2),(2),(3)) v(a) order by a;
go

-- ## edges 418 lag-lead
select a, lag(a) over (order by a), lead(a, 2, -1) over (order by a), lag(a, 0) over (order by a) from (values(1),(2),(3)) v(a) order by a;
go

-- ## edges 419 lag-negative
select lag(a, -1) over (order by a) from (values(1),(2)) v(a);
go

-- ## edges 420 lag-default-type
select lag(a, 1, 'x') over (order by a) from (values(1),(2)) v(a);
go

-- ## edges 421 ntile-zero
select ntile(0) over (order by a) from (values(1)) v(a);
go

-- ## edges 422 ntile-uneven
select a, ntile(3) over (order by a) from (values(1),(2),(3),(4),(5)) v(a) order by a;
go

-- ## edges 423 first-last-value-default-frame
select a, first_value(a) over (order by a), last_value(a) over (order by a) from (values(1),(2),(3)) v(a) order by a;
go

-- ## edges 424 ignore-nulls
select a, last_value(b) ignore nulls over (order by a rows unbounded preceding) from (values(1,10),(2,null),(3,30)) v(a,b) order by a;
go

-- ## edges 425 percentile
select distinct percentile_cont(0.5) within group (order by a) over (), percentile_disc(0.5) within group (order by a) over () from (values(1),(2),(3),(4)) v(a);
go

-- ## edges 426 range-offset
select sum(a) over (order by a range between 1 preceding and current row) from (values(1)) v(a);
go

-- ## edges 427 window-in-where
select a from (values(1)) v(a) where row_number() over (order by a) = 1;
go

-- ## edges 428 window-in-group-by
select sum(a) over () from (values(1),(2)) v(a) group by a;
go

-- ## edges 429 window-of-aggregate
select a, sum(sum(a)) over () from (values(1),(2),(2)) v(a) group by a order by a;
go

-- ## edges 430 cume-dist
select a, cume_dist() over (order by a), percent_rank() over (order by a) from (values(1),(2),(2),(3)) v(a) order by a;
go

-- ## edges 431 union-type-fail
select 1 union select 'a';
go

-- ## edges 432 union-type-fail2
select 'a' union select 1;
go

-- ## edges 433 union-nulls
select null union select null; select null intersect select null; select null except select null;
go

-- ## edges 434 set-op-precedence
select 1 union select 2 intersect select 3 except select 1;
go

-- ## edges 435 union-order-by-second-name
select 1 a union select 2 b order by b;
go

-- ## edges 436 union-parens
(select 1) union (select 2) order by 1;
go

-- ## edges 437 union-order-by-in-branch
select 1 order by 1 union select 2;
go

-- ## edges 438 union-decimal-typing
select 1 union all select 1.25 union all select cast(3 as tinyint);
go

-- ## edges 439 union-varchar-lengths
select x, datalength(x) from (select cast('a' as char(3)) x union all select 'bbbbb') t;
go

-- ## edges 440 union-top
select top 1 1 union all select top 1 2;
go

-- ## edges 441 union-into
select 1 a into #u union select 2; select * from #u order by a;
go

-- ## edges 442 except-dup
select a from (values(1),(1),(2)) v(a) except select 2;
go

-- ## edges 443 cte-basic
with a as (select 1 x) select * from a a;
go

-- ## edges 444 cte-col-count-mismatch
with a(x) as (select 1, 2) select * from a;
go

-- ## edges 445 cte-dup-name
with a as (select 1 x), a as (select 2 x) select 1;
go

-- ## edges 446 cte-unused
with a as (select 1/0 x) select 1;
go

-- ## edges 447 cte-maxrecursion
with r as (select 1 n union all select n + 1 from r where n < 10) select max(n) from r option (maxrecursion 5);
go

-- ## edges 448 cte-maxrecursion-default
with r as (select 1 n union all select n + 1 from r) select count(*) from r;
go

-- ## edges 449 cte-recursive-type-mismatch
with r as (select 1 n, 'a' s union all select n + 1, s + 'a' from r where n < 3) select * from r;
go

-- ## edges 450 cte-recursive-union
with r as (select 1 n union select n + 1 from r where n < 3) select * from r;
go

-- ## edges 451 cte-semicolon
select 1 with a as (select 1 x) select * from a;
go

-- ## edges 452 cte-referenced-twice
with a as (select 1 x) select * from a join a b on a.x = b.x;
go

-- ## edges 453 values-mismatch
select * from (values (1),(2,3)) v(a);
go

-- ## edges 454 values-type-conv
select * from (values(1,'a'),(2,1)) v(a,b);
go

-- ## edges 455 values-null-type
select a, sql_variant_property(a, 'BaseType') from (values(null)) v(a);
go

-- ## edges 456 values-col-count-alias
select * from (values(1,2)) v(a);
go

-- ## edges 457 values-standalone
values (1);
go

-- ## edges 458 join-dup-cols
select * from (select 1 a) x join (select 1 a) y on 1=1;
go

-- ## edges 459 join-ambiguous
select a from (select 1 a) x, (select 1 a) y;
go

-- ## edges 460 join-ambiguous-order-by
select x.a from (select 1 a) x, (select 1 a) y order by a;
go

-- ## edges 461 full-join
select * from (select 1 a) x full join (select 2 a) y on x.a = y.a order by x.a, y.a;
go

-- ## edges 462 natural-join
select * from (select 1 a) x natural join (select 1 a) y;
go

-- ## edges 463 join-using
select * from (select 1 a) x join (select 1 a) y using (a);
go

-- ## edges 464 join-no-on
select * from (select 1 a) x join (select 1 a) y;
go

-- ## edges 465 cross-join-on
select * from (select 1 a) x cross join (select 1 a) y on 1=1;
go

-- ## edges 466 apply-outer-ref
select * from (values(1),(2)) v(a) cross apply (select v.a * 10 b) c order by a;
go

-- ## edges 467 outer-apply-empty
select * from (values(1)) v(a) outer apply (select 1 b where 1=0) c;
go

-- ## edges 468 join-precedence
select * from (select 1 a) x left join (select 1 b) y join (select 1 c) z on y.b = z.c on x.a = y.b;
go

-- ## edges 469 old-outer-join
select * from (select 1 a) x, (select 1 b) y where x.a *= y.b;
go

-- ## edges 470 scalar-subquery-multi-col
select (select 1, 2);
go

-- ## edges 471 scalar-subquery-multi-row
select (select 1 union select 2);
go

-- ## edges 472 any-all
select 1 where 1 = any (select 1); select 2 where 1 = all (select 1 where 0=1); select 3 where 1 > some (select 0); select 4 where 1 <> all (select null);
go

-- ## edges 473 exists-having
select 1 where exists (select 1 from (values(1)) v(a) having 1=0);
go

-- ## edges 474 in-subquery-multi-col
select 1 where 1 in (select 1, 2);
go

-- ## edges 475 subquery-order-by
select * from (select 1 a order by a) t;
go

-- ## edges 476 subquery-order-by-top
select * from (select top 1 a from (values(2),(1)) v(a) order by a) t;
go

-- ## edges 477 subquery-in-group-by
select count(*) from (values(1)) v(a) group by (select 1);
go

-- ## edges 478 aggregate-of-subquery
select sum((select 1));
go

-- ## edges 479 aggregate-nested
select sum(max(a)) from (values(1)) v(a);
go

-- ## edges 480 pivot
select * from (values('a',1),('b',2),('a',3)) v(k,n) pivot (sum(n) for k in ([a],[b],[c])) p;
go

-- ## edges 481 unpivot-nulls
select * from (values(1, null, 3)) v(id, x, y) unpivot (val for col in (x, y)) u;
go

-- ## edges 482 tablesample
select count(*) from (values(1)) v(a) tablesample (10 percent);
go

-- ## edges 483 declare-dup
declare @a int = 1, @a int;
go

-- ## edges 484 varchar-default-length
declare @x varchar = 'abc'; select @x, datalength(@x);
go

-- ## edges 485 cast-varchar-default-length
select cast('abcdefghijklmnopqrstuvwxyz0123456789' as varchar), convert(varchar, replicate('x', 40));
go

-- ## edges 486 declare-truncate
declare @x varchar(3) = 'abcdef'; select @x;
go

-- ## edges 487 nvarchar-max-from-replicate
declare @n nvarchar(max) = replicate('a', 9000); select len(@n);
go

-- ## edges 488 undeclared-var
select @undeclared;
go

-- ## edges 489 set-var-multirow
declare @x int; set @x = (select a from (values(1),(2)) v(a));
go

-- ## edges 490 select-var-multirow
declare @x int; select @x = a from (values(1),(2),(3)) v(a) order by a; select @x;
go

-- ## edges 491 select-var-norow
declare @x int = 5; select @x = a from (values(1)) v(a) where 1=0; select @x; set @x = (select a from (values(1)) v(a) where 1=0); select @x;
go

-- ## edges 492 var-accumulate
declare @x int = 0; select @x = @x + a from (values(1),(2),(3)) v(a); select @x;
go

-- ## edges 493 compound-assign-null
declare @i int; set @i += 1; select @i;
go

-- ## edges 494 compound-assign-trunc
declare @s varchar(5) = 'a'; set @s += 'bcdefgh'; select @s;
go

-- ## edges 495 compound-ops
declare @i int = 7; set @i %= 4; select @i; set @i ^= 1; select @i; set @i |= 8; select @i; set @i &= 12; select @i;
go

-- ## edges 496 select-assign-and-return
declare @x int; select @x = 1, 2;
go

-- ## edges 497 var-in-top
declare @n int = 2; select top (@n) a from (values(1),(2),(3)) v(a) order by a;
go

-- ## edges 498 var-in-top-null
declare @n int; select top (@n) 1;
go

-- ## edges 499 table-var-alias
declare @t table (a int); insert @t values (1); select * from @t t where t.a = 1; select @t.a from @t;
go

-- ## edges 500 table-var-no-alias-qualified
declare @t table (a int); insert @t values (1); select [@t].a from @t;
go

-- ## edges 501 rowcount-after
select 1 union select 2; select @@rowcount; set nocount on; select @@rowcount; declare @x int = 1; select @@rowcount;
go

-- ## edges 502 rowcount-after-if
if 1=1 select 1; select @@rowcount;
go

-- ## edges 503 if-else
if 1=1 select 1 else select 2; if null = null select 3 else select 4;
go

-- ## edges 504 if-empty-block
if 1=1 begin end;
go

-- ## edges 505 while-zero
while 1=0 select 1; select 'done';
go

-- ## edges 506 while-break-continue
declare @i int = 0; while @i < 5 begin set @i += 1; if @i = 2 continue; if @i = 4 break; print @i; end; select @i;
go

-- ## edges 507 goto
goto l; select 1; l: select 2;
go

-- ## edges 508 goto-missing
goto nowhere;
go

-- ## edges 509 goto-dup-label
l: select 1; l: select 2;
go

-- ## edges 510 return-mid
select 1; return; select 2;
go

-- ## edges 511 return-value-in-batch
return 5;
go

-- ## edges 512 print-null
print null; print ''; print 1; print 1.50; print cast(null as int);
go

-- ## edges 513 print-convert-error
print 1 + 'a';
go

-- ## edges 514 print-date
print cast('2024-01-02' as date); print cast('2024-01-02 03:04' as datetime);
go

-- ## edges 515 raiserror-format
raiserror('x %d %s %i %u %o %x %X %c', 16, 1, 5, 'a', -3, 4, 8, 255, 255, 65);
go

-- ## edges 516 raiserror-width-precision
raiserror('[%5s][%-5s][%.2s][%*.*s][%05d]', 10, 1, 'ab', 'ab', 'abcdef', 5, 2, 'abcdef', 42);
go

-- ## edges 517 raiserror-msgid
raiserror(50000, 16, 1);
go

-- ## edges 518 raiserror-msgid-unknown
raiserror(60000, 16, 1);
go

-- ## edges 519 raiserror-sev0
raiserror('info', 0, 1) with nowait; raiserror('info10', 10, 1);
go

-- ## edges 520 raiserror-sev19
raiserror('x', 19, 1);
go

-- ## edges 521 raiserror-state-0
raiserror('x', 16, 0); raiserror('y', 16, -1); raiserror('z', 16, 300);
go

-- ## edges 522 raiserror-too-few-args
raiserror('%d %d', 16, 1, 5);
go

-- ## edges 523 raiserror-wrong-type
raiserror('%d', 16, 1, 'a');
go

-- ## edges 524 raiserror-percent-escape
raiserror('100%% sure %', 16, 1);
go

-- ## edges 525 raiserror-seterror
raiserror('x', 10, 1) with seterror; select @@error;
go

-- ## edges 526 throw-basic
throw 50000, 'boom', 1;
go

-- ## edges 527 throw-bad-number
throw 49999, 'x', 1;
go

-- ## edges 528 throw-state-bad
throw 50000, 'x', 256;
go

-- ## edges 529 throw-outside-catch
throw;
go

-- ## edges 530 throw-no-semicolon-before
select 1 throw 50000, 'x', 1;
go

-- ## edges 531 try-catch-basic
begin try select 1/0; end try begin catch select error_number(), error_severity(), error_state(), error_line(), error_message(), error_procedure(); end catch;
go

-- ## edges 532 try-catch-rethrow
begin try select 1/0; end try begin catch throw; end catch;
go

-- ## edges 533 try-nested
begin try begin try select 1/0; end try begin catch select 'inner', error_number(); raiserror('re', 16, 1); end catch end try begin catch select 'outer', error_number(), error_message(); end catch;
go

-- ## edges 534 try-catch-compile-error
begin try select * from nope; end try begin catch select 'caught', error_number(); end catch;
go

-- ## edges 535 try-catch-sev10
begin try raiserror('low', 10, 1); select 'after'; end try begin catch select 'caught'; end catch;
go

-- ## edges 536 error-funcs-outside
select error_number(), error_message(), @@error;
go

-- ## edges 537 at-error-after
select 1/0; select @@error; select @@error;
go

-- ## edges 538 waitfor
waitfor delay '00:00:00.010'; select 1;
go

-- ## edges 539 commit-without-begin
commit;
go

-- ## edges 540 rollback-without-begin
rollback;
go

-- ## edges 541 savepoint
begin tran; save tran s; select @@trancount; rollback tran s; select @@trancount; commit; select @@trancount;
go

-- ## edges 542 nested-rollback
begin tran; begin tran; rollback; select @@trancount;
go

-- ## edges 543 rollback-unknown-savepoint
begin tran; rollback tran nope; select @@trancount; rollback;
go

-- ## edges 544 xact-abort
set xact_abort on; begin tran; select 1/0; select @@trancount, xact_state();
go

-- ## edges 545 xact-state-in-catch
begin tran; begin try select convert(int, 'a'); end try begin catch select xact_state(), @@trancount; end catch; rollback;
go

-- ## edges 546 commit-nested-count
begin tran; begin tran; commit; select @@trancount; commit; select @@trancount;
go

-- ## edges 547 tran-names
begin tran t1; begin tran t2; rollback tran t2;
go

-- ## edges 548 tran-name-too-long
begin tran aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa; rollback;
go

-- ## edges 549 set-options
select @@datefirst, @@language, @@max_precision, @@lock_timeout, @@textsize, @@nestlevel, @@options;
go

-- ## edges 550 sessionproperty
select sessionproperty('ANSI_NULLS'), sessionproperty('QUOTED_IDENTIFIER'), sessionproperty('ARITHABORT'), sessionproperty('NUMERIC_ROUNDABORT'), sessionproperty('bogus');
go

-- ## edges 551 set-datefirst
set datefirst 1; select @@datefirst, datepart(weekday, '2024-01-07'); set datefirst 8;
go

-- ## edges 552 set-language
set language british; select @@language, datename(month, '2024-01-01'), cast('01/02/2024' as datetime); set language us_english;
go

-- ## edges 553 set-language-bad
set language klingon;
go

-- ## edges 554 set-unknown
set bogus_option on;
go

-- ## edges 555 set-rowcount
set rowcount 1; select a from (values(1),(2)) v(a) order by a; set rowcount 0;
go

-- ## edges 556 arithabort-off
set arithabort off; set ansi_warnings off; select 1/0, cast(300 as tinyint);
go

-- ## edges 557 numeric-roundabort
set numeric_roundabort on; select cast(1.25 as decimal(2,1));
go

-- ## edges 558 textsize
set textsize 2; select cast('abcdef' as varchar(max)), cast('abcdef' as varchar(10));
go

-- ## edges 559 dup-column
create table t (a int, a int);
go

-- ## edges 560 empty-table
create table t ();
go

-- ## edges 561 identity-zero-increment
create table t (a int identity(1,0));
go

-- ## edges 562 identity-negative
create table t (a int identity(0,-2), b int); insert t default values; insert t default values; select * from t order by a;
go

-- ## edges 563 identity-on-varchar
create table t (a varchar(10) identity);
go

-- ## edges 564 identity-decimal
create table t (a decimal(5,0) identity(1,1), b int); insert t(b) values (1); select * from t;
go

-- ## edges 565 identity-decimal-scale
create table t (a decimal(5,2) identity);
go

-- ## edges 566 two-identities
create table t (a int identity, b int identity);
go

-- ## edges 567 double-default
create table t (a int default 1 default 2);
go

-- ## edges 568 varchar-zero
create table t (a varchar(0));
go

-- ## edges 569 dotted-table-name
create table [t.1] (a int); insert [t.1] values (1); select * from [t.1];
go

-- ## edges 570 add-not-null-empty
create table t (a int); alter table t add b int not null; select * from t;
go

-- ## edges 571 add-not-null-nonempty
create table t (a int); insert t values (1); alter table t add b int not null;
go

-- ## edges 572 add-not-null-default
create table t (a int); insert t values (1); alter table t add b int not null default 7; select * from t;
go

-- ## edges 573 add-null-default
create table t (a int); insert t values (1); alter table t add b int null default 7; alter table t add c int default 8 with values; select * from t;
go

-- ## edges 574 alter-column-truncate
create table t (a varchar(10)); insert t values ('abcdef'); alter table t alter column a varchar(2);
go

-- ## edges 575 alter-column-int-to-tinyint
create table t (a int); insert t values (300); alter table t alter column a tinyint;
go

-- ## edges 576 temp-dup
create table #t (a int); create table #t (a int);
go

-- ## edges 577 select-into-temp
select * into #x from (select 1 a) s; select * from #x;
go

-- ## edges 578 select-into-empty
select 1 a into #y where 1=0; select * from #y;
go

-- ## edges 579 select-into-no-name
select 1 into #z;
go

-- ## edges 580 select-into-identity
select identity(int, 1, 1) as id, a into #w from (values('x'),('y')) v(a); select * from #w order by id;
go

-- ## edges 581 select-into-identity-carry
create table t (id int identity, v int); insert t values (1); select * into #c from t; insert #c (v) values (2); select * from #c order by id;
go

-- ## edges 582 check-null-passes
create table t (a int check (a > 0)); insert t values (null); select count(*) from t;
go

-- ## edges 583 check-violation-msg
create table t (a int constraint ck_pos check (a > 0)); insert t values (0);
go

-- ## edges 584 unique-nulls
create table t (a int unique); insert t values (null); insert t values (null);
go

-- ## edges 585 computed-div-zero-select
create table t (a int, b as a / 0); insert t (a) values (1); select a from t; select * from t;
go

-- ## edges 586 computed-persisted-div-zero
create table t (a int, b as a / 0 persisted); insert t (a) values (1);
go

-- ## edges 587 computed-insert
create table t (a int, b as a + 1); insert t values (1, 2);
go

-- ## edges 588 drop-if-exists
drop table if exists nope; drop view if exists nope; drop procedure if exists nope; select 'ok';
go

-- ## edges 589 drop-missing
drop table nope;
go

-- ## edges 590 drop-multi
create table a1 (x int); create table a2 (x int); drop table a1, nope, a2;
go

-- ## edges 591 view-no-colname
create view v as select 1;
go

-- ## edges 592 view-order-by
create view v as select 1 a order by a;
go

-- ## edges 593 view-top-order-by
create view v as select top 100 percent a from (values(2),(1)) x(a) order by a;
go
select * from v;
go

-- ## edges 594 view-not-first-in-batch
select 1; create view v as select 1 a;
go

-- ## edges 595 view-select-star-schema-change
create table t (a int); insert t values (1);
go
create view v as select * from t;
go
alter table t add b int;
go
select * from v;
go

-- ## edges 596 function-call-no-schema
create function f() returns int as begin return 1 end;
go
select dbo.f(); select f();
go

-- ## edges 597 function-missing
select dbo.nope();
go

-- ## edges 598 function-side-effect
create table t (a int);
go
create function f() returns int as begin insert t values (1); return 1 end;
go

-- ## edges 599 function-newid
create function f() returns uniqueidentifier as begin return newid() end;
go

-- ## edges 600 function-getdate-ok
create function f() returns int as begin return case when getdate() > '2000-01-01' then 1 else 0 end end;
go
select dbo.f();
go

-- ## edges 601 proc-params
create proc p @a int = 1 as select @a;
go
exec p; exec p 2; exec p @a = 3; exec p default;
go

-- ## edges 602 proc-unknown-param
create proc p @a int = 1 as select @a;
go
exec p @b = 1;
go

-- ## edges 603 proc-too-many-args
create proc p @a int as select @a;
go
exec p 1, 2;
go

-- ## edges 604 proc-missing-arg
create proc p @a int as select @a;
go
exec p;
go

-- ## edges 605 proc-positional-after-named
create proc p @a int, @b int as select @a, @b;
go
exec p @a = 1, 2;
go

-- ## edges 606 proc-output-not-marked
create proc p @a int output as set @a = 5;
go
declare @x int = 1; exec p @x; select @x; exec p @x output; select @x;
go

-- ## edges 607 proc-return-value
create proc p as return 7;
go
declare @r int; exec @r = p; select @r;
go

-- ## edges 608 proc-return-null
create proc p as return null;
go
declare @r int; exec @r = p; select @r;
go

-- ## edges 609 proc-numbered
create proc p;1 as select 1;
go
create proc p;2 as select 2;
go
exec p;2; exec p;
go

-- ## edges 610 exec-string
exec('select 1'); exec('select ' + '2'); execute ('select 3');
go

-- ## edges 611 exec-string-var-scope
declare @x int = 1; exec('select @x');
go

-- ## edges 612 sp-executesql
exec sp_executesql N'select @a', N'@a int', 5; exec sp_executesql N'select @a', N'@a int', @a = 6;
go

-- ## edges 613 sp-executesql-dup
exec sp_executesql N'select @a', N'@a int', @a = 5, @a = 6;
go

-- ## edges 614 sp-executesql-varchar-stmt
exec sp_executesql 'select 1';
go

-- ## edges 615 identity-funcs
create table t (id int identity, v int); insert t default values; insert t default values; select id, scope_identity(), @@identity, ident_current('t'), ident_seed('t'), ident_incr('t') from t order by id;
go

-- ## edges 616 identity-insert
create table t (id int identity, v int); set identity_insert t on; insert t (id, v) values (10, 1); set identity_insert t off; insert t (v) values (2); select * from t order by id;
go

-- ## edges 617 identity-insert-no-col-list
create table t (id int identity, v int); set identity_insert t on; insert t values (10, 1);
go

-- ## edges 618 identity-gap-on-failure
create table t (id int identity, v int check (v > 0)); insert t values (1); insert t values (0); insert t values (2); select * from t order by id;
go

-- ## edges 619 checkident-reseed
create table t (id int identity, v int); insert t values (1); dbcc checkident('t', reseed, 100); insert t values (2); select * from t order by id;
go

-- ## edges 620 checkident-noreseed
create table t (id int identity, v int); insert t values (1); dbcc checkident('t', noreseed);
go

-- ## edges 621 insert-select-empty
create table t (a int); insert t select 1 where 1=0; select @@rowcount;
go

-- ## edges 622 update-same-col-twice
create table t (a int); insert t values (1); update t set a = a + 1, a = 1;
go

-- ## edges 623 update-var-and-col
create table t (a int); insert t values (1),(2); declare @x int = 0; update t set @x = a = a + @x; select * from t order by a; select @x;
go

-- ## edges 624 update-swap
create table t (a int, b int); insert t values (1, 2); update t set a = b, b = a; select * from t;
go

-- ## edges 625 delete-top
create table t (a int); insert t values (1),(2),(3); delete top (2) from t; select count(*) from t;
go

-- ## edges 626 delete-top-order-by
create table t (a int); insert t values (1); delete top (1) from t order by a;
go

-- ## edges 627 insert-default-row
create table t (a int default 5, b int); insert t values (default, 1), (1, default); select * from t order by a;
go

-- ## edges 628 insert-string-into-int
create table t (a int); insert t values ('x');
go

-- ## edges 629 string-truncation-2628
create table t (a varchar(3)); insert t values ('abcd');
go

-- ## edges 630 string-truncation-ansi-warnings-off
set ansi_warnings off; create table t (a varchar(3)); insert t values ('abcd'); select * from t;
go

-- ## edges 631 decimal-into-int
create table t (a int); insert t values (1.9), (-1.9); select * from t order by a;
go

-- ## edges 632 decimal-string-into-int
create table t (a int); insert t values ('1.9');
go

-- ## edges 633 insert-col-count-mismatch
create table t (a int, b int); insert t values (1);
go

-- ## edges 634 insert-too-many
create table t (a int); insert t values (1, 2);
go

-- ## edges 635 insert-values-1001
create table t (a int); declare @s nvarchar(max) = N'insert t values ' + (select string_agg(cast('(' + cast(value as varchar(10)) + ')' as nvarchar(max)), ',') from generate_series(1, 1001)); exec(@s);
go

-- ## edges 636 output-inserted
create table t (id int identity, a int); insert t (a) output inserted.id, inserted.a, $action values (5);
go

-- ## edges 637 output-deleted-in-insert
create table t (a int); insert t output deleted.a values (1);
go

-- ## edges 638 output-into-table-var
create table t (a int); declare @o table (a int); insert t output inserted.a into @o values (1),(2); select * from @o order by a;
go

-- ## edges 639 merge-basic
create table t (id int primary key, v int); insert t values (1, 10);
merge t using (values (1, 11), (2, 20)) s(id, v) on t.id = s.id when matched then update set v = s.v when not matched then insert values (s.id, s.v) output $action, inserted.id, deleted.v;
go

-- ## edges 640 merge-no-semicolon
create table t (id int); merge t using (values(1)) s(id) on t.id = s.id when not matched then insert values (s.id)
go

-- ## edges 641 merge-dup-source
create table t (id int primary key, v int); insert t values (1, 10); merge t using (values (1, 11), (1, 12)) s(id, v) on t.id = s.id when matched then update set v = s.v;
go

-- ## edges 642 truncate-identity-reset
create table t (id int identity, v int); insert t values (1); truncate table t; insert t values (2); select * from t;
go

-- ## edges 643 truncate-fk
create table p (id int primary key); create table c (pid int references p(id)); truncate table p;
go

-- ## edges 644 fk-violation
create table p (id int primary key); create table c (pid int references p(id)); insert c values (1);
go

-- ## edges 645 fk-null-ok
create table p (id int primary key); create table c (pid int references p(id)); insert c values (null); select count(*) from c;
go

-- ## edges 646 fk-cascade
create table p (id int primary key); create table c (pid int references p(id) on delete cascade); insert p values (1); insert c values (1); delete p; select count(*) from c;
go

-- ## edges 647 sequence-same-row
create sequence s start with 1; select next value for s, next value for s; select next value for s;
go

-- ## edges 648 sequence-cycle
create sequence s as tinyint start with 254 maxvalue 255 cycle; select next value for s; select next value for s; select next value for s;
go

-- ## edges 649 sequence-exhausted
create sequence s as tinyint start with 255; select next value for s; select next value for s;
go

-- ## edges 650 rowversion
create table t (a int, rv rowversion); insert t (a) values (1); select count(*) from t where rv is not null; insert t values (2, 0x01);
go

-- ## edges 651 table-hint-nolock-dml
create table t (a int); insert t with (nolock) values (1);
go

-- ## edges 652 json
select json_value('{"a":1}', '$.a'), json_value('{"a":[1]}', '$.a'), json_query('{"a":1}', '$.a'), json_query('{"a":[1]}', '$.a'), isjson('1'), isjson('[]'), isjson('{'), isjson(null);
go

-- ## edges 653 json-bad
select json_value('bad', '$');
go

-- ## edges 654 json-strict
select json_value('{"a":1}', 'strict $.b');
go

-- ## edges 655 json-long-value
select json_value('{"a":"' + replicate('x', 5000) + '"}', '$.a');
go

-- ## edges 656 openjson-types
select [key], value, type from openjson('[1,"a",null,true,{},[],1.5]');
go

-- ## edges 657 openjson-with
select * from openjson('[{"a":1,"b":"x"},{"a":"2"}]') with (a int, b varchar(10), c int '$.c', j nvarchar(max) '$' as json);
go

-- ## edges 658 json-modify
select json_modify('{}', '$.a', 'x'), json_modify('{"a":1}', '$.a', null), json_modify('{"a":1}', 'strict $.a', null), json_modify('{"a":[1]}', 'append $.a', 2);
go

-- ## edges 659 for-json
select 1 a, null b, 'x' [c.d] for json path; select 1 a, null b for json path, include_null_values, without_array_wrapper;
go

-- ## edges 660 for-json-auto
select a from (values(1),(2)) v(a) for json auto;
go

-- ## edges 661 json-object-array
select json_object('a':1, 'b':null), json_object('a':1, 'b':null absent on null), json_array(1, null, 'x'), json_array(1, null null on null);
go

-- ## edges 662 for-xml
select 1 a, 'x&y' b for xml path; select 'a' + 'b' for xml path(''); select 1 a for xml raw, elements; select 1 a for xml auto;
go

-- ## edges 663 xml-parse-bad
select cast('<a>' as xml);
go

-- ## edges 664 xml-value
select cast('<a x="1">t</a>' as xml).value('(/a/@x)[1]', 'int'), cast('<a>t</a>' as xml).value('(/a)[1]', 'varchar(10)'), cast('<a/>' as xml).exist('/a'), cast('<a><b/><b/></a>' as xml).query('count(/a/b)');
go

-- ## edges 665 xml-value-non-singleton
select cast('<a>1</a>' as xml).value('/a', 'int');
go

-- ## edges 666 xml-compare
select 1 where cast('<a/>' as xml) = cast('<a/>' as xml);
go

-- ## edges 667 metadata-funcs
select object_id('sys.objects'), type_name(56), type_id('int'), col_length('sys.objects', 'name'), typeproperty('int', 'precision'), collationproperty('Latin1_General_CI_AS', 'CodePage'), databasepropertyex(db_name(), 'Collation'), serverproperty('Collation');
go

-- ## edges 668 identity-users
select user_name(), suser_sname(), system_user, current_user, session_user, schema_name(), is_member('db_owner'), is_srvrolemember('sysadmin');
go

-- ## edges 669 generate-series
select value from generate_series(1, 10, 3); select value from generate_series(5, 1); select value from generate_series(1.5, 3.0, 0.5);
go

-- ## edges 670 generate-series-zero-step
select * from generate_series(1, 5, 0);
go

-- ## edges 671 greatest-least
select greatest(1, 2.5, null), least('b', 'a', 'c'), greatest(null, null);
go

-- ## edges 672 greatest-mixed
select greatest(1, 'a');
go

-- ## edges 673 is-distinct-from
select case when null is distinct from null then 1 else 0 end, case when 1 is not distinct from null then 1 else 0 end;
go

-- ## edges 674 approx-count
select approx_count_distinct(a) from (values(1),(1),(2)) v(a);
go

-- ## edges 675 checksum
select checksum(1), checksum('a'), checksum('A'), binary_checksum('a'), binary_checksum('A'), checksum(null), checksum(1, 'a');
go

-- ## edges 676 hashbytes
select hashbytes('MD5', 'abc'), hashbytes('SHA2_256', N'abc'), hashbytes('bogus', 'abc');
go

-- ## edges 677 compress
select decompress(compress('abc')), cast(decompress(compress('abc')) as varchar(10));
go

-- ## edges 678 bit-ops
select 5 & 3, 5 | 3, 5 ^ 3, ~5, cast(5 as bit) & 1, 0x0F & 0x3C;
go

-- ## edges 679 bit-ops-binary-binary
select 0x0F & 0x3C;
go

-- ## edges 680 shift
select left_shift(1, 3), right_shift(16, 2), 1 << 4, bit_count(255), get_bit(5, 0), set_bit(0, 3);
go

-- ## edges 681 str-concat-null
select 'a' + null, concat('a', null, 1), concat_ws(',', 'a', null, 'b'), 'x' + cast(null as varchar(5));
go

-- ## edges 682 str-substring-neg
select substring('abcdef', -2, 5), substring('abc', 0, 2), substring('abc', 5, 1);
go

-- ## edges 683 str-replicate-neg
select replicate('ab', -1), replicate('ab', 0), space(-3);
go

-- ## edges 684 str-charindex-start
select charindex('b', 'abcb', 3), charindex('b', 'abcb', -5), charindex('', 'abc');
go

-- ## edges 685 str-stuff-edge
select stuff('abc', 4, 0, 'x'), stuff('abc', 5, 0, 'x'), stuff('abc', 0, 1, 'x');
go

-- ## edges 686 str-format-num
select format(1234.5678, 'N2'), format(0.5, 'P'), format(-3, '000');
go

-- ## edges 687 str-trim-chars
select trim('xy' from 'xyaxy'), ltrim('  a'), rtrim('a  ') + '|';
go

-- ## edges 688 str-string-split-ord
select value, ordinal from string_split('a,b,,c', ',', 1);
go

-- ## edges 689 str-translate
select translate('2*[3+4]/{7-2}', '[]{}', '()()');
go

-- ## edges 690 date-add-overflow
select dateadd(year, 9000, '2000-01-01');
go

-- ## edges 691 date-diff-big
select datediff(second, '1900-01-01', '2100-01-01');
go

-- ## edges 692 date-diff-big2
select datediff_big(millisecond, '1900-01-01', '2100-01-01');
go

-- ## edges 693 date-eomonth
select eomonth('2024-02-10'), eomonth('2024-02-10', 1), eomonth('2024-12-31', -12);
go

-- ## edges 694 date-parts
select datepart(iso_week, '2024-12-30'), datepart(week, '2024-12-30'), datename(weekday, '2024-12-30'), datepart(dw, '2024-12-30');
go

-- ## edges 695 date-trunc
select datetrunc(month, cast('2024-05-17 13:45' as datetime2)), datetrunc(week, cast('2024-05-17' as date));
go

-- ## edges 696 date-bucket
select date_bucket(week, 2, cast('2024-05-17' as date));
go

-- ## edges 697 conv-int-str
select cast('  12  ' as int), cast('1e3' as float), try_cast('12.5' as int);
go

-- ## edges 698 conv-money-str
select cast('$1,234.56' as money), cast('1,234' as money);
go

-- ## edges 699 conv-bit
select cast('true' as bit), cast('yes' as bit);
go

-- ## edges 700 conv-bit2
select cast(5 as bit), cast(-1 as bit), cast('0' as bit);
go

-- ## edges 701 conv-date-style
select convert(varchar(30), cast('2024-05-17 13:45:12.123' as datetime), 121), convert(varchar(10), cast('2024-05-17' as date), 3), convert(varchar(20), cast('13:45' as time), 108);
go

-- ## edges 702 conv-hex
select convert(varbinary(4), '0x1A2B', 1), convert(varchar(10), 0x1A2B, 2), cast(0x41 as varchar(2));
go

-- ## edges 703 conv-decimal-round
select cast(2.5 as int), cast(-2.5 as int), cast(2.567 as decimal(5,2)), round(2.5, 0), round(-2.5, 0);
go

-- ## edges 704 conv-float-str
select cast(0.1 as float), str(123.456, 8, 2), str(1e20);
go

-- ## edges 705 math-edge
select power(2, 0.5), power(2.0, -1), sqrt(-1);
go

-- ## edges 706 math-mod-neg
select -7 % 3, 7 % -3, -7.5 % 2;
go

-- ## edges 707 math-ceiling
select ceiling(-1.5), floor(-1.5), sign(-0.0), round(123.456, -2), round(123.456, 1, 1);
go

-- ## edges 708 agg-string-agg-order
select string_agg(v, ',') within group (order by v desc) from (values ('a'), ('c'), ('b')) t(v);
go

-- ## edges 709 agg-count-distinct-null
select count(distinct v), count(v), count(*) from (values (1), (null), (1), (2)) t(v);
go

-- ## edges 710 agg-avg-int
select avg(v), avg(cast(v as decimal(5,2))), sum(v) / count(v) from (values (1), (2)) t(v);
go

-- ## edges 711 agg-stdev
select stdev(v), var(v), stdevp(v) from (values (1), (2), (3), (4)) t(v);
go

-- ## edges 712 win-lag-default
select v, lag(v, 1, -1) over (order by v), lead(v, 2) over (order by v) from (values (1), (2), (3)) t(v);
go

-- ## edges 713 win-first-last
select v, first_value(v) over (order by v), last_value(v) over (order by v) from (values (1), (2), (3)) t(v);
go

-- ## edges 714 win-rank
select v, rank() over (order by v), dense_rank() over (order by v), ntile(2) over (order by v), percent_rank() over (order by v) from (values (1), (1), (2), (5)) t(v);
go

-- ## edges 715 win-sum-rows
select v, sum(v) over (order by v rows between 1 preceding and current row) from (values (1), (2), (3)) t(v);
go

-- ## edges 716 win-percentile
select distinct percentile_cont(0.5) within group (order by v) over (), percentile_disc(0.5) within group (order by v) over () from (values (1), (2), (3), (4)) t(v);
go

-- ## edges 717 case-types
select case when 1 = 1 then 1 else 'a' end;
go

-- ## edges 718 case-types2
select case when 1 = 0 then 1 else 'a' end;
go

-- ## edges 719 coalesce-types
select coalesce(null, 1, 'a'), isnull(null, 'abc'), isnull(cast(null as char(2)), 'abcdef');
go

-- ## edges 720 nullif
select nullif(1, 1), nullif('a', 'b'), nullif(null, 1);
go

-- ## edges 721 choose
select choose(2, 'a', 'b', 'c'), choose(4, 'a', 'b'), choose(0, 1);
go

-- ## edges 722 iif-types
select iif(1 = 1, 1, 2.5), iif(1 = 1, 'a', null);
go

-- ## edges 723 in-subq-null
select 1 where 1 not in (select v from (values (2), (null)) t(v));
go

-- ## edges 724 exists-empty
select case when exists (select 1 where 1 = 0) then 'y' else 'n' end;
go

-- ## edges 725 between-rev
select 1 where 5 between 10 and 1;
go

-- ## edges 726 like-escape
select 1 where 'a_b' like 'a!_b' escape '!', 2 where 'a%b' like 'a[%]b';
go

-- ## edges 727 like-escape2
select case when 'a_b' like 'a!_b' escape '!' then 1 end, case when 'a%b' like 'a[%]b' then 1 end, case when 'ab' like 'a[^c]' then 1 end;
go

-- ## edges 728 top-percent
select top 50 percent v from (values (1), (2), (3)) t(v) order by v;
go

-- ## edges 729 top-ties
select top 1 with ties v from (values (1), (1), (2)) t(v) order by v;
go

-- ## edges 730 offset-no-order
select v from (values (1)) t(v) offset 0 rows;
go

-- ## edges 731 distinct-order-not-selected
select distinct v from (values (1, 2)) t(v, w) order by w;
go

-- ## edges 732 groupby-having-alias
select v as x, count(*) c from (values (1), (1)) t(v) group by v having c > 1;
go

-- ## edges 733 order-by-alias-expr
select v as x from (values (2), (1)) t(v) order by x + 1;
go

-- ## edges 734 json-value-lax
select json_value('{"a":[1,2]}', '$.a'), json_value('{"a":[1,2]}', 'strict $.a');
go

-- ## edges 735 json-query
select json_query('{"a":[1,2]}', '$.a'), json_query('{"a":1}', '$.a');
go

-- ## edges 736 json-modify
select json_modify('{"a":1}', '$.b', 'x'), json_modify('{"a":1}', 'append $.c', 2), json_modify('{"a":[1]}', 'append $.a', 2);
go

-- ## edges 737 openjson-types
select [key], value, type from openjson('{"a":1,"b":"x","c":null,"d":[1],"e":{},"f":true}');
go

-- ## edges 738 isjson
select isjson('{}'), isjson('[1'), isjson(null), isjson('1', scalar);
go

-- ## edges 739 output-inserted
create table t (id int identity, v int); insert t (v) output inserted.id, inserted.v values (5), (6);
go

-- ## edges 740 update-output
create table t (v int); insert t values (1), (2); update t set v = v * 10 output deleted.v, inserted.v where v > 1;
go

-- ## edges 741 delete-top
create table t (v int); insert t values (1), (2), (3); delete top (2) from t; select count(*) from t;
go

-- ## edges 742 identity-insert
create table t (id int identity, v int); set identity_insert t on; insert t (id, v) values (10, 1); set identity_insert t off; insert t (v) values (2); select id from t order by id;
go

-- ## edges 743 scope-identity
create table t (id int identity(5, 5), v int); insert t (v) values (1); select scope_identity(), @@identity, ident_current('t');
go

-- ## edges 744 rowcount-after-if
declare @x int; select @x = 1 from (values (1), (2)) t(v); select @@rowcount;
go

-- ## edges 745 var-assign-multi
declare @x int = 0; select @x = @x + v from (values (1), (2), (3)) t(v); select @x;
go

-- ## edges 746 string-var-truncate
declare @s varchar(3) = 'abcdef'; select @s, len(@s);
go

-- ## edges 747 nvarchar-len
select len(N'ab  '), datalength(N'ab  '), len(''), datalength('');
go

-- ## edges 748 cte-recursive
with r(n) as (select 1 union all select n + 1 from r where n < 5) select sum(n) from r;
go

-- ## edges 749 cte-recursive-limit
with r(n) as (select 1 union all select n + 1 from r) select count(*) from r option (maxrecursion 10);
go

-- ## edges 750 temp-table-scope
create table #x (a int); insert #x values (1); exec('select count(*) from #x');
go

-- ## edges 751 table-var
declare @t table (a int primary key); insert @t values (2), (1); select * from @t;
go

-- ## edges 752 table-var-dup
declare @t table (a int primary key); insert @t values (1), (1);
go

-- ## edges 753 merge-dup-target
create table t (id int, v int); insert t values (1, 1); merge t using (values (1, 5), (1, 6)) s(id, v) on t.id = s.id when matched then update set v = s.v;
go

-- ## edges 754 pivot-basic
select * from (values ('a', 1), ('b', 2), ('a', 3)) s(k, v) pivot (sum(v) for k in ([a], [b])) p;
go

-- ## edges 755 cross-apply
select t.v, x.w from (values (1), (2)) t(v) cross apply (select t.v * 10 w) x;
go

-- ## edges 756 outer-apply-empty
select t.v, x.w from (values (1)) t(v) outer apply (select 1 w where 1 = 0) x;
go

-- ## edges 757 full-join
select a.v, b.v from (values (1), (2)) a(v) full join (values (2), (3)) b(v) on a.v = b.v order by a.v, b.v;
go

-- ## edges 758 except-dups
select v from (values (1), (1), (2)) t(v) except select 2;
go

-- ## edges 759 intersect-null
select null intersect select null;
go

-- ## edges 760 sysdatetime-types
select sql_variant_property(sysdatetime(), 'BaseType'), sql_variant_property(getdate(), 'BaseType'), sql_variant_property(sysdatetimeoffset(), 'BaseType');
go

-- ## edges 761 newid-type
select sql_variant_property(newid(), 'BaseType'), len(cast(newid() as varchar(50)));
go

-- ## edges 762 checksum
select checksum('abc'), checksum(1), binary_checksum('abc');
go

-- ## edges 763 hashbytes
select hashbytes('SHA2_256', 'abc'), hashbytes('MD5', N'abc');
go

-- ## edges 764 object-id-types
create table t (a int); select object_name(object_id('t')), objectproperty(object_id('t'), 'IsUserTable'), type_name(56), col_length('t', 'a');
go

-- ## edges 765 sys-columns
create table t (a int not null, b varchar(10) null, c as a + 1); select name, is_nullable, is_computed, max_length from sys.columns where object_id = object_id('t') order by column_id;
go

-- ## edges 766 info-schema
create table t (a decimal(5, 2)); select column_name, data_type, numeric_precision, numeric_scale, character_maximum_length from information_schema.columns where table_name = 't';
go

-- ## edges 767 ddl-add-notnull-default
create table t (a int); insert t values (1); alter table t add b int not null default 5; select b from t;
go

-- ## edges 768 ddl-alter-col-shrink
create table t (a varchar(10)); insert t values ('abcdef'); alter table t alter column a varchar(3);
go

-- ## edges 769 ddl-alter-col-type
create table t (a varchar(10)); insert t values ('12'), ('x'); alter table t alter column a int;
go

-- ## edges 770 ddl-drop-col-constraint
create table t (a int, b int default 1); alter table t drop column b;
go

-- ## edges 771 ddl-rename
create table t (a int); exec sp_rename 't.a', 'b', 'COLUMN'; select b from t;
go

-- ## edges 772 ddl-rename-table
create table t (a int); exec sp_rename 't', 't2'; select * from t2;
go

-- ## edges 773 ddl-create-exists
create table t (a int); create table t (b int);
go

-- ## edges 774 ddl-drop-if-exists
drop table if exists nope; drop view if exists nope; drop procedure if exists nope; select 1;
go

-- ## edges 775 ddl-computed-persisted
create table t (a int, b as a * 2 persisted); insert t (a) values (3); select b from t;
go

-- ## edges 776 ddl-computed-insert
create table t (a int, b as a * 2); insert t values (1, 2);
go

-- ## edges 777 ddl-identity-reseed
create table t (id int identity, v int); insert t (v) values (1); dbcc checkident('t', reseed, 100); insert t (v) values (2); select id from t;
go

-- ## edges 778 con-fk-violation
create table p (id int primary key); create table c (pid int references p(id)); insert c values (5);
go

-- ## edges 779 con-default-fn
create table t (a int, d datetime default getdate()); insert t (a) values (1); select case when d is not null then 1 end from t;
go

-- ## edges 780 con-pk-dup-msg
create table t (a int, b int, primary key (a, b)); insert t values (1, 2), (1, 2);
go

-- ## edges 781 tx-rollback-count
begin tran; begin tran; select @@trancount; rollback; select @@trancount;
go

-- ## edges 782 tx-save
create table t (a int); begin tran; insert t values (1); save tran s1; insert t values (2); rollback tran s1; commit; select count(*) from t;
go

-- ## edges 783 tx-xact-abort
set xact_abort on; create table t (a int primary key); begin tran; insert t values (1); insert t values (1); select 'after';
go

-- ## edges 784 tx-xact-state
begin try begin tran; select 1/0; end try begin catch select xact_state(), @@trancount; rollback; end catch;
go

-- ## edges 785 err-raiserror-fmt
raiserror('value %d and %s', 16, 1, 42, 'abc');
go

-- ## edges 786 err-raiserror-low
raiserror('info msg', 10, 1); select 1;
go

-- ## edges 787 err-throw-state
throw 50001, 'custom', 3;
go

-- ## edges 788 err-error-message
begin try select cast('x' as int); end try begin catch select error_number(), error_severity(), error_state(), error_message(); end catch;
go

-- ## edges 789 err-formatmessage
select formatmessage('hello %s %d', 'world', 5);
go

-- ## edges 790 proc-output
create proc p @a int, @b int output as set @b = @a * 2;
go
declare @r int; exec p 5, @r output; select @r;
go

-- ## edges 791 proc-default-param
create proc p @a int = 10 as select @a;
go
exec p; exec p 3; exec p @a = default;
go

-- ## edges 792 func-scalar
create function f (@x int) returns int as begin return @x + 1 end;
go
select dbo.f(1), dbo.f(null);
go

-- ## edges 793 func-tvf
create function f (@n int) returns table as return (select top (@n) v from (values (1), (2), (3)) t(v) order by v);
go
select * from dbo.f(2);
go

-- ## edges 794 func-no-schema
create function f () returns int as begin return 1 end;
go
select f();
go

-- ## edges 795 view-order
create view v as select top 100 percent a from (values (2), (1)) t(a) order by a;
go
select * from v;
go

-- ## edges 796 view-schemabinding-drop
create table t (a int);
go
create view v with schemabinding as select a from dbo.t;
go
drop table t;
go

-- ## edges 797 cursor-basic
declare c cursor for select v from (values (1), (2)) t(v); declare @v int; open c; fetch next from c into @v; select @v, @@fetch_status; close c; deallocate c;
go

-- ## edges 798 cursor-fetch-past
declare c cursor for select 1; open c; fetch next from c; fetch next from c; select @@fetch_status; close c; deallocate c;
go

-- ## edges 799 while-break
declare @i int = 0; while 1 = 1 begin set @i += 1; if @i >= 3 break; end; select @i;
go

-- ## edges 800 goto
declare @i int = 0; lbl: set @i += 1; if @i < 3 goto lbl; select @i;
go

-- ## edges 801 waitfor
waitfor delay '00:00:00.01'; select 1;
go

-- ## edges 802 exec-string
declare @s nvarchar(100) = N'select 1 + 1'; exec (@s);
go

-- ## edges 803 sp-executesql-out
declare @r int; exec sp_executesql N'set @o = 42', N'@o int output', @o = @r output; select @r;
go

-- ## edges 804 catalog-objects
create table t (a int primary key); select type_desc from sys.objects where parent_object_id = object_id('t') or object_id = object_id('t') order by type_desc;
go

-- ## edges 805 catalog-indexes
create table t (a int primary key, b int unique); create index ix on t (b) include (a); select name, type_desc, is_unique, is_primary_key from sys.indexes where object_id = object_id('t') order by index_id;
go

-- ## edges 806 catalog-types
select name, max_length, precision, scale from sys.types where name in ('int', 'decimal', 'nvarchar', 'datetime2') order by name;
go

-- ## edges 807 db-name
select db_name(), schema_name(), user_name(), suser_sname() is not null;
go

-- ## edges 808 serverproperty
select serverproperty('EngineEdition'), serverproperty('ProductMajorVersion'), @@version like 'Microsoft SQL Server%';
go

-- ## edges 809 collation-compare
select case when 'a' = 'A' then 1 else 0 end, case when 'a' = 'A' collate Latin1_General_CS_AS then 1 else 0 end;
go

-- ## edges 810 collation-conflict
create table t (a varchar(10) collate Latin1_General_CS_AS, b varchar(10) collate Latin1_General_CI_AS); select * from t where a = b;
go

-- ## edges 811 trailing-space-eq
select case when 'a' = 'a   ' then 1 else 0 end, len('a   '), datalength('a   ');
go

-- ## edges 812 like-trailing
select case when 'a' like 'a ' then 1 else 0 end, case when 'a ' like 'a' then 1 else 0 end;
go

-- ## edges 813 unicode-varchar
select cast(N'日本' as varchar(10)), cast(N'é' as varchar(5));
go

-- ## edges 814 xml-query
declare @x xml = '<r><a>1</a><a>2</a></r>'; select @x.value('count(/r/a)', 'int'), @x.query('/r/a[2]');
go

-- ## edges 815 xml-nodes
declare @x xml = '<r><a v="1"/><a v="2"/></r>'; select t.c.value('@v', 'int') from @x.nodes('/r/a') t(c);
go

-- ## edges 816 geography-dist
select round(geography::Point(47.65, -122.34, 4326).STDistance(geography::Point(47.66, -122.35, 4326)), 2);
go

-- ## edges 817 hierarchyid
select cast('/1/2/' as hierarchyid).GetLevel(), cast('/1/2/' as hierarchyid).GetAncestor(1).ToString();
go

-- ## edges 818 sequence
create sequence s start with 5 increment by 5; select next value for s, next value for s;
go

-- ## edges 819 synonym
create table t (a int); create synonym syn for t; insert syn values (1); select * from syn;
go

-- ## edges 820 temporal
create table t (id int primary key, v int, vf datetime2 generated always as row start, vt datetime2 generated always as row end, period for system_time (vf, vt)) with (system_versioning = on (history_table = dbo.th)); insert t (id, v) values (1, 1); update t set v = 2; select count(*) from th;
go

-- ## edges 821 output-into
create table t (a int); declare @o table (a int); insert t output inserted.a into @o values (1), (2); select count(*) from @o;
go

-- ## edges 822 merge-output-action
create table t (id int primary key); merge t using (values (1)) s(id) on t.id = s.id when not matched then insert values (s.id) output $action;
go

-- ## edges 823 string-agg-null
select string_agg(v, ',') from (values ('a'), (null), ('b')) t(v);
go

-- ## edges 824 string-agg-empty
select string_agg(v, ',') from (values ('a')) t(v) where 1 = 0;
go

-- ## edges 825 group-rollup
select a, sum(b) from (values (1, 10), (1, 20), (2, 5)) t(a, b) group by rollup (a);
go

-- ## edges 826 group-grouping-sets
select a, b, count(*) from (values (1, 1), (1, 2)) t(a, b) group by grouping sets ((a), (b), ());
go

-- ## edges 827 having-no-group
select count(*) from (values (1)) t(a) having count(*) > 0;
go

-- ## edges 828 subquery-multi-row
select (select v from (values (1), (2)) t(v));
go

-- ## edges 829 scalar-subq-in-set
declare @x int; set @x = (select 1 where 1 = 0); select @x;
go

-- ## edges 830 values-mixed
select * from (values (1, 'a'), (2.5, null)) t(a, b);
go

-- ## edges 831 dto-convert
select cast('2024-05-17 13:45:00 +02:00' as datetimeoffset), switchoffset(cast('2024-05-17 13:45:00 +02:00' as datetimeoffset), '-05:00'), todatetimeoffset(cast('2024-05-17 13:45' as datetime2), 60);
go

-- ## edges 832 dto-at-time-zone
select cast('2024-05-17 13:45' as datetime2) at time zone 'Pacific Standard Time';
go

-- ## edges 833 dt-smalldatetime-round
select cast('2024-05-17 13:45:29.998' as smalldatetime), cast('2024-05-17 13:45:30' as smalldatetime);
go

-- ## edges 834 dt-datetime-ms
select cast('2024-05-17 13:45:00.001' as datetime), cast('2024-05-17 13:45:00.002' as datetime), cast('2024-05-17 13:45:00.005' as datetime);
go

-- ## edges 835 dt-time-prec
select cast('13:45:00.1234567' as time(3)), cast(cast('13:45:00.9999999' as time(7)) as time(0));
go

-- ## edges 836 dt-add-month-end
select dateadd(month, 1, '2024-01-31'), dateadd(month, -1, '2024-03-31'), dateadd(year, 1, '2024-02-29');
go

-- ## edges 837 dt-diff-boundary
select datediff(year, '2023-12-31', '2024-01-01'), datediff(month, '2024-01-31', '2024-02-01'), datediff(day, '2024-01-01 23:59', '2024-01-02 00:01');
go

-- ## edges 838 dt-isdate
select isdate('2024-02-30'), isdate('20240217'), isdate('abc'), isdate('2024-02-17 25:00');
go

-- ## edges 839 dt-format
select format(cast('2024-05-17' as date), 'yyyy/MM/dd'), format(cast('2024-05-17' as date), 'D', 'en-US');
go

-- ## edges 840 money-arith
select cast(10 as money) / 3, cast(1 as money) * 1.5, $1.23456;
go

-- ## edges 841 decimal-div
select 10.0 / 3, 1 / 3.0, cast(1 as decimal(38, 10)) / 3;
go

-- ## edges 842 decimal-mult-prec
select cast(12345.678 as decimal(10, 3)) * cast(98765.4321 as decimal(10, 4));
go

-- ## edges 843 float-render
select cast(1e16 as float), cast(123456789.123 as float), cast(0.1 as real), 1e-7;
go

-- ## edges 844 int-div
select 7 / 2, -7 / 2, 7 % -2, cast(7 as float) / 2;
go

-- ## edges 845 implicit-str-int-cmp
select 1 where '10' > 9, 2 where '10' > '9';
go

-- ## edges 846 implicit-str-int-cmp2
select case when '10' > 9 then 1 end, case when '10' > '9' then 1 end;
go

-- ## edges 847 unicode-compare
select case when N'abc' = 'abc' then 1 end, case when N'ß' = 'ss' then 1 else 0 end;
go

-- ## edges 848 str-nvarchar-max-len
select len(replicate(cast('a' as varchar(max)), 10000)), datalength(replicate('a', 10000));
go

-- ## edges 849 str-upper-lower
select upper(N'straße'), lower(N'İ'), upper('é');
go

-- ## edges 850 str-patindex
select patindex('%[0-9]%', 'abc123'), patindex('%z%', 'abc'), patindex('a%', 'abc');
go

-- ## edges 851 str-soundex
select soundex('Robert'), soundex('Rupert'), difference('Robert', 'Rupert');
go

-- ## edges 852 str-quotename
select quotename('a]b'), quotename('abc', ''''), quotename(replicate('x', 200));
go

-- ## edges 853 str-reverse-unicode
select reverse(N'abc😀');
go

-- ## edges 854 str-char-ascii
select ascii('A'), char(65), unicode(N'€'), nchar(8364), char(300);
go

-- ## edges 855 str-string-escape
select string_escape('a"b\c/', 'json');
go

-- ## edges 856 case-short-circuit
select case when 1 = 1 then 1 else 1/0 end;
go

-- ## edges 857 case-agg-short
select case when 1 = 0 then max(1/0) else 1 end;
go

-- ## edges 858 coalesce-subquery
select coalesce((select 1 where 1 = 0), 2);
go

-- ## edges 859 apply-top
select t.v, x.w from (values (1), (2)) t(v) cross apply (select top 1 w from (values (10), (20)) u(w) where w > t.v * 5 order by w) x;
go

-- ## edges 860 exists-correlated
select v from (values (1), (2), (3)) t(v) where exists (select 1 from (values (2), (3)) u(w) where w = t.v) order by v;
go

-- ## edges 861 not-in-correlated
select v from (values (1), (2)) t(v) where v not in (select w from (values (2), (null)) u(w));
go

-- ## edges 862 any-all
select case when 5 > all (select v from (values (1), (2)) t(v)) then 1 end, case when 5 > any (select v from (values (6), (2)) t(v)) then 1 end;
go

-- ## edges 863 window-running
select v, sum(v) over (order by v rows unbounded preceding), avg(cast(v as float)) over (partition by v % 2) from (values (1), (2), (3), (4)) t(v) order by v;
go

-- ## edges 864 window-range
select v, sum(v) over (order by v range between unbounded preceding and current row) from (values (1), (1), (2)) t(v) order by v;
go

-- ## edges 865 window-count-distinct
select count(distinct v) over () from (values (1)) t(v);
go

-- ## edges 866 window-row-number-no-order
select row_number() over () from (values (1)) t(v);
go

-- ## edges 867 agg-nested
select max(count(*)) from (values (1)) t(v);
go

-- ## edges 868 agg-in-where
select v from (values (1)) t(v) where sum(v) > 0;
go

-- ## edges 869 group-by-expr
select v % 2, count(*) from (values (1), (2), (3)) t(v) group by v % 2 order by v % 2;
go

-- ## edges 870 order-by-ordinal-bad
select v from (values (1)) t(v) order by 2;
go

-- ## edges 871 order-by-const
select v from (values (1)) t(v) order by 'a';
go

-- ## edges 872 order-by-offset-neg
select v from (values (1)) t(v) order by v offset -1 rows;
go

-- ## edges 873 top-order-ties-no-order
select top 1 with ties v from (values (1)) t(v);
go

-- ## edges 874 distinct-top
select distinct top 2 v from (values (1), (1), (2), (3)) t(v) order by v;
go

-- ## edges 875 union-all-order-expr
select 1 a union all select 2 order by a + 1;
go

-- ## edges 876 select-into-identity
select identity(int, 1, 1) as id, v into #t from (values ('a'), ('b')) t(v); select * from #t;
go

-- ## edges 877 insert-exec
create table t (a int); insert t exec ('select 1 union all select 2'); select count(*) from t;
go

-- ## edges 878 insert-default-values
create table t (a int default 5, b int identity); insert t default values; select * from t;
go

-- ## edges 879 update-join
create table t (a int, b int); create table u (a int, c int); insert t values (1, 0); insert u values (1, 9); update t set b = u.c from t join u on t.a = u.a; select b from t;
go

-- ## edges 880 delete-join
create table t (a int); create table u (a int); insert t values (1), (2); insert u values (1); delete t from t join u on t.a = u.a; select a from t;
go

-- ## edges 881 update-multi-match
create table t (a int, b int); create table u (a int, c int); insert t values (1, 0); insert u values (1, 5), (1, 6); update t set b = u.c from t join u on t.a = u.a; select b from t;
go

-- ## edges 882 var-select-no-rows
declare @x int = 5; select @x = v from (values (1)) t(v) where 1 = 0; select @x;
go

-- ## edges 883 var-table-scope
declare @t table (a int); insert @t values (1); begin tran; insert @t values (2); rollback; select count(*) from @t;
go

-- ## edges 884 nested-tran-commit
begin tran; begin tran; commit; select @@trancount; rollback;
go

-- ## edges 885 print-number
print 1 + 1; print cast(null as varchar(10)); print N'π';
go

-- ## edges 886 nocount
set nocount on; create table t (a int); insert t values (1); select @@rowcount;
go

-- ## edges 887 rowcount-set
set rowcount 1; select v from (values (1), (2)) t(v); set rowcount 0;
go

-- ## edges 888 datefirst
set datefirst 1; select datepart(weekday, '2024-05-19'), @@datefirst;
go

-- ## edges 889 language
set language british; select cast('17/05/2024' as datetime), @@language; set language us_english;
go

-- ## edges 890 dateformat
set dateformat dmy; select cast('17/05/2024' as datetime);
go

-- ## edges 891 ansi-nulls-off
set ansi_nulls off; select 1 where null = null;
go

-- ## edges 892 quoted-identifier-off
set quoted_identifier off; select "abc";
go
