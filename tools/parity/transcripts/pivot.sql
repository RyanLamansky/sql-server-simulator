-- ## pivot 1 zzpv_pivot_agg_sum_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (sum(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 2 zzpv_pivot_agg_count_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (count(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 3 zzpv_pivot_agg_avg_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (avg(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 4 zzpv_pivot_agg_min_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (min(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 5 zzpv_pivot_agg_max_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (max(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 6 zzpv_pivot_agg_sum_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (sum(units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 7 zzpv_pivot_agg_avg_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (avg(units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 8 zzpv_pivot_agg_count_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (count(units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 9 zzpv_pivot_agg_max_note
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (max(note) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 10 zzpv_pivot_agg_min_d
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (min(d) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 11 zzpv_pivot_agg_stdev_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (stdev(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 12 zzpv_pivot_agg_var_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (var(units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 13 zzpv_pivot_agg_count_big_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (count_big(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 14 zzpv_pivot_agg_checksum_agg_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (checksum_agg(units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 15 zzpv_pivot_agg_string_agg_note_
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (string_agg(note, ',') for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 16 zzpv_pivot_agg_count_distinct_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (count(distinct amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 17 zzpv_pivot_agg_sum_distinct_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (sum(distinct units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 18 zzpv_pivot_agg_approx_count_distinct_units
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (approx_count_distinct(units) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 19 zzpv_pivot_agg_grouping_amt
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (grouping(amt) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 20 zzpv_pivot_agg_count_-
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1], [2], [3], [4] from (select region, qtr, amt, units, note, d from s) src pivot (count(*) for qtr in ([1], [2], [3], [4])) p order by region;
go

-- ## pivot 21 zzpv_pivot_types
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * into t from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2], [3], [4])) p;
select c.name, ty.name, c.max_length, c.precision, c.scale, c.is_nullable from sys.columns c join sys.types ty on ty.user_type_id = c.user_type_id where c.object_id = object_id('t') order by c.column_id;
go

-- ## pivot 22 zzpv_pivot_types_count
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * into t from (select region, qtr, units from s) src pivot (count(units) for qtr in ([1], [2])) p;
select c.name, ty.name, c.is_nullable from sys.columns c join sys.types ty on ty.user_type_id = c.user_type_id where c.object_id = object_id('t') order by c.column_id;
go

-- ## pivot 23 zzpv_pivot_extra_group
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, yr, [1], [2], [3] from (select region, yr, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2], [3])) p order by region, yr;
go

-- ## pivot 24 zzpv_pivot_implicit_group
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from s pivot (sum(amt) for qtr in ([1], [2])) p order by region, yr, units;
go

-- ## pivot 25 zzpv_pivot_missing_value
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [9] from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([9])) p order by region;
go

-- ## pivot 26 zzpv_pivot_dup_in
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [1])) p;
go

-- ## pivot 27 zzpv_pivot_in_collides
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([region], [1])) p;
go

-- ## pivot 28 zzpv_pivot_varchar_key
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select qtr, [east], [west], [north], [south] from (select region, qtr, amt from s) src pivot (sum(amt) for region in ([east], [west], [north], [south])) p order by qtr;
go

-- ## pivot 29 zzpv_pivot_varchar_key_ci
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select qtr, [EAST], [West] from (select region, qtr, amt from s) src pivot (sum(amt) for region in ([EAST], [West])) p order by qtr;
go

-- ## pivot 30 zzpv_pivot_date_key
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [2023-01-15], [2024-01-15] from (select region, d, amt from s) src pivot (sum(amt) for d in ([2023-01-15], [2024-01-15])) p order by region;
go

-- ## pivot 31 zzpv_pivot_bad_conv
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([x], [1])) p;
go

-- ## pivot 32 zzpv_pivot_null_key
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, units, amt from s) src pivot (sum(amt) for units in ([1], [null])) p order by region;
go

-- ## pivot 33 zzpv_pivot_where_after
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1] from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p where [1] > 8 order by region;
go

-- ## pivot 34 zzpv_pivot_join_after
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select p.region, p.[1], x.c from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p join (select region, count(*) c from s group by region) x on x.region = p.region order by p.region;
go

-- ## pivot 35 zzpv_pivot_cte
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
with src as (select region, qtr, amt from s) select region, [1], [3] from src pivot (max(amt) for qtr in ([1], [3])) p order by region;
go

-- ## pivot 36 zzpv_pivot_chain
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, yr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p1 pivot (max([1]) for yr in ([2023], [2024])) p2 order by region;
go

-- ## pivot 37 zzpv_pivot_no_alias
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2]));
go

-- ## pivot 38 zzpv_pivot_expr_agg
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt * 2) for qtr in ([1], [2])) p;
go

-- ## pivot 39 zzpv_pivot_two_aggs
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt), max(amt) for qtr in ([1], [2])) p;
go

-- ## pivot 40 zzpv_pivot_unknown_col
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(nosuch) for qtr in ([1], [2])) p;
go

-- ## pivot 41 zzpv_pivot_unknown_for
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt) for nosuch in ([1], [2])) p;
go

-- ## pivot 42 zzpv_pivot_qualified_ref
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select p.region, p.[1] from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p order by p.region;
go

-- ## pivot 43 zzpv_pivot_src_ref_after
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select src.region from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p;
go

-- ## pivot 44 zzpv_pivot_in_view
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
go
create view v as select region, [1], [2] from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p;
go
select * from v order by region; select c.name, ty.name, c.precision, c.scale from sys.columns c join sys.types ty on ty.user_type_id = c.user_type_id where c.object_id = object_id('v') order by c.column_id;
go

-- ## pivot 45 zzpv_pivot_numeric_names
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select region, [1] as q1, [2] q2 from (select region, qtr, units from s) src pivot (sum(units) for qtr in ([1], [2])) p order by q1, region;
go

-- ## pivot 46 zzpv_pivot_apply
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select r.region, x.[1] from (select distinct region from s) r cross apply (select [1] from (select qtr, amt from s where s.region = r.region) src pivot (sum(amt) for qtr in ([1])) p) x order by r.region;
go

-- ## pivot 47 zzpv_pivot_float_sum
create table f (k int, c varchar(2), v float); insert f values (1, 'a', 0.1), (1, 'a', 0.2), (1, 'b', 1e308), (1, 'b', 1e308);
select * from f pivot (sum(v) for c in ([a], [b])) p;
go

-- ## pivot 48 zzpv_pivot_overflow
create table f (k int, c varchar(2), v int); insert f values (1, 'a', 2147483647), (1, 'a', 1);
select * from f pivot (sum(v) for c in ([a])) p;
go

-- ## pivot 49 zzpv_pivot_bit_key
create table f (k int, c bit, v int); insert f values (1, 1, 5), (1, 0, 6);
select * from f pivot (sum(v) for c in ([0], [1])) p;
go

-- ## pivot 50 zzpv_pivot_guid_val
create table f (k int, c varchar(2), v uniqueidentifier); insert f values (1, 'a', '6F9619FF-8B86-D011-B42D-00C04FC964FF');
select * from f pivot (max(v) for c in ([a])) p;
go

-- ## pivot 51 zzpv_pivot_xml_val
create table f (k int, c varchar(2), v xml); insert f values (1, 'a', '<x/>');
select * from f pivot (max(v) for c in ([a])) p;
go

-- ## pivot 52 zzpv_pivot_text_key
create table f (k int, c text, v int); insert f values (1, 'a', 5);
select * from f pivot (sum(v) for c in ([a])) p;
go

-- ## pivot 53 zzpv_pivot_empty
create table f (k int, c varchar(2), v int);
select * from f pivot (sum(v) for c in ([a])) p;
go

-- ## pivot 54 zzpv_pivot_top
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select top (2) region, [1] from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p order by region desc;
go

-- ## pivot 55 zzpv_pivot_into_temp
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * into #t from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p; select count(*) from #t;
go

-- ## pivot 56 zzpv_pivot_group_by_after
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select count(*), sum([1]) from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in ([1], [2])) p;
go

-- ## pivot 57 zzpv_pivot_subquery_in
create table s (region varchar(10), yr int, qtr int, amt decimal(9, 2), units int, note nvarchar(20), d date);
insert s values ('east', 2023, 1, 10.50, 3, N'a', '2023-01-15'), ('east', 2023, 2, 20.25, 4, N'b', '2023-04-15'),
  ('east', 2024, 1, 5.00, 1, null, '2024-01-15'), ('west', 2023, 1, 7.75, 2, N'c', '2023-02-01'),
  ('west', 2024, 3, 12.00, 6, N'd', '2024-07-01'), ('west', 2024, 3, 3.00, 1, N'e', '2024-08-01'),
  ('north', 2024, 4, null, null, N'f', '2024-10-01');
select * from (select region, qtr, amt from s) src pivot (sum(amt) for qtr in (select 1)) p;
go

-- ## pivot 58 zzpv_unpivot_basic
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select id, col, val from w unpivot (val for col in (a, b, c)) u order by id, col;
go

-- ## pivot 59 zzpv_unpivot_types
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select id, col, val into t from w unpivot (val for col in (a, b, c)) u;
select c.name, ty.name, c.max_length, c.is_nullable from sys.columns c join sys.types ty on ty.user_type_id = c.user_type_id where c.object_id = object_id('t') order by c.column_id;
go

-- ## pivot 60 zzpv_unpivot_type_conflict
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (val for col in (a, f)) u;
go

-- ## pivot 61 zzpv_unpivot_len_conflict
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (val for col in (v1, v2)) u;
go

-- ## pivot 62 zzpv_unpivot_unicode_conflict
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (val for col in (v1, n1)) u;
go

-- ## pivot 63 zzpv_unpivot_cast_fix
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select id, col, val from (select id, cast(v1 as varchar(20)) v1, v2 from w) s unpivot (val for col in (v1, v2)) u order by id, col;
go

-- ## pivot 64 zzpv_unpivot_name_collision
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (id for col in (a, b)) u;
go

-- ## pivot 65 zzpv_unpivot_col_collision
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (val for a in (b, c)) u;
go

-- ## pivot 66 zzpv_unpivot_dup
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (val for col in (a, a)) u;
go

-- ## pivot 67 zzpv_unpivot_unknown
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from w unpivot (val for col in (a, nosuch)) u;
go

-- ## pivot 68 zzpv_unpivot_star
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from (select id, a, b from w) s unpivot (val for col in (a, b)) u order by id, col;
go

-- ## pivot 69 zzpv_unpivot_col_type
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select col, sql_variant_property(col, 'BaseType') t, sql_variant_property(col, 'MaxLength') l from (select id, a, b from w) s unpivot (val for col in (a, b)) u order by id, col;
go

-- ## pivot 70 zzpv_unpivot_bracketed
create table w2 (id int, [x y] int, [1] int); insert w2 values (1, 5, 6);
select id, col, val from w2 unpivot (val for col in ([x y], [1])) u order by col;
go

-- ## pivot 71 zzpv_unpivot_then_pivot
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select * from (select id, col, val from w unpivot (val for col in (a, b, c)) u) s pivot (sum(val) for col in ([a], [b], [c])) p order by id;
go

-- ## pivot 72 zzpv_unpivot_where
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
select id, col, val from w unpivot (val for col in (a, b, c)) u where val > 2 order by id, col;
go

-- ## pivot 73 zzpv_unpivot_cte_view
create table w (id int, a int, b int, c int, v1 varchar(10), v2 varchar(20), n1 nvarchar(10), f float);
insert w values (1, 10, null, 30, 'x', 'yy', N'p', 1.5), (2, null, null, null, null, 'z', null, null), (3, 1, 2, 3, 'm', 'n', N'q', 2.5);
go
create view uv as select id, col, val from w unpivot (val for col in (a, b, c)) u;
go
select * from uv order by id, col;
go

-- ## pivot 74 zzpv_unpivot_xml_col
create table w3 (id int, a xml, b xml); insert w3 values (1, '<a/>', '<b/>');
select * from w3 unpivot (val for col in (a, b)) u;
go

-- ## pivot 75 zzpv_unpivot_computed
create table w4 (id int, a int, b as a * 2); insert w4 (id, a) values (1, 4);
select * from w4 unpivot (val for col in (a, b)) u order by col;
go

-- ## pivot 76 zzpv_rcte_count
with n as (select 1 i union all select i + 1 from n where i < 10) select i from n order by i;
go

-- ## pivot 77 zzpv_rcte_maxrec
with n as (select 1 i union all select i + 1 from n where i < 10) select i from n option (maxrecursion 5);
go

-- ## pivot 78 zzpv_rcte_maxrec_zero
with n as (select 1 i union all select i + 1 from n where i < 150) select count(*) from n option (maxrecursion 0);
go

-- ## pivot 79 zzpv_rcte_default_100
with n as (select 1 i union all select i + 1 from n where i < 101) select count(*) from n;
go

-- ## pivot 80 zzpv_rcte_default_101
with n as (select 1 i union all select i + 1 from n where i < 102) select count(*) from n;
go

-- ## pivot 81 zzpv_rcte_type_mismatch
with n as (select 1 i union all select cast(i + 1 as bigint) from n where i < 3) select i from n;
go

-- ## pivot 82 zzpv_rcte_len_mismatch
with n as (select cast('a' as varchar(10)) s, 1 i union all select s + 'b', i + 1 from n where i < 3) select s from n;
go

-- ## pivot 83 zzpv_rcte_len_fixed
with n as (select cast('a' as varchar(10)) s, 1 i union all select cast(s + 'b' as varchar(10)), i + 1 from n where i < 3) select s from n order by i;
go

-- ## pivot 84 zzpv_rcte_group
with n as (select 1 i union all select max(i) + 1 from n where i < 3) select i from n;
go

-- ## pivot 85 zzpv_rcte_distinct
with n as (select 1 i union all select distinct i + 1 from n where i < 3) select i from n;
go

-- ## pivot 86 zzpv_rcte_top
with n as (select 1 i union all select top (1) i + 1 from n where i < 3) select i from n;
go

-- ## pivot 87 zzpv_rcte_twice
with n as (select 1 i union all select a.i + 1 from n a join n b on a.i = b.i where a.i < 3) select i from n;
go

-- ## pivot 88 zzpv_rcte_union
with n as (select 1 i union select i + 1 from n where i < 3) select i from n;
go

-- ## pivot 89 zzpv_rcte_left_join
create table e (id int, mgr int); insert e values (1, null), (2, 1), (3, 2);
with n as (select id, 0 lvl from e where mgr is null union all select e.id, n.lvl + 1 from n left join e on e.mgr = n.id where e.id is not null) select id, lvl from n order by id;
go

-- ## pivot 90 zzpv_rcte_subquery
with n as (select 1 i union all select i + 1 from n where i < (select max(i) from n)) select i from n;
go

-- ## pivot 91 zzpv_rcte_hierarchy
create table e (id int, mgr int, name varchar(10)); insert e values (1, null, 'boss'), (2, 1, 'a'), (3, 1, 'b'), (4, 2, 'c'), (5, 4, 'd');
with h as (select id, name, 0 lvl, cast(name as varchar(max)) path from e where mgr is null union all select e.id, e.name, h.lvl + 1, h.path + '/' + e.name from e join h on e.mgr = h.id) select id, lvl, path from h order by path;
go

-- ## pivot 92 zzpv_rcte_multi_anchor
with n as (select 1 i union all select 100 union all select i + 1 from n where i < 3 or (i >= 100 and i < 102)) select i from n order by i;
go

-- ## pivot 93 zzpv_rcte_multi_recursive
with n as (select 1 i union all select i + 1 from n where i < 3 union all select i * 10 from n where i = 2) select i from n order by i;
go

-- ## pivot 94 zzpv_rcte_used_twice
with n as (select 1 i union all select i + 1 from n where i < 3) select a.i, b.i from n a cross join n b order by a.i, b.i;
go

-- ## pivot 95 zzpv_rcte_order_by_inner
with n as (select 1 i union all select i + 1 from n where i < 3 order by i) select i from n;
go

-- ## pivot 96 zzpv_rcte_outer_ref_agg
with n as (select 1 i union all select i + 1 from n where i < 5) select sum(i), count(*), max(i) from n;
go

-- ## pivot 97 zzpv_rcte_window_rec
with n as (select 1 i union all select row_number() over (order by i) + i from n where i < 5) select i from n;
go

-- ## pivot 98 zzpv_rcte_nonrec_view
create view rv as with n as (select 1 i union all select i + 1 from n where i < 4) select i from n;
go
select i from rv order by i;
go

-- ## pivot 99 zzpv_rcte_maxrec_view
create view rv as with n as (select 1 i union all select i + 1 from n where i < 200) select i from n;
go
select count(*) from rv option (maxrecursion 300);
go

-- ## pivot 100 zzpv_rcte_insert
create table t (i int); with n as (select 1 i union all select i + 1 from n where i < 5) insert t select i from n; select count(*), sum(i) from t;
go

-- ## pivot 101 zzpv_rcte_null_anchor
with n as (select cast(null as int) i, 1 d union all select i, d + 1 from n where d < 3) select i, d from n order by d;
go

-- ## pivot 102 zzpv_rcte_infinite_caught
begin try with n as (select 1 i union all select i + 1 from n) select count(*) from n; end try begin catch select error_number(), error_severity(), error_state(), error_message(); end catch;
go

-- ## pivot 103 zzpv_rcte_dates
with d as (select cast('2024-01-29' as date) dt union all select dateadd(day, 1, dt) from d where dt < '2024-02-02') select dt from d order by dt;
go

-- ## pivot 104 zzpv_rcte_string_concat_types
with n as (select 1 i, cast('x' as nvarchar(max)) s union all select i + 1, s + N'y' from n where i < 4) select i, s, sql_variant_property(cast(s as nvarchar(100)), 'BaseType') from n order by i;
go

-- ## pivot 105 zzpv_rcte_cols_list
with n (k) as (select 1 union all select k + 1 from n where k < 3) select k from n order by k;
go

-- ## pivot 106 zzpv_rcte_cols_count
with n (k, j) as (select 1 union all select k + 1 from n where k < 3) select k from n;
go

-- ## pivot 107 zzpv_rcte_anchor_ref
with n as (select i from n union all select 1) select i from n;
go

-- ## pivot 108 zzpv_rcte_except
with n as (select 1 i except select i + 1 from n where i < 3) select i from n;
go

-- ## pivot 109 zzpv_gs_basic
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, b, sum(v) s, grouping(a) ga, grouping(b) gb from g group by grouping sets ((a), (b), ()) order by ga, gb, a, b;
go

-- ## pivot 110 zzpv_gs_rollup
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, b, sum(v) s, grouping_id(a, b) gid from g group by rollup (a, b) order by gid, a, b;
go

-- ## pivot 111 zzpv_gs_cube
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, b, c, sum(v) s, grouping_id(a, b, c) gid from g group by cube (a, b, c) order by gid, a, b, c;
go

-- ## pivot 112 zzpv_gs_nested_rollup
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, b, c, sum(v) s, grouping_id(a, b, c) gid from g group by grouping sets (rollup (a, b), (c)) order by gid, a, b, c;
go

-- ## pivot 113 zzpv_gs_having_grouping
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, sum(v) s from g group by rollup (a) having grouping(a) = 1;
go

-- ## pivot 114 zzpv_gs_mixed
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, b, c, count(*) n from g group by a, rollup (b, c) order by a, b, c;
go

-- ## pivot 115 zzpv_gs_dup_sets
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, count(*) n from g group by grouping sets ((a), (a), ()) order by a;
go

-- ## pivot 116 zzpv_gs_grouping_bad
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, grouping(c) from g group by rollup (a);
go

-- ## pivot 117 zzpv_gs_grouping_id_type
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select top (1) sql_variant_property(grouping_id(a, b), 'BaseType') t, sql_variant_property(grouping(a), 'BaseType') t2 from g group by cube (a, b);
go

-- ## pivot 118 zzpv_gs_with_rollup_legacy
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, sum(v) s from g group by a with rollup order by grouping(a), a;
go

-- ## pivot 119 zzpv_gs_with_cube_legacy
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, b, sum(v) s from g group by a, b with cube order by grouping(a), grouping(b), a, b;
go

-- ## pivot 120 zzpv_gs_distinct_agg
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, count(distinct b) n from g group by rollup (a) order by grouping(a), a;
go

-- ## pivot 121 zzpv_gs_expression
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select c % 2 k, sum(v) s from g group by rollup (c % 2) order by grouping(c % 2), k;
go

-- ## pivot 122 zzpv_gs_window
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select a, sum(v) s, rank() over (order by sum(v) desc) r from g group by rollup (a) order by r, a;
go

-- ## pivot 123 zzpv_gs_empty_table
create table e (a int, v int);
select a, sum(v) s, count(*) n from e group by rollup (a);
go

-- ## pivot 124 zzpv_gs_empty_set_only
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select sum(v) s, count(*) n from g group by grouping sets (());
go

-- ## pivot 125 zzpv_gs_too_many
create table g (a varchar(5), b varchar(5), c int, v int);
insert g values ('x', 'p', 1, 10), ('x', 'q', 1, 20), ('y', 'p', 2, 30), ('y', null, 2, 40), (null, 'p', 3, 50);
select count(*) from g group by cube (a, b, c, v, a, b, c, v, a, b, c, v, a);
go
