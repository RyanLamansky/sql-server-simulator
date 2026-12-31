-- ## window-grouping 1 q00
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, v, sum(v) over (partition by g order by k) s from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 2 q01
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, v, sum(v) over (partition by g order by k rows between unbounded preceding and current row) s from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 3 q02
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, v, avg(v) over (partition by g order by k range between 1 preceding and current row) s from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 4 q03
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, count(*) over (partition by g order by k rows between 1 preceding and 1 following) c from t order by g, k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 5 q04
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, lag(v, 1, -1) over (partition by g order by k) l, lead(v, 2) over (order by g, k) ld from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 6 q05
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, first_value(v) over (partition by g order by k) f, last_value(v) over (partition by g order by k) l from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 7 q06
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, first_value(v) ignore nulls over (partition by g order by k rows between unbounded preceding and unbounded following) f from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 8 q07
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, row_number() over (order by k) rn, rank() over (order by k) r, dense_rank() over (order by k) dr, ntile(4) over (order by k) nt from t order by k, g, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 9 q08
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, percent_rank() over (partition by g order by k) pr, cume_dist() over (partition by g order by k) cd from t order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 10 q09
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, percentile_cont(0.5) within group (order by v) over (partition by g) pc, percentile_disc(0.5) within group (order by v) over (partition by g) pd from t order by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 11 q10
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, v, sum(v) over w s from t window w as (partition by g order by k) order by g, k, v; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 12 q11
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, row_number() over (order by (select null)) rn from t order by rn; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 13 q12
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k from t where row_number() over (order by k) = 1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 14 q13
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, sum(k) over (partition by g) s from t group by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 15 q14
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, sum(sum(k)) over () s from t group by g order by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 16 q15
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, count(distinct k) over (partition by g) c from t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 17 q16
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, sum(v) over (order by k rows between current row and 1 preceding) s from t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 18 q17
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, sum(v) over (order by k range between 1 preceding and 1 following) s from t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 19 q18
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, ntile(0) over (order by k) n from t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 20 q19
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, lag(v, -1) over (order by k) l from t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 21 q20
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, sum(v) s, grouping(g) gg, grouping(k) gk, grouping_id(g, k) gi from t group by rollup (g, k) order by g, k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 22 q21
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, count(*) c from t group by cube (g, k) order by g, k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 23 q22
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, count(*) c from t group by grouping sets ((g), (k), ()) order by g, k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 24 q23
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, count(*) c from t group by grouping sets (g, rollup (k)) order by g, k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 25 q24
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, count(*) c from t group by all g order by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 26 q25
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, count(*) c from t group by g with rollup order by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 27 q26
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, count(*) c from t group by g, k with cube order by g, k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 28 q27
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select grouping(k) from t group by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 29 q28
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, count(*) from t group by g having grouping(g) = 0; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 30 q29
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k, sum(v) from t group by rollup (g), cube (k) order by 1, 2; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 31 q30
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select string_agg(k, ',') within group (order by k desc) s, g from t group by g order by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 32 q31
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select approx_percentile_cont(0.5) within group (order by v) a from t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 33 q32
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, count(*) over (partition by g) c, count(*) c2 from t group by g, k order by g; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 34 q33
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select top 2 with ties g, k from t order by k; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 35 q34
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k from t order by k offset 1 rows fetch next 2 rows only; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 36 q35
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k from t order by k offset -1 rows; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## window-grouping 37 q36
create table t (g varchar(2), k int, v decimal(6, 2)); insert t values ('a', 1, 1.5), ('a', 2, null), ('a', 3, 3), ('b', 1, 10), ('b', 1, 20), (null, 9, 9)
go
begin try select g, k from t order by k offset 1 rows fetch next 0 rows only; end try begin catch select error_number() en, error_message() em; end catch;
go
