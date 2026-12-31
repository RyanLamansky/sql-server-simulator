-- ## new-scalars 1 e00
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(''abc123'', ''[0-9]+''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 2 e01
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(''ABC'', ''abc'', ''i''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 3 e02
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(''a
b'', ''^b'', ''m''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 4 e03
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(null, ''a''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 5 e04
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_replace(''a1b22c333'', ''[0-9]+'', ''#''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 6 e05
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_replace(''a1b22c333'', ''[0-9]+'', ''#'', 1, 2))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 7 e06
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_replace(''abc'', ''(b)'', ''[\1]''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 8 e07
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_substr(''a1b22c333'', ''[0-9]+'', 1, 3))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 9 e08
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_substr(''abc'', ''z''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 10 e09
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_instr(''a1b22c333'', ''[0-9]+'', 1, 2))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 11 e10
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_instr(''a1b22c333'', ''[0-9]+'', 1, 2, 1))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 12 e11
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_count(''banana'', ''an''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 13 e12
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_count(''banana'', ''A'', 1, ''i''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 14 e13
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(''x'', ''(''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 15 e14
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(''aaa'', ''a{2,1}''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 16 e15
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_replace(''héllo'', ''\w'', ''*''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 17 e16
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_like(''abc'', ''\d'', ''x''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 18 e17
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_substr(''foo@bar.com'', ''@(.*)'', 1, 1, '''', 1))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 19 e18
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), regexp_replace(''abc'', '''', ''-''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 20 e19
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), unistr(N''\00e9t\00e9''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 21 e20
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), unistr(N''\+01F600''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 22 e21
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), unistr(N''x\\y''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 23 e22
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), unistr(N''\zz''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 24 e23
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), base64_encode(0x48656C6C6F))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 25 e24
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), base64_decode(''SGVsbG8=''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 26 e25
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), base64_encode(0x00, 1))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 27 e26
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), base64_decode(''!!''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 28 e27
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), edit_distance(''kitten'', ''sitting''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 29 e28
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), edit_distance_similarity(''kitten'', ''sitting''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 30 e29
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), jaro_winkler_distance(''martha'', ''marhta''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 31 e30
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), jaro_winkler_similarity(''martha'', ''marhta''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 32 e31
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), substring(''abc'', 2))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 33 e32
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), ''a'' || ''b'')', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 34 e33
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), concat_ws(''|'', ''a'', null, ''c''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 35 e34
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), trim(''x'' from ''xxaxx''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 36 e35
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), ltrim(''xxa'', ''x''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 37 e36
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), rtrim(''axx'', ''x''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 38 e37
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), string_agg(null, '',''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 39 e38
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), current_date)', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 40 e39
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), datediff_big(nanosecond, ''2024-01-01'', ''2024-01-02''))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 41 e40
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), date_bucket(week, 1, cast(''2024-01-10'' as date)))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 42 e41
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), date_bucket(month, 3, cast(''2024-05-10'' as date), cast(''2024-01-01'' as date)))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 43 e42
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), datetrunc(quarter, cast(''2024-05-10'' as date)))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 44 e43
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), datetrunc(iso_week, cast(''2024-05-10'' as datetime2)))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 45 e44
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), datetrunc(millisecond, cast(''2024-05-10'' as date)))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 46 e45
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), greatest(1, 2.5, null))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 47 e46
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), least(''b'', ''a'', null))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 48 e47
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), greatest(cast(1 as int), cast(2 as bigint)))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 49 e48
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), least(null, null))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 50 e49
select case when 1 is distinct from null then 1 else 0 end a, case when null is not distinct from null then 1 else 0 end b;
go

-- ## new-scalars 51 e50
declare @r nvarchar(4000); begin try exec sp_executesql N'select @o = convert(nvarchar(4000), power(cast(2 as decimal(5,2)), 3))', N'@o nvarchar(4000) output', @r output; select @r r end try begin catch select concat('E', error_number(), ' s', error_state(), ': ', error_message()) r end catch;
go

-- ## new-scalars 52 product_agg
create table t (v decimal(5,2)); insert t values (1.5), (2), (null), (3); select product(v) p, product(distinct v) pd from t;
go

-- ## new-scalars 53 product_int
create table t (v int); insert t values (100000), (100000); begin try select product(v) from t end try begin catch select error_number(), error_message() end catch;
go

-- ## new-scalars 54 regexp_split
select * from regexp_split_to_table('a1b22c', '[0-9]+');
go

-- ## new-scalars 55 regexp_matches
select * from regexp_matches('a1b22c333', '([a-z])([0-9]+)');
go

-- ## new-scalars 56 string_split_ord
select value, ordinal from string_split('a,b,,c', ',', 1);
go

-- ## new-scalars 57 approx_pct
create table t (v int); insert t select value from generate_series(1, 100); select approx_percentile_cont(0.5) within group (order by v) c, approx_percentile_disc(0.5) within group (order by v) d from t;
go

-- ## new-scalars 58 generate_series_step
select value from generate_series(10, 1, -3);
go

-- ## new-scalars 59 generate_series_dec
select value from generate_series(0.0, 1.0, 0.25);
go

-- ## new-scalars 60 json_object_regexp
select json_object('m': regexp_substr('x9', '[0-9]')) j;
go

-- ## new-scalars 61 regexp_in_check
create table t (s varchar(10) check (regexp_like(s, '^[a-z]+$'))); begin try insert t values ('A1') end try begin catch select error_number(), error_message() end catch;
go

-- ## new-scalars 62 regexp_index_where
create table t (id int primary key, s varchar(10)); insert t values (1, 'ab1'), (2, 'cd'); select id from t where regexp_like(s, '\d') order by id;
go

-- ## new-scalars 63 regexp_collation_ci
select case when regexp_like('ABC' collate Latin1_General_CI_AS, 'abc') then 1 else 0 end ci;
go
