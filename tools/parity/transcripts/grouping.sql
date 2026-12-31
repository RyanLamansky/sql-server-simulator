-- ## grouping 1
create table p (id int primary key, name varchar(20), price decimal(9, 2), cat int, tags varchar(50), added datetime2(0)); insert p values (1, 'apple', 1.5, 1, 'red,green', '2026-01-01 10:00'), (2, 'pear', 2, 1, 'green', '2026-01-02 11:30'), (3, 'plum', null, 2, null, '2026-02-01'), (4, 'fig', 3.25, null, '', '2026-02-15 23:59:59'), (5, 'kiwi', 0.75, 2, 'green,brown,fuzzy', '2026-03-01')
go
create table k (id int primary key, name varchar(20)); insert k values (1, 'tree'), (2, 'vine'), (3, 'none')
go
select t.value, count(*) n, string_agg(p.name, '|') within group (order by p.name) names from p cross apply string_split(p.tags, ',') t where t.value <> '' group by t.value order by n desc, t.value
go
select p.* from p where exists (select 1 from string_split(p.tags, ',') s where s.value in ('red', 'brown')) order by id
go
declare @ids varchar(50) = '1,3,5'; select id from p where id in (select cast(value as int) from string_split(@ids, ',')) order by id
go
declare @j nvarchar(max) = N'[{"id":1,"q":2},{"id":4,"q":5}]'; select p.name, j.q, p.price * j.q t from openjson(@j) with (id int, q int) j join p on p.id = j.id order by p.id
go
select k.name, p.name from k left join p on p.cat = k.id and p.price > 1 order by k.id, p.id
go
select k.name, count(p.id) n, avg(p.price) a, sum(p.price) s from k left join p on p.cat = k.id group by k.name order by k.name
go
select name, price, rank() over (order by price desc) r, sum(price) over (order by id) s from p order by id
go
select year(added) y, month(added) m, count(*) n from p group by year(added), month(added) order by y, m
go
select * from p where added >= '2026-02-01' and added < dateadd(month, 1, '2026-02-01') order by id
go
select cat, max(case when price > 1 then name end) m from p group by cat having count(*) > 1 order by cat
go
select top 1 with ties name from p order by len(name)
go
select coalesce(k.name, 'n/a') c, p.name from p full join k on k.id = p.cat order by c, p.name
go
select p.name, x.n from p outer apply (select count(*) n from p q where q.cat = p.cat and q.id <> p.id) x order by p.id
go
select name from p where name like '[a-k]%' order by name
go
select name from p where name like '%i%' escape '\' and price is not null order by name
go
select isnull(price, 0) + 1 a, price + 1 b, price * 1.1 c, price / 3 d from p order by id
go
select id, choose(cat, 'x', 'y') c, iif(price is null, 'np', 'p') i from p order by id
go
select convert(varchar(10), added, 120) a, convert(varchar(8), added, 108) b, format(added, 'dd MMM yyyy') c from p order by id
go
select name, replace(tags, ',', ' ') r, len(tags) l, charindex(',', tags) c, substring(tags, 1, 3) s from p order by id
go
select cat, name from (select *, row_number() over (partition by cat order by price desc, id) rn from p) x where rn = 1 order by cat
go
select a.name, b.name from p a join p b on b.cat = a.cat and b.id > a.id order by a.id
go
select (select name, price from p where id < 3 order by id for json path, root('items')) j
go
select (select id [@id], name from p where id < 3 order by id for xml path('p'), root('r'), type) x
go
select sum(iif(cat = 1, 1, 0)) c1, sum(iif(cat = 2, 1, 0)) c2, count(cat) n, count(distinct cat) d from p
go
select datediff(day, min(added), max(added)) d, datediff(hour, '2026-01-01', max(added)) h from p
go
select id from p where not (price > 1) order by id
go
select id from p where price not in (1.5, 2) order by id
go
select id from p where cat not in (select id from k where id > 1) order by id
go
select id from p where cat <> all (select id from k where id = 3) order by id
go
select try_cast(tags as int) a, try_convert(date, name) b, parse('1,234.5' as decimal(9, 2) using 'en-US') c from p where id = 1
go
insert p (id, name) select max(id) + 1, 'new' from p; select id, name, price from p where id = 6; delete p where id = 6
go
update p set price = price * 1.1, name = upper(name) where cat = 1; select id, name, price from p where cat = 1 order by id
go
update p set price = k.id from p join k on k.id = p.cat; select id, price from p order by id
go
begin tran; delete p where cat = 2; select count(*) from p; rollback; select count(*) from p
go
declare @n int; select @n = count(*) from p where price > 1; if @n > 2 select 'many' else select 'few'
go
select name, value from p cross apply (values ('price', cast(price as varchar(20))), ('cat', cast(cat as varchar(20)))) v(k, value) where id < 3 order by id, k
go
select greatest(1, 2, null) g, least('b', 'a') l, isnull(nullif('', ''), 'e') e, concat('a', null, 1) c, left('abc', 2) + right('abc', 1) lr
go
select grouping(cat) g, cat, sum(price) s from p group by cat with rollup order by g, cat
go
select stdev(price) s, var(price) v from p
go
select approx_count_distinct(cat) a from p
go
select p.name, lead(p.name) over (order by p.id) n, lag(p.price, 1, 0) over (order by p.id) l from p order by p.id
go

-- ## grouping 2
create table t (s varchar(20), i int, j int); insert t values ('abc', null, null); select nullif(s, cast(null as int)) from t
go
select nullif(s, i) from t
go
select case s when cast(null as int) then 1 else 2 end from t
go
select case s when i then 1 else 2 end from t
go
select case s when null then 1 when i then 3 else 2 end from t
go
declare @n int; select nullif(s, @n) from t
go
declare @n int; select case when s = @n then 1 else 2 end from t
go
declare @n int; if 'abc' = @n select 1 else select 2
go
declare @n int, @s varchar(9) = 'abc'; if @s = @n select 1 else select 2
go
declare @n int, @s varchar(9) = 'abc'; if @s = null select 1 else select 2
go
select case i when 'abc' then 1 else 2 end from t
go
select case null when 'abc' then 1 else 2 end
go
select case when s in (null, i) then 1 else 2 end from t
go
select case when s between null and i then 1 else 2 end from t
go
select case when s between i and null then 1 else 2 end from t
go
select case when null in (select s from t) then 1 else 2 end
go
select case when s = any (select null) then 1 else 2 end from t
go
select count(*) from t a join t b on a.s = null
go
select nullif(s, null + 1) from t
go
select case when s = null + 1 then 1 else 2 end from t
go
select case when s is distinct from null then 1 else 2 end from t
go
select case when s is distinct from i then 1 else 2 end from t
go
select count(*) from t where s = (select null)
go
select count(*) from t where s = nullif(1, 1)
go
merge t using (select null k) x on t.s = x.k when matched then delete; select @@rowcount
go

-- ## grouping 3
create table t (s varchar(20), i int); insert t values ('abc', null)
go
select count(*) from t join (select null n) x on t.s = x.n
go
select count(*) from t left join (select null n) x on t.s = x.n
go
select count(*) from t, (select null n) x where t.s = x.n
go
select count(*) from t join (select null n) x on t.s = x.n and t.s > ''
go
select count(*) from t join (select null n) x on case when t.s = x.n then 1 else 0 end = 1
go
create table u (j int, k int); insert u values (1, 5)
go
select case when t.s = u.j then 1 else 2 end from t left join u on u.k = 6
go
select case when t.s = u.j then 1 else 2 end from t left join u on u.k = t.i
go
select t.s + u.j from t left join u on u.k = 6
go
select count(*) from t left join u on u.k = 6 where t.s = u.j
go
select count(*) from t left join u on u.k = 6 where t.s = u.j or u.k is null
go
select case when s = (select j from u where k = 6) then 1 else 2 end from t
go
select count(*) from t where s = (select j from u where k = 6)
go
select count(*) from t where s in (select i from t)
go
select count(*) from t where i in (select s from t)
go
select count(*) from t where not exists (select 1 from u where u.j = t.s)
go

-- ## grouping 4
create table t (id int, i int, s varchar(20)); insert t values (1, 1, 'abc'), (2, null, ''), (3, 3, ' ')
go
select id from t where i = 'abc' or 1 = 1
go
select id from t where i = s or 1 = 1
go
select id from t where id = 1/0 or 1 = 1
go
select id from t where 1 = 1 or id = 1/0
go
select id from t where 1 = 1 or i/0 = 1
go
select id from t where i/0 = 1 or 1 = 1
go
select id from t where (1 = 0 and i = 'abc') or id = 1
go
select id from t where (i = 'abc' and 1 = 0) or id = 1
go
select id from t where (1 = 0 and id = 1/0) or id = 1
go
select id from t where (id = 1 and (1 = 1 or i = 'abc'))
go
select id from t where not (1 = 1 or i = 'abc')
go
select id from t where not (1 = 0 and i = 'abc')
go
select id from t where 1 = 1 and (1 = 1 or i = 'abc') and id < 3
go
select id from t where (1 = 1 or i = 'abc') and id < 3 and i = 'x'
go
select case when 1 = 1 or i = 'abc' then 1 else 0 end from t
go
select case when i = s or 1 = 1 then 1 else 0 end from t
go
select count(*) from t a join t b on 1 = 1 or a.i = 'abc'
go
select count(*) from t a left join t b on a.id = b.id and (1 = 1 or a.i = 'abc')
go
select id from t where null = 1 or i = 'abc'
go
select id from t where id = 1 or (null = 1 and i = 'abc')
go
select count(*) from t having 1 = 1 or max(i) = 'abc'
go
select count(*) from t having max(i) = 'abc' or 1 = 1
go
update t set s = 'q' where 1 = 1 or i = 'abc'; select @@rowcount
go
delete t where 1 = 0 and i = 'abc'; select @@rowcount
go
select id from t where 'x' is not null or i = 'abc'
go
select id from t where 'x' = 'x' or i = 'abc'
go
select id from t where exists (select 1) or i = 'abc'
go
select id from t where 1 in (1, 2) or i = 'abc'
go
select id from t where 'a' like '%' or i = 'abc'
go
select id from t where getdate() > '2000-01-01' or i = 'abc'
go

-- ## grouping 5
create table h (id int not null, n int null, st int not null); create table k (id int not null primary key, n int null, st int not null check (st in (1,2,3)), u int not null check (u > 0 and u < 10)); create table e (id int not null primary key, n int null, st int not null); create table e2 (id int not null, st int not null); insert h values (1, 1, 1), (2, null, 2); insert k values (1, 1, 1, 1), (2, null, 2, 2); create index ie2 on e2 (id)
go
declare @s varchar(9) = 'abc'; select count(*) from h where id is null and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where n is null and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id = 1 and id = 2 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id > 5 and id < 3 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id >= 5 and id < 5 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id > 5 and id < 6 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id in (1, 2) and id = 3 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id = 1 and id <> 1 and st = @s
go
declare @s varchar(9) = 'abc', @i int = 1, @j int = 2; select count(*) from h where id = @i and id = @j and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where id between 5 and 3 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where n = 1 and n is null and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from k where st = 5 and n = @s
go
declare @s varchar(9) = 'abc'; select count(*) from k where st > 10 and n = @s
go
declare @s varchar(9) = 'abc'; select count(*) from k where u = 10 and n = @s
go
declare @s varchar(9) = 'abc'; select count(*) from k where st = 5 and st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h where not exists (select 1 from e where e.id = h.id and e.st = @s)
go
declare @s varchar(9) = 'abc'; select count(*) from h where not exists (select 1 from e2 where e2.id = h.id and e2.st = @s)
go
declare @s varchar(9) = 'abc'; select count(*) from h where not exists (select 1 from e2 where e2.st = @s)
go
declare @s varchar(9) = 'abc'; select count(*) from h where exists (select 1 from k where k.id = h.id and k.st = @s)
go
declare @s varchar(9) = 'abc'; select count(*) from h left join e on e.id = h.id and e.st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h left join e2 on e2.id = h.id and e2.st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h join e on e.id = h.id and e.st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h join e2 on e2.id = h.id and e2.st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h join e on e.id = h.id where e.st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from h join e on e.id = h.id where h.st = @s
go
declare @s varchar(9) = 'abc'; select count(*) from e join h on e.id = h.id where e.st = @s
go
declare @s varchar(9) = 'abc'; select (select count(*) from e where e.id = h.id and e.st = @s) from h
go
declare @s varchar(9) = 'abc'; select (select count(*) from e2 where e2.id = h.id and e2.st = @s) from h
go
declare @s varchar(9) = 'abc'; select count(*) from h cross apply (select top 1 1 x from e where e.id = h.id and e.st = @s) q
go
declare @s varchar(9) = 'abc'; select count(*) from h where id in (select id from e where st = @s)
go
declare @s varchar(9) = 'abc'; select count(*) from h where h.st = 1 and h.st = @s
go
declare @s varchar(9) = '1'; select count(*) from h where h.st = 1 and h.st = @s
go
select count(*) from h where id is null and st = 'abc'
go
update h set n = 5 where id is null and st = 'abc'
go
delete h where id = 1 and id = 2 and st = 'abc'
go
select 1/0 from h where id is null
go
select count(*) from h where id is null and n = 1/0
go

-- ## grouping 6
create table g (i int, s varchar(9), d date, n int not null); insert g values (null, 'abc', null, 1); create table e (i int, s varchar(9), d date, n int not null); create table ek (i int primary key, v int); create table c (i int not null primary key, st int not null check (st in (1, 2)), u int not null check (u > 0 and u < 10)); insert c values (1, 1, 1)
go
select count(*) from g where n is null and i = 'x'; select count(*) from g where n = 1 and n = 2 and i = 'x'; select count(*) from g where n > 5 and n < 3 and i = 'x'; select count(*) from g where n between 5 and 3 and i = 'x'
go
select count(*) from g where n in (1, 2) and n = 3 and i = 'x'; select count(*) from g where n = 1 and n <> 1 and i = 'x'; select count(*) from c where st = 5 and u = 'x'; select count(*) from c where u >= 10 and st = 'x'
go
select count(*) from g where not exists (select 1 from ek where ek.i = g.n and ek.v = 'x'); select count(*) from g left join ek on ek.i = g.n and ek.v = 'x'
go
select 1 from g where n > 5 and n < 6 and i = 'x'
go
select 1 from g where i is null and i = 'x'
go
declare @a int = 1, @b int = 2; select 1 from g where n = @a and n = @b and i = 'x'
go
select 1 from g left join e on e.n = g.n and e.i = 'x'
go

-- ## grouping 7
create table g (i int, s varchar(9), d date, n int not null); insert g values (null, 'abc', null, 1); create table e (i int, s varchar(9), d date, n int not null); create table k (i int primary key, v int); create table c (i int not null primary key, st int not null check (st in (1, 2)), u int not null check (u > 0 and u < 10)); insert c values (1, 1, 1); create table ek (i int primary key, v int); insert k values (1, null), (2, 5)
go
select 1 from e where i = 'x'
go
select 1 from e where 'x' = i
go
select 1 from e where n = 1 or i = 'x'
go
select 1 from e where i between 1 and 'x'
go
select 1 from e where i not in (1, 'x')
go
select 1 from e where d = '20201301'
go
select 1 from g where i = '5000000000'
go
select count(*) from e where i = 'x'
go
select i + 'x' from e
go
select 1 from g left join e on e.i = 'x'
go
select 1 from e order by i + 'x'
go
declare @s varchar(9) = 'x'; select 1 from e where i = @s
go
update e set n = 2 where i = 'x'
go
delete e where i = 'x'
go
insert e (n) select 1 from g where i = 'x'
go
select 1 from ek where i = 'x'
go
select v + 'x' from k where i > 9
go
declare @x int; set @x = (select count(*) from e where i = 'x')
go
select 1 from g where not exists (select 1 from e where i = 'x')
go
select 1 from g where i = s
go
select case when i = s then 1 else 0 end from g
go
select case when i = 'x' then 1 else 0 end from g
go
select 1 from g where i in (1, s)
go
select i + s from g
go
select nullif(i, 'x') from g
go
declare @i int; select 1 where @i = 'x'
go
select nullif(s, i) from g
go
select case s when null then 1 when i then 2 end from g
go
select 1 from g where s in (null, i)
go
select 1 from g where null = 1 or i = 'x'
go
select 1 from g where n > 5 and n < 6 and i = 'x'
go
declare @a int = 1, @b int = 2; select 1 from g where n = @a and n = @b and i = 'x'
go
select 1 from g left join e on e.n = g.n and e.i = 'x'
go
declare @i int = 1; select 1 from g where @i = 1 or i = 'x'
go
select 1 from g cross join (select cast(null as int) c) x where g.s = x.c
go
create table h (i int check (i = 'x'), s varchar(5)); insert h (s) values ('a')
go
select count(*) from (select 1 a from g where i = 'x' and 1 = 0) q
go
select count(*) from (select top 0 1 a from g where i = 'x') q
go
select count(*) from (select case when i = 'x' then 1 else 0 end a from e) q
go
select count(*) from (select 1 a from ek where i = 1 and v = 'x') q
go
select count(*) from (select 1 a from k where i = 9 and v = 'x') q
go
if exists (select 1 from e where i = 'x') select 1 else select 2
go
if exists (select 1 from e where i = 1 / 0) select 1 else select 2
go
select case when exists (select 1 from e where i = 'x') then 1 else 0 end
go
select coalesce((select n from e where i = 'x'), 5)
go
select isnull(n, 'x') from g
go
select count(*) from g where i = ''
go
declare @s varchar(9); select count(*) from g where i = @s
go
select count(*) from g where s = 'x' or i = '5'
go
select count(*) from g where 1 = 1 or i = 'x'
go
select count(*) from g where i = 'x' or 1 = 1
go
select count(*) from g where i = 1 / 0 or 'a' is not null
go
select count(*) from g where (1 = 0 and i = 'x') or n = 1
go
select count(*) from g where n = 1 and not (1 = 0 and i = 1 / 0)
go
select count(*) from g a join g b on 1 = 1 or a.i = 'x'
go
select count(*) from g where n is null and i = 'x'
go
select count(*) from g where i is null and i = 'x'
go
declare @x char(1) = 'x'; select count(*) from g where n = 1 and n = 2 and i = @x
go
declare @x char(1) = 'x'; select count(*) from g where n > 5 and n < 3 and i = @x
go
declare @x char(1) = 'x'; select count(*) from g where n between 5 and 3 and i = @x
go
declare @x char(1) = 'x'; select count(*) from g where n in (1, 2) and n = 3 and i = @x
go
declare @x char(1) = 'x'; select count(*) from g where n = 1 and n <> 1 and i = @x
go
declare @x char(1) = 'x'; select count(*) from c where st = 5 and u = @x
go
declare @x char(1) = 'x'; select count(*) from c where u >= 10 and st = @x
go
select count(*) from g where not exists (select 1 from ek where ek.i = g.n and ek.v = 'x')
go
select count(*) from g left join ek on ek.i = g.n and ek.v = 'x'
go
select case s when null then 1 when 'abc' then 2 end from g
go
select count(*) from g where nullif(s, null) = 'abc'
go
select count(*) from g where nullif(s, cast(null as int)) = 'abc'
go
select count(*) from g where s = null + 1
go
select count(*) from g where s = (select null)
go
select count(*) from g where s between null and i
go
select count(*) from g where s in (null, 'abc')
go
select count(*) from g where s + iif(i > 0, 'x', null) = 'abcx' or n = 1
go
select count(*) from g where s + case when i > 0 then 'x' else null end = 'abcx' or n = 1
go
select count(*) from g where s + (null + null) is null
go
select count(*) from g cross join (select null c) x where g.s = x.c or n = 1
go
select count(*) from g join (select null c) x on g.s = x.c
go
select count(*) from g left join (select null c union all select null) x on g.s = x.c
go

-- ## grouping 8
create table a(id int primary key, k int, s varchar(10)); insert a values(1,1,'a'),(2,2,'b'); create table vs(k varchar(10) primary key, n int); insert vs values('1',1),('01',null),('2',5); create table cp(k varchar(10) collate Latin1_General_BIN2 not null primary key, n int); insert cp values('a',1),('A',2)
go
create table t(id int primary key, x int, s datetime2 generated always as row start, e datetime2 generated always as row end, period for system_time(s,e)) with (system_versioning = on (history_table = dbo.th)); insert t(id,x) values(1,1),(2,2); update t set x = 3
go
create view vt as select id, x from t
go
select a.id, count(b.k) c, sum(b.n) s, max(b.n) m, count(*) r, avg(b.n) v from a left join vs b on b.k = a.k group by a.id order by a.id
go
select a.id, count(b.k) c, sum(b.n) s, max(b.n) m, count(*) r from a join cp b on b.k = a.s collate Latin1_General_CI_AS group by a.id order by a.id
go
select id, sum(x) s, count(*) c from (select id, x from t for system_time all) q group by id order by id
go
select id, sum(x) s, count(*) c, min(x) m from vt for system_time all group by id order by id
go
select id, sum(x) s, count(*) c, min(x) m from t for system_time all group by id order by id
go
select distinct id from (select id from t for system_time all) q order by id
go
select distinct id from vt for system_time all order by id
go
select distinct a.id from a join vs b on b.k = a.k order by a.id
go
select a.id, (select sum(b.n) from vs b where b.k = a.k) s from a order by a.id
go
declare c cursor local for select distinct a.id from a join vs b on b.k = a.k; open c; declare @i int; fetch next from c into @i; while @@fetch_status = 0 begin print @i; fetch next from c into @i end
go
select a.id, string_agg(b.k, ',') within group (order by b.k) s, stdev(b.n) d, count_big(distinct b.n) e from a left join vs b on b.k = a.k group by a.id order by a.id
go

-- ## grouping 9
create view zz_iv as select Id, g, v from zz_i
go
create view zz_ivr as select Id as k, g as h from zz_i
go
select count(identitycol) from zz_iv
go
select count(identitycol) from zz_ivr
go
select count(identitycol) from zz_ive
go
select count(identitycol) from (select * from zz_i) d
go
select count(identitycol) from (select v, Id, g from zz_iv) d
go
select count(identitycol) from zz_i a join zz_iv b on a.Id = b.Id
go
with c as (select * from zz_i) select count(identitycol) from c
go
with c as (select * from zz_iv) select count(identitycol) from c
go
select count(b.identitycol) from zz_i a join zz_iv b on a.Id = b.Id
go
select x.identitycol from zz_i a cross apply (select a.Id, a.g) x
go
begin tran; update zz_iv set v = 1 where identitycol is not null; select @@rowcount; rollback
go
begin tran; delete zz_iv where identitycol is not null; select @@rowcount; rollback
go
begin tran; update a set v = 1 from zz_iv a where a.identitycol is not null; select @@rowcount; rollback
go
begin tran; with c as (select * from zz_i) update c set v = 1 where identitycol is not null; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.identitycol is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i using (select 1 x) s on identitycol is not null when matched then update set v = 3; select @@rowcount; rollback
go
begin tran; merge zz_i t using zz_iv s on t.Id = s.Id and s.identitycol is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.Id = s.x when matched and t.identitycol is not null then delete; select @@rowcount; rollback
go
begin tran; declare @o table (o sql_variant); merge zz_i t using (select 1 x) s on t.Id = s.x when matched then delete output deleted.identitycol into @o; select count(o) from @o; rollback
go
begin tran; declare @o table (o sql_variant); update zz_i set v = 2 output inserted.identitycol into @o; select count(o) from @o; rollback
go
begin tran; insert zz_i (identitycol, v) values (null, 3); rollback
go
begin tran; update zz_i set identitycol = default; rollback
go
select 1 from zz_i group by identitycol
go
select sum(1) over (order by identitycol) from zz_i
go
select (select max(b.identitycol) from zz_i b where b.Id = a.identitycol) from zz_i a
go
select top 1 1 from zz_i order by identitycol
go
select identitycol as identitycol from zz_i
go
select 1 as identitycol
go
select count(rowguidcol) from zz_iv
go
select count(rowguidcol) from zz_ivr
go
select count(rowguidcol) from zz_ive
go
select count(rowguidcol) from (select * from zz_i) d
go
select count(rowguidcol) from (select v, Id, g from zz_iv) d
go
select count(rowguidcol) from zz_i a join zz_iv b on a.Id = b.Id
go
with c as (select * from zz_i) select count(rowguidcol) from c
go
with c as (select * from zz_iv) select count(rowguidcol) from c
go
select count(b.rowguidcol) from zz_i a join zz_iv b on a.Id = b.Id
go
select x.rowguidcol from zz_i a cross apply (select a.Id, a.g) x
go
begin tran; update zz_iv set v = 1 where rowguidcol is not null; select @@rowcount; rollback
go
begin tran; delete zz_iv where rowguidcol is not null; select @@rowcount; rollback
go
begin tran; update a set v = 1 from zz_iv a where a.rowguidcol is not null; select @@rowcount; rollback
go
begin tran; with c as (select * from zz_i) update c set v = 1 where rowguidcol is not null; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.rowguidcol is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i using (select 1 x) s on rowguidcol is not null when matched then update set v = 3; select @@rowcount; rollback
go
begin tran; merge zz_i t using zz_iv s on t.Id = s.Id and s.rowguidcol is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.Id = s.x when matched and t.rowguidcol is not null then delete; select @@rowcount; rollback
go
begin tran; declare @o table (o sql_variant); merge zz_i t using (select 1 x) s on t.Id = s.x when matched then delete output deleted.rowguidcol into @o; select count(o) from @o; rollback
go
begin tran; declare @o table (o sql_variant); update zz_i set v = 2 output inserted.rowguidcol into @o; select count(o) from @o; rollback
go
begin tran; insert zz_i (rowguidcol, v) values (null, 3); rollback
go
begin tran; update zz_i set rowguidcol = default; rollback
go
select 1 from zz_i group by rowguidcol
go
select sum(1) over (order by rowguidcol) from zz_i
go
select (select max(b.rowguidcol) from zz_i b where b.Id = a.rowguidcol) from zz_i a
go
select top 1 1 from zz_i order by rowguidcol
go
select rowguidcol as rowguidcol from zz_i
go
select 1 as rowguidcol
go
select count($identity) from zz_iv
go
select count($identity) from zz_ivr
go
select count($identity) from zz_ive
go
select count($identity) from (select * from zz_i) d
go
select count($identity) from (select v, Id, g from zz_iv) d
go
select count($identity) from zz_i a join zz_iv b on a.Id = b.Id
go
with c as (select * from zz_i) select count($identity) from c
go
with c as (select * from zz_iv) select count($identity) from c
go
select count(b.$identity) from zz_i a join zz_iv b on a.Id = b.Id
go
select x.$identity from zz_i a cross apply (select a.Id, a.g) x
go
begin tran; update zz_iv set v = 1 where $identity is not null; select @@rowcount; rollback
go
begin tran; delete zz_iv where $identity is not null; select @@rowcount; rollback
go
begin tran; update a set v = 1 from zz_iv a where a.$identity is not null; select @@rowcount; rollback
go
begin tran; with c as (select * from zz_i) update c set v = 1 where $identity is not null; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.$identity is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i using (select 1 x) s on $identity is not null when matched then update set v = 3; select @@rowcount; rollback
go
begin tran; merge zz_i t using zz_iv s on t.Id = s.Id and s.$identity is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.Id = s.x when matched and t.$identity is not null then delete; select @@rowcount; rollback
go
begin tran; declare @o table (o sql_variant); merge zz_i t using (select 1 x) s on t.Id = s.x when matched then delete output deleted.$identity into @o; select count(o) from @o; rollback
go
begin tran; declare @o table (o sql_variant); update zz_i set v = 2 output inserted.$identity into @o; select count(o) from @o; rollback
go
begin tran; insert zz_i ($identity, v) values (null, 3); rollback
go
begin tran; update zz_i set $identity = default; rollback
go
select 1 from zz_i group by $identity
go
select sum(1) over (order by $identity) from zz_i
go
select (select max(b.$identity) from zz_i b where b.Id = a.$identity) from zz_i a
go
select top 1 1 from zz_i order by $identity
go
select $identity as $identity from zz_i
go
select 1 as $identity
go
select count($rowguid) from zz_iv
go
select count($rowguid) from zz_ivr
go
select count($rowguid) from zz_ive
go
select count($rowguid) from (select * from zz_i) d
go
select count($rowguid) from (select v, Id, g from zz_iv) d
go
select count($rowguid) from zz_i a join zz_iv b on a.Id = b.Id
go
with c as (select * from zz_i) select count($rowguid) from c
go
with c as (select * from zz_iv) select count($rowguid) from c
go
select count(b.$rowguid) from zz_i a join zz_iv b on a.Id = b.Id
go
select x.$rowguid from zz_i a cross apply (select a.Id, a.g) x
go
begin tran; update zz_iv set v = 1 where $rowguid is not null; select @@rowcount; rollback
go
begin tran; delete zz_iv where $rowguid is not null; select @@rowcount; rollback
go
begin tran; update a set v = 1 from zz_iv a where a.$rowguid is not null; select @@rowcount; rollback
go
begin tran; with c as (select * from zz_i) update c set v = 1 where $rowguid is not null; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.$rowguid is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i using (select 1 x) s on $rowguid is not null when matched then update set v = 3; select @@rowcount; rollback
go
begin tran; merge zz_i t using zz_iv s on t.Id = s.Id and s.$rowguid is not null when matched then delete; select @@rowcount; rollback
go
begin tran; merge zz_i t using (select 1 x) s on t.Id = s.x when matched and t.$rowguid is not null then delete; select @@rowcount; rollback
go
begin tran; declare @o table (o sql_variant); merge zz_i t using (select 1 x) s on t.Id = s.x when matched then delete output deleted.$rowguid into @o; select count(o) from @o; rollback
go
begin tran; declare @o table (o sql_variant); update zz_i set v = 2 output inserted.$rowguid into @o; select count(o) from @o; rollback
go
begin tran; insert zz_i ($rowguid, v) values (null, 3); rollback
go
begin tran; update zz_i set $rowguid = default; rollback
go
select 1 from zz_i group by $rowguid
go
select sum(1) over (order by $rowguid) from zz_i
go
select (select max(b.$rowguid) from zz_i b where b.Id = a.$rowguid) from zz_i a
go
select top 1 1 from zz_i order by $rowguid
go
select $rowguid as $rowguid from zz_i
go
select 1 as $rowguid
go
drop view zz_iv, zz_ivr, zz_ive
go
drop table zz_i
go

-- ## grouping 10
drop table if exists zz_e; create table zz_e (id int identity(1,1) primary key, name varchar(50), dept varchar(20), salary money, hired datetime, mgr int null, active bit default 1, notes nvarchar(max)); insert zz_e (name, dept, salary, hired, mgr) values ('Ann', 'IT', 100, '20200105', null), ('Bob', 'IT', 200, '20210310', 1), ('Cy', 'HR', 150, '20190820', 1), ('Di', 'HR', null, '20220101', 3), ('Ed', null, 90, '20220630', 3)
go
select name [Name of], salary 'Pay' from zz_e order by [Name of]
go
select "name" from zz_e order by "name"
go
select e.name + ' (' + isnull(e.dept, '-') + ')' as who from zz_e e order by 1
go
select count(*), count(dept), count(distinct dept), sum(salary), avg(salary), min(hired), max(name) from zz_e
go
select dept, count(*) cnt from zz_e group by dept having count(*) > 1 order by count(*) desc, dept
go
select dept, count(*) cnt from zz_e group by all dept order by dept
go
select top 3 with ties name, salary from zz_e order by salary desc
go
select top 50 percent name from zz_e order by name
go
select * from (select row_number() over (order by salary desc) rn, name from zz_e) x where rn between 2 and 3
go
select name from zz_e where dept in ('IT', 'HR') and not salary is null order by name
go
select name from zz_e where not dept = 'IT'
go
select name from zz_e where dept <> 'IT' or dept is null order by name
go
select name from zz_e where hired >= '2021-01-01' and hired < dateadd(year, 1, '2021-01-01')
go
select name from zz_e where year(hired) = 2022 and month(hired) = 6
go
select name from zz_e where name like '[A-C]%' order by name
go
select convert(varchar, hired, 101), convert(varchar(10), hired, 120), convert(char(8), hired, 112), convert(varchar(5), hired, 108) from zz_e where id = 1
go
select datename(month, hired) + ' ' + datename(year, hired) from zz_e where id = 1
go
select datediff(day, hired, '20230101') / 365.25 from zz_e where id = 1
go
select dateadd(dd, 0, datediff(dd, 0, hired)), dateadd(mm, datediff(mm, 0, hired), 0), dateadd(ms, -3, dateadd(mm, datediff(mm, 0, hired) + 1, 0)) from zz_e where id = 2
go
select cast(floor(cast(hired as float)) as datetime) from zz_e where id = 2
go
select stuff((select ',' + name from zz_e order by name for xml path('')), 1, 1, '')
go
select dept, stuff((select ', ' + name from zz_e b where b.dept = a.dept order by name for xml path(''), type).value('.', 'varchar(max)'), 1, 2, '') names from zz_e a where dept is not null group by dept order by dept
go
declare @s varchar(max); select @s = coalesce(@s + ',', '') + name from zz_e order by id; select @s
go
declare @s varchar(8000) set @s = '' select @s = @s + name + ';' from zz_e select left(@s, len(@s) - 1)
go
select isnull(m.name, 'none') boss, e.name from zz_e e left outer join zz_e m on m.id = e.mgr order by e.id
go
select e.name from zz_e e where exists (select * from zz_e x where x.mgr = e.id) order by 1
go
select e.name, (select count(*) from zz_e x where x.mgr = e.id) subs from zz_e e order by subs desc, 1
go
with h as (select id, name, 0 lvl, cast(name as varchar(max)) path from zz_e where mgr is null union all select e.id, e.name, h.lvl + 1, h.path + '>' + e.name from zz_e e join h on h.id = e.mgr) select replicate('  ', lvl) + name, path from h order by path
go
select case when salary >= 150 then 'high' when salary is null then '?' else 'low' end band, count(*) from zz_e group by case when salary >= 150 then 'high' when salary is null then '?' else 'low' end order by band
go
select sum(case when dept = 'IT' then 1 else 0 end) it, sum(case dept when 'HR' then 1 else 0 end) hr from zz_e
go
select * from (select dept, salary from zz_e where dept is not null) s pivot (sum(salary) for dept in ([IT], [HR])) p
go
update zz_e set salary = salary * 1.1 where dept = 'IT'; select @@rowcount
go
update e set salary = isnull(e.salary, 0) + m.salary from zz_e e inner join zz_e m on e.mgr = m.id where e.id = 4; select salary from zz_e where id = 4
go
update zz_e set name = upper(left(name, 1)) + lower(substring(name, 2, len(name))); select name from zz_e order by id
go
delete from zz_e from zz_e e join zz_e m on e.mgr = m.id where m.name = 'nobody'; select @@rowcount
go
insert into zz_e (name, dept) select name + '2', dept from zz_e where id < 3; select scope_identity(), @@identity, ident_current('zz_e')
go
insert into zz_e (name) values ('Fay'); select scope_identity() as id
go
insert into zz_e default values; select count(*) from zz_e where name is null
go
insert zz_e (name) output inserted.id values ('Gus')
go
set identity_insert zz_e on; insert zz_e (id, name) values (100, 'Hal'); set identity_insert zz_e off; select name from zz_e where id = 100
go
delete top (1) from zz_e where id > 50; select @@rowcount
go
delete zz_e where id not in (select min(id) from zz_e group by name, dept); select count(*) from zz_e
go
with d as (select *, row_number() over (partition by dept order by id) r from zz_e) delete d where r > 2; select count(*) from zz_e
go
if exists (select 1 from zz_e where name = 'Ann') print 'yes' else print 'no'
go
if (select count(*) from zz_e) > 3 begin select 'many' end else begin select 'few' end
go
if object_id('tempdb..#t') is not null drop table #t; select id, name into #t from zz_e; select count(*) from #t; drop table #t
go
create table #t (id int primary key clustered, v varchar(10) not null default ('x')) insert #t (id) values (1) select * from #t drop table #t
go
declare @t table (id int identity, name varchar(50) not null, primary key (id)); insert into @t (name) select name from zz_e where name is not null order by id; select * from @t
go
declare @i int; set @i = 1; while @i <= 3 begin print @i; set @i = @i + 1; if @i = 3 break; continue; end
go
declare @name varchar(50) declare cur cursor for select name from zz_e where id < 4 open cur fetch next from cur into @name while @@fetch_status = 0 begin print @name fetch next from cur into @name end close cur deallocate cur
go
begin tran; update zz_e set name = 'X'; rollback tran; select count(*) from zz_e where name = 'X'
go
begin transaction t1 insert zz_e (name) values ('T') if @@error <> 0 rollback transaction t1 else commit transaction t1 select @@trancount
go
begin try select 1/0 end try begin catch select error_number() n, error_message() m, error_severity() s, error_state() st, error_line() l, error_procedure() p end catch
go
begin try begin tran insert zz_e (id) values (1) commit end try begin catch if @@trancount > 0 rollback; declare @m nvarchar(2000) = error_message(); raiserror(@m, 16, 1) end catch
go
declare @sql nvarchar(500), @c int; set @sql = N'select @c = count(*) from zz_e where dept = @d'; exec sp_executesql @sql, N'@d varchar(20), @c int output', @d = 'HR', @c = @c output; select @c
go
declare @sql varchar(500); set @sql = 'select top 1 name from zz_e order by id'; exec(@sql); execute (@sql)
go
select name from zz_e where id = 1 union all select 'total ' + cast(count(*) as varchar) from zz_e
go
select a.name, b.name from zz_e a, zz_e b where a.id = b.mgr and a.id = 1 order by b.id
go
select a.name, b.name from zz_e a cross join (select 'z' name) b where a.id = 1
go
select name, lag(name) over (order by id) p, lead(name, 1, '-') over (order by id) n from zz_e where id < 4
go
select name, sum(salary) over (order by id rows unbounded preceding) run from zz_e where id < 4 order by id
go
select name, salary, rank() over (order by salary desc) r, dense_rank() over (order by salary desc) d, ntile(2) over (order by salary desc) t from zz_e where salary is not null order by r, name
go
select coalesce(dept, 'all') d, count(*) from zz_e group by dept with rollup order by grouping(dept), d
go
select dept, active, count(*) from zz_e group by dept, active with cube order by 1, 2
go
select charindex('n', name), patindex('%[n]%', name), len(name), datalength(name), reverse(name), replace(name, 'n', 'N') from zz_e where id = 1
go
select right('00000' + cast(id as varchar(5)), 5), str(id, 5), str(12.345, 6, 2), replicate('0', 3 - len(id)) + convert(varchar, id) from zz_e where id = 1
go
select ltrim(rtrim('  a b  ')) + '|', space(3) + 'x', char(65) + char(13) + char(10) + 'b', ascii('A'), nchar(8364), unicode(N'€')
go
select isnumeric('12'), isdate('2020-02-30'), isdate('20200229'), nullif(1, 1), isnull(null, 'a'), coalesce(null, null, 3)
go
select round(12.345, 2), round(12.345, 2, 1), ceiling(1.2), floor(-1.2), abs(-3), power(2, 10), sqrt(16), sign(-5), 7 % 3, 7 / 2, 7 / 2.0, square(3), pi()
go
select getdate() - 1 where getdate() > '20200101'
having 1 = 0
go
select cast('2020-01-31' as datetime) + 1, dateadd(month, 1, '2020-01-31'), eomonth('2020-02-10'), day(eomonth('2021-02-01')), datepart(weekday, '20200105'), datepart(week, '20200105'), datepart(dy, '20200301')
go
drop table zz_e
go

-- ## grouping 11
create table t (id int primary key, i int, b bigint, s varchar(9), n nvarchar(9), c char(6), ci varchar(9) collate Latin1_General_CS_AS, d decimal(9, 1)); insert t select value, nullif(value % 90, 7), value, nullif(cast(value % 90 as varchar(9)), '8'), cast(value % 95 as nvarchar(9)), cast(value % 50 as varchar(6)), iif(value % 2 = 0, 'ab', 'AB') + cast(value % 9 as varchar(3)), value % 60 + 0.5 from generate_series(1, 400)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i in (1, 4, 7, 10, 13)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i not in (1, 4, 7, 10, 13)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i in (1, 4, 7, null)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i not in (1, 4, 7, null)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i in (1, 4000000000, 7, 10)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where b in (1, 4, 7, 400)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i in ('1', '4', '10')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i in (1, 4.0, '10', 13)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where s in ('1', '4', '8', '10   ')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where s not in ('1', '4', '8')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where s in ('1', N'4', '10')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where s in (1, 4, 10)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where n in ('1', '4', '94')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where n not in (N'1', N'4', N'94')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where c in ('1', '4 ', '10')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where ci in ('AB1', 'ab2', 'Ab3')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where s in ('1', '4' collate Latin1_General_BIN, '10')
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where d in (1, 1.5, 2.5, 4.50)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i in (@a, @b, @c, 13)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where i not in (@a, @b, @c, @null)
go
declare @a int = 1, @b int = 4, @c bigint = 10, @null int, @s nvarchar(9) = N'1'; select concat(count(*), ' ', sum(id)) from t where s in (@s, '4', '10')
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from (select top 400 id, i from t order by id) t where i in (@v, 500, 501); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i, @n = @n + 1, b = b where i in (@v, 2, 3) and id < 90; select @n
go
declare @k int = 0, @r varchar(99) = ''; while @k < 3 begin set @r += concat((select count(*) from t where i in (@k * 40, 88, 89) or i in (@k, 87)), ' '); set @k += 1 end; select @r
go
select string_agg(cast(n as varchar(9)), ' ') within group (order by id) from (select a.id, (select count(*) from t b where b.i in (1, 2, a.i)) n from t a where a.id < 6) x
go

-- ## grouping 12
create table zz_j (id int primary key, js nvarchar(max), cs varchar(100)); insert zz_j select value, concat('[', value % 5, ',', value % 7, ']'), concat(value % 5, ',', value % 7) from generate_series(1, 60)
go
select count(*) from zz_j t where 3 in (select value from openjson(t.js) with (value int '$'))
go
select count(*) from zz_j t where 3 not in (select value from openjson(t.js) with (value int '$'))
go
select count(*) from zz_j t where 3 = any (select value from openjson(t.js) with (value int '$'))
go
select count(*) from zz_j t where '3' in (select value from string_split(t.cs, ','))
go
select count(*) from zz_j t where '3' not in (select value from string_split(t.cs, ','))
go
select count(*) from zz_j t join zz_j u on u.id = t.id where 3 in (select value from openjson(t.js) with (value int '$')) and u.id > 5
go
select count(*) from zz_j t where t.id in (select value from generate_series(t.id - 1, t.id + 1))
go
select count(*) from zz_j t where 5 in (select x.a + 1 from (select t.id % 9 a) x)
go
select count(*) from zz_j t where 4 in (select d.v from (values (t.id % 5), (t.id % 7)) d(v))
go
select count(*) from zz_j t where exists (select 1 from openjson(t.js) where value = '3')
go
select count(*) from zz_j t where (select max(cast(value as int)) from openjson(t.js)) = 4
go
delete zz_j where 3 in (select value from openjson(js) with (value int '$')); select count(*) from zz_j
go
update zz_j set cs = 'x' where 2 in (select value from openjson(js) with (value int '$')); select count(*) from zz_j where cs = 'x'
go
declare @p int = 4; select count(*) from zz_j t where @p in (select value from openjson(t.js) with (value int '$'))
go
drop table zz_j
go

-- ## grouping 13
create table th(id int primary key, v int, s varchar(20), f datetime2 generated always as row start, t datetime2 generated always as row end, period for system_time (f, t)) with (system_versioning = on (history_table = dbo.th_h))
go
insert th(id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
update th set v = v + 1 where id < 3
go
delete th where id = 3
go
update th set s = 'z' where id = 1
go
create table org(node hierarchyid primary key, lvl as node.GetLevel(), name varchar(20), boss as node.GetAncestor(1))
go
insert org(node, name) values ('/', 'root'), ('/1/', 'a'), ('/2/', 'b'), ('/1/1/', 'aa'), ('/1/2/', 'ab'), ('/2/1/', 'ba'), ('/1/1/1/', 'aaa')
go
create table person(id int primary key, name varchar(20)) as node
go
create table likes(since int) as edge
go
insert person values (1, 'ann'), (2, 'bob'), (3, 'cat'), (4, 'dan')
go
insert likes select a.$node_id, b.$node_id, 2000 + a.id * 10 + b.id from person a join person b on b.id = a.id % 4 + 1 or (a.id = 1 and b.id = 3)
go
create table base(id int primary key, g int not null, v int not null)
go
insert base select value, value % 4, value from generate_series(1, 40)
go
create view dbo.iv with schemabinding as select g, sum(v) as total, count_big(*) as n from dbo.base group by g
go
create unique clustered index cx on dbo.iv(g)
go
select id, v, s from th for system_time all order by id, v, s
go
select count(*), count(distinct id) from th for system_time all
go
select h.id, count(*) c from th for system_time all h group by h.id having count(*) > 1 order by h.id
go
select x.id, (select max(v) from th for system_time all y where y.id = x.id) m from th x order by x.id
go
select id from th where id in (select id from th for system_time all where s = 'a') order by id
go
select a.id, b.v from th a left join th for system_time all b on b.id = a.id and b.v <> a.v order by 1, 2
go
select id, row_number() over (partition by id order by t) rn from th for system_time all order by id, rn
go
with q as (select * from th for system_time all) select id, max(v) from q group by id order by id
go
select id from th for system_time as of '2000-01-01'
go
select id, v from th for system_time contained in ('2000-01-01', '9999-12-31') order by id, v
go
select node.ToString(), lvl, name, boss.ToString() from org order by node
go
select o.name, (select count(*) from org c where c.node.IsDescendantOf(o.node) = 1 and c.node <> o.node) n from org o order by o.node
go
select p.name, c.name from org p join org c on c.boss = p.node order by p.node, c.node
go
select name from org where node.IsDescendantOf('/1/') = 1 order by node desc
go
select name from org where node.GetAncestor(1) = '/1/' order by name
go
select lvl, string_agg(name, ',') within group (order by node) from org group by lvl order by lvl
go
select top 2 name, node.GetReparentedValue('/1/', '/3/').ToString() from org where node.IsDescendantOf('/1/') = 1 order by node
go
select max(node).ToString(), min(node).ToString() from org
go
declare @p hierarchyid = '/1/'; select @p.GetDescendant((select max(node) from org where node.GetAncestor(1) = @p), null).ToString()
go
select a.name, b.name from person a, likes l, person b where match(a-(l)->b) order by 1, 2
go
select a.name, count(b.id) from person a, likes l, person b where match(a-(l)->b) group by a.name order by 1
go
select a.name, c.name from person a, likes l1, person b, likes l2, person c where match(a-(l1)->b-(l2)->c) and a.id <> c.id order by 1, 2
go
select a.name from person a where not exists (select 1 from likes l, person b where match(a-(l)->b) and b.id = 3) order by 1
go
select a.name, string_agg(b.name, '>') within group (graph path), count(b.name) within group (graph path) from person a, likes for path l, person for path b where match(shortest_path(a(-(l)->b){1,2})) order by 1, 2
go
select a.name, last_value(b.name) within group (graph path) x from person a, likes for path l, person for path b where match(shortest_path(a(-(l)->b)+)) and a.id = 1 order by 2
go
select g, total, n from dbo.iv with (noexpand) order by g
go
select g, sum(v), count_big(*) from base group by g order by g
go
update base set v = v + 1 where g = 2; select g, total from dbo.iv with (noexpand) order by g
go
delete base where g = 3; select count(*), sum(total) from dbo.iv
go
insert base values (100, 9, 5); select v.g, v.total, b.id from dbo.iv v with (noexpand) join base b on b.g = v.g and b.id > 38 order by 1, 3
go
merge base t using (values (1, 1, 50), (200, 9, 7)) s(id, g, v) on s.id = t.id when matched then update set v = s.v when not matched then insert values (s.id, s.g, s.v); select g, total, n from dbo.iv with (noexpand) order by g
go
select x.g, x.total from dbo.iv x where x.total > (select avg(total) from dbo.iv) order by x.g
go
declare @s varchar(max) = ''; select @s = @s + name + ',' from org order by node; select @s
go
declare @s varchar(max) = ''; select @s = @s + s + ',' from th for system_time all order by id, t; select @s
go
declare @n bigint = 0; select @n = @n + total from dbo.iv with (noexpand) order by g desc; select @n
go
select id, v from th where v = (select max(v) from th) order by id
go
update th set v = 5 output deleted.v, inserted.v where id = 2; select count(*) from th_h
go
select id, datediff(second, f, t) / 100000000 from th for system_time all where id = 3
go
select o.name from org o order by o.node.GetLevel() desc, o.name offset 1 rows fetch next 3 rows only
go
select iif(node.IsDescendantOf('/1/') = 1, 'in', 'out') w, count(*) from org group by iif(node.IsDescendantOf('/1/') = 1, 'in', 'out') order by 1
go

-- ## grouping 14
create table t (a int); insert t values (1)
go
print 'a'; set parseonly on; select nosuch from t; set parseonly off; print 'b'
go
set parseonly on; select nosuch from t
go
select a from t
go
set parseonly on; select a frm t where; set parseonly off
go
set parseonly on
go
select a from t; print 'x'
go
declare @x int; declare @x int
go
select a from t t2 where 1 =
go
set parseonly off
go
select a from t
go
-- reconnect
create table t (a int); insert t values (1)
go
print 'a'; set noexec on; select nosuch from t; set noexec off; print 'b'
go
print 'a'; set noexec on; select a from t; insert t values (5); set noexec off; print 'b'; select count(*) c from t
go
set noexec on
go
select nosuch from t
go
create table z (i int)
go
set noexec off
go
select count(*) c from t; select object_id('z') o
go
-- reconnect
create table t (a int); insert t values (1)
go
set fmtonly on; select a from t; insert t values (5); set fmtonly off; select count(*) c from t
go
set fmtonly on
go
select a from t; select 1 x; exec sp_executesql N'select a from t where a = @p', N'@p int', 1
go
set fmtonly off
go
-- reconnect
create table t (a int); insert t values (1), (2), (3)
go
set rowcount 2; select a from t; update t set a = a + 10; select @@rowcount r; set rowcount 0; select a from t
go
set rowcount 1; delete t; set rowcount 0; select count(*) c from t
go
declare @n int = 1; set rowcount @n; select a from t; set rowcount 0
go
-- reconnect
set dateformat dmy; select convert(varchar(10), cast('03/04/2020' as datetime), 120) d; set dateformat mdy
go
set language french; select datename(month, '20200201') m, @@langid l; set language us_english
go
set datefirst 1; select datepart(weekday, '20200106') w, @@datefirst f; set datefirst 7
go
set concat_null_yields_null off; select 'a' + null x; set concat_null_yields_null on
go
set ansi_nulls off; declare @n int; select case when @n = null then 'eq' else 'ne' end x; set ansi_nulls on
go
set arithabort off; set ansi_warnings off; select 1 / 0 x, cast(300 as tinyint) y; set ansi_warnings on
go
set numeric_roundabort on; declare @d decimal(4, 2) = 1.234; select @d x
go
set numeric_roundabort off; set identity_insert nosuch on
go
set nocount on; select 1 a; set nocount off; select @@options & 512 n
go

-- ## grouping 15
select 1 'x' order by 'x'
go
select 1 'x' order by 'y'
go
select 1 'x', 2 'x' order by 'x'
go
create table #o (v int, w varchar(9)); insert #o values (2, 'b'), (1, 'c'), (3, 'a')
go
select v, w from #o order by 1, 'v'
go
select v 'x' from #o order by 'x', 1
go
select v as a, v as b from #o order by 'a', 'b'
go
select v as a from #o order by 'a', a
go
select v, count(*) over (order by v) 'n' from #o order by 'n' desc
go
select distinct v, w 'q' from #o order by 'q'
go
select v 'x' from #o where v > 1 union all select v from #o where v = 1 order by ('x') desc
go
select v from #o union all select 5 'z' order by 'z'
go
select v 'x' from #o except select 1 order by 'x' desc
go
select top 1 with ties v 'x' from #o order by 'x'
go
select v 'x', w from #o order by w, 'x' offset 1 rows
go
select cast(w as text) 'x' from #o order by 'x'
go
select 'k' 'x' from #o order by 'x'
go
select max(w) 'm', v % 2 'g' from #o group by v % 2 order by 'g', 'm'
go
select v % 2 'g', count(*) c from #o group by rollup(v % 2) order by 'g'
go
declare @a int; select @a = v from #o order by 'v' desc; select @a
go
declare @a int; select @a = v from #o order by 'a'
go
select v 'x' from #o order by 'x' asc
go
select null 'x' from #o order by 'x'
go
select o.*, p.v 'pv' from #o o join #o p on o.v = p.v + 1 order by 'pv'
go
select o.*, p.* from #o o join #o p on o.v = p.v + 1 order by 'v'
go
drop table #o
go

-- ## grouping 16
create proc p @o int output as set @o = 7; return 4
go
create table t (a int); insert t values (1), (2)
go
create function f(@a int) returns int as begin return @a * 2 end
go
declare @s nvarchar(300) = quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.p', @o int, @r int; exec @r = @s @o output; select @r, @o
go
declare @s nvarchar(300) = quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.f', @r int; exec @r = @s 5; select @r
go
declare @s nvarchar(300) = quotename(@@servername) + '...p', @o int, @r int; exec @r = @s @o output; select @r, @o
go
declare @q nvarchar(max) = 'select * from ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t'; exec(@q)
go
declare @q nvarchar(max) = 'select t.a from ' + quotename(@@servername) + '.' + quotename(db_name()) + '..t t join t u on t.a = u.a order by 1'; exec(@q)
go
declare @q nvarchar(max) = 'insert ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t values (3); select @@rowcount'; exec(@q)
go
declare @q nvarchar(max) = 'update ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t set a = a + 1; delete ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t where a = 2; select * from t order by a'; exec(@q)
go
declare @q nvarchar(max) = 'select count(*) from ' + quotename(@@servername) + '.' + quotename(db_name()) + '.sys.tables'; exec(@q)
go
declare @q nvarchar(max) = 'select * from ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.nope'; exec(@q)
go
declare @q nvarchar(max) = 'select * from ' + quotename(@@servername) + '.nodb.dbo.nope'; exec(@q)
go
declare @q nvarchar(max) = 'select ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.f(4)'; exec(@q)
go
declare @q nvarchar(max) = 'create table ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t9 (a int)'; exec(@q)
go
declare @q nvarchar(max) = 'truncate table ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t'; exec(@q)
go
declare @q nvarchar(max) = 'drop table ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t'; exec(@q)
go
declare @q nvarchar(max) = 'merge ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t as t using (select 3 a) s on s.a = t.a when matched then update set a = 9;'; exec(@q)
go
select object_id(quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t') - object_id('t')
go
create synonym sy for dbo.t
go
declare @q nvarchar(max) = 'create synonym s4 for ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t'; exec(@q)
go
select count(*) from s4
go
declare @q nvarchar(max) = 'begin tran; insert ' + quotename(@@servername) + '.' + quotename(db_name()) + '.dbo.t values (30); rollback; select count(*) from t'; exec(@q)
go
declare @q nvarchar(max) = 'exec(''select 5'') at ' + quotename(@@servername); exec(@q)
go
declare @q nvarchar(max) = 'select * from openquery(' + quotename(@@servername) + ', ''select 5 a'')'; exec(@q)
go

-- ## grouping 17
create table zz(a int)
go
create database zz_own_idn0 collate Danish_Norwegian_CI_AS
go
create database zz_own_idn1 collate German_PhoneBook_CI_AS
go
create database zz_own_idn2 collate Turkish_CI_AS
go
create database zz_own_idn3 collate Hungarian_CI_AS
go
create database zz_own_idn4 collate Japanese_CI_AS
go
create database zz_own_idn5 collate Latin1_General_100_CI_AI
go
create database zz_own_idn6 collate French_CI_AS
go
create database zz_own_idn7 collate Estonian_CI_AS
go
create database zz_own_idn8 collate SQL_Latin1_General_CP1250_CI_AS
go
use zz_own_idn0; select 'Danish_Norwegian_CI_AS'
go
use zz_own_idn0; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn0; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn0; declare @straße int = 5; select @strasse
go
use zz_own_idn0; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn0; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn0; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn0; declare @Müller int = 5; select @Mueller
go
use zz_own_idn0; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn0; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn0; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn0; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn0; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn0; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn0; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn0; declare @ID int = 5; select @id
go
use zz_own_idn0; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn0; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn0; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn0; declare @işe int = 5; select @İŞE
go
use zz_own_idn0; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn0; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn0; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn0; declare @sz int = 5; select @SZ
go
use zz_own_idn0; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn0; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn0; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn0; declare @ssz int = 5; select @szsz
go
use zz_own_idn0; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn0; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn0; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn0; declare @cote int = 5; select @côté
go
use zz_own_idn0; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn0; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn0; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn0; declare @カ int = 5; select @ｶ
go
use zz_own_idn0; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn0; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn0; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn0; declare @か int = 5; select @カ
go
use zz_own_idn0; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn0; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn0; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn0; declare @æ int = 5; select @ae
go
use zz_own_idn0; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn0; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn0; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn0; declare @zz int = 5; select @Zz
go
use zz_own_idn0; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn0; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn0; exec pz @STRASSE = 1
go
use zz_own_idn0; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn1; select 'German_PhoneBook_CI_AS'
go
use zz_own_idn1; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn1; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn1; declare @straße int = 5; select @strasse
go
use zz_own_idn1; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn1; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn1; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn1; declare @Müller int = 5; select @Mueller
go
use zz_own_idn1; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn1; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn1; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn1; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn1; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn1; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn1; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn1; declare @ID int = 5; select @id
go
use zz_own_idn1; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn1; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn1; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn1; declare @işe int = 5; select @İŞE
go
use zz_own_idn1; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn1; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn1; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn1; declare @sz int = 5; select @SZ
go
use zz_own_idn1; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn1; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn1; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn1; declare @ssz int = 5; select @szsz
go
use zz_own_idn1; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn1; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn1; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn1; declare @cote int = 5; select @côté
go
use zz_own_idn1; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn1; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn1; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn1; declare @カ int = 5; select @ｶ
go
use zz_own_idn1; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn1; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn1; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn1; declare @か int = 5; select @カ
go
use zz_own_idn1; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn1; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn1; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn1; declare @æ int = 5; select @ae
go
use zz_own_idn1; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn1; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn1; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn1; declare @zz int = 5; select @Zz
go
use zz_own_idn1; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn1; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn1; exec pz @STRASSE = 1
go
use zz_own_idn1; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn2; select 'Turkish_CI_AS'
go
use zz_own_idn2; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn2; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn2; declare @straße int = 5; select @strasse
go
use zz_own_idn2; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn2; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn2; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn2; declare @Müller int = 5; select @Mueller
go
use zz_own_idn2; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn2; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn2; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn2; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn2; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn2; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn2; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn2; declare @ID int = 5; select @id
go
use zz_own_idn2; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn2; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn2; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn2; declare @işe int = 5; select @İŞE
go
use zz_own_idn2; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn2; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn2; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn2; declare @sz int = 5; select @SZ
go
use zz_own_idn2; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn2; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn2; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn2; declare @ssz int = 5; select @szsz
go
use zz_own_idn2; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn2; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn2; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn2; declare @cote int = 5; select @côté
go
use zz_own_idn2; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn2; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn2; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn2; declare @カ int = 5; select @ｶ
go
use zz_own_idn2; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn2; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn2; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn2; declare @か int = 5; select @カ
go
use zz_own_idn2; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn2; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn2; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn2; declare @æ int = 5; select @ae
go
use zz_own_idn2; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn2; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn2; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn2; declare @zz int = 5; select @Zz
go
use zz_own_idn2; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn2; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn2; exec pz @STRASSE = 1
go
use zz_own_idn2; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn3; select 'Hungarian_CI_AS'
go
use zz_own_idn3; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn3; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn3; declare @straße int = 5; select @strasse
go
use zz_own_idn3; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn3; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn3; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn3; declare @Müller int = 5; select @Mueller
go
use zz_own_idn3; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn3; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn3; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn3; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn3; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn3; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn3; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn3; declare @ID int = 5; select @id
go
use zz_own_idn3; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn3; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn3; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn3; declare @işe int = 5; select @İŞE
go
use zz_own_idn3; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn3; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn3; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn3; declare @sz int = 5; select @SZ
go
use zz_own_idn3; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn3; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn3; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn3; declare @ssz int = 5; select @szsz
go
use zz_own_idn3; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn3; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn3; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn3; declare @cote int = 5; select @côté
go
use zz_own_idn3; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn3; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn3; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn3; declare @カ int = 5; select @ｶ
go
use zz_own_idn3; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn3; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn3; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn3; declare @か int = 5; select @カ
go
use zz_own_idn3; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn3; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn3; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn3; declare @æ int = 5; select @ae
go
use zz_own_idn3; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn3; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn3; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn3; declare @zz int = 5; select @Zz
go
use zz_own_idn3; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn3; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn3; exec pz @STRASSE = 1
go
use zz_own_idn3; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn4; select 'Japanese_CI_AS'
go
use zz_own_idn4; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn4; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn4; declare @straße int = 5; select @strasse
go
use zz_own_idn4; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn4; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn4; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn4; declare @Müller int = 5; select @Mueller
go
use zz_own_idn4; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn4; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn4; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn4; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn4; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn4; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn4; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn4; declare @ID int = 5; select @id
go
use zz_own_idn4; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn4; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn4; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn4; declare @işe int = 5; select @İŞE
go
use zz_own_idn4; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn4; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn4; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn4; declare @sz int = 5; select @SZ
go
use zz_own_idn4; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn4; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn4; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn4; declare @ssz int = 5; select @szsz
go
use zz_own_idn4; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn4; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn4; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn4; declare @cote int = 5; select @côté
go
use zz_own_idn4; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn4; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn4; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn4; declare @カ int = 5; select @ｶ
go
use zz_own_idn4; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn4; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn4; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn4; declare @か int = 5; select @カ
go
use zz_own_idn4; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn4; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn4; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn4; declare @æ int = 5; select @ae
go
use zz_own_idn4; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn4; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn4; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn4; declare @zz int = 5; select @Zz
go
use zz_own_idn4; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn4; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn4; exec pz @STRASSE = 1
go
use zz_own_idn4; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn5; select 'Latin1_General_100_CI_AI'
go
use zz_own_idn5; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn5; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn5; declare @straße int = 5; select @strasse
go
use zz_own_idn5; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn5; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn5; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn5; declare @Müller int = 5; select @Mueller
go
use zz_own_idn5; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn5; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn5; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn5; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn5; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn5; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn5; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn5; declare @ID int = 5; select @id
go
use zz_own_idn5; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn5; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn5; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn5; declare @işe int = 5; select @İŞE
go
use zz_own_idn5; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn5; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn5; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn5; declare @sz int = 5; select @SZ
go
use zz_own_idn5; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn5; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn5; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn5; declare @ssz int = 5; select @szsz
go
use zz_own_idn5; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn5; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn5; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn5; declare @cote int = 5; select @côté
go
use zz_own_idn5; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn5; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn5; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn5; declare @カ int = 5; select @ｶ
go
use zz_own_idn5; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn5; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn5; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn5; declare @か int = 5; select @カ
go
use zz_own_idn5; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn5; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn5; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn5; declare @æ int = 5; select @ae
go
use zz_own_idn5; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn5; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn5; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn5; declare @zz int = 5; select @Zz
go
use zz_own_idn5; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn5; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn5; exec pz @STRASSE = 1
go
use zz_own_idn5; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn6; select 'French_CI_AS'
go
use zz_own_idn6; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn6; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn6; declare @straße int = 5; select @strasse
go
use zz_own_idn6; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn6; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn6; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn6; declare @Müller int = 5; select @Mueller
go
use zz_own_idn6; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn6; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn6; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn6; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn6; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn6; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn6; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn6; declare @ID int = 5; select @id
go
use zz_own_idn6; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn6; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn6; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn6; declare @işe int = 5; select @İŞE
go
use zz_own_idn6; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn6; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn6; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn6; declare @sz int = 5; select @SZ
go
use zz_own_idn6; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn6; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn6; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn6; declare @ssz int = 5; select @szsz
go
use zz_own_idn6; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn6; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn6; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn6; declare @cote int = 5; select @côté
go
use zz_own_idn6; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn6; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn6; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn6; declare @カ int = 5; select @ｶ
go
use zz_own_idn6; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn6; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn6; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn6; declare @か int = 5; select @カ
go
use zz_own_idn6; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn6; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn6; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn6; declare @æ int = 5; select @ae
go
use zz_own_idn6; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn6; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn6; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn6; declare @zz int = 5; select @Zz
go
use zz_own_idn6; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn6; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn6; exec pz @STRASSE = 1
go
use zz_own_idn6; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn7; select 'Estonian_CI_AS'
go
use zz_own_idn7; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn7; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn7; declare @straße int = 5; select @strasse
go
use zz_own_idn7; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn7; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn7; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn7; declare @Müller int = 5; select @Mueller
go
use zz_own_idn7; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn7; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn7; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn7; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn7; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn7; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn7; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn7; declare @ID int = 5; select @id
go
use zz_own_idn7; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn7; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn7; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn7; declare @işe int = 5; select @İŞE
go
use zz_own_idn7; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn7; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn7; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn7; declare @sz int = 5; select @SZ
go
use zz_own_idn7; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn7; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn7; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn7; declare @ssz int = 5; select @szsz
go
use zz_own_idn7; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn7; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn7; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn7; declare @cote int = 5; select @côté
go
use zz_own_idn7; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn7; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn7; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn7; declare @カ int = 5; select @ｶ
go
use zz_own_idn7; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn7; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn7; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn7; declare @か int = 5; select @カ
go
use zz_own_idn7; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn7; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn7; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn7; declare @æ int = 5; select @ae
go
use zz_own_idn7; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn7; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn7; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn7; declare @zz int = 5; select @Zz
go
use zz_own_idn7; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn7; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn7; exec pz @STRASSE = 1
go
use zz_own_idn7; select name from sys.tables where name like N'stra%' order by name
go
use zz_own_idn8; select 'SQL_Latin1_General_CP1250_CI_AS'
go
use zz_own_idn8; create table [straße] (x int); insert [strasse] values(1); select count(*) from [straße]
go
use zz_own_idn8; declare @t table(x int); create table c0([straße] int, [strasse] int); select 1
go
use zz_own_idn8; declare @straße int = 5; select @strasse
go
use zz_own_idn8; create table d0(v int); insert d0(v) values(1); select [straße] from (select v as [strasse] from d0) q
go
use zz_own_idn8; create table [Müller] (x int); insert [Mueller] values(1); select count(*) from [Müller]
go
use zz_own_idn8; declare @t table(x int); create table c1([Müller] int, [Mueller] int); select 1
go
use zz_own_idn8; declare @Müller int = 5; select @Mueller
go
use zz_own_idn8; create table d1(v int); insert d1(v) values(1); select [Müller] from (select v as [Mueller] from d1) q
go
use zz_own_idn8; create table [Aarhus] (x int); insert [Århus] values(1); select count(*) from [Aarhus]
go
use zz_own_idn8; declare @t table(x int); create table c2([Aarhus] int, [Århus] int); select 1
go
use zz_own_idn8; declare @Aarhus int = 5; select @Århus
go
use zz_own_idn8; create table d2(v int); insert d2(v) values(1); select [Aarhus] from (select v as [Århus] from d2) q
go
use zz_own_idn8; create table [ID] (x int); insert [id] values(1); select count(*) from [ID]
go
use zz_own_idn8; declare @t table(x int); create table c3([ID] int, [id] int); select 1
go
use zz_own_idn8; declare @ID int = 5; select @id
go
use zz_own_idn8; create table d3(v int); insert d3(v) values(1); select [ID] from (select v as [id] from d3) q
go
use zz_own_idn8; create table [işe] (x int); insert [İŞE] values(1); select count(*) from [işe]
go
use zz_own_idn8; declare @t table(x int); create table c4([işe] int, [İŞE] int); select 1
go
use zz_own_idn8; declare @işe int = 5; select @İŞE
go
use zz_own_idn8; create table d4(v int); insert d4(v) values(1); select [işe] from (select v as [İŞE] from d4) q
go
use zz_own_idn8; create table [sz] (x int); insert [SZ] values(1); select count(*) from [sz]
go
use zz_own_idn8; declare @t table(x int); create table c5([sz] int, [SZ] int); select 1
go
use zz_own_idn8; declare @sz int = 5; select @SZ
go
use zz_own_idn8; create table d5(v int); insert d5(v) values(1); select [sz] from (select v as [SZ] from d5) q
go
use zz_own_idn8; create table [ssz] (x int); insert [szsz] values(1); select count(*) from [ssz]
go
use zz_own_idn8; declare @t table(x int); create table c6([ssz] int, [szsz] int); select 1
go
use zz_own_idn8; declare @ssz int = 5; select @szsz
go
use zz_own_idn8; create table d6(v int); insert d6(v) values(1); select [ssz] from (select v as [szsz] from d6) q
go
use zz_own_idn8; create table [cote] (x int); insert [côté] values(1); select count(*) from [cote]
go
use zz_own_idn8; declare @t table(x int); create table c7([cote] int, [côté] int); select 1
go
use zz_own_idn8; declare @cote int = 5; select @côté
go
use zz_own_idn8; create table d7(v int); insert d7(v) values(1); select [cote] from (select v as [côté] from d7) q
go
use zz_own_idn8; create table [カ] (x int); insert [ｶ] values(1); select count(*) from [カ]
go
use zz_own_idn8; declare @t table(x int); create table c8([カ] int, [ｶ] int); select 1
go
use zz_own_idn8; declare @カ int = 5; select @ｶ
go
use zz_own_idn8; create table d8(v int); insert d8(v) values(1); select [カ] from (select v as [ｶ] from d8) q
go
use zz_own_idn8; create table [か] (x int); insert [カ] values(1); select count(*) from [か]
go
use zz_own_idn8; declare @t table(x int); create table c9([か] int, [カ] int); select 1
go
use zz_own_idn8; declare @か int = 5; select @カ
go
use zz_own_idn8; create table d9(v int); insert d9(v) values(1); select [か] from (select v as [カ] from d9) q
go
use zz_own_idn8; create table [æ] (x int); insert [ae] values(1); select count(*) from [æ]
go
use zz_own_idn8; declare @t table(x int); create table c10([æ] int, [ae] int); select 1
go
use zz_own_idn8; declare @æ int = 5; select @ae
go
use zz_own_idn8; create table d10(v int); insert d10(v) values(1); select [æ] from (select v as [ae] from d10) q
go
use zz_own_idn8; create table [zz] (x int); insert [Z z] values(1); select count(*) from [zz]
go
use zz_own_idn8; declare @t table(x int); create table c11([zz] int, [Z z] int); select 1
go
use zz_own_idn8; declare @zz int = 5; select @Zz
go
use zz_own_idn8; create table d11(v int); insert d11(v) values(1); select [zz] from (select v as [Z z] from d11) q
go
use zz_own_idn8; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_idn8; exec pz @STRASSE = 1
go
use zz_own_idn8; select name from sys.tables where name like N'stra%' order by name
go

-- ## grouping 18
create table zz(a int)
go
create table o1(id int primary key, a int, b int) insert o1 select value, value % 50, value % 3 from generate_series(1,130)
go
create table i1(id int primary key, a int, z int, s varchar(10))
go
insert i1 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create table o2(id int primary key, a int, b int) insert o2 select value, value % 50, value % 3 from generate_series(1,130)
go
create table i2(id int primary key, a int, z int, s varchar(10))
go
insert i2 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create index xi2 on i2(a)
go
create table o3(id int primary key, a int, b int) insert o3 select value, value % 50, value % 3 from generate_series(1,130)
go
create table i3(id int primary key, a int, z int, s varchar(10))
go
insert i3 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create index xi3 on i3(a) include(z)
go
create table o4(id int primary key, a int, b int) insert o4 select value, value % 50, value % 3 from generate_series(1,130)
go
create table i4(id int, a int, z int, s varchar(10)) create clustered index ci4 on i4(a)
go
insert i4 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create table o5(id int primary key, a int, b int) insert o5 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i5(id int primary key, a int, z int, s varchar(10))
go
insert i5 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,2000)
go
create table o6(id int primary key, a int, b int) insert o6 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i6(id int primary key, a int, z int, s varchar(10))
go
insert i6 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,2000)
go
create index xi6 on i6(a)
go
create table o7(id int primary key, a int, b int) insert o7 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i7(id int primary key, a int, z int, s varchar(10))
go
insert i7 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,2000)
go
create index xi7 on i7(a) include(z)
go
create table o8(id int primary key, a int, b int) insert o8 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i8(id int, a int, z int, s varchar(10)) create clustered index ci8 on i8(a)
go
insert i8 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,2000)
go
create table o9(id int primary key, a int, b int) insert o9 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i9(id int primary key, a int, z int, s varchar(10))
go
create table o10(id int primary key, a int, b int) insert o10 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i10(id int primary key, a int, z int, s varchar(10))
go
create index xi10 on i10(a)
go
create table o11(id int primary key, a int, b int) insert o11 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i11(id int primary key, a int, z int, s varchar(10))
go
create index xi11 on i11(a) include(z)
go
create table o12(id int primary key, a int, b int) insert o12 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i12(id int, a int, z int, s varchar(10)) create clustered index ci12 on i12(a)
go
create table o13(id int primary key, a int, b int) insert o13 select value, value % 50, value % 3 from generate_series(1,1000)
go
create table i13(id int primary key, a int, z int, s varchar(10))
go
insert i13 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create table o14(id int primary key, a int, b int) insert o14 select value, value % 50, value % 3 from generate_series(1,1000)
go
create table i14(id int primary key, a int, z int, s varchar(10))
go
insert i14 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create index xi14 on i14(a)
go
create table o15(id int primary key, a int, b int) insert o15 select value, value % 50, value % 3 from generate_series(1,1000)
go
create table i15(id int primary key, a int, z int, s varchar(10))
go
insert i15 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create index xi15 on i15(a) include(z)
go
create table o16(id int primary key, a int, b int) insert o16 select value, value % 50, value % 3 from generate_series(1,1000)
go
create table i16(id int, a int, z int, s varchar(10)) create clustered index ci16 on i16(a)
go
insert i16 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,200)
go
create table o17(id int primary key, a int, b int) insert o17 select value, value % 50, value % 3 from generate_series(1,5000)
go
create table i17(id int primary key, a int, z int, s varchar(10))
go
insert i17 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,5000)
go
create table o18(id int primary key, a int, b int) insert o18 select value, value % 50, value % 3 from generate_series(1,5000)
go
create table i18(id int primary key, a int, z int, s varchar(10))
go
insert i18 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,5000)
go
create index xi18 on i18(a)
go
create table o19(id int primary key, a int, b int) insert o19 select value, value % 50, value % 3 from generate_series(1,5000)
go
create table i19(id int primary key, a int, z int, s varchar(10))
go
insert i19 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,5000)
go
create index xi19 on i19(a) include(z)
go
create table o20(id int primary key, a int, b int) insert o20 select value, value % 50, value % 3 from generate_series(1,5000)
go
create table i20(id int, a int, z int, s varchar(10)) create clustered index ci20 on i20(a)
go
insert i20 select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end, case when value = 77 then 'x' else '1' end from generate_series(1,5000)
go
create table o21(id int primary key, a int, b int) insert o21 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i21(id int primary key, a int, z int, s varchar(10))
go
create table o22(id int primary key, a int, b int) insert o22 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i22(id int primary key, a int, z int, s varchar(10))
go
create index xi22 on i22(a)
go
create table o23(id int primary key, a int, b int) insert o23 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i23(id int primary key, a int, z int, s varchar(10))
go
create index xi23 on i23(a) include(z)
go
create table o24(id int primary key, a int, b int) insert o24 select value, value % 50, value % 3 from generate_series(1,200)
go
create table i24(id int, a int, z int, s varchar(10)) create clustered index ci24 on i24(a)
go
create table o25(id int primary key, a int, b int) insert o25 select value, value % 50, value % 3 from generate_series(1,500)
go
create table i25(id int primary key, a int, z int, s varchar(10))
go
create table o26(id int primary key, a int, b int) insert o26 select value, value % 50, value % 3 from generate_series(1,500)
go
create table i26(id int primary key, a int, z int, s varchar(10))
go
create index xi26 on i26(a)
go
create table o27(id int primary key, a int, b int) insert o27 select value, value % 50, value % 3 from generate_series(1,500)
go
create table i27(id int primary key, a int, z int, s varchar(10))
go
create index xi27 on i27(a) include(z)
go
create table o28(id int primary key, a int, b int) insert o28 select value, value % 50, value % 3 from generate_series(1,500)
go
create table i28(id int, a int, z int, s varchar(10)) create clustered index ci28 on i28(a)
go
select count(*) from o1 o where exists (select 1 from i1 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o1 o where a in (select i.a from i1 i where 10 / i.z > 0)
go
select count(*) from o1 o where a in (select i.a from i1 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o1 o where not exists (select 1 from i1 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o1 o where a not in (select i.a from i1 i where cast(i.s as int) > 0)
go
select count(*) from o1 o where exists (select 1 from i1 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o2 o where exists (select 1 from i2 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o2 o where a in (select i.a from i2 i where 10 / i.z > 0)
go
select count(*) from o2 o where a in (select i.a from i2 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o2 o where not exists (select 1 from i2 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o2 o where a not in (select i.a from i2 i where cast(i.s as int) > 0)
go
select count(*) from o2 o where exists (select 1 from i2 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o3 o where exists (select 1 from i3 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o3 o where a in (select i.a from i3 i where 10 / i.z > 0)
go
select count(*) from o3 o where a in (select i.a from i3 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o3 o where not exists (select 1 from i3 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o3 o where a not in (select i.a from i3 i where cast(i.s as int) > 0)
go
select count(*) from o3 o where exists (select 1 from i3 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o4 o where exists (select 1 from i4 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o4 o where a in (select i.a from i4 i where 10 / i.z > 0)
go
select count(*) from o4 o where a in (select i.a from i4 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o4 o where not exists (select 1 from i4 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o4 o where a not in (select i.a from i4 i where cast(i.s as int) > 0)
go
select count(*) from o4 o where exists (select 1 from i4 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o5 o where exists (select 1 from i5 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o5 o where a in (select i.a from i5 i where 10 / i.z > 0)
go
select count(*) from o5 o where a in (select i.a from i5 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o5 o where not exists (select 1 from i5 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o5 o where a not in (select i.a from i5 i where cast(i.s as int) > 0)
go
select count(*) from o5 o where exists (select 1 from i5 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o6 o where exists (select 1 from i6 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o6 o where a in (select i.a from i6 i where 10 / i.z > 0)
go
select count(*) from o6 o where a in (select i.a from i6 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o6 o where not exists (select 1 from i6 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o6 o where a not in (select i.a from i6 i where cast(i.s as int) > 0)
go
select count(*) from o6 o where exists (select 1 from i6 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o7 o where exists (select 1 from i7 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o7 o where a in (select i.a from i7 i where 10 / i.z > 0)
go
select count(*) from o7 o where a in (select i.a from i7 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o7 o where not exists (select 1 from i7 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o7 o where a not in (select i.a from i7 i where cast(i.s as int) > 0)
go
select count(*) from o7 o where exists (select 1 from i7 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o8 o where exists (select 1 from i8 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o8 o where a in (select i.a from i8 i where 10 / i.z > 0)
go
select count(*) from o8 o where a in (select i.a from i8 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o8 o where not exists (select 1 from i8 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o8 o where a not in (select i.a from i8 i where cast(i.s as int) > 0)
go
select count(*) from o8 o where exists (select 1 from i8 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o9 o where exists (select 1 from i9 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o9 o where a in (select i.a from i9 i where 10 / i.z > 0)
go
select count(*) from o9 o where a in (select i.a from i9 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o9 o where not exists (select 1 from i9 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o9 o where a not in (select i.a from i9 i where cast(i.s as int) > 0)
go
select count(*) from o9 o where exists (select 1 from i9 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o10 o where exists (select 1 from i10 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o10 o where a in (select i.a from i10 i where 10 / i.z > 0)
go
select count(*) from o10 o where a in (select i.a from i10 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o10 o where not exists (select 1 from i10 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o10 o where a not in (select i.a from i10 i where cast(i.s as int) > 0)
go
select count(*) from o10 o where exists (select 1 from i10 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o11 o where exists (select 1 from i11 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o11 o where a in (select i.a from i11 i where 10 / i.z > 0)
go
select count(*) from o11 o where a in (select i.a from i11 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o11 o where not exists (select 1 from i11 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o11 o where a not in (select i.a from i11 i where cast(i.s as int) > 0)
go
select count(*) from o11 o where exists (select 1 from i11 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o12 o where exists (select 1 from i12 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o12 o where a in (select i.a from i12 i where 10 / i.z > 0)
go
select count(*) from o12 o where a in (select i.a from i12 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o12 o where not exists (select 1 from i12 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o12 o where a not in (select i.a from i12 i where cast(i.s as int) > 0)
go
select count(*) from o12 o where exists (select 1 from i12 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o13 o where exists (select 1 from i13 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o13 o where a in (select i.a from i13 i where 10 / i.z > 0)
go
select count(*) from o13 o where a in (select i.a from i13 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o13 o where not exists (select 1 from i13 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o13 o where a not in (select i.a from i13 i where cast(i.s as int) > 0)
go
select count(*) from o13 o where exists (select 1 from i13 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o14 o where exists (select 1 from i14 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o14 o where a in (select i.a from i14 i where 10 / i.z > 0)
go
select count(*) from o14 o where a in (select i.a from i14 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o14 o where not exists (select 1 from i14 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o14 o where a not in (select i.a from i14 i where cast(i.s as int) > 0)
go
select count(*) from o14 o where exists (select 1 from i14 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o15 o where exists (select 1 from i15 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o15 o where a in (select i.a from i15 i where 10 / i.z > 0)
go
select count(*) from o15 o where a in (select i.a from i15 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o15 o where not exists (select 1 from i15 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o15 o where a not in (select i.a from i15 i where cast(i.s as int) > 0)
go
select count(*) from o15 o where exists (select 1 from i15 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o16 o where exists (select 1 from i16 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o16 o where a in (select i.a from i16 i where 10 / i.z > 0)
go
select count(*) from o16 o where a in (select i.a from i16 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o16 o where not exists (select 1 from i16 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o16 o where a not in (select i.a from i16 i where cast(i.s as int) > 0)
go
select count(*) from o16 o where exists (select 1 from i16 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o17 o where exists (select 1 from i17 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o17 o where a in (select i.a from i17 i where 10 / i.z > 0)
go
select count(*) from o17 o where a in (select i.a from i17 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o17 o where not exists (select 1 from i17 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o17 o where a not in (select i.a from i17 i where cast(i.s as int) > 0)
go
select count(*) from o17 o where exists (select 1 from i17 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o18 o where exists (select 1 from i18 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o18 o where a in (select i.a from i18 i where 10 / i.z > 0)
go
select count(*) from o18 o where a in (select i.a from i18 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o18 o where not exists (select 1 from i18 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o18 o where a not in (select i.a from i18 i where cast(i.s as int) > 0)
go
select count(*) from o18 o where exists (select 1 from i18 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o19 o where exists (select 1 from i19 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o19 o where a in (select i.a from i19 i where 10 / i.z > 0)
go
select count(*) from o19 o where a in (select i.a from i19 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o19 o where not exists (select 1 from i19 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o19 o where a not in (select i.a from i19 i where cast(i.s as int) > 0)
go
select count(*) from o19 o where exists (select 1 from i19 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o20 o where exists (select 1 from i20 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o20 o where a in (select i.a from i20 i where 10 / i.z > 0)
go
select count(*) from o20 o where a in (select i.a from i20 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o20 o where not exists (select 1 from i20 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o20 o where a not in (select i.a from i20 i where cast(i.s as int) > 0)
go
select count(*) from o20 o where exists (select 1 from i20 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o21 o where exists (select 1 from i21 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o21 o where a in (select i.a from i21 i where 10 / i.z > 0)
go
select count(*) from o21 o where a in (select i.a from i21 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o21 o where not exists (select 1 from i21 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o21 o where a not in (select i.a from i21 i where cast(i.s as int) > 0)
go
select count(*) from o21 o where exists (select 1 from i21 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o22 o where exists (select 1 from i22 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o22 o where a in (select i.a from i22 i where 10 / i.z > 0)
go
select count(*) from o22 o where a in (select i.a from i22 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o22 o where not exists (select 1 from i22 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o22 o where a not in (select i.a from i22 i where cast(i.s as int) > 0)
go
select count(*) from o22 o where exists (select 1 from i22 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o23 o where exists (select 1 from i23 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o23 o where a in (select i.a from i23 i where 10 / i.z > 0)
go
select count(*) from o23 o where a in (select i.a from i23 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o23 o where not exists (select 1 from i23 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o23 o where a not in (select i.a from i23 i where cast(i.s as int) > 0)
go
select count(*) from o23 o where exists (select 1 from i23 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o24 o where exists (select 1 from i24 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o24 o where a in (select i.a from i24 i where 10 / i.z > 0)
go
select count(*) from o24 o where a in (select i.a from i24 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o24 o where not exists (select 1 from i24 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o24 o where a not in (select i.a from i24 i where cast(i.s as int) > 0)
go
select count(*) from o24 o where exists (select 1 from i24 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o25 o where exists (select 1 from i25 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o25 o where a in (select i.a from i25 i where 10 / i.z > 0)
go
select count(*) from o25 o where a in (select i.a from i25 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o25 o where not exists (select 1 from i25 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o25 o where a not in (select i.a from i25 i where cast(i.s as int) > 0)
go
select count(*) from o25 o where exists (select 1 from i25 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o26 o where exists (select 1 from i26 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o26 o where a in (select i.a from i26 i where 10 / i.z > 0)
go
select count(*) from o26 o where a in (select i.a from i26 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o26 o where not exists (select 1 from i26 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o26 o where a not in (select i.a from i26 i where cast(i.s as int) > 0)
go
select count(*) from o26 o where exists (select 1 from i26 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o27 o where exists (select 1 from i27 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o27 o where a in (select i.a from i27 i where 10 / i.z > 0)
go
select count(*) from o27 o where a in (select i.a from i27 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o27 o where not exists (select 1 from i27 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o27 o where a not in (select i.a from i27 i where cast(i.s as int) > 0)
go
select count(*) from o27 o where exists (select 1 from i27 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o28 o where exists (select 1 from i28 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o28 o where a in (select i.a from i28 i where 10 / i.z > 0)
go
select count(*) from o28 o where a in (select i.a from i28 i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o28 o where not exists (select 1 from i28 i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o28 o where a not in (select i.a from i28 i where cast(i.s as int) > 0)
go
select count(*) from o28 o where exists (select 1 from i28 i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go

-- ## grouping 19
create table o(id int primary key, a int) insert o select value, value % 50 from generate_series(1,130)
go
create table i(id int, a int, z int) create clustered index ci on i(a) insert i select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
create table j(id int primary key, a int, z int) insert j select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
create table k(id int primary key, a int, z int) create index ix on k(a) insert k select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
create table o2(id int primary key, a int) insert o2 select value, value % 50 from generate_series(1,200)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z > 0 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z <> 0 and 10 / i.z > 0 and i.id > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and j.z <> 0 and 10 / j.z > 0)
go
select count(*) from o where exists (select 1 from k where k.a = o.a and k.z <> 0 and 10 / k.z > 0)
go
select count(*) from o where a in (select i.a from i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o2 where not exists (select 1 from big i where i.a = o2.a and cast(i.s as int) > 0)
go
select count(*) from o2 where exists (select 1 from big i where i.a = o2.a and cast(i.s as int) > 0)
go
select count(*) from o2 where a not in (select i.a from big i where i.a = o2.a and cast(i.s as int) > 0)
go

-- ## grouping 20
create table o(id int primary key, a int) insert o select value, value % 50 from generate_series(1,130)
go
create table i(id int, a int, z int) create clustered index ci on i(a) insert i select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
create table j(id int primary key, a int, z int) insert j select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
create table k(id int primary key, a int, z int) create index ix on k(a) insert k select value, value % 50, case when value = 77 then 0 else 1 end from generate_series(1,200)
go
create table o2(id int primary key, a int) insert o2 select value, value % 50 from generate_series(1,200)
go
select count(*) from i where i.z <> 0 and 10 / i.z > 0
go
select count(*) from i where 10 / i.z > 0 and i.z <> 0
go
select count(*) from (select a from i where i.z <> 0 and 10 / i.z > 0) d
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z <> 0 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z = 1 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and case when i.z = 0 then 0 else 10 / i.z end > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and nullif(i.z, 0) is not null and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.id <> 77 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.a < 1000 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z between 1 and 5 and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z in (1,2) and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.z <> 0 and 10 % i.z = 0)
go

-- ## grouping 21
create table o(id int primary key, a int, b int) insert o select value, value % 50, value % 3 from generate_series(1,200)
go
create table i(id int primary key, a int, z int) insert i select value, case when value = 77 then 1000000 else value % 50 end, case when value = 77 then 0 else 1 end from generate_series(1,2000)
go
create table n(id int primary key, a int, b int) insert n select value, null, value % 3 from generate_series(1,200)
go
select count(*) from o where o.b = 0 or a in (select i.a from i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b = 0 or not exists (select 1 from i where i.a = o.a and 10 / i.z > 0)
go
select sum(iif(exists (select 1 from i where i.a = o.a and 10 / i.z > 0), 1, 0)) from o
go
select sum(coalesce(case when exists (select 1 from i where i.a = o.a and 10 / i.z > 0) then 1 end, 0)) from o
go
select count(*) from o where o.b = 0 or o.id in (select id from o o2 where exists (select 1 from i where i.a = o2.a and 10 / i.z > 0))
go
select count(*) from n o where exists (select 1 from i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.b = 0 or exists (select 1 from i where i.a = o.a and cast(cast(i.z as varchar(5)) + 'x' as int) > 0 and i.z = 0)
go
select count(*) from o where o.b = 1 and exists (select 1 from i where i.a = o.a and 10 / i.z > 0) or o.b <> 1
go

-- ## grouping 22
create table Ty0(a int, b int)
insert Ty0 values(1,2)
create table Ly0(m int)
go
create function Fy0(@x int) returns int as begin return @x end
go
insert Ly0 values(10)
select dbo.Fy0(a) from Ty0
insert Ly0 values(20)
go
exec('alter function Fy0(@x int, @y int) returns int as begin return @x end')
go
insert Ly0 values(10)
select dbo.Fy0(a) from Ty0
insert Ly0 values(20)
go
select count(*) from Ly0
go
insert Ly0 values(10)
select dbo.Fy0(a) from Ty0
insert Ly0 values(20)
go
select count(*) from Ly0
go
-- reconnect
create table Ty1(a int, b int)
insert Ty1 values(1,2)
create table Ly1(m int)
go
create function Fy1(@x int) returns int as begin return @x end
go
insert Ly1 values(10)
if 1 = 0 select dbo.Fy1(a) from Ty1
insert Ly1 values(20)
go
exec('alter function Fy1(@x int, @y int) returns int as begin return @x end')
go
insert Ly1 values(10)
if 1 = 0 select dbo.Fy1(a) from Ty1
insert Ly1 values(20)
go
select count(*) from Ly1
go
insert Ly1 values(10)
if 1 = 0 select dbo.Fy1(a) from Ty1
insert Ly1 values(20)
go
select count(*) from Ly1
go
-- reconnect
create table Ty2(a int, b int)
insert Ty2 values(1,2)
create table Ly2(m int)
go
create function Fy2(@x int) returns int as begin return @x end
go
create procedure Py2 as
insert Ly2 values(10)
select dbo.Fy2(a) from Ty2
insert Ly2 values(20)
go
exec Py2
go
exec('alter function Fy2(@x int, @y int) returns int as begin return @x end')
go
exec Py2
go
select count(*) from Ly2
go
exec Py2
go
select count(*) from Ly2
go
-- reconnect
create table Ty3(a int, b int)
insert Ty3 values(1,2)
create table Ly3(m int)
go
create function Fy3(@x int) returns int as begin return @x end
go
create procedure Py3 as
insert Ly3 values(10)
if 1 = 0 select dbo.Fy3(a) from Ty3
insert Ly3 values(20)
go
exec Py3
go
exec('alter function Fy3(@x int, @y int) returns int as begin return @x end')
go
exec Py3
go
select count(*) from Ly3
go
exec Py3
go
select count(*) from Ly3
go
-- reconnect
create table Ty4(a int, b int)
insert Ty4 values(1,2)
create table Ly4(m int)
go
create function Fy4(@x int) returns int as begin return @x end
go
insert Ly4 values(10)
select dbo.Fy4(a) from Ty4
insert Ly4 values(20)
go
exec('alter function Fy4() returns int as begin return 1 end')
go
insert Ly4 values(10)
select dbo.Fy4(a) from Ty4
insert Ly4 values(20)
go
select count(*) from Ly4
go
insert Ly4 values(10)
select dbo.Fy4(a) from Ty4
insert Ly4 values(20)
go
select count(*) from Ly4
go
-- reconnect
create table Ty5(a int, b int)
insert Ty5 values(1,2)
create table Ly5(m int)
go
create function Fy5(@x int) returns int as begin return @x end
go
insert Ly5 values(10)
if 1 = 0 select dbo.Fy5(a) from Ty5
insert Ly5 values(20)
go
exec('alter function Fy5() returns int as begin return 1 end')
go
insert Ly5 values(10)
if 1 = 0 select dbo.Fy5(a) from Ty5
insert Ly5 values(20)
go
select count(*) from Ly5
go
insert Ly5 values(10)
if 1 = 0 select dbo.Fy5(a) from Ty5
insert Ly5 values(20)
go
select count(*) from Ly5
go
-- reconnect
create table Ty6(a int, b int)
insert Ty6 values(1,2)
create table Ly6(m int)
go
create function Fy6(@x int) returns int as begin return @x end
go
create procedure Py6 as
insert Ly6 values(10)
select dbo.Fy6(a) from Ty6
insert Ly6 values(20)
go
exec Py6
go
exec('alter function Fy6() returns int as begin return 1 end')
go
exec Py6
go
select count(*) from Ly6
go
exec Py6
go
select count(*) from Ly6
go
-- reconnect
create table Ty7(a int, b int)
insert Ty7 values(1,2)
create table Ly7(m int)
go
create function Fy7(@x int) returns int as begin return @x end
go
create procedure Py7 as
insert Ly7 values(10)
if 1 = 0 select dbo.Fy7(a) from Ty7
insert Ly7 values(20)
go
exec Py7
go
exec('alter function Fy7() returns int as begin return 1 end')
go
exec Py7
go
select count(*) from Ly7
go
exec Py7
go
select count(*) from Ly7
go
-- reconnect
create table Ty8(a int, b int)
insert Ty8 values(1,2)
create table Ly8(m int)
go
create function Fy8(@x int) returns table as return select @x x
go
insert Ly8 values(10)
select * from dbo.Fy8(1)
insert Ly8 values(20)
go
exec('alter function Fy8(@x int, @y int) returns table as return select @x x')
go
insert Ly8 values(10)
select * from dbo.Fy8(1)
insert Ly8 values(20)
go
select count(*) from Ly8
go
insert Ly8 values(10)
select * from dbo.Fy8(1)
insert Ly8 values(20)
go
select count(*) from Ly8
go
-- reconnect
create table Ty9(a int, b int)
insert Ty9 values(1,2)
create table Ly9(m int)
go
create function Fy9(@x int) returns table as return select @x x
go
insert Ly9 values(10)
if 1 = 0 select * from dbo.Fy9(1)
insert Ly9 values(20)
go
exec('alter function Fy9(@x int, @y int) returns table as return select @x x')
go
insert Ly9 values(10)
if 1 = 0 select * from dbo.Fy9(1)
insert Ly9 values(20)
go
select count(*) from Ly9
go
insert Ly9 values(10)
if 1 = 0 select * from dbo.Fy9(1)
insert Ly9 values(20)
go
select count(*) from Ly9
go
-- reconnect
create table Ty10(a int, b int)
insert Ty10 values(1,2)
create table Ly10(m int)
go
create function Fy10(@x int) returns table as return select @x x
go
create procedure Py10 as
insert Ly10 values(10)
select * from dbo.Fy10(1)
insert Ly10 values(20)
go
exec Py10
go
exec('alter function Fy10(@x int, @y int) returns table as return select @x x')
go
exec Py10
go
select count(*) from Ly10
go
exec Py10
go
select count(*) from Ly10
go
-- reconnect
create table Ty11(a int, b int)
insert Ty11 values(1,2)
create table Ly11(m int)
go
create function Fy11(@x int) returns table as return select @x x
go
create procedure Py11 as
insert Ly11 values(10)
if 1 = 0 select * from dbo.Fy11(1)
insert Ly11 values(20)
go
exec Py11
go
exec('alter function Fy11(@x int, @y int) returns table as return select @x x')
go
exec Py11
go
select count(*) from Ly11
go
exec Py11
go
select count(*) from Ly11
go
-- reconnect
create table Ty12(a int, b int)
insert Ty12 values(1,2)
create table Ly12(m int)
go
create function Fy12(@x int) returns table as return select @x x
go
insert Ly12 values(10)
select * from dbo.Fy12(1)
insert Ly12 values(20)
go
exec('alter function Fy12() returns table as return select 1 x')
go
insert Ly12 values(10)
select * from dbo.Fy12(1)
insert Ly12 values(20)
go
select count(*) from Ly12
go
insert Ly12 values(10)
select * from dbo.Fy12(1)
insert Ly12 values(20)
go
select count(*) from Ly12
go
-- reconnect
create table Ty13(a int, b int)
insert Ty13 values(1,2)
create table Ly13(m int)
go
create function Fy13(@x int) returns table as return select @x x
go
insert Ly13 values(10)
if 1 = 0 select * from dbo.Fy13(1)
insert Ly13 values(20)
go
exec('alter function Fy13() returns table as return select 1 x')
go
insert Ly13 values(10)
if 1 = 0 select * from dbo.Fy13(1)
insert Ly13 values(20)
go
select count(*) from Ly13
go
insert Ly13 values(10)
if 1 = 0 select * from dbo.Fy13(1)
insert Ly13 values(20)
go
select count(*) from Ly13
go
-- reconnect
create table Ty14(a int, b int)
insert Ty14 values(1,2)
create table Ly14(m int)
go
create function Fy14(@x int) returns table as return select @x x
go
create procedure Py14 as
insert Ly14 values(10)
select * from dbo.Fy14(1)
insert Ly14 values(20)
go
exec Py14
go
exec('alter function Fy14() returns table as return select 1 x')
go
exec Py14
go
select count(*) from Ly14
go
exec Py14
go
select count(*) from Ly14
go
-- reconnect
create table Ty15(a int, b int)
insert Ty15 values(1,2)
create table Ly15(m int)
go
create function Fy15(@x int) returns table as return select @x x
go
create procedure Py15 as
insert Ly15 values(10)
if 1 = 0 select * from dbo.Fy15(1)
insert Ly15 values(20)
go
exec Py15
go
exec('alter function Fy15() returns table as return select 1 x')
go
exec Py15
go
select count(*) from Ly15
go
exec Py15
go
select count(*) from Ly15
go
-- reconnect
create table Ty16(a int, b int)
insert Ty16 values(1,2)
create table Ly16(m int)
go
create function Fy16(@x int) returns table as return select @x x
go
insert Ly16 values(10)
select x from dbo.Fy16(1)
insert Ly16 values(20)
go
exec('alter function Fy16(@x int) returns table as return select @x y')
go
insert Ly16 values(10)
select x from dbo.Fy16(1)
insert Ly16 values(20)
go
select count(*) from Ly16
go
insert Ly16 values(10)
select x from dbo.Fy16(1)
insert Ly16 values(20)
go
select count(*) from Ly16
go
-- reconnect
create table Ty17(a int, b int)
insert Ty17 values(1,2)
create table Ly17(m int)
go
create function Fy17(@x int) returns table as return select @x x
go
insert Ly17 values(10)
if 1 = 0 select x from dbo.Fy17(1)
insert Ly17 values(20)
go
exec('alter function Fy17(@x int) returns table as return select @x y')
go
insert Ly17 values(10)
if 1 = 0 select x from dbo.Fy17(1)
insert Ly17 values(20)
go
select count(*) from Ly17
go
insert Ly17 values(10)
if 1 = 0 select x from dbo.Fy17(1)
insert Ly17 values(20)
go
select count(*) from Ly17
go
-- reconnect
create table Ty18(a int, b int)
insert Ty18 values(1,2)
create table Ly18(m int)
go
create function Fy18(@x int) returns table as return select @x x
go
create procedure Py18 as
insert Ly18 values(10)
select x from dbo.Fy18(1)
insert Ly18 values(20)
go
exec Py18
go
exec('alter function Fy18(@x int) returns table as return select @x y')
go
exec Py18
go
select count(*) from Ly18
go
exec Py18
go
select count(*) from Ly18
go
-- reconnect
create table Ty19(a int, b int)
insert Ty19 values(1,2)
create table Ly19(m int)
go
create function Fy19(@x int) returns table as return select @x x
go
create procedure Py19 as
insert Ly19 values(10)
if 1 = 0 select x from dbo.Fy19(1)
insert Ly19 values(20)
go
exec Py19
go
exec('alter function Fy19(@x int) returns table as return select @x y')
go
exec Py19
go
select count(*) from Ly19
go
exec Py19
go
select count(*) from Ly19
go
-- reconnect
create table Ty20(a int, b int)
insert Ty20 values(1,2)
create table Ly20(m int)
go
create function Fy20(@x int) returns int as begin return @x end
go
insert Ly20 values(10)
select dbo.Fy20(a) from Ty20
insert Ly20 values(20)
go
drop function Fy20
go
insert Ly20 values(10)
select dbo.Fy20(a) from Ty20
insert Ly20 values(20)
go
select count(*) from Ly20
go
insert Ly20 values(10)
select dbo.Fy20(a) from Ty20
insert Ly20 values(20)
go
select count(*) from Ly20
go
-- reconnect
create table Ty21(a int, b int)
insert Ty21 values(1,2)
create table Ly21(m int)
go
create function Fy21(@x int) returns int as begin return @x end
go
insert Ly21 values(10)
if 1 = 0 select dbo.Fy21(a) from Ty21
insert Ly21 values(20)
go
drop function Fy21
go
insert Ly21 values(10)
if 1 = 0 select dbo.Fy21(a) from Ty21
insert Ly21 values(20)
go
select count(*) from Ly21
go
insert Ly21 values(10)
if 1 = 0 select dbo.Fy21(a) from Ty21
insert Ly21 values(20)
go
select count(*) from Ly21
go
-- reconnect
create table Ty22(a int, b int)
insert Ty22 values(1,2)
create table Ly22(m int)
go
create function Fy22(@x int) returns int as begin return @x end
go
create procedure Py22 as
insert Ly22 values(10)
select dbo.Fy22(a) from Ty22
insert Ly22 values(20)
go
exec Py22
go
drop function Fy22
go
exec Py22
go
select count(*) from Ly22
go
exec Py22
go
select count(*) from Ly22
go
-- reconnect
create table Ty23(a int, b int)
insert Ty23 values(1,2)
create table Ly23(m int)
go
create function Fy23(@x int) returns int as begin return @x end
go
create procedure Py23 as
insert Ly23 values(10)
if 1 = 0 select dbo.Fy23(a) from Ty23
insert Ly23 values(20)
go
exec Py23
go
drop function Fy23
go
exec Py23
go
select count(*) from Ly23
go
exec Py23
go
select count(*) from Ly23
go
-- reconnect
create table Ty24(a int, b int)
insert Ty24 values(1,2)
create table Ly24(m int)
go
create function Fy24(@x int) returns table as return select @x x
go
insert Ly24 values(10)
select * from dbo.Fy24(1)
insert Ly24 values(20)
go
drop function Fy24
go
insert Ly24 values(10)
select * from dbo.Fy24(1)
insert Ly24 values(20)
go
select count(*) from Ly24
go
insert Ly24 values(10)
select * from dbo.Fy24(1)
insert Ly24 values(20)
go
select count(*) from Ly24
go
-- reconnect
create table Ty25(a int, b int)
insert Ty25 values(1,2)
create table Ly25(m int)
go
create function Fy25(@x int) returns table as return select @x x
go
insert Ly25 values(10)
if 1 = 0 select * from dbo.Fy25(1)
insert Ly25 values(20)
go
drop function Fy25
go
insert Ly25 values(10)
if 1 = 0 select * from dbo.Fy25(1)
insert Ly25 values(20)
go
select count(*) from Ly25
go
insert Ly25 values(10)
if 1 = 0 select * from dbo.Fy25(1)
insert Ly25 values(20)
go
select count(*) from Ly25
go
-- reconnect
create table Ty26(a int, b int)
insert Ty26 values(1,2)
create table Ly26(m int)
go
create function Fy26(@x int) returns table as return select @x x
go
create procedure Py26 as
insert Ly26 values(10)
select * from dbo.Fy26(1)
insert Ly26 values(20)
go
exec Py26
go
drop function Fy26
go
exec Py26
go
select count(*) from Ly26
go
exec Py26
go
select count(*) from Ly26
go
-- reconnect
create table Ty27(a int, b int)
insert Ty27 values(1,2)
create table Ly27(m int)
go
create function Fy27(@x int) returns table as return select @x x
go
create procedure Py27 as
insert Ly27 values(10)
if 1 = 0 select * from dbo.Fy27(1)
insert Ly27 values(20)
go
exec Py27
go
drop function Fy27
go
exec Py27
go
select count(*) from Ly27
go
exec Py27
go
select count(*) from Ly27
go
-- reconnect
create table Ty28(a int, b int)
insert Ty28 values(1,2)
create table Ly28(m int)
go
insert Ly28 values(10)
select a from Ty28 where b = cast('20200101' as date)
insert Ly28 values(20)
go
drop table Ty28
create table Ty28(a int, b uniqueidentifier)
go
insert Ly28 values(10)
select a from Ty28 where b = cast('20200101' as date)
insert Ly28 values(20)
go
select count(*) from Ly28
go
insert Ly28 values(10)
select a from Ty28 where b = cast('20200101' as date)
insert Ly28 values(20)
go
select count(*) from Ly28
go
-- reconnect
create table Ty29(a int, b int)
insert Ty29 values(1,2)
create table Ly29(m int)
go
insert Ly29 values(10)
if 1 = 0 select a from Ty29 where b = cast('20200101' as date)
insert Ly29 values(20)
go
drop table Ty29
create table Ty29(a int, b uniqueidentifier)
go
insert Ly29 values(10)
if 1 = 0 select a from Ty29 where b = cast('20200101' as date)
insert Ly29 values(20)
go
select count(*) from Ly29
go
insert Ly29 values(10)
if 1 = 0 select a from Ty29 where b = cast('20200101' as date)
insert Ly29 values(20)
go
select count(*) from Ly29
go
-- reconnect
create table Ty30(a int, b int)
insert Ty30 values(1,2)
create table Ly30(m int)
go
create procedure Py30 as
insert Ly30 values(10)
select a from Ty30 where b = cast('20200101' as date)
insert Ly30 values(20)
go
exec Py30
go
drop table Ty30
create table Ty30(a int, b uniqueidentifier)
go
exec Py30
go
select count(*) from Ly30
go
exec Py30
go
select count(*) from Ly30
go
-- reconnect
create table Ty31(a int, b int)
insert Ty31 values(1,2)
create table Ly31(m int)
go
create procedure Py31 as
insert Ly31 values(10)
if 1 = 0 select a from Ty31 where b = cast('20200101' as date)
insert Ly31 values(20)
go
exec Py31
go
drop table Ty31
create table Ty31(a int, b uniqueidentifier)
go
exec Py31
go
select count(*) from Ly31
go
exec Py31
go
select count(*) from Ly31
go
-- reconnect
create table Ty32(a int, b int)
insert Ty32 values(1,2)
create table Ly32(m int)
go
insert Ly32 values(10)
declare @v int = 0 select @v = b from Ty32
insert Ly32 values(20)
go
drop table Ty32
create table Ty32(a int, b datetime2)
go
insert Ly32 values(10)
declare @v int = 0 select @v = b from Ty32
insert Ly32 values(20)
go
select count(*) from Ly32
go
insert Ly32 values(10)
declare @v int = 0 select @v = b from Ty32
insert Ly32 values(20)
go
select count(*) from Ly32
go
-- reconnect
create table Ty33(a int, b int)
insert Ty33 values(1,2)
create table Ly33(m int)
go
insert Ly33 values(10)
if 1 = 0 declare @v int = 0 select @v = b from Ty33
insert Ly33 values(20)
go
drop table Ty33
create table Ty33(a int, b datetime2)
go
insert Ly33 values(10)
if 1 = 0 declare @v int = 0 select @v = b from Ty33
insert Ly33 values(20)
go
select count(*) from Ly33
go
insert Ly33 values(10)
if 1 = 0 declare @v int = 0 select @v = b from Ty33
insert Ly33 values(20)
go
select count(*) from Ly33
go
-- reconnect
create table Ty34(a int, b int)
insert Ty34 values(1,2)
create table Ly34(m int)
go
create procedure Py34 as
insert Ly34 values(10)
declare @v int = 0 select @v = b from Ty34
insert Ly34 values(20)
go
exec Py34
go
drop table Ty34
create table Ty34(a int, b datetime2)
go
exec Py34
go
select count(*) from Ly34
go
exec Py34
go
select count(*) from Ly34
go
-- reconnect
create table Ty35(a int, b int)
insert Ty35 values(1,2)
create table Ly35(m int)
go
create procedure Py35 as
insert Ly35 values(10)
if 1 = 0 declare @v int = 0 select @v = b from Ty35
insert Ly35 values(20)
go
exec Py35
go
drop table Ty35
create table Ty35(a int, b datetime2)
go
exec Py35
go
select count(*) from Ly35
go
exec Py35
go
select count(*) from Ly35
go
-- reconnect
create table Ty36(a int, b int)
insert Ty36 values(1,2)
create table Ly36(m int)
go
insert Ly36 values(10)
select sum(b) from Ty36
insert Ly36 values(20)
go
alter table Ty36 drop column b
alter table Ty36 add b varchar(5)
go
insert Ly36 values(10)
select sum(b) from Ty36
insert Ly36 values(20)
go
select count(*) from Ly36
go
insert Ly36 values(10)
select sum(b) from Ty36
insert Ly36 values(20)
go
select count(*) from Ly36
go
-- reconnect
create table Ty37(a int, b int)
insert Ty37 values(1,2)
create table Ly37(m int)
go
insert Ly37 values(10)
if 1 = 0 select sum(b) from Ty37
insert Ly37 values(20)
go
alter table Ty37 drop column b
alter table Ty37 add b varchar(5)
go
insert Ly37 values(10)
if 1 = 0 select sum(b) from Ty37
insert Ly37 values(20)
go
select count(*) from Ly37
go
insert Ly37 values(10)
if 1 = 0 select sum(b) from Ty37
insert Ly37 values(20)
go
select count(*) from Ly37
go
-- reconnect
create table Ty38(a int, b int)
insert Ty38 values(1,2)
create table Ly38(m int)
go
create procedure Py38 as
insert Ly38 values(10)
select sum(b) from Ty38
insert Ly38 values(20)
go
exec Py38
go
alter table Ty38 drop column b
alter table Ty38 add b varchar(5)
go
exec Py38
go
select count(*) from Ly38
go
exec Py38
go
select count(*) from Ly38
go
-- reconnect
create table Ty39(a int, b int)
insert Ty39 values(1,2)
create table Ly39(m int)
go
create procedure Py39 as
insert Ly39 values(10)
if 1 = 0 select sum(b) from Ty39
insert Ly39 values(20)
go
exec Py39
go
alter table Ty39 drop column b
alter table Ty39 add b varchar(5)
go
exec Py39
go
select count(*) from Ly39
go
exec Py39
go
select count(*) from Ly39
go
-- reconnect
create table Ty40(a int, b int)
insert Ty40 values(1,2)
create table Ly40(m int)
go
insert Ly40 values(10)
select a from Ty40 where b + cast(1 as bit) = 1
insert Ly40 values(20)
go
drop table Ty40
create table Ty40(a int, b date)
go
insert Ly40 values(10)
select a from Ty40 where b + cast(1 as bit) = 1
insert Ly40 values(20)
go
select count(*) from Ly40
go
insert Ly40 values(10)
select a from Ty40 where b + cast(1 as bit) = 1
insert Ly40 values(20)
go
select count(*) from Ly40
go
-- reconnect
create table Ty41(a int, b int)
insert Ty41 values(1,2)
create table Ly41(m int)
go
insert Ly41 values(10)
if 1 = 0 select a from Ty41 where b + cast(1 as bit) = 1
insert Ly41 values(20)
go
drop table Ty41
create table Ty41(a int, b date)
go
insert Ly41 values(10)
if 1 = 0 select a from Ty41 where b + cast(1 as bit) = 1
insert Ly41 values(20)
go
select count(*) from Ly41
go
insert Ly41 values(10)
if 1 = 0 select a from Ty41 where b + cast(1 as bit) = 1
insert Ly41 values(20)
go
select count(*) from Ly41
go
-- reconnect
create table Ty42(a int, b int)
insert Ty42 values(1,2)
create table Ly42(m int)
go
create procedure Py42 as
insert Ly42 values(10)
select a from Ty42 where b + cast(1 as bit) = 1
insert Ly42 values(20)
go
exec Py42
go
drop table Ty42
create table Ty42(a int, b date)
go
exec Py42
go
select count(*) from Ly42
go
exec Py42
go
select count(*) from Ly42
go
-- reconnect
create table Ty43(a int, b int)
insert Ty43 values(1,2)
create table Ly43(m int)
go
create procedure Py43 as
insert Ly43 values(10)
if 1 = 0 select a from Ty43 where b + cast(1 as bit) = 1
insert Ly43 values(20)
go
exec Py43
go
drop table Ty43
create table Ty43(a int, b date)
go
exec Py43
go
select count(*) from Ly43
go
exec Py43
go
select count(*) from Ly43
go
-- reconnect
create table Ty44(a int, b int)
insert Ty44 values(1,2)
create table Ly44(m int)
go
insert Ly44 values(10)
select a from Ty44 where b = 'q'
insert Ly44 values(20)
go
alter table Ty44 add c int
go
insert Ly44 values(10)
select a from Ty44 where b = 'q'
insert Ly44 values(20)
go
select count(*) from Ly44
go
insert Ly44 values(10)
select a from Ty44 where b = 'q'
insert Ly44 values(20)
go
select count(*) from Ly44
go
-- reconnect
create table Ty45(a int, b int)
insert Ty45 values(1,2)
create table Ly45(m int)
go
insert Ly45 values(10)
if 1 = 0 select a from Ty45 where b = 'q'
insert Ly45 values(20)
go
alter table Ty45 add c int
go
insert Ly45 values(10)
if 1 = 0 select a from Ty45 where b = 'q'
insert Ly45 values(20)
go
select count(*) from Ly45
go
insert Ly45 values(10)
if 1 = 0 select a from Ty45 where b = 'q'
insert Ly45 values(20)
go
select count(*) from Ly45
go
-- reconnect
create table Ty46(a int, b int)
insert Ty46 values(1,2)
create table Ly46(m int)
go
create procedure Py46 as
insert Ly46 values(10)
select a from Ty46 where b = 'q'
insert Ly46 values(20)
go
exec Py46
go
alter table Ty46 add c int
go
exec Py46
go
select count(*) from Ly46
go
exec Py46
go
select count(*) from Ly46
go
-- reconnect
create table Ty47(a int, b int)
insert Ty47 values(1,2)
create table Ly47(m int)
go
create procedure Py47 as
insert Ly47 values(10)
if 1 = 0 select a from Ty47 where b = 'q'
insert Ly47 values(20)
go
exec Py47
go
alter table Ty47 add c int
go
exec Py47
go
select count(*) from Ly47
go
exec Py47
go
select count(*) from Ly47
go
-- reconnect
create table Ty48(a int, b int)
insert Ty48 values(1,2)
create table Ly48(m int)
go
insert Ly48 values(10)
insert Ty48 values(3,4)
insert Ly48 values(20)
go
drop table Ty48
create table Ty48(a int identity, b int)
go
insert Ly48 values(10)
insert Ty48 values(3,4)
insert Ly48 values(20)
go
select count(*) from Ly48
go
insert Ly48 values(10)
insert Ty48 values(3,4)
insert Ly48 values(20)
go
select count(*) from Ly48
go
-- reconnect
create table Ty49(a int, b int)
insert Ty49 values(1,2)
create table Ly49(m int)
go
insert Ly49 values(10)
if 1 = 0 insert Ty49 values(3,4)
insert Ly49 values(20)
go
drop table Ty49
create table Ty49(a int identity, b int)
go
insert Ly49 values(10)
if 1 = 0 insert Ty49 values(3,4)
insert Ly49 values(20)
go
select count(*) from Ly49
go
insert Ly49 values(10)
if 1 = 0 insert Ty49 values(3,4)
insert Ly49 values(20)
go
select count(*) from Ly49
go
-- reconnect
create table Ty50(a int, b int)
insert Ty50 values(1,2)
create table Ly50(m int)
go
create procedure Py50 as
insert Ly50 values(10)
insert Ty50 values(3,4)
insert Ly50 values(20)
go
exec Py50
go
drop table Ty50
create table Ty50(a int identity, b int)
go
exec Py50
go
select count(*) from Ly50
go
exec Py50
go
select count(*) from Ly50
go
-- reconnect
create table Ty51(a int, b int)
insert Ty51 values(1,2)
create table Ly51(m int)
go
create procedure Py51 as
insert Ly51 values(10)
if 1 = 0 insert Ty51 values(3,4)
insert Ly51 values(20)
go
exec Py51
go
drop table Ty51
create table Ty51(a int identity, b int)
go
exec Py51
go
select count(*) from Ly51
go
exec Py51
go
select count(*) from Ly51
go
-- reconnect
create table Ty52(a int, b int)
insert Ty52 values(1,2)
create table Ly52(m int)
go
insert Ly52 values(10)
insert Ty52(a,b) values(3,4)
insert Ly52 values(20)
go
drop table Ty52
create table Ty52(a int identity, b int)
go
insert Ly52 values(10)
insert Ty52(a,b) values(3,4)
insert Ly52 values(20)
go
select count(*) from Ly52
go
insert Ly52 values(10)
insert Ty52(a,b) values(3,4)
insert Ly52 values(20)
go
select count(*) from Ly52
go
-- reconnect
create table Ty53(a int, b int)
insert Ty53 values(1,2)
create table Ly53(m int)
go
insert Ly53 values(10)
if 1 = 0 insert Ty53(a,b) values(3,4)
insert Ly53 values(20)
go
drop table Ty53
create table Ty53(a int identity, b int)
go
insert Ly53 values(10)
if 1 = 0 insert Ty53(a,b) values(3,4)
insert Ly53 values(20)
go
select count(*) from Ly53
go
insert Ly53 values(10)
if 1 = 0 insert Ty53(a,b) values(3,4)
insert Ly53 values(20)
go
select count(*) from Ly53
go
-- reconnect
create table Ty54(a int, b int)
insert Ty54 values(1,2)
create table Ly54(m int)
go
create procedure Py54 as
insert Ly54 values(10)
insert Ty54(a,b) values(3,4)
insert Ly54 values(20)
go
exec Py54
go
drop table Ty54
create table Ty54(a int identity, b int)
go
exec Py54
go
select count(*) from Ly54
go
exec Py54
go
select count(*) from Ly54
go
-- reconnect
create table Ty55(a int, b int)
insert Ty55 values(1,2)
create table Ly55(m int)
go
create procedure Py55 as
insert Ly55 values(10)
if 1 = 0 insert Ty55(a,b) values(3,4)
insert Ly55 values(20)
go
exec Py55
go
drop table Ty55
create table Ty55(a int identity, b int)
go
exec Py55
go
select count(*) from Ly55
go
exec Py55
go
select count(*) from Ly55
go
-- reconnect
create table Ty56(a int, b int)
insert Ty56 values(1,2)
create table Ly56(m int)
go
insert Ly56 values(10)
update Ty56 set a = 5
insert Ly56 values(20)
go
drop table Ty56
create table Ty56(a int identity, b int)
go
insert Ly56 values(10)
update Ty56 set a = 5
insert Ly56 values(20)
go
select count(*) from Ly56
go
insert Ly56 values(10)
update Ty56 set a = 5
insert Ly56 values(20)
go
select count(*) from Ly56
go
-- reconnect
create table Ty57(a int, b int)
insert Ty57 values(1,2)
create table Ly57(m int)
go
insert Ly57 values(10)
if 1 = 0 update Ty57 set a = 5
insert Ly57 values(20)
go
drop table Ty57
create table Ty57(a int identity, b int)
go
insert Ly57 values(10)
if 1 = 0 update Ty57 set a = 5
insert Ly57 values(20)
go
select count(*) from Ly57
go
insert Ly57 values(10)
if 1 = 0 update Ty57 set a = 5
insert Ly57 values(20)
go
select count(*) from Ly57
go
-- reconnect
create table Ty58(a int, b int)
insert Ty58 values(1,2)
create table Ly58(m int)
go
create procedure Py58 as
insert Ly58 values(10)
update Ty58 set a = 5
insert Ly58 values(20)
go
exec Py58
go
drop table Ty58
create table Ty58(a int identity, b int)
go
exec Py58
go
select count(*) from Ly58
go
exec Py58
go
select count(*) from Ly58
go
-- reconnect
create table Ty59(a int, b int)
insert Ty59 values(1,2)
create table Ly59(m int)
go
create procedure Py59 as
insert Ly59 values(10)
if 1 = 0 update Ty59 set a = 5
insert Ly59 values(20)
go
exec Py59
go
drop table Ty59
create table Ty59(a int identity, b int)
go
exec Py59
go
select count(*) from Ly59
go
exec Py59
go
select count(*) from Ly59
go
-- reconnect
create table Ty60(a int, b int)
insert Ty60 values(1,2)
create table Ly60(m int)
go
insert Ly60 values(10)
update Ty60 set b = 5
insert Ly60 values(20)
go
drop table Ty60
create table Ty60(a int, b as a + 1)
go
insert Ly60 values(10)
update Ty60 set b = 5
insert Ly60 values(20)
go
select count(*) from Ly60
go
insert Ly60 values(10)
update Ty60 set b = 5
insert Ly60 values(20)
go
select count(*) from Ly60
go
-- reconnect
create table Ty61(a int, b int)
insert Ty61 values(1,2)
create table Ly61(m int)
go
insert Ly61 values(10)
if 1 = 0 update Ty61 set b = 5
insert Ly61 values(20)
go
drop table Ty61
create table Ty61(a int, b as a + 1)
go
insert Ly61 values(10)
if 1 = 0 update Ty61 set b = 5
insert Ly61 values(20)
go
select count(*) from Ly61
go
insert Ly61 values(10)
if 1 = 0 update Ty61 set b = 5
insert Ly61 values(20)
go
select count(*) from Ly61
go
-- reconnect
create table Ty62(a int, b int)
insert Ty62 values(1,2)
create table Ly62(m int)
go
create procedure Py62 as
insert Ly62 values(10)
update Ty62 set b = 5
insert Ly62 values(20)
go
exec Py62
go
drop table Ty62
create table Ty62(a int, b as a + 1)
go
exec Py62
go
select count(*) from Ly62
go
exec Py62
go
select count(*) from Ly62
go
-- reconnect
create table Ty63(a int, b int)
insert Ty63 values(1,2)
create table Ly63(m int)
go
create procedure Py63 as
insert Ly63 values(10)
if 1 = 0 update Ty63 set b = 5
insert Ly63 values(20)
go
exec Py63
go
drop table Ty63
create table Ty63(a int, b as a + 1)
go
exec Py63
go
select count(*) from Ly63
go
exec Py63
go
select count(*) from Ly63
go
-- reconnect
create table Ty64(a int, b int)
insert Ty64 values(1,2)
create table Ly64(m int)
go
insert Ly64 values(10)
insert Ty64(a) values(3)
insert Ly64 values(20)
go
drop table Ty64
create table Ty64(a int, b int not null)
go
insert Ly64 values(10)
insert Ty64(a) values(3)
insert Ly64 values(20)
go
select count(*) from Ly64
go
insert Ly64 values(10)
insert Ty64(a) values(3)
insert Ly64 values(20)
go
select count(*) from Ly64
go
-- reconnect
create table Ty65(a int, b int)
insert Ty65 values(1,2)
create table Ly65(m int)
go
insert Ly65 values(10)
if 1 = 0 insert Ty65(a) values(3)
insert Ly65 values(20)
go
drop table Ty65
create table Ty65(a int, b int not null)
go
insert Ly65 values(10)
if 1 = 0 insert Ty65(a) values(3)
insert Ly65 values(20)
go
select count(*) from Ly65
go
insert Ly65 values(10)
if 1 = 0 insert Ty65(a) values(3)
insert Ly65 values(20)
go
select count(*) from Ly65
go
-- reconnect
create table Ty66(a int, b int)
insert Ty66 values(1,2)
create table Ly66(m int)
go
create procedure Py66 as
insert Ly66 values(10)
insert Ty66(a) values(3)
insert Ly66 values(20)
go
exec Py66
go
drop table Ty66
create table Ty66(a int, b int not null)
go
exec Py66
go
select count(*) from Ly66
go
exec Py66
go
select count(*) from Ly66
go
-- reconnect
create table Ty67(a int, b int)
insert Ty67 values(1,2)
create table Ly67(m int)
go
create procedure Py67 as
insert Ly67 values(10)
if 1 = 0 insert Ty67(a) values(3)
insert Ly67 values(20)
go
exec Py67
go
drop table Ty67
create table Ty67(a int, b int not null)
go
exec Py67
go
select count(*) from Ly67
go
exec Py67
go
select count(*) from Ly67
go
-- reconnect
create table Ty68(a int, b int)
insert Ty68 values(1,2)
create table Ly68(m int)
go
insert Ly68 values(10)
insert Ty68(a,b) values(3,'abcdef')
insert Ly68 values(20)
go
drop table Ty68
create table Ty68(a int, b varchar(2))
go
insert Ly68 values(10)
insert Ty68(a,b) values(3,'abcdef')
insert Ly68 values(20)
go
select count(*) from Ly68
go
insert Ly68 values(10)
insert Ty68(a,b) values(3,'abcdef')
insert Ly68 values(20)
go
select count(*) from Ly68
go
-- reconnect
create table Ty69(a int, b int)
insert Ty69 values(1,2)
create table Ly69(m int)
go
insert Ly69 values(10)
if 1 = 0 insert Ty69(a,b) values(3,'abcdef')
insert Ly69 values(20)
go
drop table Ty69
create table Ty69(a int, b varchar(2))
go
insert Ly69 values(10)
if 1 = 0 insert Ty69(a,b) values(3,'abcdef')
insert Ly69 values(20)
go
select count(*) from Ly69
go
insert Ly69 values(10)
if 1 = 0 insert Ty69(a,b) values(3,'abcdef')
insert Ly69 values(20)
go
select count(*) from Ly69
go
-- reconnect
create table Ty70(a int, b int)
insert Ty70 values(1,2)
create table Ly70(m int)
go
create procedure Py70 as
insert Ly70 values(10)
insert Ty70(a,b) values(3,'abcdef')
insert Ly70 values(20)
go
exec Py70
go
drop table Ty70
create table Ty70(a int, b varchar(2))
go
exec Py70
go
select count(*) from Ly70
go
exec Py70
go
select count(*) from Ly70
go
-- reconnect
create table Ty71(a int, b int)
insert Ty71 values(1,2)
create table Ly71(m int)
go
create procedure Py71 as
insert Ly71 values(10)
if 1 = 0 insert Ty71(a,b) values(3,'abcdef')
insert Ly71 values(20)
go
exec Py71
go
drop table Ty71
create table Ty71(a int, b varchar(2))
go
exec Py71
go
select count(*) from Ly71
go
exec Py71
go
select count(*) from Ly71
go
-- reconnect
create table Ty72(a int, b int)
insert Ty72 values(1,2)
create table Ly72(m int)
go
insert Ly72 values(10)
insert Ty72(a,b) select 1
insert Ly72 values(20)
go
alter table Ty72 add c int
go
insert Ly72 values(10)
insert Ty72(a,b) select 1
insert Ly72 values(20)
go
select count(*) from Ly72
go
insert Ly72 values(10)
insert Ty72(a,b) select 1
insert Ly72 values(20)
go
select count(*) from Ly72
go
-- reconnect
create table Ty73(a int, b int)
insert Ty73 values(1,2)
create table Ly73(m int)
go
insert Ly73 values(10)
if 1 = 0 insert Ty73(a,b) select 1
insert Ly73 values(20)
go
alter table Ty73 add c int
go
insert Ly73 values(10)
if 1 = 0 insert Ty73(a,b) select 1
insert Ly73 values(20)
go
select count(*) from Ly73
go
insert Ly73 values(10)
if 1 = 0 insert Ty73(a,b) select 1
insert Ly73 values(20)
go
select count(*) from Ly73
go
-- reconnect
create table Ty74(a int, b int)
insert Ty74 values(1,2)
create table Ly74(m int)
go
create procedure Py74 as
insert Ly74 values(10)
insert Ty74(a,b) select 1
insert Ly74 values(20)
go
exec Py74
go
alter table Ty74 add c int
go
exec Py74
go
select count(*) from Ly74
go
exec Py74
go
select count(*) from Ly74
go
-- reconnect
create table Ty75(a int, b int)
insert Ty75 values(1,2)
create table Ly75(m int)
go
create procedure Py75 as
insert Ly75 values(10)
if 1 = 0 insert Ty75(a,b) select 1
insert Ly75 values(20)
go
exec Py75
go
alter table Ty75 add c int
go
exec Py75
go
select count(*) from Ly75
go
exec Py75
go
select count(*) from Ly75
go
-- reconnect
create table Ty76(a int, b int)
insert Ty76 values(1,2)
create table Ly76(m int)
go
insert Ly76 values(10)
insert Ty76(a,b) values(1,2)
insert Ly76 values(20)
go
drop table Ty76
create table Ty76(a int, b rowversion)
go
insert Ly76 values(10)
insert Ty76(a,b) values(1,2)
insert Ly76 values(20)
go
select count(*) from Ly76
go
insert Ly76 values(10)
insert Ty76(a,b) values(1,2)
insert Ly76 values(20)
go
select count(*) from Ly76
go
-- reconnect
create table Ty77(a int, b int)
insert Ty77 values(1,2)
create table Ly77(m int)
go
insert Ly77 values(10)
if 1 = 0 insert Ty77(a,b) values(1,2)
insert Ly77 values(20)
go
drop table Ty77
create table Ty77(a int, b rowversion)
go
insert Ly77 values(10)
if 1 = 0 insert Ty77(a,b) values(1,2)
insert Ly77 values(20)
go
select count(*) from Ly77
go
insert Ly77 values(10)
if 1 = 0 insert Ty77(a,b) values(1,2)
insert Ly77 values(20)
go
select count(*) from Ly77
go
-- reconnect
create table Ty78(a int, b int)
insert Ty78 values(1,2)
create table Ly78(m int)
go
create procedure Py78 as
insert Ly78 values(10)
insert Ty78(a,b) values(1,2)
insert Ly78 values(20)
go
exec Py78
go
drop table Ty78
create table Ty78(a int, b rowversion)
go
exec Py78
go
select count(*) from Ly78
go
exec Py78
go
select count(*) from Ly78
go
-- reconnect
create table Ty79(a int, b int)
insert Ty79 values(1,2)
create table Ly79(m int)
go
create procedure Py79 as
insert Ly79 values(10)
if 1 = 0 insert Ty79(a,b) values(1,2)
insert Ly79 values(20)
go
exec Py79
go
drop table Ty79
create table Ty79(a int, b rowversion)
go
exec Py79
go
select count(*) from Ly79
go
exec Py79
go
select count(*) from Ly79
go
-- reconnect
create table Ty80(a int, b int)
insert Ty80 values(1,2)
create table Ly80(m int)
go
insert Ly80 values(10)
select sum((select max(b) from Ty80))
insert Ly80 values(20)
go
alter table Ty80 add c int
go
insert Ly80 values(10)
select sum((select max(b) from Ty80))
insert Ly80 values(20)
go
select count(*) from Ly80
go
insert Ly80 values(10)
select sum((select max(b) from Ty80))
insert Ly80 values(20)
go
select count(*) from Ly80
go
-- reconnect
create table Ty81(a int, b int)
insert Ty81 values(1,2)
create table Ly81(m int)
go
insert Ly81 values(10)
if 1 = 0 select sum((select max(b) from Ty81))
insert Ly81 values(20)
go
alter table Ty81 add c int
go
insert Ly81 values(10)
if 1 = 0 select sum((select max(b) from Ty81))
insert Ly81 values(20)
go
select count(*) from Ly81
go
insert Ly81 values(10)
if 1 = 0 select sum((select max(b) from Ty81))
insert Ly81 values(20)
go
select count(*) from Ly81
go
-- reconnect
create table Ty82(a int, b int)
insert Ty82 values(1,2)
create table Ly82(m int)
go
create procedure Py82 as
insert Ly82 values(10)
select sum((select max(b) from Ty82))
insert Ly82 values(20)
go
exec Py82
go
alter table Ty82 add c int
go
exec Py82
go
select count(*) from Ly82
go
exec Py82
go
select count(*) from Ly82
go
-- reconnect
create table Ty83(a int, b int)
insert Ty83 values(1,2)
create table Ly83(m int)
go
create procedure Py83 as
insert Ly83 values(10)
if 1 = 0 select sum((select max(b) from Ty83))
insert Ly83 values(20)
go
exec Py83
go
alter table Ty83 add c int
go
exec Py83
go
select count(*) from Ly83
go
exec Py83
go
select count(*) from Ly83
go
-- reconnect
create table Ty84(a int, b int)
insert Ty84 values(1,2)
create table Ly84(m int)
go
insert Ly84 values(10)
select z.b from Ty84
insert Ly84 values(20)
go
alter table Ty84 drop column b
go
insert Ly84 values(10)
select z.b from Ty84
insert Ly84 values(20)
go
select count(*) from Ly84
go
insert Ly84 values(10)
select z.b from Ty84
insert Ly84 values(20)
go
select count(*) from Ly84
go
-- reconnect
create table Ty85(a int, b int)
insert Ty85 values(1,2)
create table Ly85(m int)
go
insert Ly85 values(10)
if 1 = 0 select z.b from Ty85
insert Ly85 values(20)
go
alter table Ty85 drop column b
go
insert Ly85 values(10)
if 1 = 0 select z.b from Ty85
insert Ly85 values(20)
go
select count(*) from Ly85
go
insert Ly85 values(10)
if 1 = 0 select z.b from Ty85
insert Ly85 values(20)
go
select count(*) from Ly85
go
-- reconnect
create table Ty86(a int, b int)
insert Ty86 values(1,2)
create table Ly86(m int)
go
create procedure Py86 as
insert Ly86 values(10)
select z.b from Ty86
insert Ly86 values(20)
go
exec Py86
go
alter table Ty86 drop column b
go
exec Py86
go
select count(*) from Ly86
go
exec Py86
go
select count(*) from Ly86
go
-- reconnect
create table Ty87(a int, b int)
insert Ty87 values(1,2)
create table Ly87(m int)
go
create procedure Py87 as
insert Ly87 values(10)
if 1 = 0 select z.b from Ty87
insert Ly87 values(20)
go
exec Py87
go
alter table Ty87 drop column b
go
exec Py87
go
select count(*) from Ly87
go
exec Py87
go
select count(*) from Ly87
go
-- reconnect
create table Ty88(a int, b int)
insert Ty88 values(1,2)
create table Ly88(m int)
go
insert Ly88 values(10)
select * from (select * from Ty88) d
insert Ly88 values(20)
go
drop table Ty88
create table Ty88(a int)
go
insert Ly88 values(10)
select * from (select * from Ty88) d
insert Ly88 values(20)
go
select count(*) from Ly88
go
insert Ly88 values(10)
select * from (select * from Ty88) d
insert Ly88 values(20)
go
select count(*) from Ly88
go
-- reconnect
create table Ty89(a int, b int)
insert Ty89 values(1,2)
create table Ly89(m int)
go
insert Ly89 values(10)
if 1 = 0 select * from (select * from Ty89) d
insert Ly89 values(20)
go
drop table Ty89
create table Ty89(a int)
go
insert Ly89 values(10)
if 1 = 0 select * from (select * from Ty89) d
insert Ly89 values(20)
go
select count(*) from Ly89
go
insert Ly89 values(10)
if 1 = 0 select * from (select * from Ty89) d
insert Ly89 values(20)
go
select count(*) from Ly89
go
-- reconnect
create table Ty90(a int, b int)
insert Ty90 values(1,2)
create table Ly90(m int)
go
create procedure Py90 as
insert Ly90 values(10)
select * from (select * from Ty90) d
insert Ly90 values(20)
go
exec Py90
go
drop table Ty90
create table Ty90(a int)
go
exec Py90
go
select count(*) from Ly90
go
exec Py90
go
select count(*) from Ly90
go
-- reconnect
create table Ty91(a int, b int)
insert Ty91 values(1,2)
create table Ly91(m int)
go
create procedure Py91 as
insert Ly91 values(10)
if 1 = 0 select * from (select * from Ty91) d
insert Ly91 values(20)
go
exec Py91
go
drop table Ty91
create table Ty91(a int)
go
exec Py91
go
select count(*) from Ly91
go
exec Py91
go
select count(*) from Ly91
go
-- reconnect
create table Ty92(a int, b int)
insert Ty92 values(1,2)
create table Ly92(m int)
go
insert Ly92 values(10)
select * from (select * from Ty92) d(x, y)
insert Ly92 values(20)
go
alter table Ty92 add c int
go
insert Ly92 values(10)
select * from (select * from Ty92) d(x, y)
insert Ly92 values(20)
go
select count(*) from Ly92
go
insert Ly92 values(10)
select * from (select * from Ty92) d(x, y)
insert Ly92 values(20)
go
select count(*) from Ly92
go
-- reconnect
create table Ty93(a int, b int)
insert Ty93 values(1,2)
create table Ly93(m int)
go
insert Ly93 values(10)
if 1 = 0 select * from (select * from Ty93) d(x, y)
insert Ly93 values(20)
go
alter table Ty93 add c int
go
insert Ly93 values(10)
if 1 = 0 select * from (select * from Ty93) d(x, y)
insert Ly93 values(20)
go
select count(*) from Ly93
go
insert Ly93 values(10)
if 1 = 0 select * from (select * from Ty93) d(x, y)
insert Ly93 values(20)
go
select count(*) from Ly93
go
-- reconnect
create table Ty94(a int, b int)
insert Ty94 values(1,2)
create table Ly94(m int)
go
create procedure Py94 as
insert Ly94 values(10)
select * from (select * from Ty94) d(x, y)
insert Ly94 values(20)
go
exec Py94
go
alter table Ty94 add c int
go
exec Py94
go
select count(*) from Ly94
go
exec Py94
go
select count(*) from Ly94
go
-- reconnect
create table Ty95(a int, b int)
insert Ty95 values(1,2)
create table Ly95(m int)
go
create procedure Py95 as
insert Ly95 values(10)
if 1 = 0 select * from (select * from Ty95) d(x, y)
insert Ly95 values(20)
go
exec Py95
go
alter table Ty95 add c int
go
exec Py95
go
select count(*) from Ly95
go
exec Py95
go
select count(*) from Ly95
go
-- reconnect
create table Ty96(a int, b int)
insert Ty96 values(1,2)
create table Ly96(m int)
go
insert Ly96 values(10)
select a, b from Ty96 union select * from Ty96
insert Ly96 values(20)
go
alter table Ty96 add c int
go
insert Ly96 values(10)
select a, b from Ty96 union select * from Ty96
insert Ly96 values(20)
go
select count(*) from Ly96
go
insert Ly96 values(10)
select a, b from Ty96 union select * from Ty96
insert Ly96 values(20)
go
select count(*) from Ly96
go
-- reconnect
create table Ty97(a int, b int)
insert Ty97 values(1,2)
create table Ly97(m int)
go
insert Ly97 values(10)
if 1 = 0 select a, b from Ty97 union select * from Ty97
insert Ly97 values(20)
go
alter table Ty97 add c int
go
insert Ly97 values(10)
if 1 = 0 select a, b from Ty97 union select * from Ty97
insert Ly97 values(20)
go
select count(*) from Ly97
go
insert Ly97 values(10)
if 1 = 0 select a, b from Ty97 union select * from Ty97
insert Ly97 values(20)
go
select count(*) from Ly97
go
-- reconnect
create table Ty98(a int, b int)
insert Ty98 values(1,2)
create table Ly98(m int)
go
create procedure Py98 as
insert Ly98 values(10)
select a, b from Ty98 union select * from Ty98
insert Ly98 values(20)
go
exec Py98
go
alter table Ty98 add c int
go
exec Py98
go
select count(*) from Ly98
go
exec Py98
go
select count(*) from Ly98
go
-- reconnect
create table Ty99(a int, b int)
insert Ty99 values(1,2)
create table Ly99(m int)
go
create procedure Py99 as
insert Ly99 values(10)
if 1 = 0 select a, b from Ty99 union select * from Ty99
insert Ly99 values(20)
go
exec Py99
go
alter table Ty99 add c int
go
exec Py99
go
select count(*) from Ly99
go
exec Py99
go
select count(*) from Ly99
go
-- reconnect
create table Ty100(a int, b int)
insert Ty100 values(1,2)
create table Ly100(m int)
go
insert Ly100 values(10)
insert Ly100 select * from Ty100
insert Ly100 values(20)
go
select 1
go
insert Ly100 values(10)
insert Ly100 select * from Ty100
insert Ly100 values(20)
go
select count(*) from Ly100
go
insert Ly100 values(10)
insert Ly100 select * from Ty100
insert Ly100 values(20)
go
select count(*) from Ly100
go
-- reconnect
create table Ty101(a int, b int)
insert Ty101 values(1,2)
create table Ly101(m int)
go
insert Ly101 values(10)
if 1 = 0 insert Ly101 select * from Ty101
insert Ly101 values(20)
go
select 1
go
insert Ly101 values(10)
if 1 = 0 insert Ly101 select * from Ty101
insert Ly101 values(20)
go
select count(*) from Ly101
go
insert Ly101 values(10)
if 1 = 0 insert Ly101 select * from Ty101
insert Ly101 values(20)
go
select count(*) from Ly101
go
-- reconnect
create table Ty102(a int, b int)
insert Ty102 values(1,2)
create table Ly102(m int)
go
create procedure Py102 as
insert Ly102 values(10)
insert Ly102 select * from Ty102
insert Ly102 values(20)
go
exec Py102
go
select 1
go
exec Py102
go
select count(*) from Ly102
go
exec Py102
go
select count(*) from Ly102
go
-- reconnect
create table Ty103(a int, b int)
insert Ty103 values(1,2)
create table Ly103(m int)
go
create procedure Py103 as
insert Ly103 values(10)
if 1 = 0 insert Ly103 select * from Ty103
insert Ly103 values(20)
go
exec Py103
go
select 1
go
exec Py103
go
select count(*) from Ly103
go
exec Py103
go
select count(*) from Ly103
go

-- ## grouping 23
create table Tt0(a int, b int)
create table Qt0(a int, b int)
create table Lt0(m int)
go
create trigger trt0 on Tt0 after insert as
begin
 insert Lt0 values(10)
 if 1 = 0 select b from Qt0
end
go
insert Tt0(a) values(1)
go
alter table Qt0 drop column b
go
insert Tt0(a) values(2)
go
select count(*) from Tt0
go
insert Tt0(a) values(3)
go
select count(*) from Tt0
go
-- reconnect
create table Tt1(a int, b int)
create table Qt1(a int, b int)
create table Lt1(m int)
go
create trigger trt1 on Tt1 after insert as
begin
 insert Lt1 values(10)
 if 1 = 0 select b from Qt1
end
go
insert Tt1(a) values(1)
go
alter table Tt1 add c int
go
alter table Qt1 drop column b
go
insert Tt1(a) values(2)
go
select count(*) from Tt1
go
insert Tt1(a) values(3)
go
select count(*) from Tt1
go
-- reconnect
create table Tt2(a int, b int)
create table Qt2(a int, b int)
create table Lt2(m int)
go
create trigger trt2 on Tt2 after insert as
begin
 insert Lt2 values(10)
 if 1 = 0 select b from Qt2
end
go
insert Tt2(a) values(1)
go
alter table Qt2 drop column b
go
alter table Tt2 add c int
go
insert Tt2(a) values(2)
go
select count(*) from Tt2
go
insert Tt2(a) values(3)
go
select count(*) from Tt2
go
-- reconnect
create table Tt3(a int, b int)
create table Qt3(a int, b int)
create table Lt3(m int)
go
create trigger trt3 on Tt3 after insert as
begin
 insert Lt3 values(10)
 if 1 = 0 select b from Qt3
end
go
insert Tt3(a) values(1)
go
alter table Qt3 drop column b
go
create index ixt3 on Tt3(a)
go
insert Tt3(a) values(2)
go
select count(*) from Tt3
go
insert Tt3(a) values(3)
go
select count(*) from Tt3
go
-- reconnect
create table Tt4(a int, b int)
create table Qt4(a int, b int)
create table Lt4(m int)
go
create trigger trt4 on Tt4 after insert as
begin
 insert Lt4 values(10)
 if 1 = 0 select b from Tt4
end
go
insert Tt4(a) values(1)
go
alter table Tt4 drop column b
go
insert Tt4(a) values(2)
go
select count(*) from Tt4
go
insert Tt4(a) values(3)
go
select count(*) from Tt4
go
-- reconnect
create table Tt5(a int, b int)
create table Qt5(a int, b int)
create table Lt5(m int)
go
create trigger trt5 on Tt5 after insert as
begin
 insert Lt5 values(10)
 if 1 = 0 select b from inserted
end
go
insert Tt5(a) values(1)
go
alter table Tt5 drop column b
go
insert Tt5(a) values(2)
go
select count(*) from Tt5
go
insert Tt5(a) values(3)
go
select count(*) from Tt5
go
-- reconnect
create table Tt6(a int, b int)
create table Qt6(a int, b int)
create table Lt6(m int)
go
create trigger trt6 on Tt6 after insert as
begin
 insert Lt6 values(10)
 if 1 = 0 select b from Qt6
end
go
insert Tt6(a) values(1)
go
alter table Qt6 drop column b
go
update statistics Tt6
go
insert Tt6(a) values(2)
go
select count(*) from Tt6
go
insert Tt6(a) values(3)
go
select count(*) from Tt6
go
-- reconnect
create table Tt7(a int, b int)
create table Qt7(a int, b int)
create table Lt7(m int)
go
create trigger trt7 on Tt7 after insert as
begin
 insert Lt7 values(10)
 if 1 = 0 select b from Qt7
end
go
insert Tt7(a) values(1)
go
alter table Qt7 drop column b
go
alter table Tt7 add constraint ckt7 check (a > 0)
go
insert Tt7(a) values(2)
go
select count(*) from Tt7
go
insert Tt7(a) values(3)
go
select count(*) from Tt7
go
-- reconnect
create table Tt8(a int, b int)
create table Qt8(a int, b int)
create table Lt8(m int)
go
create trigger trt8 on Tt8 after insert as
begin
 insert Lt8 values(10)
 if 1 = 0 select b from Qt8
end
go
insert Tt8(a) values(1)
go
alter table Qt8 drop column b
go
disable trigger trt8 on Tt8
go
enable trigger trt8 on Tt8
go
insert Tt8(a) values(2)
go
select count(*) from Tt8
go
insert Tt8(a) values(3)
go
select count(*) from Tt8
go

-- ## grouping 24
create table Tx0(a int, b int)
create table Lx0(m int)
create table Ux0(z int)
go
insert Lx0 values(10)
insert Tx0 values(3,4)
insert Lx0 values(20)
go
alter table Tx0 add c int
go
insert Lx0 values(10)
insert Tx0 values(3,4)
insert Lx0 values(20)
go
select count(*) from Lx0
go
insert Lx0 values(10)
insert Tx0 values(3,4)
insert Lx0 values(20)
go
select count(*) from Lx0
go
insert Lx0 values(10)
insert Tx0 values(3,4)
insert Lx0 values(20)
go
select count(*) from Lx0
go
insert Lx0 values(10)
insert Tx0 values(3,4)
insert Lx0 values(20)
go
select count(*) from Lx0
go
-- reconnect
create table Tx1(a int, b int)
create table Lx1(m int)
create table Ux1(z int)
go
insert Lx1 values(10)
select b from Tx1
insert Lx1 values(20)
go
alter table Tx1 drop column b
go
insert Lx1 values(10)
select b from Tx1
insert Lx1 values(20)
go
select count(*) from Lx1
go
insert Lx1 values(10)
select b from Tx1
insert Lx1 values(20)
go
select count(*) from Lx1
go
insert Lx1 values(10)
select b from Tx1
insert Lx1 values(20)
go
select count(*) from Lx1
go
insert Lx1 values(10)
select b from Tx1
insert Lx1 values(20)
go
select count(*) from Lx1
go
-- reconnect
create table Tx2(a int, b int)
create table Lx2(m int)
create table Ux2(z int)
go
insert Lx2 values(10)
update Tx2 set b = 1
insert Lx2 values(20)
go
alter table Tx2 drop column b
go
insert Lx2 values(10)
update Tx2 set b = 1
insert Lx2 values(20)
go
select count(*) from Lx2
go
insert Lx2 values(10)
update Tx2 set b = 1
insert Lx2 values(20)
go
select count(*) from Lx2
go
insert Lx2 values(10)
update Tx2 set b = 1
insert Lx2 values(20)
go
select count(*) from Lx2
go
insert Lx2 values(10)
update Tx2 set b = 1
insert Lx2 values(20)
go
select count(*) from Lx2
go
-- reconnect
create table Tx3(a int, b int)
create table Lx3(m int)
create table Ux3(z int)
go
insert Lx3 values(10)
select * from Tx3
insert Lx3 values(20)
go
drop table Tx3
go
insert Lx3 values(10)
select * from Tx3
insert Lx3 values(20)
go
select count(*) from Lx3
go
insert Lx3 values(10)
select * from Tx3
insert Lx3 values(20)
go
select count(*) from Lx3
go
insert Lx3 values(10)
select * from Tx3
insert Lx3 values(20)
go
select count(*) from Lx3
go
insert Lx3 values(10)
select * from Tx3
insert Lx3 values(20)
go
select count(*) from Lx3
go
-- reconnect
create table Tx4(a int, b int)
create table Lx4(m int)
create table Ux4(z int)
go
insert Lx4 values(10)
select a from Tx4, Ux4
insert Lx4 values(20)
go
alter table Ux4 add a int
go
insert Lx4 values(10)
select a from Tx4, Ux4
insert Lx4 values(20)
go
select count(*) from Lx4
go
insert Lx4 values(10)
select a from Tx4, Ux4
insert Lx4 values(20)
go
select count(*) from Lx4
go
insert Lx4 values(10)
select a from Tx4, Ux4
insert Lx4 values(20)
go
select count(*) from Lx4
go
insert Lx4 values(10)
select a from Tx4, Ux4
insert Lx4 values(20)
go
select count(*) from Lx4
go
-- reconnect
create table Tx5(a int, b int)
create table Lx5(m int)
create table Ux5(z int)
go
exec sp_executesql N'insert Lx5 values(10)
insert Tx5 values(3,4)
insert Lx5 values(20)'
go
alter table Tx5 add c int
go
exec sp_executesql N'insert Lx5 values(10)
insert Tx5 values(3,4)
insert Lx5 values(20)'
go
select count(*) from Lx5
go
exec sp_executesql N'insert Lx5 values(10)
insert Tx5 values(3,4)
insert Lx5 values(20)'
go
select count(*) from Lx5
go
exec sp_executesql N'insert Lx5 values(10)
insert Tx5 values(3,4)
insert Lx5 values(20)'
go
select count(*) from Lx5
go
exec sp_executesql N'insert Lx5 values(10)
insert Tx5 values(3,4)
insert Lx5 values(20)'
go
select count(*) from Lx5
go
-- reconnect
create table Tx6(a int, b int)
create table Lx6(m int)
create table Ux6(z int)
go
exec sp_executesql N'insert Lx6 values(10)
select b from Tx6
insert Lx6 values(20)'
go
alter table Tx6 drop column b
go
exec sp_executesql N'insert Lx6 values(10)
select b from Tx6
insert Lx6 values(20)'
go
select count(*) from Lx6
go
exec sp_executesql N'insert Lx6 values(10)
select b from Tx6
insert Lx6 values(20)'
go
select count(*) from Lx6
go
exec sp_executesql N'insert Lx6 values(10)
select b from Tx6
insert Lx6 values(20)'
go
select count(*) from Lx6
go
exec sp_executesql N'insert Lx6 values(10)
select b from Tx6
insert Lx6 values(20)'
go
select count(*) from Lx6
go
-- reconnect
create table Tx7(a int, b int)
create table Lx7(m int)
create table Ux7(z int)
go
exec sp_executesql N'insert Lx7 values(10)
update Tx7 set b = 1
insert Lx7 values(20)'
go
alter table Tx7 drop column b
go
exec sp_executesql N'insert Lx7 values(10)
update Tx7 set b = 1
insert Lx7 values(20)'
go
select count(*) from Lx7
go
exec sp_executesql N'insert Lx7 values(10)
update Tx7 set b = 1
insert Lx7 values(20)'
go
select count(*) from Lx7
go
exec sp_executesql N'insert Lx7 values(10)
update Tx7 set b = 1
insert Lx7 values(20)'
go
select count(*) from Lx7
go
exec sp_executesql N'insert Lx7 values(10)
update Tx7 set b = 1
insert Lx7 values(20)'
go
select count(*) from Lx7
go
-- reconnect
create table Tx8(a int, b int)
create table Lx8(m int)
create table Ux8(z int)
go
exec sp_executesql N'insert Lx8 values(10)
select * from Tx8
insert Lx8 values(20)'
go
drop table Tx8
go
exec sp_executesql N'insert Lx8 values(10)
select * from Tx8
insert Lx8 values(20)'
go
select count(*) from Lx8
go
exec sp_executesql N'insert Lx8 values(10)
select * from Tx8
insert Lx8 values(20)'
go
select count(*) from Lx8
go
exec sp_executesql N'insert Lx8 values(10)
select * from Tx8
insert Lx8 values(20)'
go
select count(*) from Lx8
go
exec sp_executesql N'insert Lx8 values(10)
select * from Tx8
insert Lx8 values(20)'
go
select count(*) from Lx8
go
-- reconnect
create table Tx9(a int, b int)
create table Lx9(m int)
create table Ux9(z int)
go
exec sp_executesql N'insert Lx9 values(10)
select a from Tx9, Ux9
insert Lx9 values(20)'
go
alter table Ux9 add a int
go
exec sp_executesql N'insert Lx9 values(10)
select a from Tx9, Ux9
insert Lx9 values(20)'
go
select count(*) from Lx9
go
exec sp_executesql N'insert Lx9 values(10)
select a from Tx9, Ux9
insert Lx9 values(20)'
go
select count(*) from Lx9
go
exec sp_executesql N'insert Lx9 values(10)
select a from Tx9, Ux9
insert Lx9 values(20)'
go
select count(*) from Lx9
go
exec sp_executesql N'insert Lx9 values(10)
select a from Tx9, Ux9
insert Lx9 values(20)'
go
select count(*) from Lx9
go
-- reconnect
create table Tx10(a int, b int)
create table Lx10(m int)
create table Ux10(z int)
go
create procedure Px10 as
insert Lx10 values(10)
insert Tx10 values(3,4)
insert Lx10 values(20)
go
exec Px10
go
alter table Tx10 add c int
go
exec Px10
go
select count(*) from Lx10
go
exec Px10
go
select count(*) from Lx10
go
exec Px10
go
select count(*) from Lx10
go
exec Px10
go
select count(*) from Lx10
go
-- reconnect
create table Tx11(a int, b int)
create table Lx11(m int)
create table Ux11(z int)
go
create procedure Px11 as
insert Lx11 values(10)
select b from Tx11
insert Lx11 values(20)
go
exec Px11
go
alter table Tx11 drop column b
go
exec Px11
go
select count(*) from Lx11
go
exec Px11
go
select count(*) from Lx11
go
exec Px11
go
select count(*) from Lx11
go
exec Px11
go
select count(*) from Lx11
go
-- reconnect
create table Tx12(a int, b int)
create table Lx12(m int)
create table Ux12(z int)
go
create procedure Px12 as
insert Lx12 values(10)
update Tx12 set b = 1
insert Lx12 values(20)
go
exec Px12
go
alter table Tx12 drop column b
go
exec Px12
go
select count(*) from Lx12
go
exec Px12
go
select count(*) from Lx12
go
exec Px12
go
select count(*) from Lx12
go
exec Px12
go
select count(*) from Lx12
go
-- reconnect
create table Tx13(a int, b int)
create table Lx13(m int)
create table Ux13(z int)
go
create procedure Px13 as
insert Lx13 values(10)
select * from Tx13
insert Lx13 values(20)
go
exec Px13
go
drop table Tx13
go
exec Px13
go
select count(*) from Lx13
go
exec Px13
go
select count(*) from Lx13
go
exec Px13
go
select count(*) from Lx13
go
exec Px13
go
select count(*) from Lx13
go
-- reconnect
create table Tx14(a int, b int)
create table Lx14(m int)
create table Ux14(z int)
go
create procedure Px14 as
insert Lx14 values(10)
select a from Tx14, Ux14
insert Lx14 values(20)
go
exec Px14
go
alter table Ux14 add a int
go
exec Px14
go
select count(*) from Lx14
go
exec Px14
go
select count(*) from Lx14
go
exec Px14
go
select count(*) from Lx14
go
exec Px14
go
select count(*) from Lx14
go

-- ## grouping 25
select top 5 WITH TIES object_id from sys.objects order by object_id
go
select all 1
go
create table zz_lg (id int identity primary key, a int, b varchar(20)); insert zz_lg values (1, 'x'), (2, 'y'), (2, 'z')
go
select * from zz_lg (nolock) where a = 1
go
select * from zz_lg with (nolock, index = 1)
go
select * from zz_lg (index = 1)
go
select * from zz_lg holdlock
go
select * from zz_lg as t (holdlock tablock)
go
select a, count(*) from zz_lg group by all a
go
select a, count(*) c from zz_lg group by a with rollup
go
select a, count(*) c from zz_lg group by a with cube order by 1
go
set rowcount 1; select id from zz_lg; set rowcount 0
go
select id from zz_lg order by 1 for browse
go
print 'a' + space(2) + 'b' print 'c'
go
declare @a int select @a = 1 select @a if @a = 1 print 'one' else print 'two'
go
begin tran begin tran commit work rollback work select @@trancount
go
begin transaction t1 with mark save transaction s1 rollback transaction s1 commit transaction t1
go
update statistics zz_lg with fullscan
go
create statistics zz_st on zz_lg (a, b) with sample 50 percent, norecompute
go
exec sp_executesql N'select @p', N'@p int', 5; exec sp_help
go
create proc zz_pn;1 as select 1
go
create proc zz_pn;2 as select 2
go
exec zz_pn;2
go
exec zz_pn
go
drop proc zz_pn
go
select id = 5, 'n' = 6, [x y] = 7
go
if exists (select * from zz_lg) begin select 1 end else begin select 2 end;
go
select a from zz_lg compute sum(a)
go
select * from zz_lg, zz_lg b where zz_lg.id *= b.id
go
raiserror 50001 'x'
go
insert zz_lg select 5, 'q' union select 6, 'r'
go
insert into zz_lg (a) values (default)
go
insert zz_lg default values
go
delete top (1) from zz_lg
go
delete zz_lg from zz_lg t join zz_lg u on t.id = u.id where u.a = 6
go
update top (1) zz_lg set a = a + 1
go
update zz_lg set a = t.a from (select 9 a) t
go
truncate table zz_lg
go
set nocount on set nocount off
go
set ansi_nulls, ansi_padding on
go
select convert(char(10), getdate(), 101) where 1 = 0
go
declare @t table (a int) insert @t values (1) select * from @t
go
declare @x as int, @y as varchar(5) = 'q'; set @x = 3; set @x += 2; select @x, @y
go
goto l1; l1: select 'l1'
go
while 1 = 1 begin break end
go
select case when 1 = 1 then 'a' end, case 1 when 1 then 'b' else 'c' end, nullif(1, 1), coalesce(null, 5)
go
select 1 as a into #zz; select * from #zz; drop table #zz
go
select 5 % 3, 5 & 3, 5 | 3, 5 ^ 3, ~5, -5, +5, 1 / 2, 1. / 2
go
select 1 !< 2, 1
go
select 1 where 1 !< 2 or 2 !> 1 or 1 <> 2 or 1 != 1
go
select 'a' like 'a'
go
select 1 where 'a_c' like 'a!_c' escape '!'
go
select { fn now() } where 1 = 0
go
select { fn concat('a', 'b') }, { d '2020-01-02' }, { ts '2020-01-02 03:04:05' }, { fn ucase('a') }
go
select /* a /* nested */ b */ 1 -- trailing
go
select N'a' 'b'
go
execute ('select 1') execute ('select 2')
go
exec ('select 1'), ('select 2')
go
dbcc useroptions
go
drop table zz_lg
go

-- ## grouping 26
create table u (s varchar(9) collate Latin1_General_100_CI_AS_SC_UTF8 not null, p varchar(9) collate SQL_Latin1_General_CP850_CI_AS, b varchar(9) collate Latin1_General_100_BIN2_UTF8 primary key); insert u values (N'é', N'é', N'é')
go
select count(*) a from u where s = 'é'
go
select count(*) a from u where b = 'é'
go
select count(*) a from u where p = 'é'
go
select count(*) a from u where p = 'Ÿ'
go
select count(*) a from u where s = 'éx'
go
select count(*) a from u where s < 'éx'
go
select count(*) a from u where b in ('é', 'éé')
go
select count(*) a from u x join u y on x.s = y.b collate Latin1_General_100_CI_AS_SC_UTF8 where x.s = 'é'
go

-- ## grouping 27
create table u (id int, s varchar(40) collate Latin1_General_100_CI_AS_SC_UTF8, s1 varchar(1) collate Latin1_General_100_CI_AS_SC_UTF8, s2 varchar(9) collate Latin1_General_100_CI_AS_SC_UTF8 not null); insert u values (1, N'é', null, N'é')
go
select count(*) a from u where s = 'é'
go
select id a from u where s = 'é'
go
select count(*) a from u where s2 = 'é'
go
select id a from u where s2 = 'é'
go
select count(id) a from u where s2 = 'é'
go
select id a from u where s2 = 'é' and id > 0
go
select id a from u where 'é' = s2
go
select id a from u where s2 in ('é')
go
select id a from u where s2 <= 'é'
go

-- ## grouping 28
select 1
go
create table mh_0 (a int primary key, b int, c varchar(20), d decimal(9, 2)); create table mh_1 (a int not null, b int not null, c varchar(20), d decimal(9, 2), primary key (a, b)); create table mh_2 (a int, b int, c varchar(20) not null, d decimal(9, 2) not null); create index mh_i on mh_2 (a)
go
insert mh_0 values (0, 1, 'zero', 0), (1, 2, 'one', 1.5), (2, null, 'two', null), (3, 0, null, -3.25), (4, 1, 'Four', 4), (5, 5, 'five ', 5.05), (6, null, null, null)
go
insert mh_1 select a.value, b.value, nullif(concat('k', a.value * b.value), 'k0'), nullif(a.value - b.value, 0) * 1.25 from generate_series(0, 3) a cross join generate_series(0, 2) b
go
insert mh_2 values (0, 0, 'x', 1), (0, 0, 'x', 1), (1, null, 'one', 2.5), (null, 1, 'y', 3), (null, null, '', 0), (4, 2, 'Four', -1), (9, 9, 'nine', 9.99)
go
create or alter view dbo.mh_v0 as select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select abs(iif(t0.c is not null, 1, 0)) % 4 a, t0.a b, upper(case when (exists (select 1 from dbo.mh_0 e where e.a = t0.a) or t0.a = t0.a) then t0.c end) c, t0.d / nullif(t0.b, 0) d from dbo.mh_2 t0 where (t0.c like '_' and t0.c = t0.c)) x
go
create or alter function dbo.mh_f1(@x int = 2, @y varchar(20) = 'one') returns decimal(18, 4) as begin return (select sum(q.d) from dbo.mh_v0 q where (select count(distinct s.c) from dbo.mh_2 s where (@x <= s.a and s.a between @x and s.a)) between len(q.c) and nullif(q.a, -1)) end
go
create or alter function dbo.mh_f4(@x int = 2, @y varchar(20) = 'one') returns int with returns null on null input as begin return (select count(*) from dbo.mh_v0 q where @x between isnull(0, 3) and cast(q.d as int)) end
go
create or alter view dbo.mh_v5 as select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select distinct t0.b a, t0.b b, upper(concat(t0.c, '-', t0.a)) c, isnull(1.5, 0) d from dbo.mh_2 t0 where exists (select 1 from dbo.mh_1 e where e.a = isnull(t0.b, 0))) x
go
create or alter function dbo.mh_f6(@x int = 2, @y varchar(20) = 'one') returns varchar(200) as begin return upper(left(@y, 3)) end
go
create or alter function dbo.mh_t7(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select nullif(t1.b + t1.a, 1) a, (select count(*) from dbo.mh_0 s where dbo.mh_f1(t1.a, t0.c) = dbo.mh_f1(@x, @y)) b, replace(dbo.mh_f6(t0.b, t1.c), 'o', '0') c, t0.d d from dbo.mh_v5 t0 cross apply (select top (2) i.b + 4 a, t0.b b, isnull(i.c, 'none') c, dbo.mh_f1(@x, t0.c) d from dbo.mh_v5 i where cast(t0.b as varchar(12)) is not null) t1 where dbo.mh_f4(@x, @y) > @x union all select iif(t0.a between t1.b and t0.b, 1, 0) a, t1.b b, coalesce((select max(s.c) from dbo.mh_v0 s where (select max('k2') from dbo.mh_0 s where t1.b <= (select count(*) from dbo.mh_0 s where dbo.mh_f6(t1.b, @y) like '%o%')) <= case when dbo.mh_f4(s.a, @y) between (select max(s.a) from dbo.mh_1 s where (t0.c like '_' or s.a = -1)) and isnull(-1, 4) then t1.c end), cast(t0.d as varchar(30)), '?') c, case when @x <= t0.b then t1.d else 0 end d from dbo.mh_2 t0 left join dbo.mh_v5 t1 on t1.a = t0.a where t0.a = t0.b) x
go
create or alter function dbo.mh_t8(@x int = 2, @y varchar(20) = 'one') returns table as return select x.a, x.b, cast(x.c as varchar(200)) c, cast(x.d as decimal(18, 4)) d from (select iif(@x = t1.b, 1, 0) a, iif(t1.d > t1.d, 1, 0) b, upper(case when isnull(t0.d, 0) = (select sum(s.d) from dbo.mh_2 s where concat(t1.c, '-', t0.a) like 'k%') then t1.c end) c, isnull(t1.d, 0) d from dbo.mh_v5 t0 outer apply dbo.mh_t7(t0.b, @y) t1 where t1.a not in (select n.a from dbo.mh_v0 n where n.a is not null) union all select cast((select sum(s.d) from dbo.mh_1 s where (select count(distinct s.c) from dbo.mh_t7(t1.b, t1.c) s where (not exists (select 1 from dbo.mh_1 e where e.a = 4) and t1.a in (select n.a from dbo.mh_v5 n where n.a is not null))) is null) as int) a, dbo.mh_f4(nullif(@x, 5), @y) b, concat(cast(t0.b as varchar(12)), '-', dbo.mh_f4(t0.b, t1.c)) c, t1.d d from dbo.mh_v5 t0 full join dbo.mh_v5 t1 on t1.a = t0.a and @x between 0 and @x where dbo.mh_f6(@x, 'Four') like 'f%') x
go
select t1.a, cast((select sum(s.d) from dbo.mh_1 s where (select count(distinct s.c) from dbo.mh_t7(t1.b, t1.c) s where (not exists (select 1 from dbo.mh_1 e where e.a = 4) and t1.a in (select n.a from dbo.mh_v5 n where n.a is not null))) is null) as int) r from dbo.mh_v5 t1
go
select t1.a, (select sum(s.d) from dbo.mh_1 s where (select count(distinct s.c) from dbo.mh_t7(t1.b, t1.c) s where (not exists (select 1 from dbo.mh_1 e where e.a = 4) and t1.a in (select n.a from dbo.mh_v5 n where n.a is not null))) is null) r from dbo.mh_v5 t1
go
select t1.a, (select count(distinct s.c) from dbo.mh_t7(t1.b, t1.c) s) r from dbo.mh_v5 t1
go
select t1.a, (select sum(s.d) from dbo.mh_1 s where (select count(distinct s.c) from dbo.mh_t7(t1.b, t1.c) s) is null) r from dbo.mh_v5 t1
go
select t1.a, (select sum(s.d) from dbo.mh_1 s where (select count(distinct s.c) from dbo.mh_t7(t1.b, t1.c) s where t1.a in (select n.a from dbo.mh_v5 n where n.a is not null)) is null) r from dbo.mh_v5 t1
go

-- ## grouping 29
create table t (a int, b int, d decimal(9, 2)); insert t values (1, 1, 1.5), (2, 2, 2.5)
go
create table u (a int, c varchar(9)); insert u values (1, 'x'), (5, 'y')
go
create function tf (@x int) returns table as return select a, c from u where a = @x
go
select t.a, (select sum(s.d) from t s where (select count(distinct x.c) from u x where x.a = t.a) is null) r from t
go
select t.a, (select sum(s.d) from t s where (select count(*) from u x where x.a = t.a) is null) r from t
go
select t.a, (select sum(s.d) from t s where (select count(distinct x.c) from u x where x.a = t.a and t.a in (select n.a from u n)) is null) r from t
go
select t.a, (select sum(s.d) from t s where (select count(distinct x.c) from u x where t.a in (select n.a from u n where n.a is not null)) is null) r from t
go
select t.a, (select sum(s.d) from t s where (select count(distinct x.c) from u x where not exists (select 1 from u e where e.a = 4) and t.a in (select n.a from u n where n.a is not null)) is null) r from t
go
select t.a, cast((select sum(s.d) from t s where (select count(distinct x.c) from u x where t.a in (select n.a from u n where n.a is not null)) is null) as int) r from t
go
select t.a, cast((select sum(s.d) from t s where 1 = 0) as int) r from t
go
select t.a, (select sum(s.d) from t s where (select count(distinct x.c) from tf(t.b) x where t.a in (select n.a from u n where n.a is not null)) is null) r from t
go
select t.a, cast((select sum(s.d) from t s where (select count(distinct x.c) from tf(t.b) x where (not exists (select 1 from u e where e.a = 4) and t.a in (select n.a from u n where n.a is not null))) is null) as int) r from t
go

-- ## grouping 30
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create function dbo.ck() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select count(*) from dbo.zk) end
go
insert zk values (1, (select count(*) from zk)), (1, (select count(*) from zk)), (2, (select count(*) from zk)), (3, (select count(*) from zk)); select * from zk order by id
go

-- ## grouping 31
create table t (id int primary key, g int); insert t select value, value % 5 from generate_series(1, 200)
go
create view vd as select sysdatetime() d
go
create function fr() returns float as begin return (select r from dbo.vr) end
go
create function fr2(@x int) returns float as begin declare @r float; select @r = r + @x from dbo.vr; return @r end
go
create function fr3(@x int) returns float with inline = off as begin declare @r float; select @r = r + @x from dbo.vr; return @r end
go
create function fn() returns uniqueidentifier as begin return (select n from dbo.vn) end
go
create function fn2(@x int) returns varchar(50) as begin declare @r varchar(50); select @r = concat(n, @x) from dbo.vn; return @r end
go
create function fd() returns datetime2 as begin return (select d from dbo.vd) end
go
create function lk(@g int) returns int as begin return (select max(id) from dbo.t where g = @g) end
go
select name, is_inlineable from sys.sql_modules m join sys.objects o on o.object_id = m.object_id where o.type = 'FN' order by name
go
select count(distinct dbo.fr()), count(distinct dbo.fr2(1)), count(distinct dbo.fr3(1)) from t
go
select count(distinct dbo.fn()), count(distinct dbo.fn2(1)) from t
go
select count(distinct dbo.fd()) from t
go
select count(distinct dbo.fr2(g)), count(distinct dbo.fn2(g)) from t
go
select sum(dbo.lk(g)) from t
go
begin tran; update t set g = dbo.lk(g); select sum(g), min(g), max(g) from t; rollback
go
create table c (a int, constraint ck check (a >= 0)); 
go
create function cn() returns int as begin return (select count(*) from dbo.c) end
go
alter table c add constraint ck2 check (dbo.cn() < 4)
go
insert c values (1), (2), (3); select count(*) from c
go
insert c values (4), (5); select count(*) from c
go
insert c values (4), (5)
go
select count(*) from c
go
delete c; insert c select value from generate_series(1, 6)
go
select count(*) from c
go
create table k (a int, b as dbo.cn() + a); insert c values (1); insert k values (1), (2); select * from k
go
begin tran; insert c values (2); select * from k; rollback
go

-- ## grouping 32
create table n (v int, g int); insert n values (1, 1), (null, 1), (3, 2)
go
create function pw(@x int) returns int with inline = off as begin return @x end
go
create function pi1(@x int) returns int as begin return @x end
go
create function pt(@x int) returns @r table (a int) as begin insert @r values (@x) return end
go
create function pa(@x int) returns int with inline = off as begin return (select sum(v) from n) end
go
select sum(v), dbo.pw(1) from n
go
select sum(v), dbo.pi1(1) from n
go
select sum(v) from n where dbo.pw(1) = 1
go
select sum(v) from n where dbo.pw(g) = 1
go
select sum(dbo.pw(v)) from n
go
select g, sum(v) from n group by g having dbo.pw(1) = 1 order by g
go
select dbo.pw(sum(v)) from n
go
select dbo.pw(1), (select sum(v) from n)
go
select sum(v), (select max(a) from pt(1)) from n
go
select sum(v) from n cross apply pt(g) p
go
select dbo.pw(g), sum(v) from n group by g order by g
go
declare @a int; select @a = sum(v) + dbo.pw(1) from n; select @a
go
declare @a int; set @a = (select sum(v) from n) + dbo.pw(1); select @a
go
select sum(v) from n; select dbo.pw(1)
go
select dbo.pa(1)
go
select sum(v), dbo.pa(1) from n
go
insert n select sum(v), dbo.pw(5) from n
go
update n set v = (select sum(v) from n) where dbo.pw(g) = 2
go
select sum(v) from n union all select dbo.pw(1)
go
select dbo.pw(1) union all select sum(v) from n
go
select max(x) from (select sum(v) x, dbo.pw(1) y from n) q
go
select x, y from (select sum(v) x from n) q cross join (select dbo.pw(1) y) r
go

-- ## grouping 33
create table emp (id int primary key, mgr int, name varchar(20), dept varchar(10), sal decimal(9,2), hired date); insert emp values (1, null, 'Ann', 'X', 100, '2019-01-31'), (2, 1, 'Bob', 'X', 80, '2020-02-29'), (3, 1, 'Cid', 'Y', 80, '2020-03-01'), (4, 2, 'Dee', 'X', 60, '2021-12-31'), (5, 2, 'Eve', 'Y', 60, '2022-01-01'), (6, 5, 'Fay', null, null, '2022-01-01')
go
create table ev (d date, u int, v int); insert ev values ('2024-01-01', 1, 5), ('2024-01-02', 1, 7), ('2024-01-03', 1, null), ('2024-01-05', 1, 2), ('2024-01-06', 1, 4), ('2024-01-01', 2, 1), ('2024-01-04', 2, 9)
go
create table q (id int identity primary key, st varchar(5) default 'new', p int); insert q (p) values (3), (1), (2), (1)
go
select stuff((select ', ' + name from emp order by name for xml path('')), 1, 2, '')
go
select dept, stuff((select ',' + name from emp e where e.dept = d.dept order by sal desc, name for xml path(''), type).value('.', 'varchar(max)'), 1, 1, '') l from emp d group by dept order by dept
go
with c as (select id, mgr, name, 0 lv, cast(name as varchar(max)) p from emp where mgr is null union all select e.id, e.mgr, e.name, lv + 1, p + '>' + e.name from emp e join c on c.id = e.mgr) select replicate('  ', lv) + name, p from c order by p
go
with c as (select *, dateadd(day, -row_number() over (partition by u order by d), d) g from ev) select u, min(d) f, max(d) t, count(*) n from c group by u, g order by u, f
go
with c as (select d, u, v, case when datediff(day, lag(d) over (partition by u order by d), d) = 1 then 0 else 1 end s from ev), g as (select *, sum(s) over (partition by u order by d rows unbounded preceding) grp from c) select u, grp, min(d), max(d), sum(v) from g group by u, grp order by u, grp
go
declare @p int = 2, @s int = 2; select id, name, count(*) over () total from emp order by sal desc, id offset (@p - 1) * @s rows fetch next @s rows only
go
declare @p int = 2, @s int = 2; with c as (select *, row_number() over (order by sal desc, id) rn from emp) select id, rn from c where rn between (@p - 1) * @s + 1 and @p * @s order by rn
go
declare @c nvarchar(max), @q nvarchar(max); select @c = string_agg(quotename(dept), ',') within group (order by dept) from (select distinct dept from emp where dept is not null) x; set @q = N'select * from (select dept, id from emp) s pivot (count(id) for dept in (' + @c + N')) p'; exec sp_executesql @q
go
declare @c nvarchar(max) = N''; select @c += N',' + quotename(dept) from (select distinct dept from emp where dept is not null) x order by dept; select @c, stuff(@c, 1, 1, '')
go
begin tran; with c as (select top (2) * from q with (updlock, readpast, rowlock) where st = 'new' order by p, id) update c set st = 'busy' output inserted.id, deleted.st, inserted.st; select id, st from q order by id; rollback
go
begin tran; delete top (1) from q with (readpast) output deleted.id, deleted.p where st = 'new'; select count(*) from q; rollback
go
begin tran; update emp with (updlock, serializable) set sal = 5 where id = 9; if @@rowcount = 0 insert emp (id, name) values (9, 'New'); select id, name, sal from emp where id = 9; rollback
go
begin tran; if not exists (select 1 from emp where id = 9) insert emp (id, name) values (9, 'A') else update emp set name = 'B' where id = 9; select name from emp where id = 9; rollback
go
select e.name, m.name from emp e left join emp m on m.id = e.mgr where m.name is null or m.name like '[A-B]%' order by e.id
go
select dept, name, sal from (select *, dense_rank() over (partition by dept order by sal desc) r from emp) x where r <= 1 order by dept, name
go
select top 1 with ties name, sal from emp where sal is not null order by row_number() over (partition by dept order by sal desc, id)
go
select d.dept, x.name from (select distinct dept from emp) d cross apply (select top 1 name from emp e where e.dept = d.dept order by sal desc, id) x order by d.dept
go
select e.id, x.name from emp e outer apply (select top 1 name from emp s where s.mgr = e.id order by s.id) x order by e.id
go
with d as (select *, row_number() over (partition by dept order by id) rn from emp) select count(*) from d where rn > 1
go
begin tran; with d as (select *, row_number() over (partition by dept order by id) rn from emp) delete d where rn > 1; select id from emp order by id; rollback
go
select datename(month, hired) + ' ' + datename(year, hired) m, count(*) from emp group by datename(month, hired) + ' ' + datename(year, hired), year(hired), month(hired) order by year(hired), month(hired)
go
select dateadd(month, datediff(month, 0, hired), 0) ms, eomonth(hired) me from emp order by id
go
with n as (select top 7 row_number() over (order by (select null)) - 1 n from sys.all_objects) select dateadd(day, n, '2024-01-01') d, isnull(sum(v), 0) v from n left join ev on ev.d = dateadd(day, n, '2024-01-01') group by n order by n
go
select value, ordinal from string_split('a,b,,c', ',', 1) order by ordinal
go
select ltrim(rtrim(m.n.value('.', 'varchar(9)'))) from (select cast('<x>' + replace('a, b ,c', ',', '</x><x>') + '</x>' as xml) x) s cross apply x.nodes('/x') m(n)
go
select sum(case when dept = 'X' then sal end) x, sum(case when dept = 'Y' then 1 else 0 end) y, count(distinct dept) d, count(*) - count(sal) nulls from emp
go
select dept, sum(sal) s from emp group by rollup (dept) order by grouping(dept), dept
go
select coalesce(dept, 'none') d, sum(sal) from emp group by dept having sum(sal) > 100 order by 2 desc
go
select d, v, sum(v) over (partition by u order by d) r, avg(v * 1.0) over (partition by u order by d rows between 1 preceding and current row) a, first_value(v) over (partition by u order by d) f from ev order by u, d
go
select u, d, v, max(v) over (partition by u, c) filled from (select *, count(v) over (partition by u order by d) c from ev) x order by u, d
go
select percentile_cont(0.5) within group (order by sal) over () from emp where id = 1
go
select name, sal, cast(100.0 * sal / sum(sal) over () as decimal(5, 2)) pct from emp order by id
go
select name from emp where exists (select sal intersect select 80) order by name
go
select a.id, b.id from emp a join emp b on a.id < b.id and (a.sal = b.sal or (a.sal is null and b.sal is null)) order by 1, 2
go
select * from (values ('a', 1), ('b', 2)) v(k, n) unpivot (x for c in (n)) u
go
select name, isnull(nullif(dept, 'X'), 'other') from emp order by id
go
declare @d date = '2024-02-29'; select dateadd(year, 1, @d), datediff(year, '2000-03-01', @d) - case when dateadd(year, datediff(year, '2000-03-01', @d), '2000-03-01') > @d then 1 else 0 end age
go
select datepart(weekday, '2024-01-01'), (datepart(weekday, '2024-01-01') + @@datefirst - 2) % 7 + 1
go
select convert(varchar(8), dateadd(second, 3725, 0), 108), right('0' + cast(5 as varchar(2)), 2), format(1234.5, 'N2')
go
begin try begin tran; insert emp (id, name) values (1, 'dup'); commit end try begin catch if xact_state() <> 0 rollback; select error_number(), error_severity(), error_state(), error_line(), left(error_message(), 40) end catch; select @@trancount
go
declare @o table (id int, act varchar(10)); begin tran; merge emp t using (values (1, 'Ann2'), (8, 'Hal')) s(id, name) on s.id = t.id when matched then update set name = s.name when not matched then insert (id, name) values (s.id, s.name) output inserted.id, $action into @o; select * from @o order by id; rollback
go
declare c cursor local fast_forward for select id, name from emp where dept = 'X' order by id; declare @i int, @n varchar(20), @r varchar(99) = ''; open c; fetch next from c into @i, @n; while @@fetch_status = 0 begin set @r += concat(@i, @n, ';'); fetch next from c into @i, @n end; close c; deallocate c; select @r
go
declare @i int = 0; while 1 = 1 begin update top (2) q set st = 'x' where st <> 'x'; if @@rowcount = 0 break; set @i += 1 end; select @i, (select count(*) from q where st = 'x'); update q set st = 'new'
go
select t.name, c.name, ty.name, c.max_length, c.is_nullable from sys.tables t join sys.columns c on c.object_id = t.object_id join sys.types ty on ty.user_type_id = c.user_type_id where t.name = 'emp' order by c.column_id
go
select column_name, data_type, character_maximum_length, numeric_precision, is_nullable from information_schema.columns where table_name = 'emp' order by ordinal_position
go
if object_id('tempdb..#w') is not null drop table #w; select * into #w from emp where 1 = 0; insert #w (id) values (1); select count(*) from #w; drop table #w
go
select checksum_agg(binary_checksum(*)) from emp where id < 3
go
select soundex('Robert'), difference('Robert', 'Rupert'), patindex('%[0-9]%', 'ab3c'), substring('ab3c', patindex('%[0-9]%', 'ab3c'), 9), reverse('abc'), charindex('b', 'abcb', 3), stuff('abc', 2, 1, 'XY'), parsename('a.b.c', 2)
go
select iif(try_cast('x' as int) is null, 'bad', 'ok'), try_convert(date, '20240230'), isnumeric('1e5'), isnumeric('-'), isdate('2024-02-30')
go
select name, sal, lag(sal, 1, 0) over (order by id) p, sal - lag(sal) over (order by id) diff, ntile(3) over (order by id) t, cume_dist() over (order by sal) c from emp order by id
go
select json_value('{"a":{"b":[1,2]}}', '$.a.b[1]'), (select id, name as 'n.v' from emp where id < 3 for json path), (select count(*) from openjson('[1,2,3]'))
go

-- ## grouping 34
create table p(id int primary key)
go
create table e1(id int primary key, v int, s varchar(20))
go
insert e1 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e1
go
alter table e1 add c int not null
go
select count(*) from sys.columns where object_id = object_id('e1')
go
insert e1 (id) values (1)
go
select count(*), min(id) from e1
go
create table e2(id int primary key, v int, s varchar(20))
go
insert e2 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e2
go
alter table e2 add c int not null, d int not null default 3
go
select count(*) from sys.columns where object_id = object_id('e2')
go
insert e2 (id) values (1)
go
select count(*), min(id) from e2
go
create table e3(id int primary key, v int, s varchar(20))
go
insert e3 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e3
go
alter table e3 alter column v int not null
go
select count(*) from sys.columns where object_id = object_id('e3')
go
insert e3 (id) values (1)
go
select count(*), min(id) from e3
go
create table e4(id int primary key, v int, s varchar(20))
go
insert e4 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e4
go
alter table e4 alter column s int
go
select count(*) from sys.columns where object_id = object_id('e4')
go
insert e4 (id) values (1)
go
select count(*), min(id) from e4
go
create table e5(id int primary key, v int, s varchar(20))
go
insert e5 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e5
go
alter table e5 alter column s varchar(1)
go
select count(*) from sys.columns where object_id = object_id('e5')
go
insert e5 (id) values (1)
go
select count(*), min(id) from e5
go
create table e6(id int primary key, v int, s varchar(20))
go
insert e6 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e6
go
alter table e6 add constraint ck6 check (v > 1000)
go
select count(*) from sys.columns where object_id = object_id('e6')
go
insert e6 (id) values (1)
go
select count(*), min(id) from e6
go
create table e7(id int primary key, v int, s varchar(20))
go
insert e7 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e7
go
alter table e7 add constraint un7 unique (v)
go
select count(*) from sys.columns where object_id = object_id('e7')
go
insert e7 (id) values (1)
go
select count(*), min(id) from e7
go
create table e8(id int primary key, v int, s varchar(20))
go
insert e8 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e8
go
alter table e8 add constraint fk8 foreign key (v) references p(id)
go
select count(*) from sys.columns where object_id = object_id('e8')
go
insert e8 (id) values (1)
go
select count(*), min(id) from e8
go
create table e9(id int primary key, v int, s varchar(20))
go
insert e9 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e9
go
create unique index ux9 on e9(v)
go
select count(*) from sys.columns where object_id = object_id('e9')
go
insert e9 (id) values (1)
go
select count(*), min(id) from e9
go
create table e10(id int primary key, v int, s varchar(20))
go
insert e10 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e10
go
create statistics st10 on e10(v)
go
select count(*) from sys.columns where object_id = object_id('e10')
go
insert e10 (id) values (1)
go
select count(*), min(id) from e10
go
create table e11(id int primary key, v int, s varchar(20))
go
insert e11 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e11
go
create nonclustered columnstore index nc11 on e11(v)
go
select count(*) from sys.columns where object_id = object_id('e11')
go
insert e11 (id) values (1)
go
select count(*), min(id) from e11
go
create table e12(id int primary key, v int, s varchar(20))
go
insert e12 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e12
go
alter table e12 add r int identity
go
select count(*) from sys.columns where object_id = object_id('e12')
go
insert e12 (id) values (1)
go
select count(*), min(id) from e12
go
create table e13(id int primary key, v int, s varchar(20))
go
insert e13 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e13
go
select count(*) from sys.columns where object_id = object_id('e13')
go
insert e13 (id) values (1)
go
select count(*), min(id) from e13
go
create table e14(id int primary key, v int, s varchar(20))
go
insert e14 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e14
go
truncate table e14
go
select count(*) from sys.columns where object_id = object_id('e14')
go
insert e14 (id) values (1)
go
select count(*), min(id) from e14
go
create table e15(id int primary key, v int, s varchar(20))
go
insert e15 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e15
go
alter table e15 drop column v
go
select count(*) from sys.columns where object_id = object_id('e15')
go
insert e15 (id) values (1)
go
select count(*), min(id) from e15
go
create table e16(id int primary key, v int, s varchar(20))
go
insert e16 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e16
go
alter table e16 rebuild
go
select count(*) from sys.columns where object_id = object_id('e16')
go
insert e16 (id) values (1)
go
select count(*), min(id) from e16
go
create table e17(id int primary key, v int, s varchar(20))
go
insert e17 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e17
go
create fulltext index on e17(s)
go
select count(*) from sys.columns where object_id = object_id('e17')
go
insert e17 (id) values (1)
go
select count(*), min(id) from e17
go
create table x1(id int primary key, v int, s varchar(20))
go
insert x1 select value, value, concat('n', value) from generate_series(1, 300)
go
delete x1
go
create index ix1 on x1(v)
go
select rows from sys.partitions where object_id = object_id('x1')
go
select row_count, used_page_count from sys.dm_db_partition_stats where object_id = object_id('x1')
go
select indexproperty(object_id('x1'), 'ix1', 'IndexDepth')
go
select objectpropertyex(object_id('x1'), 'Cardinality')
go
select rows, rowcnt from sys.sysindexes where id = object_id('x1')
go
exec sp_spaceused 'x1'
go
select rows, rows_sampled, unfiltered_rows from sys.stats st cross apply sys.dm_db_stats_properties(st.object_id, st.stats_id) where st.object_id = object_id('x1')
go
select count(*), max(v), min(v), sum(v) from x1
go
select top 1 v from x1 order by v
go
select 1 where exists (select 1 from x1)
go
select 1 where 1 not in (select v from x1)
go
select 1 where 1 > all (select v from x1)
go
update x1 set v = 1
go
merge x1 t using (values (1)) s(id) on s.id = t.id when not matched then insert (id) values (s.id) output $action;
go
delete x1
go
dbcc checkident('x1')
go
create table e18(id int , v int, s varchar(20))
go
insert e18 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e18
go
alter table e18 add c int not null
go
select count(*) from sys.columns where object_id = object_id('e18')
go
insert e18 (id) values (1)
go
select count(*), min(id) from e18
go
create table e19(id int , v int, s varchar(20))
go
insert e19 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e19
go
alter table e19 add c int not null, d int not null default 3
go
select count(*) from sys.columns where object_id = object_id('e19')
go
insert e19 (id) values (1)
go
select count(*), min(id) from e19
go
create table e20(id int , v int, s varchar(20))
go
insert e20 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e20
go
alter table e20 alter column v int not null
go
select count(*) from sys.columns where object_id = object_id('e20')
go
insert e20 (id) values (1)
go
select count(*), min(id) from e20
go
create table e21(id int , v int, s varchar(20))
go
insert e21 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e21
go
alter table e21 alter column s int
go
select count(*) from sys.columns where object_id = object_id('e21')
go
insert e21 (id) values (1)
go
select count(*), min(id) from e21
go
create table e22(id int , v int, s varchar(20))
go
insert e22 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e22
go
alter table e22 alter column s varchar(1)
go
select count(*) from sys.columns where object_id = object_id('e22')
go
insert e22 (id) values (1)
go
select count(*), min(id) from e22
go
create table e23(id int , v int, s varchar(20))
go
insert e23 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e23
go
alter table e23 add constraint ck23 check (v > 1000)
go
select count(*) from sys.columns where object_id = object_id('e23')
go
insert e23 (id) values (1)
go
select count(*), min(id) from e23
go
create table e24(id int , v int, s varchar(20))
go
insert e24 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e24
go
alter table e24 add constraint un24 unique (v)
go
select count(*) from sys.columns where object_id = object_id('e24')
go
insert e24 (id) values (1)
go
select count(*), min(id) from e24
go
create table e25(id int , v int, s varchar(20))
go
insert e25 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e25
go
alter table e25 add constraint fk25 foreign key (v) references p(id)
go
select count(*) from sys.columns where object_id = object_id('e25')
go
insert e25 (id) values (1)
go
select count(*), min(id) from e25
go
create table e26(id int , v int, s varchar(20))
go
insert e26 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e26
go
create unique index ux26 on e26(v)
go
select count(*) from sys.columns where object_id = object_id('e26')
go
insert e26 (id) values (1)
go
select count(*), min(id) from e26
go
create table e27(id int , v int, s varchar(20))
go
insert e27 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e27
go
create statistics st27 on e27(v)
go
select count(*) from sys.columns where object_id = object_id('e27')
go
insert e27 (id) values (1)
go
select count(*), min(id) from e27
go
create table e28(id int , v int, s varchar(20))
go
insert e28 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e28
go
create nonclustered columnstore index nc28 on e28(v)
go
select count(*) from sys.columns where object_id = object_id('e28')
go
insert e28 (id) values (1)
go
select count(*), min(id) from e28
go
create table e29(id int , v int, s varchar(20))
go
insert e29 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e29
go
alter table e29 add r int identity
go
select count(*) from sys.columns where object_id = object_id('e29')
go
insert e29 (id) values (1)
go
select count(*), min(id) from e29
go
create table e30(id int , v int, s varchar(20))
go
insert e30 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e30
go
select count(*) from sys.columns where object_id = object_id('e30')
go
insert e30 (id) values (1)
go
select count(*), min(id) from e30
go
create table e31(id int , v int, s varchar(20))
go
insert e31 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e31
go
truncate table e31
go
select count(*) from sys.columns where object_id = object_id('e31')
go
insert e31 (id) values (1)
go
select count(*), min(id) from e31
go
create table e32(id int , v int, s varchar(20))
go
insert e32 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e32
go
alter table e32 drop column v
go
select count(*) from sys.columns where object_id = object_id('e32')
go
insert e32 (id) values (1)
go
select count(*), min(id) from e32
go
create table e33(id int , v int, s varchar(20))
go
insert e33 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e33
go
alter table e33 rebuild
go
select count(*) from sys.columns where object_id = object_id('e33')
go
insert e33 (id) values (1)
go
select count(*), min(id) from e33
go
create table e34(id int , v int, s varchar(20))
go
insert e34 select value, value, concat('n', value) from generate_series(1, 300)
go
delete e34
go
create fulltext index on e34(s)
go
select count(*) from sys.columns where object_id = object_id('e34')
go
insert e34 (id) values (1)
go
select count(*), min(id) from e34
go
create table x0(id int , v int, s varchar(20))
go
insert x0 select value, value, concat('n', value) from generate_series(1, 300)
go
delete x0
go
create index ix0 on x0(v)
go
select rows from sys.partitions where object_id = object_id('x0')
go
select row_count, used_page_count from sys.dm_db_partition_stats where object_id = object_id('x0')
go
select indexproperty(object_id('x0'), 'ix0', 'IndexDepth')
go
select objectpropertyex(object_id('x0'), 'Cardinality')
go
select rows, rowcnt from sys.sysindexes where id = object_id('x0')
go
exec sp_spaceused 'x0'
go
select rows, rows_sampled, unfiltered_rows from sys.stats st cross apply sys.dm_db_stats_properties(st.object_id, st.stats_id) where st.object_id = object_id('x0')
go
select count(*), max(v), min(v), sum(v) from x0
go
select top 1 v from x0 order by v
go
select 1 where exists (select 1 from x0)
go
select 1 where 1 not in (select v from x0)
go
select 1 where 1 > all (select v from x0)
go
update x0 set v = 1
go
merge x0 t using (values (1)) s(id) on s.id = t.id when not matched then insert (id) values (s.id) output $action;
go
delete x0
go
dbcc checkident('x0')
go

-- ## grouping 35
create table o(id int primary key, a int)
go
insert o select value, value % 9 from generate_series(1,200)
go
create table i(id int primary key, a int, z int, s varchar(9))
go
insert i select value, value % 9, case when value = 100 then 0 else 1 end, iif(value = 100, 'x', cast(value as varchar)) from generate_series(1,200)
go
create table j(id int primary key, a int not null, z int, s varchar(9))
go
insert j select value, value % 500, case when value = 100 then 0 else 1 end, iif(value = 100, 'x', cast(value as varchar)) from generate_series(1,1000)
go
create index ja on j(a)
go
select count(*) from o where o.a in (select i.a from i where i.id < o.id and 10 / i.z > 0)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where i.id < o.id and 10 / i.z > 0)
go
select count(*) from o where o.a not in (select i.a from i where i.id < o.id and 10 / i.z > 0)
go
select count(*) from o where o.id = 3 and o.a not in (select i.a from i where i.id < o.id and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.id < o.id and 10 / i.z > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and i.id < o.id and 10 / i.z > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and 10 / i.z > 0)
go
select count(*) from o where o.a in (select i.a from i where 10 / i.z > 0)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where 10 / i.z > 0)
go
select count(*) from o where o.a = any (select i.a from i where i.id > o.id and 10 / i.z > 0)
go
select count(*) from o where o.id = 3 and o.a = any (select i.a from i where i.id > o.id and 10 / i.z > 0)
go
select count(*) from o where (select count(*) from i where i.a = o.a and 10 / i.z > 0) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from i where i.a = o.a and 10 / i.z > 0) > 0
go
select count(*) from o where o.a in (select i.a from i where i.id < o.id and cast(i.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where i.id < o.id and cast(i.s as int) > 0)
go
select count(*) from o where o.a not in (select i.a from i where i.id < o.id and cast(i.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a not in (select i.a from i where i.id < o.id and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.id < o.id and cast(i.s as int) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and i.id < o.id and cast(i.s as int) > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and cast(i.s as int) > 0)
go
select count(*) from o where o.a in (select i.a from i where cast(i.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where cast(i.s as int) > 0)
go
select count(*) from o where o.a = any (select i.a from i where i.id > o.id and cast(i.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a = any (select i.a from i where i.id > o.id and cast(i.s as int) > 0)
go
select count(*) from o where (select count(*) from i where i.a = o.a and cast(i.s as int) > 0) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from i where i.a = o.a and cast(i.s as int) > 0) > 0
go
select count(*) from o where o.a in (select i.a from i where i.id < o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where i.id < o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.a not in (select i.a from i where i.id < o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a not in (select i.a from i where i.id < o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.id < o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and i.id < o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.a in (select i.a from i where 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.a = any (select i.a from i where i.id > o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a = any (select i.a from i where i.id > o.id and 10 / (i.z * o.id) > 0)
go
select count(*) from o where (select count(*) from i where i.a = o.a and 10 / (i.z * o.id) > 0) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from i where i.a = o.a and 10 / (i.z * o.id) > 0) > 0
go
select count(*) from o where o.a in (select i.a from i where i.id < o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where i.id < o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.a not in (select i.a from i where i.id < o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a not in (select i.a from i where i.id < o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and i.id < o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and i.id < o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where exists (select 1 from i where i.a = o.a and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and exists (select 1 from i where i.a = o.a and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.a in (select i.a from i where cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a in (select i.a from i where cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.a = any (select i.a from i where i.id > o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a = any (select i.a from i where i.id > o.id and cast(i.s as int) > o.id - 1000)
go
select count(*) from o where (select count(*) from i where i.a = o.a and cast(i.s as int) > o.id - 1000) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from i where i.a = o.a and cast(i.s as int) > o.id - 1000) > 0
go
select count(*) from o where o.a in (select j.a from j where j.id < o.id and 10 / j.z > 0)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where j.id < o.id and 10 / j.z > 0)
go
select count(*) from o where o.a not in (select j.a from j where j.id < o.id and 10 / j.z > 0)
go
select count(*) from o where o.id = 3 and o.a not in (select j.a from j where j.id < o.id and 10 / j.z > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and j.id < o.id and 10 / j.z > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and j.id < o.id and 10 / j.z > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and 10 / j.z > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and 10 / j.z > 0)
go
select count(*) from o where o.a in (select j.a from j where 10 / j.z > 0)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where 10 / j.z > 0)
go
select count(*) from o where o.a = any (select j.a from j where j.id > o.id and 10 / j.z > 0)
go
select count(*) from o where o.id = 3 and o.a = any (select j.a from j where j.id > o.id and 10 / j.z > 0)
go
select count(*) from o where (select count(*) from j where j.a = o.a and 10 / j.z > 0) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from j where j.a = o.a and 10 / j.z > 0) > 0
go
select count(*) from o where o.a in (select j.a from j where j.id < o.id and cast(j.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where j.id < o.id and cast(j.s as int) > 0)
go
select count(*) from o where o.a not in (select j.a from j where j.id < o.id and cast(j.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a not in (select j.a from j where j.id < o.id and cast(j.s as int) > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and j.id < o.id and cast(j.s as int) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and j.id < o.id and cast(j.s as int) > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and cast(j.s as int) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and cast(j.s as int) > 0)
go
select count(*) from o where o.a in (select j.a from j where cast(j.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where cast(j.s as int) > 0)
go
select count(*) from o where o.a = any (select j.a from j where j.id > o.id and cast(j.s as int) > 0)
go
select count(*) from o where o.id = 3 and o.a = any (select j.a from j where j.id > o.id and cast(j.s as int) > 0)
go
select count(*) from o where (select count(*) from j where j.a = o.a and cast(j.s as int) > 0) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from j where j.a = o.a and cast(j.s as int) > 0) > 0
go
select count(*) from o where o.a in (select j.a from j where j.id < o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where j.id < o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.a not in (select j.a from j where j.id < o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a not in (select j.a from j where j.id < o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and j.id < o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and j.id < o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.a in (select j.a from j where 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.a = any (select j.a from j where j.id > o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where o.id = 3 and o.a = any (select j.a from j where j.id > o.id and 10 / (j.z * o.id) > 0)
go
select count(*) from o where (select count(*) from j where j.a = o.a and 10 / (j.z * o.id) > 0) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from j where j.a = o.a and 10 / (j.z * o.id) > 0) > 0
go
select count(*) from o where o.a in (select j.a from j where j.id < o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where j.id < o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.a not in (select j.a from j where j.id < o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a not in (select j.a from j where j.id < o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and j.id < o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and j.id < o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where exists (select 1 from j where j.a = o.a and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and exists (select 1 from j where j.a = o.a and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.a in (select j.a from j where cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a in (select j.a from j where cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.a = any (select j.a from j where j.id > o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where o.id = 3 and o.a = any (select j.a from j where j.id > o.id and cast(j.s as int) > o.id - 1000)
go
select count(*) from o where (select count(*) from j where j.a = o.a and cast(j.s as int) > o.id - 1000) > 0
go
select count(*) from o where o.id = 3 and (select count(*) from j where j.a = o.a and cast(j.s as int) > o.id - 1000) > 0
go

-- ## grouping 36
create table t (id int primary key, a int, b int not null, s varchar(10), g int)
go
create table u (id int primary key, a int, b int not null, s varchar(10), g int)
go
insert t select value, nullif(value * 7 % 41, 5), value * 11 % 37, nullif(concat('k', value * 5 % 23), 'k3'), nullif(value % 6, 4) from generate_series(1, 220)
go
insert u select value, nullif(value * 13 % 43, 7), value * 17 % 41, nullif(concat('k', value * 3 % 29), 'k4'), nullif(value % 7, 3) from generate_series(1, 260)
go
select count(*), 180 from t where a in (select u.a from u where u.id < t.id)
go
select count(*), 180 from t where a = any (select u.a from u where u.id < t.id)
go
select count(*), 6 from t where not a in (select u.a from u where u.id < t.id)
go
select count(*), 6 from t where a not in (select u.a from u where u.id < t.id)
go
select count(*), 6 from t where a <> all (select u.a from u where u.id < t.id)
go
select count(*), 34 from t where a not in (select u.a from u where u.id < t.id and u.a is not null)
go
select count(*), 110 from t where b in (select u.b from u where u.g <> t.g and u.id > t.id)
go
select count(*), 72 from t where b not in (select u.b from u where u.g <> t.g and u.id > t.id)
go
select count(*), 34 from t where case when a in (select u.a from u where u.id < t.id) then 1 when not a in (select u.a from u where u.id < t.id) then 2 else 3 end = 3
go
select count(*), 172 from t where s in (select u.s from u where u.id between t.id - 40 and t.id + 40)
go

