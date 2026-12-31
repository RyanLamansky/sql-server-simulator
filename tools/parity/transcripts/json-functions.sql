-- ## json-functions 1 cast_00
declare @r nvarchar(max); begin try set @r = cast(cast(N'{}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 2 len_00
begin try select datalength(cast(N'{}' as json)) dl, isjson(N'{}') ij, json_value(cast(N'{}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 3 cast_01
declare @r nvarchar(max); begin try set @r = cast(cast(N'[]' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 4 len_01
begin try select datalength(cast(N'[]' as json)) dl, isjson(N'[]') ij, json_value(cast(N'[]' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 5 cast_02
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"a":1}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 6 len_02
begin try select datalength(cast(N'{"a":1}' as json)) dl, isjson(N'{"a":1}') ij, json_value(cast(N'{"a":1}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 7 cast_03
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"a":1,"a":2}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 8 len_03
begin try select datalength(cast(N'{"a":1,"a":2}' as json)) dl, isjson(N'{"a":1,"a":2}') ij, json_value(cast(N'{"a":1,"a":2}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 9 cast_04
declare @r nvarchar(max); begin try set @r = cast(cast(N'{ "b" : [1, 2.50, true, null, "x"] }' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 10 len_04
begin try select datalength(cast(N'{ "b" : [1, 2.50, true, null, "x"] }' as json)) dl, isjson(N'{ "b" : [1, 2.50, true, null, "x"] }') ij, json_value(cast(N'{ "b" : [1, 2.50, true, null, "x"] }' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 11 cast_05
declare @r nvarchar(max); begin try set @r = cast(cast(N'[1,[2,[3]]]' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 12 len_05
begin try select datalength(cast(N'[1,[2,[3]]]' as json)) dl, isjson(N'[1,[2,[3]]]') ij, json_value(cast(N'[1,[2,[3]]]' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 13 cast_06
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"n":1e3}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 14 len_06
begin try select datalength(cast(N'{"n":1e3}' as json)) dl, isjson(N'{"n":1e3}') ij, json_value(cast(N'{"n":1e3}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 15 cast_07
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"n":-0.0}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 16 len_07
begin try select datalength(cast(N'{"n":-0.0}' as json)) dl, isjson(N'{"n":-0.0}') ij, json_value(cast(N'{"n":-0.0}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 17 cast_08
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"s":"\u00e9\n"}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 18 len_08
begin try select datalength(cast(N'{"s":"\u00e9\n"}' as json)) dl, isjson(N'{"s":"\u00e9\n"}') ij, json_value(cast(N'{"s":"\u00e9\n"}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 19 cast_09
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"o":{"p":{"q":1}}}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 20 len_09
begin try select datalength(cast(N'{"o":{"p":{"q":1}}}' as json)) dl, isjson(N'{"o":{"p":{"q":1}}}') ij, json_value(cast(N'{"o":{"p":{"q":1}}}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 21 cast_10
declare @r nvarchar(max); begin try set @r = cast(cast(N'"str"' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 22 len_10
begin try select datalength(cast(N'"str"' as json)) dl, isjson(N'"str"') ij, json_value(cast(N'"str"' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 23 cast_11
declare @r nvarchar(max); begin try set @r = cast(cast(N'123' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 24 len_11
begin try select datalength(cast(N'123' as json)) dl, isjson(N'123') ij, json_value(cast(N'123' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 25 cast_12
declare @r nvarchar(max); begin try set @r = cast(cast(N'null' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 26 len_12
begin try select datalength(cast(N'null' as json)) dl, isjson(N'null') ij, json_value(cast(N'null' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 27 cast_13
declare @r nvarchar(max); begin try set @r = cast(cast(N'true' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 28 len_13
begin try select datalength(cast(N'true' as json)) dl, isjson(N'true') ij, json_value(cast(N'true' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 29 cast_14
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"a":}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 30 len_14
begin try select datalength(cast(N'{"a":}' as json)) dl, isjson(N'{"a":}') ij, json_value(cast(N'{"a":}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 31 cast_15
declare @r nvarchar(max); begin try set @r = cast(cast(N'[1,]' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 32 len_15
begin try select datalength(cast(N'[1,]' as json)) dl, isjson(N'[1,]') ij, json_value(cast(N'[1,]' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 33 cast_16
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"x":1' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 34 len_16
begin try select datalength(cast(N'{"x":1' as json)) dl, isjson(N'{"x":1') ij, json_value(cast(N'{"x":1' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 35 cast_17
declare @r nvarchar(max); begin try set @r = cast(cast(N'' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 36 len_17
begin try select datalength(cast(N'' as json)) dl, isjson(N'') ij, json_value(cast(N'' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 37 cast_18
declare @r nvarchar(max); begin try set @r = cast(cast(N' ' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 38 len_18
begin try select datalength(cast(N' ' as json)) dl, isjson(N' ') ij, json_value(cast(N' ' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 39 cast_19
declare @r nvarchar(max); begin try set @r = cast(cast(N'{"big":12345678901234567890123}' as json) as nvarchar(max)) end try begin catch set @r = concat('E', error_number(), ': ', error_message()) end catch; select @r r;
go

-- ## json-functions 40 len_19
begin try select datalength(cast(N'{"big":12345678901234567890123}' as json)) dl, isjson(N'{"big":12345678901234567890123}') ij, json_value(cast(N'{"big":12345678901234567890123}' as json), '$.a') jv end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 41 col_store
create table t (id int primary key, j json); insert t values (1, N'{"a":[1,2]}'), (2, N'[ 1 , 2 ]'), (3, null); select id, cast(j as nvarchar(max)) j, datalength(j) dl from t order by id;
go

-- ## json-functions 42 col_invalid
create table t (id int primary key, j json); begin try insert t values (1, N'{bad') end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 43 compare
declare @a json = N'{"a":1}'; begin try select case when @a = @a then 1 end end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 44 order_by
create table t (j json); insert t values (N'1'), (N'2'); begin try select * from t order by j end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 45 group_by
create table t (j json); insert t values (N'1'); begin try select count(*) from t group by j end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 46 distinct
create table t (j json); insert t values (N'1'); begin try select distinct j from t end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 47 to_varchar
declare @j json = N'{"é":"ü"}'; select cast(@j as varchar(100)) v, cast(@j as nvarchar(100)) n, cast(@j as varbinary(100)) b;
go

-- ## json-functions 48 from_varbinary
begin try select cast(cast(0x7B7D as varbinary(10)) as json) end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 49 sql_variant
begin try declare @v sql_variant = cast(N'1' as json) end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 50 concat
declare @j json = N'{"a":1}'; begin try select @j + N'x' end try begin catch select error_number(), error_message() end catch;
go

-- ## json-functions 51 isnull
declare @j json; select cast(isnull(@j, N'[]') as nvarchar(10)) v;
go

-- ## json-functions 52 coalesce
declare @j json = N'[1]'; select cast(coalesce(@j, N'{}') as nvarchar(10)) v, sql_variant_property(cast(coalesce(@j, N'{}') as nvarchar(10)), 'BaseType') bt;
go

-- ## json-functions 53 modify
declare @j json = N'{"a":1}'; set @j.modify('$.a', 5); set @j.modify('$.b', 'x'); select cast(@j as nvarchar(max)) v;
go

-- ## json-functions 54 modify_append
declare @j json = N'{"a":[1]}'; set @j.modify('append $.a', 2); select cast(@j as nvarchar(max)) v;
go

-- ## json-functions 55 modify_strict
declare @j json = N'{"a":1}'; begin try set @j.modify('strict $.b', 5) end try begin catch select error_number(), error_message() end catch; select cast(@j as nvarchar(max)) v;
go

-- ## json-functions 56 json_value_returning
declare @j json = N'{"a":"12","d":"2024-01-02"}'; select json_value(@j, '$.a' returning int) i, json_value(@j, '$.d' returning date) d;
go

-- ## json-functions 57 json_query
declare @j json = N'{"a":[1,{"b":2}]}'; select json_query(@j, '$.a') q, json_query(@j, '$.a[1]') q1;
go

-- ## json-functions 58 json_contains
declare @j json = N'{"a":[1,2,3],"b":"x"}'; select json_contains(@j, 2, '$.a[*]') c1, json_contains(@j, 'x', '$.b') c2, json_contains(@j, 9, '$.a[*]') c3;
go

-- ## json-functions 59 json_path_exists
declare @j json = N'{"a":{"b":null}}'; select json_path_exists(@j, '$.a.b') e1, json_path_exists(@j, '$.a.c') e2;
go

-- ## json-functions 60 json_object
select json_object('a': 1, 'b': null, 'c': N'x') o1, json_object('a': 1, 'b': null absent on null) o2, json_object() o3;
go

-- ## json-functions 61 json_array
select json_array(1, null, N'x', cast(1.5 as decimal(5,2))) a1, json_array(1, null null on null) a2, json_array() a3;
go

-- ## json-functions 62 json_object_nested
select json_object('a': json_array(1, 2), 'b': json_object('c': 3)) o;
go

-- ## json-functions 63 json_objectagg
create table t (k varchar(5), v int); insert t values ('a', 1), ('b', 2); select json_objectagg(k: v) o from t;
go

-- ## json-functions 64 json_arrayagg
create table t (v int); insert t values (3), (1), (2); select json_arrayagg(v order by v) a, json_arrayagg(v) b from t;
go

-- ## json-functions 65 json_arrayagg_null
create table t (v int); insert t values (1), (null); select json_arrayagg(v) a, json_arrayagg(v null on null) b from t;
go

-- ## json-functions 66 json_object_types
select json_object('d': cast('2024-01-02' as date), 'dt': cast('2024-01-02T03:04:05.123' as datetime2(3)), 'b': cast(1 as bit), 'g': cast('6F9619FF-8B86-D011-B42D-00C04FC964FF' as uniqueidentifier), 'bin': 0x0102) o;
go

-- ## json-functions 67 openjson_json
declare @j json = N'[{"a":1},{"a":2}]'; select * from openjson(@j) with (a int);
go

-- ## json-functions 68 for_json_json_col
create table t (id int, j json); insert t values (1, N'{"x":1}'); select id, j from t for json path;
go

-- ## json-functions 69 json_modify_on_json
declare @j json = N'{"a":1}'; select json_modify(@j, '$.a', 2) m, sql_variant_property(json_modify(cast(@j as nvarchar(max)), '$.a', 2), 'BaseType') bt;
go

-- ## json-functions 70 isjson_types
select isjson(N'1', value) v, isjson(N'1', scalar) s, isjson(N'{}', object) o, isjson(N'[]', array) a, isjson(N'[]', object) ao;
go

-- ## json-functions 71 json_col_catalog
create table t (j json); select c.name, t2.name tn, c.max_length, c.system_type_id from sys.columns c join sys.types t2 on t2.user_type_id = c.user_type_id where c.object_id = object_id('t');
go

-- ## json-functions 72 json_index
create table t (id int primary key, j json); begin try create json index ix on t (j) for ('$.a') end try begin catch select error_number(), error_message() end catch; select name, type_desc from sys.indexes where object_id = object_id('t') order by index_id;
go

-- ## json-functions 73 json_param_len
declare @j json = replicate(cast(N'1' as nvarchar(max)), 10); select datalength(@j) dl;
go
