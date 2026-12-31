-- ## window-frames 1 zzwf_sum_rows
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (partition by g order by id rows between 1 preceding and current row) s from w order by id;
go

-- ## window-frames 2 zzwf_sum_rows_following
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (partition by g order by id rows between current row and 2 following) s from w order by id;
go

-- ## window-frames 3 zzwf_sum_range_default
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (partition by g order by v) s from w order by id;
go

-- ## window-frames 4 zzwf_sum_range_ties
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(d) over (order by dt) s from w order by id;
go

-- ## window-frames 5 zzwf_avg_decimal
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, avg(d) over (partition by g) a from w order by id;
go

-- ## window-frames 6 zzwf_avg_int
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, avg(v) over (partition by g) a from w order by id;
go

-- ## window-frames 7 zzwf_count_star_frame
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, count(*) over (order by id rows between unbounded preceding and 1 preceding) c from w order by id;
go

-- ## window-frames 8 zzwf_min_max_frame
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, min(s) over (order by id rows between 2 preceding and 2 following) mn, max(s) over (order by id rows between 2 preceding and 2 following) mx from w order by id;
go

-- ## window-frames 9 zzwf_stdev_frame
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, stdev(f) over (order by id rows between 2 preceding and current row) sd from w order by id;
go

-- ## window-frames 10 zzwf_var_partition
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, var(d) over (partition by g) va, varp(d) over (partition by g) vp from w order by id;
go

-- ## window-frames 11 zzwf_count_distinct_over
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, count(distinct v) over (partition by g) c from w;
go

-- ## window-frames 12 zzwf_range_offset
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id range between 1 preceding and current row) s from w;
go

-- ## window-frames 13 zzwf_rows_without_order
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (rows between 1 preceding and current row) s from w;
go

-- ## window-frames 14 zzwf_frame_reversed
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id rows between current row and 1 preceding) s from w;
go

-- ## window-frames 15 zzwf_frame_following_start
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id rows between 1 following and 3 following) s from w order by id;
go

-- ## window-frames 16 zzwf_frame_unbounded_both
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id rows between unbounded preceding and unbounded following) s from w order by id;
go

-- ## window-frames 17 zzwf_frame_neg_offset
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id rows between -1 preceding and current row) s from w;
go

-- ## window-frames 18 zzwf_frame_var_offset
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
declare @n int = 2; select id, sum(v) over (order by id rows between @n preceding and current row) s from w order by id;
go

-- ## window-frames 19 zzwf_string_agg_over
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, string_agg(s, ',') over (partition by g) x from w;
go

-- ## window-frames 20 zzwf_rank_family
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, row_number() over (order by v, id) rn, rank() over (order by v) rk, dense_rank() over (order by v) dr from w order by id;
go

-- ## window-frames 21 zzwf_ntile
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, ntile(3) over (order by id) n3, ntile(10) over (order by id) n10 from w order by id;
go

-- ## window-frames 22 zzwf_ntile_zero
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, ntile(0) over (order by id) n from w;
go

-- ## window-frames 23 zzwf_ntile_null
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, ntile(null) over (order by id) n from w;
go

-- ## window-frames 24 zzwf_ntile_var
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
declare @n int = 2; select id, ntile(@n) over (partition by g order by id) n from w order by id;
go

-- ## window-frames 25 zzwf_ntile_expr
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, ntile(v) over (order by id) n from w;
go

-- ## window-frames 26 zzwf_rank_no_order
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, rank() over (partition by g) r from w;
go

-- ## window-frames 27 zzwf_row_number_order_const
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, row_number() over (order by (select null)) rn from w order by id;
go

-- ## window-frames 28 zzwf_row_number_frame
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, row_number() over (order by id rows unbounded preceding) rn from w;
go

-- ## window-frames 29 zzwf_percent_rank
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, percent_rank() over (partition by g order by v) pr, cume_dist() over (partition by g order by v) cd from w order by id;
go

-- ## window-frames 30 zzwf_percentile_cont
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select distinct g, percentile_cont(0.5) within group (order by d) over (partition by g) pc, percentile_disc(0.5) within group (order by d) over (partition by g) pd from w order by g;
go

-- ## window-frames 31 zzwf_percentile_cont_desc
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select distinct g, percentile_cont(0.25) within group (order by v desc) over (partition by g) pc from w order by g;
go

-- ## window-frames 32 zzwf_percentile_out_of_range
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select percentile_cont(1.5) within group (order by v) over () from w;
go

-- ## window-frames 33 zzwf_percentile_order_by_over
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select percentile_cont(0.5) within group (order by v) over (order by id) from w;
go

-- ## window-frames 34 zzwf_percentile_type
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select top (1) sql_variant_property(percentile_cont(0.5) within group (order by v) over (), 'BaseType') t, sql_variant_property(percentile_disc(0.5) within group (order by d) over (), 'BaseType') t2 from w;
go

-- ## window-frames 35 zzwf_lag_lead
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v) over (order by id) lg, lead(v, 2) over (order by id) ld from w order by id;
go

-- ## window-frames 36 zzwf_lag_default
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, 1, -1) over (partition by g order by id) lg from w order by id;
go

-- ## window-frames 37 zzwf_lag_default_type
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, 1, 1.5) over (order by id) lg from w order by id;
go

-- ## window-frames 38 zzwf_lag_default_string
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(s, 1, 'none') over (order by id) lg from w order by id;
go

-- ## window-frames 39 zzwf_lag_default_bad
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, 1, 'x') over (order by id) lg from w;
go

-- ## window-frames 40 zzwf_lag_negative
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, -1) over (order by id) lg from w;
go

-- ## window-frames 41 zzwf_lag_zero
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, 0) over (order by id) lg from w order by id;
go

-- ## window-frames 42 zzwf_lag_null_offset
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, null) over (order by id) lg from w;
go

-- ## window-frames 43 zzwf_lag_var_offset
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
declare @o bigint = 2; select id, lag(v, @o) over (order by id) lg from w order by id;
go

-- ## window-frames 44 zzwf_lag_column_offset
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v, id) over (order by id) lg from w;
go

-- ## window-frames 45 zzwf_lag_no_order
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v) over (partition by g) lg from w;
go

-- ## window-frames 46 zzwf_lag_frame
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v) over (order by id rows between 1 preceding and current row) lg from w;
go

-- ## window-frames 47 zzwf_lag_ignore_nulls
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v) ignore nulls over (order by id) lg, lead(v) ignore nulls over (order by id) ld from w order by id;
go

-- ## window-frames 48 zzwf_lag_respect_nulls
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, lag(v) respect nulls over (order by id) lg from w order by id;
go

-- ## window-frames 49 zzwf_first_last_value
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, first_value(v) over (partition by g order by id) fv, last_value(v) over (partition by g order by id) lv from w order by id;
go

-- ## window-frames 50 zzwf_last_value_full_frame
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, last_value(v) over (partition by g order by id rows between unbounded preceding and unbounded following) lv from w order by id;
go

-- ## window-frames 51 zzwf_first_value_ignore_nulls
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, first_value(v) ignore nulls over (order by id rows between current row and unbounded following) fv, last_value(v) ignore nulls over (order by id rows between unbounded preceding and current row) lv from w order by id;
go

-- ## window-frames 52 zzwf_first_value_no_order
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, first_value(v) over (partition by g) fv from w;
go

-- ## window-frames 53 zzwf_first_value_string
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, first_value(s) over (order by s desc) fv from w order by id;
go

-- ## window-frames 54 zzwf_nth_value
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, nth_value(v, 2) over (order by id) nv from w;
go

-- ## window-frames 55 zzwf_window_clause
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over w1 s, avg(v) over w1 a from w window w1 as (partition by g order by id) order by id;
go

-- ## window-frames 56 zzwf_window_clause_extend
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (w1 rows between 1 preceding and current row) s from w window w1 as (partition by g order by id) order by id;
go

-- ## window-frames 57 zzwf_window_clause_chain
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over w2 s from w window w1 as (partition by g), w2 as (w1 order by id) order by id;
go

-- ## window-frames 58 zzwf_window_clause_undefined
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over w9 s from w;
go

-- ## window-frames 59 zzwf_window_clause_dup
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over w1 s from w window w1 as (partition by g), w1 as (order by id);
go

-- ## window-frames 60 zzwf_window_clause_override_order
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (w1 order by v) s from w window w1 as (partition by g order by id);
go

-- ## window-frames 61 zzwf_window_clause_cycle
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over w1 s from w window w1 as (w2), w2 as (w1);
go

-- ## window-frames 62 zzwf_window_clause_partition_extend
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (w1 partition by g) s from w window w1 as (order by id);
go

-- ## window-frames 63 zzwf_in_where
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id from w where row_number() over (order by id) = 1;
go

-- ## window-frames 64 zzwf_in_group_by
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select count(*) from w group by row_number() over (order by id);
go

-- ## window-frames 65 zzwf_nested
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(row_number() over (order by id)) over () s from w;
go

-- ## window-frames 66 zzwf_in_order_by
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id from w order by row_number() over (order by v desc), id;
go

-- ## window-frames 67 zzwf_over_aggregate
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select g, sum(sum(v)) over () total, rank() over (order by sum(v) desc) r from w group by g order by g;
go

-- ## window-frames 68 zzwf_over_group_column_missing
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select g, sum(v) over (order by id) s from w group by g;
go

-- ## window-frames 69 zzwf_distinct_with_window
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select distinct g, count(*) over (partition by g) c from w order by g;
go

-- ## window-frames 70 zzwf_top_with_ties_window
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select top (2) with ties id, rank() over (order by g) r from w order by r;
go

-- ## window-frames 71 zzwf_window_in_cte_filter
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
with x as (select id, g, row_number() over (partition by g order by v desc, id) rn from w) select id from x where rn = 1 order by id;
go

-- ## window-frames 72 zzwf_window_over_union
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select v, sum(v) over () s from (select v from w where g = 'a' union all select v from w where g = 'c') u order by v;
go

-- ## window-frames 73 zzwf_window_partition_expr
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, count(*) over (partition by v % 2) c from w order by id;
go

-- ## window-frames 74 zzwf_window_partition_const
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, count(*) over (partition by 1) c from w order by id;
go

-- ## window-frames 75 zzwf_window_order_const
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by 1) s from w;
go

-- ## window-frames 76 zzwf_window_order_subquery
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by (select 1)) s from w order by id;
go

-- ## window-frames 77 zzwf_window_on_text
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
create table tx (id int, t text); insert tx values (1, 'a'); select id, count(*) over (partition by t) c from tx;
go

-- ## window-frames 78 zzwf_window_partition_xml
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
create table tx (id int, x xml); insert tx values (1, '<a/>'); select id, count(*) over (partition by x) c from tx;
go

-- ## window-frames 79 zzwf_window_decimal_precision
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select top (1) sql_variant_property(sum(d) over (), 'Precision') p, sql_variant_property(sum(d) over (), 'Scale') sc, sql_variant_property(avg(d) over (), 'Scale') asc2 from w;
go

-- ## window-frames 80 zzwf_window_int_overflow
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
create table o (id int, v int); insert o values (1, 2147483647), (2, 1); select id, sum(v) over (order by id) s from o;
go

-- ## window-frames 81 zzwf_window_count_big
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select top (1) sql_variant_property(count_big(*) over (), 'BaseType') t from w;
go

-- ## window-frames 82 zzwf_window_checksum_agg
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, checksum_agg(v) over (partition by g) c from w order by id;
go

-- ## window-frames 83 zzwf_window_grouping
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select g, grouping(g) over () x from w group by rollup (g);
go

-- ## window-frames 84 zzwf_window_approx
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, approx_count_distinct(v) over () c from w;
go

-- ## window-frames 85 zzwf_window_json_arrayagg
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, json_arrayagg(v) over (partition by g) j from w;
go

-- ## window-frames 86 zzwf_window_merge_frames
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id rows 2 preceding) s from w order by id;
go

-- ## window-frames 87 zzwf_window_rows_current
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by id rows current row) s from w order by id;
go

-- ## window-frames 88 zzwf_window_range_unbounded_following
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by v range between current row and unbounded following) s from w order by id;
go

-- ## window-frames 89 zzwf_window_multi_order
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, sum(v) over (order by g desc, id) s from w order by id;
go

-- ## window-frames 90 zzwf_window_collate_partition
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, count(*) over (partition by s collate Latin1_General_CS_AS) c from w order by id;
go

-- ## window-frames 91 zzwf_window_null_partition
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
select id, count(*) over (partition by v) c from w order by id;
go

-- ## window-frames 92 zzwf_window_update
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
create table u2 (id int primary key, v int, r int); insert u2 values (1, 5, 0), (2, 3, 0); update u2 set r = row_number() over (order by v);
go

-- ## window-frames 93 zzwf_window_update_via_cte
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
create table u2 (id int primary key, v int, r int); insert u2 values (1, 5, 0), (2, 3, 0); with c as (select r, row_number() over (order by v) rn from u2) update c set r = rn; select id, r from u2 order by id;
go

-- ## window-frames 94 zzwf_window_delete_via_cte
create table w (id int primary key, g varchar(5), v int, d decimal(9, 3), f float, s nvarchar(10), dt date);
insert w values (1, 'a', 10, 1.5, 0.5, N'x', '2024-01-01'), (2, 'a', null, 2.25, null, null, '2024-01-03'), (3, 'a', 30, null, 2.5, N'z', '2024-01-03'),
  (4, 'b', 5, 4.125, 1.0, N'y', '2024-02-01'), (5, 'b', 5, 5.5, null, N'w', null), (6, 'b', null, null, 3.0, N'v', '2024-02-05'), (7, 'c', 7, 7.75, 7.0, N'u', '2024-03-01');
create table u2 (id int primary key, v int); insert u2 values (1, 5), (2, 5), (3, 6); with c as (select row_number() over (partition by v order by id) rn from u2) delete c where rn > 1; select id from u2 order by id;
go
