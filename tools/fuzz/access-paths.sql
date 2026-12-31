create table dbo.o (id int identity not null primary key, cid int not null, code varchar(20) not null, ncode nvarchar(20) not null, d datetime2(3) not null, dt datetime not null, amt decimal(12,2) not null, st tinyint not null, big bigint not null, g uniqueidentifier not null, note varchar(200) null, pid int null, cc as cid + 1000000, yr as year(d) persisted); create index ix_cid on dbo.o (cid) include (amt); create unique index ux_code on dbo.o (code); create index ix_ncode on dbo.o (ncode); create index ix_d on dbo.o (d); create index ix_dt on dbo.o (dt); create index ix_st_d on dbo.o (st, d); create index ix_big on dbo.o (big); create unique index ux_g on dbo.o (g); create index ix_pid on dbo.o (pid); create index ix_cc on dbo.o (cc); create index ix_yr_cid on dbo.o (yr, cid)
;;
insert dbo.o (cid, code, ncode, d, dt, amt, st, big, g, note, pid) select value % 5000, 'C' + right('000000' + cast(value as varchar(10)), 6), N'N' + right('000000' + cast(value as varchar(10)), 6), dateadd(minute, value, '2020-01-01'), dateadd(minute, value, '2020-01-01'), value % 997, value % 5, cast(value as bigint) * 10, cast(cast(value as binary(4)) + 0x000000000000000000000000 as uniqueidentifier), replicate('n', value % 150), case when value % 50 = 0 then null else value / 50 end from generate_series(1, 100000)
;;
create table dbo.l (oid int not null, ln int not null, sku varchar(20) not null, qty int not null, primary key (oid, ln)); create index ix_sku on dbo.l (sku); insert dbo.l select o.value, l.value, 'S' + cast((o.value * 7 + l.value) % 3000 as varchar(10)), l.value from generate_series(1, 50000) o cross join generate_series(1, 2) l
;;
create table dbo.s (k int not null, v int not null); insert dbo.s values (5, 1), (77, 2), (99999, 3)
;;
create view dbo.v as select id, cid, code, amt, d, st from dbo.o
;;
create view dbo.vj as select o.id, o.code, l.ln, l.sku, l.qty from dbo.o o join dbo.l l on l.oid = o.id
;;
create view dbo.vg as select cid, count(*) n, sum(amt) t from dbo.o group by cid
;;
create view dbo.vu as select id, code from dbo.o where st = 1 union all select id, code from dbo.o where st = 2
;;
create function dbo.f (@c int) returns table as return select id, amt from dbo.o where cid = @c
;;
update statistics dbo.o; update statistics dbo.l
;;
create view dbo.vo as select o.id, o.cid, o.code, o.amt, x.v from dbo.o o left join dbo.s x on x.k = o.id
;;
create function dbo.fi (@c int) returns table as return (select id, code, amt from dbo.o where cid = @c)
;;
create function dbo.fs (@id int) returns int as begin return (select cid from dbo.o where id = @id) end
;;
create function dbo.fm (@c int) returns @r table (id int, amt decimal(12,2)) as begin insert @r select id, amt from dbo.o where cid = @c; return end
;;
create procedure dbo.pk @id int = null, @c int = null, @code varchar(20) = null as select id, cid, code from dbo.o where (@id is null or id = @id) and (@c is null or cid = @c) and (@code is null or code = @code) option (recompile)
;;
create procedure dbo.pi @id int, @c int as if @id is not null select id, code from dbo.o where id = @id; else select id, code from dbo.o where cid = @c
;;
create type dbo.ids as table (id int not null primary key)
go
select o.id, x.v from dbo.o o, (values (5, 1), (77, 2)) x (k, v) where x.k = o.id
select o.id, x.v from (values (5, 1), (77, 2)) x (k, v) join dbo.o o on x.k = o.id
select o.id from dbo.o o join (values (5), (77)) x (k) on x.k = o.id
declare @t table (id int); insert @t values (5), (77); select o.id from dbo.o o, @t t where t.id = o.id
declare @t table (id int); insert @t values (5), (77); select o.id from dbo.o o where o.id in (select id from @t)
declare @t table (id int); insert @t values (5), (77); select o.id from dbo.o o where o.cid in (select id from @t)
declare @t dbo.ids; insert @t values (5), (77); update o set amt = 1 from dbo.o o join @t t on t.id = o.id
declare @t dbo.ids; insert @t values (5), (77); update dbo.o set amt = 1 from @t t where t.id = dbo.o.id
declare @t dbo.ids; insert @t values (5), (77); delete l from dbo.l l join @t t on t.id = l.oid
select o.id from dbo.o o join string_split('5,77,900', ',') s on o.id = s.value
select o.id from dbo.o o join string_split('5,77,900', ',') s on o.id = cast(s.value as int)
select o.id from dbo.o o where o.id in (select cast(value as int) from string_split('5,77,900', ','))
select o.id from dbo.o o cross apply string_split('5,77', ',') s where o.id = cast(s.value as int)
select o.id, j.v from openjson('[{"id":5,"v":1},{"id":77,"v":2}]') with (id int, v int) j join dbo.o o on o.id = j.id
select o.id, j.v from dbo.o o join openjson('[{"id":5,"v":1},{"id":77,"v":2}]') with (id int, v int) j on o.id = j.id
update o set amt = j.v from dbo.o o join openjson('[{"id":5,"v":1},{"id":77,"v":2}]') with (id int, v int) j on o.id = j.id
declare @x xml = '<r><i>5</i><i>77</i></r>'; select o.id from dbo.o o join (select n.value('.', 'int') id from @x.nodes('/r/i') t (n)) x on x.id = o.id
declare @x xml = '<r><i>5</i><i>77</i></r>'; select o.id from dbo.o o where o.id in (select n.value('.', 'int') from @x.nodes('/r/i') t (n))
select o.id from dbo.o o join generate_series(5, 9) g on g.value = o.id
select count(*) from dbo.o o left join dbo.l l on l.oid = o.id where l.oid is null
select count(*) from dbo.o o where o.id not in (select oid from dbo.l)
select count(*) from dbo.o o where not exists (select 1 from dbo.l l where l.oid = o.id and l.qty > 3)
select count(*) from dbo.o o where o.cid = 17 and not exists (select 1 from dbo.l l where l.oid = o.id)
select o.id from dbo.o o where o.cid = 17 and o.id not in (select oid from dbo.l where qty > 2)
select count(*) from (select id from dbo.o except select oid from dbo.l) x
select count(*) from (select cid from dbo.o intersect select k from dbo.s) x
insert dbo.s (k, v) select o.id, 1 from dbo.o o where o.cid = 17 and not exists (select 1 from dbo.s s where s.k = o.id)
insert dbo.s (k, v) select id, 1 from dbo.o where cid = 17 except select k, v from dbo.s
select o.cid, x.id from (select distinct cid from dbo.o where cid < 5) o cross apply (select top (1) id from dbo.o i where i.cid = o.cid order by i.id desc) x
select * from (select id, cid, row_number() over (partition by cid order by d desc) rn from dbo.o where cid between 10 and 12) x where rn = 1
select * from (select id, cid, row_number() over (partition by cid order by d desc) rn from dbo.o) x where rn = 1 and cid = 17
select o.id, o.cid from dbo.o o where o.cid in (10, 11) and o.d = (select max(d) from dbo.o i where i.cid = o.cid)
select o.id, o.cid from dbo.o o join (select cid, max(d) md from dbo.o group by cid) m on m.cid = o.cid and m.md = o.d where o.cid = 17
select o.id, o.cid from dbo.o o left join dbo.o p on p.cid = o.cid and p.id > o.id where o.cid = 17 and p.id is null
select o.id, (select count(*) from dbo.l l where l.oid = o.id) n from dbo.o o where o.cid = 17
select o.id, (select top (1) sku from dbo.l l where l.oid = o.id order by ln) n from dbo.o o where o.cid = 17
select c.cid, count(l.oid) from (select distinct cid from dbo.o where cid < 20) c left join dbo.o o on o.cid = c.cid left join dbo.l l on l.oid = o.id group by c.cid
select top (10) o.id, sum(l.qty) from dbo.o o join dbo.l l on l.oid = o.id group by o.id order by sum(l.qty) desc, o.id
select sku, count(distinct oid) from dbo.l where sku in ('S1', 'S2') group by sku
select id, code from dbo.o order by id offset 500 rows fetch next 20 rows only
select id, code from dbo.o order by id offset 90000 rows fetch next 20 rows only
select id, code from dbo.o where cid = 17 order by d desc offset 0 rows fetch next 10 rows only
select id from (select id, row_number() over (order by id) rn from dbo.o) x where rn between 101 and 120
select id from (select id, row_number() over (order by d) rn from dbo.o) x where rn between 101 and 120
select top (20) id from dbo.o where id > 5000 order by id
select top (20) id from dbo.o where d < '2020-02-01' order by d desc
select top (20) id from dbo.o where st = 1 order by d
select top (20) id from dbo.o where st in (1, 2) order by d
select id, code, count(*) over () total from dbo.o where cid = 17 order by id offset 0 rows fetch next 5 rows only
select top (5) o.id, o.code, s.v from dbo.o o left join dbo.s s on s.k = o.id order by o.id desc
select top (5) o.id from dbo.o o join dbo.l l on l.oid = o.id order by o.id desc, l.ln
select * from dbo.vo where id = 77
select * from dbo.vo where v = 1
select * from dbo.vg where cid = 17
select * from dbo.vg where cid in (17, 18) and n > 1
select top (3) * from dbo.vg order by t desc, cid
select * from dbo.fi(17)
select s.k, f.id from dbo.s s cross apply dbo.fi(s.k) f
select s.k, f.id from dbo.s s cross apply dbo.fm(s.k) f
select o.id, dbo.fs(o.id) from dbo.o o where o.cid = 17
select id from dbo.o where id = dbo.fs(5)
select id from dbo.o where cid = dbo.fs(5)
exec dbo.pk @id = 5
exec dbo.pk @c = 17
exec dbo.pk @code = 'C000123'
exec dbo.pi @id = 5, @c = null
exec dbo.pi @id = null, @c = 17
exec sp_executesql N'select id from dbo.o where id = @i', N'@i int', @i = 5
exec sp_executesql N'select id from dbo.o where code = @i', N'@i nvarchar(20)', @i = N'C000123'
exec sp_executesql N'select id from dbo.o where code like @i + ''%''', N'@i varchar(20)', @i = 'C00012'
update dbo.vo set amt = 3 where id = 77
update v set amt = 3 from dbo.vo v where v.id = 77
delete from dbo.l where oid in (select id from dbo.o where cid = 17)
update dbo.o set amt = (select max(v) from dbo.s where s.k = o.id) where id in (select k from dbo.s where k < 100)
update o set amt = x.n from dbo.o o cross apply (select count(*) n from dbo.l l where l.oid = o.id) x where o.cid = 17
update o set amt = x.n from dbo.o o join (select oid, count(*) n from dbo.l group by oid) x on x.oid = o.id where o.cid = 17
update dbo.o set amt = x.n from (select oid, count(*) n from dbo.l where sku = 'S1' group by oid) x where x.oid = dbo.o.id
with x as (select id, amt, row_number() over (order by id) rn from dbo.o where cid = 17) update x set amt = rn
with x as (select id, row_number() over (partition by cid, st order by id) rn from dbo.o where cid = 17) delete x where rn > 1
with x as (select top (5) * from dbo.o where st = 1 order by d) update x set amt = 0
with x as (select top (5) * from dbo.o where st = 1 order by d) delete x
delete top (10) from dbo.o where cid = 17
delete o from dbo.o o left join dbo.l l on l.oid = o.id where l.oid is null and o.cid = 17
delete o from dbo.o o, dbo.s s where s.k = o.id
delete from dbo.o where id in (select k from dbo.s where v = 1) or id = 900
delete dbo.o where exists (select 1 from dbo.s s where s.k = dbo.o.id) and cid < 100000
merge dbo.o t using (values (5, 1), (77, 2)) s (k, v) on t.id = s.k when matched then update set amt = s.v;
merge dbo.o t using dbo.s s on s.k = t.id when matched then update set amt = s.v when not matched then insert (cid, code, ncode, d, dt, amt, st, big, g) values (1, concat('Z', s.k), 'z', '2020-01-01', '2020-01-01', 1, 1, 1, newid());
merge dbo.o t using (select oid, count(*) n from dbo.l where sku = 'S1' group by oid) s on s.oid = t.id when matched then update set amt = s.n;
merge dbo.s t using (select id, cid from dbo.o where cid = 17) s on s.id = t.k when matched then update set v = s.cid when not matched by target then insert (k, v) values (s.id, s.cid) when not matched by source and t.v = 1 then delete;
select id, cid into #x from dbo.o where cid = 17; select o.id from dbo.o o join #x x on x.id = o.id
select id, cid into #x from dbo.o where cid < 50; create index ix on #x (cid); select count(*) from #x x join dbo.o o on o.cid = x.cid and o.id = x.id
select id into #x from dbo.o where cid = 17; update o set amt = 2 from dbo.o o where exists (select 1 from #x x where x.id = o.id)
select id into #x from dbo.o where cid = 17; delete l from dbo.l l where l.oid in (select id from #x)
select id into #x from dbo.o where cid = 17; delete dbo.l from #x where #x.id = l.oid
select cid, sum(amt) over (partition by cid) from dbo.o where cid = 17
select id, lag(id) over (partition by cid order by id) from dbo.o where cid = 17
select id, sum(amt) over (partition by cid order by id rows unbounded preceding) from dbo.o where cid in (17, 18)
select count(*) from (select id, sum(amt) over (partition by cid order by id rows between 2 preceding and current row) x from dbo.o) y where x > 100
select count(*) from (select id, sum(amt) over (partition by st order by id) x from dbo.o) y where x > 100
select count(*) from (select id, avg(amt) over (partition by st order by id rows between 500 preceding and 500 following) x from dbo.o) y where x > 100
select count(*) from (select id, max(amt) over (order by id rows between 1000 preceding and current row) x from dbo.o) y where x > 100
select count(*) from (select id, first_value(amt) over (partition by st order by d desc) x from dbo.o) y where x > 100
select count(*) from (select id, ntile(10) over (order by d) x from dbo.o) y where x = 3
select count(*) from (select id, dense_rank() over (order by cid) x from dbo.o) y where x = 3
select max(id), min(id), max(d), min(d) from dbo.o
select max(d) from dbo.o where cid = 17
select st, count(*), max(d) from dbo.o group by st
select year(d), month(d), count(*) from dbo.o group by year(d), month(d) order by 1, 2
select cid, st, count(*) from dbo.o where cid < 100 group by grouping sets ((cid), (st), ()) order by cid, st
select st, [1], [2] from (select st, cid, amt from dbo.o where cid in (1, 2)) p pivot (sum(amt) for cid in ([1], [2])) q
select string_agg(code, ',') within group (order by id) from dbo.o where cid = 17
select distinct st from dbo.o
select count(distinct cid) from dbo.o
select count(distinct code) from dbo.o
select id from dbo.o where id = 5 or code = 'C000123' or cid = 17
select id from dbo.o where (id = 5 or cid = 17) and st = 2
select id from dbo.o where id in (5, 6, 7, 8) and code like 'C%'
select id from dbo.o where d >= '2020-01-05' and d < dateadd(day, 1, '2020-01-05') and st = 1
select id from dbo.o where convert(date, d) = '2020-01-05'
select id from dbo.o where cast(d as date) between '2020-01-05' and '2020-01-06' and st = 1
select id from dbo.o where code like 'C00012_'
select id from dbo.o where code like '%123'
select id from dbo.o where ncode = 'N000123' and code = N'C000123'
select id from dbo.o where cid = '17'
select id from dbo.o where code in ('C000001', 'C000002') and note is null
select id from dbo.o where charindex('123', code) > 0
select id from dbo.o where isnull(note, '') = ''  and id < 1000
select id from dbo.o where case when st = 1 then cid else id end = 17
select id from dbo.o where cid = 17 and amt = (select max(amt) from dbo.o where cid = 17)
select id from dbo.o where cid = 17 and amt > all (select amt from dbo.o where cid = 18)
select id from dbo.o where id > any (select k from dbo.s) and id < 100
select a.id, b.id from dbo.o a join dbo.o b on b.id = a.id + 1 where a.cid = 17
select a.id, b.id from dbo.o a join dbo.o b on b.id between a.id and a.id + 2 where a.cid = 17
select a.id, b.id from dbo.o a join dbo.o b on b.code = a.code and b.id <> a.id where a.cid = 17
select count(*) from dbo.o a join dbo.o b on a.id = b.id and a.cid = b.cid
select count(*) from dbo.o a join dbo.o b on a.cid = b.cid and a.st = b.st where a.cid < 50
select count(*) from dbo.o a join dbo.o b on a.code = b.code or a.id = b.id where a.cid = 17
select count(*) from dbo.o a join dbo.s s on s.k = a.id or s.k = a.cid
select count(*) from dbo.o a left join dbo.s s on s.k = a.id and s.v > 0
select count(*) from dbo.o a full join dbo.l l on l.oid = a.id
select count(*) from dbo.o o join dbo.l l on l.oid = o.id where l.sku = 'S1' and o.st = 2
select count(*) from dbo.o o join dbo.l l on l.oid = o.id join dbo.s s on s.k = o.cid where s.v = 1
select count(*) from dbo.l l, dbo.o o, dbo.s s where l.oid = o.id and s.k = o.id
select count(*) from dbo.s s, dbo.l l, dbo.o o where l.oid = o.id and s.k = l.oid and o.cid > 0
declare @i int = 0, @n int = 0; while @i < 200 begin select @n += count(*) from dbo.o where id = @i; set @i += 1 end; select @n
declare @i int = 0; while @i < 200 begin update dbo.o set amt = amt + 1 where id = @i; set @i += 1 end
declare @i int = 0; while @i < 100 begin insert dbo.s (k, v) values (@i + 1000000, 1); set @i += 1 end
declare @i int, @n int = 0; declare c cursor local fast_forward for select id from dbo.o where cid < 5; open c; fetch next from c into @i; while @@fetch_status = 0 begin set @n += @i; fetch next from c into @i end; select @n
declare @i int, @n int = 0; declare c cursor local for select id from dbo.o where cid < 5; open c; fetch next from c into @i; while @@fetch_status = 0 begin set @n += @i; fetch next from c into @i end; select @n
declare @i int, @n int = 0; declare c cursor local static for select id from dbo.o where cid < 5 order by d; open c; fetch next from c into @i; while @@fetch_status = 0 begin set @n += @i; fetch next from c into @i end; select @n
declare @i int, @n int = 0; declare c cursor local keyset for select id from dbo.o where cid < 5; open c; fetch next from c into @i; while @@fetch_status = 0 begin update dbo.o set amt = 1 where current of c; set @n += 1; fetch next from c into @i end; select @n
declare @n int = 0; select @n = @n + cid from dbo.o where id < 500; select @n
declare @s varchar(max) = ''; select @s = @s + code + ',' from dbo.o where id < 500 order by id; select len(@s)
if exists (select * from dbo.o where cid = 17) select 1 else select 0
if (select count(*) from dbo.o where cid = 17) > 0 select 1
if not exists (select * from dbo.o where code = 'nope') select 1
with n as (select 1 i union all select i + 1 from n where i < 90) select count(*) from n
with n as (select 1 i union all select i + 1 from n where i < 2000) select count(*) from n option (maxrecursion 0)
with n as (select cast('2020-01-01' as date) d union all select dateadd(day, 1, d) from n where d < '2020-03-01') select n.d, count(o.id) from n left join dbo.o o on o.d >= n.d and o.d < dateadd(day, 1, n.d) group by n.d option (maxrecursion 0)
with n as (select value i from generate_series(1, 60)) select n.i, count(o.id) from n left join dbo.o o on datediff(day, '2020-01-01', o.d) = n.i group by n.i
select x.code, (select count(*) from dbo.o y where y.code < x.code and y.cid = 17) from dbo.o x where x.cid = 17
select o.id, stuff((select ',' + l.sku from dbo.l l where l.oid = o.id order by l.ln for xml path('')), 1, 1, '') from dbo.o o where o.cid = 17
select o.id, (select l.sku, l.qty from dbo.l l where l.oid = o.id for json path) from dbo.o o where o.cid = 17
