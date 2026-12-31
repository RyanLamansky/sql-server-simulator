-- ## dates 1
select 'a' + null, null + 'a'
go
select null + null + 'a'
go
declare @i int; select @i + 1 + 'x'
go
select cast(null as int) + 'x'
go
select datepart(year, 0x0000901A00000000)
go

-- ## dates 2
create table t (id int, s varchar(20), i int, d date, m money, vb varbinary(10)); insert t values (1, 'abc', 1, '2020-01-15', 1.5, 0x0102FF), (2, 'def', null, null, null, null), (3, null, 3, '2021-02-03', 922337203685477.5807, 0x)
go
select eomonth(coalesce(d, null)) from t; select eomonth(case when i > 0 then d end) from t; select eomonth(iif(i = 1, d, null)) from t; select eomonth(nullif(d, '2020-01-15')) from t
go
select id from t where s + case when i > 0 then 'x' end = 'abcx'
go
select id from t where s + iif(i > 0, 'x', null) = 'abcx' or id = 2
go
update t set s = s + case when i > 5 then 'x' end where id = 1; select s from t where id = 1
go
declare @s varchar(20) = 'abc'; set @s = @s + case when 1 = 0 then 'x' end; select @s
go
declare @s varchar(20) = 'abc'; set @s += case when 1 = 0 then 'x' end; select @s
go
declare @s varchar(20) = 'abc'; if @s + case when @s = 'q' then 'x' end = 'abc' select 1 else select 2
go
print 'abc' + case when 1 = 0 then 'x' end
go
create table c (s varchar(20), i int, k as s + case when i > 0 then 'x' end, check (s + case when i > 0 then 'x' end <> 'q')); insert c values ('abc', 0), ('b', 1); select k from c
go
create function f (@s varchar(20), @i int) returns varchar(30) as begin return @s + case when @i > 0 then 'x' end end
go
select dbo.f('abc', 0), dbo.f('abc', 1)
go
select id from t order by s + case when i > 5 then 'x' end, id
go
select count(*) from t group by s + case when i > 5 then 'x' end
go
select max(s + case when i > 5 then 'x' end) from t having max(s + case when i > 5 then 'x' end) is null
go
select 1 from t a join t b on a.s + case when a.i > 5 then 'x' end = b.s
go
insert t (id, s) values (9, 'abc' + case when 1 = 0 then 'x' end); select s from t where id = 9
go
merge t using (select 1 id, 'q' q) x on t.id = x.id when matched then update set s = x.q + case when t.i > 5 then 'x' end; select s from t where id = 1
go
exec('select ''abc'' + case when 1 = 0 then ''x'' end')
go
select try_convert(date, vb), try_cast(vb as date) from t
go
select try_convert(date, 0x0102FF), try_convert(datetime2, 0x0102FF), try_convert(time, 0x0102FF), try_convert(datetimeoffset, 0x0102FF)
go
select cast(0x0102FF as date)
go
select cast(0xFFFFFF as date)
go
select convert(binary(8), cast(m as float)) from t; select convert(binary(8), cast(cast(922337203685477.5807 as money) as float)), convert(binary(8), cast(cast(123456789012.3457 as money) as float)), convert(binary(8), cast(cast(-0.0001 as money) as float)), convert(binary(8), cast(cast(214748.3647 as smallmoney) as float)), convert(binary(8), cast(cast(98765432109876.5432 as money) as float))
go
select hashbytes('MD5', s + null) from t
go
select charindex(case when i = 1 then 'a' end, s) from t; select len(case when i = 1 then 'a' end), upper(case when i = 1 then 'a' end), replace(s, case when i = 1 then 'a' end, 'z'), left(case when i = 1 then 'a' end, 1), stuff(case when i = 1 then 'abc' end, 1, 1, 'x') from t
go
select dateadd(day, 1, case when i = 1 then d end), datediff(day, case when i = 1 then d end, d), year(case when i = 1 then d end), datename(month, case when i = 1 then d end), datetrunc(month, case when i = 1 then d end) from t
go

-- ## dates 3
create table t (id int not null primary key, a int, c as a * 2, v as (a + 1) persisted, s varchar(max), f datetime2 generated always as row start hidden not null, u datetime2 generated always as row end hidden not null, period for system_time (f, u)) with (system_versioning = on (history_table = dbo.th))
go
select id, a, c, v, len(s) from t for system_time all order by 1, 2
go
select id, a, c, v, len(s) from th order by id, a
go
select name, is_computed, is_nullable from sys.columns where object_id = object_id('th') order by column_id
go
select h.id, h.c from th h join t for system_time all x on x.id = h.id and x.c = h.c order by 1, 2
go
declare @d datetime2 = (select min(u) from th); select id, a, c from t for system_time as of @d order by id
go
select max(c), min(v), count(*) from t for system_time all where c > 5
go

