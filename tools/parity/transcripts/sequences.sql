-- ## sequences 1 default
create sequence s
go
select next value for s a, next value for s b; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 2 tinyint_cycle
create sequence s as tinyint start with 254 increment by 1 cycle
go
select next value for s; select next value for s; select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 3 exhaust
create sequence s as tinyint start with 255
go
select next value for s; select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 4 negative
create sequence s start with -1 increment by -5 minvalue -20 maxvalue 0 cycle
go
select next value for s from (values (1),(2),(3),(4),(5),(6)) v(x); select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 5 decimal
create sequence s as decimal(5, 0) start with 99998
go
select next value for s; select next value for s; select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 6 decimal_scale
create sequence s as decimal(5, 2)
go

-- ## sequences 7 bad_type
create sequence s as varchar(10)
go

-- ## sequences 8 start_out
create sequence s as tinyint start with 300
go

-- ## sequences 9 min_gt_max
create sequence s minvalue 10 maxvalue 5
go

-- ## sequences 10 inc_zero
create sequence s increment by 0
go

-- ## sequences 11 start_below_min
create sequence s start with 1 minvalue 5
go

-- ## sequences 12 restart
create sequence s start with 10
go
select next value for s; alter sequence s restart with 3; select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 13 restart_default
create sequence s start with 10
go
select next value for s; alter sequence s restart; select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 14 alter_inc
create sequence s
go
select next value for s; alter sequence s increment by 10; select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 15 in_default
create sequence s start with 100
go
create table t (id int default next value for s, v int); insert t (v) values (1), (2); select * from t order by id
go

-- ## sequences 16 in_where
create sequence s
go
select 1 where next value for s > 0
go

-- ## sequences 17 in_case
create sequence s
go
select case when 1 = 1 then next value for s end
go

-- ## sequences 18 in_union
create sequence s
go
select next value for s union select 1
go

-- ## sequences 19 in_distinct
create sequence s
go
select distinct next value for s from (values (1), (2)) v(x)
go

-- ## sequences 20 in_top
create sequence s
go
select top 1 next value for s from (values (1), (2)) v(x)
go

-- ## sequences 21 over_order
create sequence s
go
select x, next value for s over (order by x desc) n from (values (1), (2), (3)) v(x) order by x
go

-- ## sequences 22 get_range
create sequence s start with 5 increment by 2
go
declare @f sql_variant, @l sql_variant, @c int; exec sp_sequence_get_range @sequence_name = N's', @range_size = 3, @range_first_value = @f output, @range_last_value = @l output, @range_cycle_count = @c output; select cast(@f as int) f, cast(@l as int) l, @c c; select next value for s
go

-- ## sequences 23 rollback
create sequence s
go
begin tran; select next value for s; rollback; select next value for s
go

-- ## sequences 24 drop_in_use
create sequence s
go
create table t (id int default next value for s)
go
drop sequence s
go

-- ## sequences 25 cache
create sequence s cache 5
go
select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 26 no_cache_val
create sequence s no cache
go
select next value for s; select name, type_name(system_type_id) t, cast(start_value as varchar) s, cast(increment as varchar) i, cast(minimum_value as varchar) mn, cast(maximum_value as varchar) mx, is_cycling, is_cached, cache_size, cast(current_value as varchar) cv, is_exhausted from sys.sequences order by name
go

-- ## sequences 27 bigint_max
create sequence s as bigint start with 9223372036854775806
go
select next value for s; select next value for s; select next value for s
go
-- ## sequences 28 a default after a CHECK
create sequence s1 start with 1
go
create function f2(@a int) returns bit as begin return 1 end
go
create function f1() returns int as begin return 1 end
go
create table a1 (d int default next value for s1)
go
create table a2 (b int check (b > 0), d int default (next value for dbo.s1))
go
create table a3 (a int, c as a + 1, d int default (next value for dbo.s1))
go
create table a4 (b int check (dbo.f2(b) = 1), d int default (next value for dbo.s1))
go
create table a5 (a int, c as dbo.f2(a), d int default (next value for dbo.s1))
go
create table a6 (a int default dbo.f1(), d int default (next value for dbo.s1))
go
create table a7 (d int default (next value for dbo.s1), b int check (b > 0))
go
create table a8 (d int default (next value for dbo.s1), a int, c as a + 1)
go
create table a9 (a int default 5, d int default (next value for dbo.s1), e int default (next value for dbo.s1))
go
create table b1 (b int, d int default (next value for dbo.s1), check (b > 0))
go
create table b2 (b int, check (b > 0), d int default (next value for dbo.s1))
go
create table b3 (b int constraint ckb check (b > 0) default (next value for dbo.s1))
go
create table b4 (b int default (next value for dbo.s1) check (b > 0))
go
create table b6 (a int); alter table b6 add b as a + 1, d int default (next value for dbo.s1)
go
create table b7 (a int); alter table b7 add constraint ck7 check (a > 0), constraint df7 default (next value for dbo.s1) for a
go
create table b8 (a int, index ix (a) where a > 0, d int default (next value for dbo.s1))
go
create table b9 (a int check (a > 0)); alter table b9 add d int default (next value for dbo.s1)
go
select name from sys.tables order by name
go
