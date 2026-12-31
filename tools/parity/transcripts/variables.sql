-- ## variables 1
select a = 1 b
go
select a = 1 as b
go
select 'a' = 1 b
go
declare @v int; select @v = 1 b; select @v
go
declare @v int; select @v = 1 as b
go
select a = 1, 2 b
go
select a = (select 1) b
go
select a = t.x b from (select 1 x) t
go
select a = 1 + 1 from (select 1 x) t
go
select a = 1 a = 2
go
select a = count(*) over () b from (select 1 x) t
go
select a = case when 1 = 1 then 2 end b
go
select x = 1 'y'
go
select x = 1 [y]
go
select a = 1 l: select 2
go
select a = 1 print 'x'
go
select a = 1 null
go

-- ## variables 2
create table t(id int primary key, v int, s varchar(10), g int, h varchar(5), k int not null)
go
insert t values(3,30,'cc',1,'x',1),(1,70,'a',2,'y',1),(5,10,'eeeee',1,'y',2),(2,50,'bbbbbbb',2,'x',2),(7,NULL,'dddd',3,NULL,1),(4,20,'ffffff',NULL,'x',3),(6,60,'ggg',2,'z',3),(8,5,'hh',3,'x',2),(9,NULL,'i',NULL,NULL,1)
go
create table ix(id int primary key, v int, s varchar(10), g int, h varchar(5), k int not null) insert ix select * from t create index gi on ix(g) include(s, v)
go
create view vw as select id, v, s, g, h, k from t
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from ix group by k having count(*) > 1 order by max(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k having count(*) > 1 order by max(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k order by max(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k having count(*) > 1 order by count(*) desc, max(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from ix group by k order by max(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k having max(g) > 0 order by min(id) + 1; select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k having max(g) > 0 order by min(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k having count(*) > 1 order by k; select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t group by k having count(*) > 1 order by sum(v); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from t where id > 0 group by k order by max(id); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, min(s)) from t group by rollup(g) having count(*) > 0 order by -g; select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, g, ',') from t group by rollup(g) order by min(id) + 1, isnull(g,0) desc; select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, g, ',') from t group by rollup(g) having g is not null order by min(id) + 1, isnull(g,0) desc; select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, min(s)) from t group by rollup(g) having count(g) > 0 order by coalesce(g,0); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, min(s)) from t group by rollup(g) order by coalesce(g,0); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*)) from t group by rollup(g) having sum(v) > 0 order by isnull(g,0); select @s
go
declare @s varchar(max) = ''; select @s = concat(@s, min(s)) from t group by g having count(g) > 0 order by coalesce(g,0); select @s
go

-- ## variables 3
declare @a int; set @a = foo + bar
go
declare @a int = foo + bar
go
if 1 = 0 begin declare @a int; set @a = foo + bar + (select baz) end
go
create procedure zz_q as return foo + bar
go
declare @a int; set @a = foo; select 1
go
select 1; if 1 = 0 begin declare @a int; set @a = foo end
go
select 1; declare @a int; set @a = foo
go
if 1 = 0 begin declare @a varchar(9); set @a = "foo" end
go
set quoted_identifier off; declare @a varchar(9); set @a = "foo"; select @a
go
if 1 = 0 begin declare @a xml; set @a = foo end
go
if 1 = 0 begin declare @a int; set @a = max(foo) end
go
if 1 = 0 begin declare @a int; set @a = isnull(foo, zz_none.bar) end
go
if 1 = 0 begin declare @a int; select @a = foo end
go

-- ## variables 4
create table t (id int primary key, i int, s varchar(9)); insert t values (1, 1, '1'), (2, 2, '2'), (3, 3, '3'), (4, 7, '4'), (5, 1, '1')
go
create function f (@x int) returns int as begin return @x end
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i > @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i + 0 = @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i = @v + 0; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where @v < 3; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where case when i = @v then 1 else 0 end = 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i between @v and @v + 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = @v + i from t where i <> @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where s like cast(@v as varchar(9)) + '%'; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = t.i + 1 from t join t u on u.i = @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = t.i + 1 from t join t u on u.id = t.id and u.i = @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where exists (select 1 from t u where u.i = @v and u.id = t.id); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i in (select u.i from t u where u.i = @v); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += case when i = @v then 1 else 0 end, @v = i + 1 from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += case when i = @v then 1 else 0 end from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select top (@v) @n += 1, @v = i + 1 from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i = @v order by id; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where i = @v or i = 7; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = x.g from (select i, i + @v g from t) x; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = x.g from (select i, i + @v g from t) x where x.g < 6; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, @n = @n + 1, i = i where i = @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @n = @n + 1, @v = i + 1 where i > @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where dbo.f(i) = @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t cross apply (select @v w) y where y.w = i; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i + 1 from t where id = 1 or i in (@v, 55); select concat(@n, ' ', @v)
go

-- ## variables 5
create table t (id int primary key, i int, k int); insert t values (1, 1, 0), (2, 2, 0), (3, 3, 0), (4, 7, 0), (5, 1, 0); create table z (k int)
go
create function f (@x int) returns int as begin return @x end
go
declare @v int = 1, @n int = 0; select @n += 1, @v = (select count(*) from t u where u.i > @v) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += (select max(u.i) from t u where u.i > @v), @v = i from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i, @n += case when exists (select 1 from t u where u.i = @v and u.id = t.id) then 1 else 0 end from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += g from (select i, i + @v g from t) x; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from t cross apply (select @v w) y; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from t cross apply (select @v + t.i w) y; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i, @n += dbo.f(@v) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i from t order by i * @v desc; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v = i from t order by @v, id desc; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = @v + 1, k = @v, @n = @n + k; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = k = @v + 1, @n = @n + 1; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set k = @v, @v = @v + 1; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i, k = case when i = @v then 1 else 0 end; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = @v + 1, k = i output inserted.k + @v into z where i > @v; select string_agg(k, ',') within group (order by k) from z; delete z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = @v + 1, k = x.g from t join (select id, i + @v g from t) x on x.id = t.id; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = @v + 1, k = (select count(*) from t u where u.i > @v); select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = max(i) + @v, @n = count(*) from t having count(*) > @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i, @n += 1 from t group by i having i > @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @n += 1, @v += row_number() over (order by id + @v) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select distinct @n += 1, @v = i from t where i > @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; declare @s varchar(99) = ''; select @s += cast(i as varchar(9)) from t where len(@s) < 2; select @s; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; declare @s varchar(99) = ''; select @s = concat(@s, i, ',') from t where @s not like '%' + cast(i as varchar(9)) + '%'; select @s; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; declare @s varchar(99) = 'a'; select @s += cast(i as varchar(9)) + right(@s, 1), @n += len(@s) from t; select @s; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select top 1 @v = i from t where i > @v order by i; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i from t where i > @v order by i desc; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = @v * 2, @n += 1 from t where @v < 5; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i from t where i > @v; select @n = max(i) from t where i > @v; select concat(@n, ' ', @v)
go

-- ## variables 6
create table t (id int primary key, i int, s varchar(9), k int); insert t values (1, 1, '1', 0), (2, 2, '2', 0), (3, 3, '3', 0), (4, 7, '4', 0), (5, 1, '1', 0)
go
declare @v int = 1, @n int = 0; select @v = i from t where i > @v; select @n = max(i) from t where i <= @v; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i from t where i = 7; if @v = 7 set @n = 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; while @v < 40 select @v = @v * 2, @n += 1 from t where id = 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i from t where i = 7; set @n = @v + 1; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i where i = 7; print @v; declare @w int = @v; select concat(@w, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i from t where i = 7; exec sp_executesql N'set @x = @x + 1', N'@x int output', @v output; select concat(@n, ' ', @v)
go

-- ## variables 7
create table t (id int primary key, i int, k int); insert t values (1, 1, 0), (2, 2, 0), (3, 3, 0), (4, 7, 0), (5, 1, 0); create table l (k int); create table a1 (id int primary key check (id < 3), i int, k int); create table a2 (id int primary key check (id >= 3), i int, k int); insert a1 values (1, 1, 0), (2, 2, 0); insert a2 values (3, 3, 0), (4, 7, 0)
go
create view w as select id, i, k from t
go
create trigger wt on w instead of update as insert l select k from inserted
go
create view p as select * from a1 union all select * from a2
go
create view j as select t.id, t.i, t.k, u.i ui from t join t u on u.id = t.id
go
declare @v int = 1, @n int = 0; update w set @v = @v + 1, k = @v; select string_agg(k, ',') within group (order by k) from l; select concat(@n, ' ', @v); delete l
go
declare @v int = 1, @n int = 0; update w set @v = @v + 1, k = @v where i > @v; select string_agg(k, ',') within group (order by k) from l; select concat(@n, ' ', @v); delete l
go
declare @v int = 1, @n int = 0; update w set @v = i, k = case when i = @v then 1 else 0 end, @n += 1; select string_agg(k, ',') within group (order by k) from l; select concat(@n, ' ', @v); delete l
go
declare @v int = 1, @n int = 0; update p set @v = @v + 1, k = @v where i >= @v; select string_agg(k, ',') within group (order by id) from p; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update j set @v = @v + 1, k = @v where ui > @v; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; update x set @v = @v + 1, k = @v from t x join a1 on a1.id = x.id or a1.i < @v; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using a1 on t.id = a1.id and a1.i >= @v when matched and t.i >= @v then update set k = @v, @v = t.i + 5; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched and t.i > @v then update set @v = @v + 1, k = @v; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched then update set @v = @v + 1, k = @v output inserted.k, @v;; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; update top (2) t set @v = @v + 1, k = @v output deleted.k, inserted.k, @v; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched and t.i > 1 then update set k = @v, @v = t.i when matched then update set k = @v + 10, @v = @v + 1; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched then update set k = (select max(@v)), @v = @v + 1; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using t s on t.id = s.id when matched then update set k = @v, @v = 1 / (t.i - 7); select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go
declare @v int = 1, @n int = 0; merge t using (select 9 id) s on t.id = s.id when not matched then insert values (s.id, @v, @v) when not matched by source then update set @v = @v + 1, k = @v; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v); update t set k = 0
go

-- ## variables 8
create table t (id int primary key, i int, k int); insert t values (1, 1, 0), (2, 2, 0), (3, 3, 0), (4, 7, 0), (5, 1, 0)
go
create function f (@x int) returns int as begin return @x end
go
create function tf (@x int) returns table as return select @x g
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select @v) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select @v + 1) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select @v where @v > 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select max(@v)) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select top 1 @v) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select (select @v)) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select w from (select @v w) z) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select w from (values (@v)) z(w)) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += (select max(w) from (values (@v), (t.i)) z(w)) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from (select i, @v w from t) z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from (select i, @v + 0 w from t) z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from (select i, abs(@v) w from t) z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from (select i, isnull(i, @v) w from t) z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += w from (select i, case when i > 1 then @v else 0 end w from t) z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(exists (select @v where @v > 1), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v in (select @v), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(i in (@v, 7), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += count(@v) from t group by i; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += sum(@v) from t group by i; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += sum(@v) + @v from t group by i; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += sum(@v) over () from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += lag(i, 1, @v) over (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += g from t cross apply (values (@v)) z(g); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += g from t cross apply (values (@v), (@v + 1)) z(g); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += g from t cross apply dbo.tf(@v) z; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += value from t cross apply string_split(cast(@v as varchar(9)), ','); select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += dbo.f((select @v)) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += nullif(@v, 2) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += coalesce(@v, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += choose(@v, 10, 20, 30, 40, 50, 60, 70, 80) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += coalesce((select @v where t.i = 9), @v) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, k = (select @v); select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, k = (select @v where i > 0); select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, k = w from (select id a, i b, @v w from t) z where a = id; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, k = w from t join (select id a, i b, @v + 1 w from t) z on a = id; select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go

-- ## variables 9
create table t (id int primary key, i int, k int); insert t values (1, 1, 0), (2, 2, 0), (3, 3, 0), (4, 7, 0), (5, 1, 0)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v in (select u.i from t u where u.i = 1), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v not in (select u.i from t u where u.i = 1), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v = any (select u.i from t u where u.i = 1), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v < all (select u.i from t u where u.i > 1), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v + i in (select u.i from t u where u.id = t.id + 1), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(@v = (select max(u.i) from t u where u.i < 3), 1, 0) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; update t set @v = i + 1, k = iif(@v in (select u.i from t u where u.i = 1), 1, 0); select string_agg(k, ',') within group (order by id) from t; select concat(@n, ' ', @v)
go
declare @v int = 1, @n int = 0; select @v = i + 1, @n += iif(abs(@v) in (select 1 from t u where u.i = 7), 1, 0) from t; select concat(@n, ' ', @v)
go

-- ## variables 10
create table t (i int, d decimal(18, 4)); insert t values (1, 3)
go
select d / iif(1 = 1, nullif(4, 0), 5) x from t
go
select d / case when 1 = 1 then nullif(4, 0) end x from t
go
select d / coalesce(null, nullif(4, 0), 5) x from t
go
select d / coalesce(iif(1 = 1, 4, 5), 1) x from t
go
select d / iif(1 = 1, coalesce(4, 5), 5) x from t
go
select d / nullif(coalesce(4, 0), 0) x from t
go
select d / nullif(iif(1 = 1, 4, 5), 0) x from t
go
declare @v int = 1; update t set @v = i, @v = @v + 1; select @v
go
declare @v int = 1; update t set @v = i, @v = i = 5; select @v
go
declare @v int = 1; merge t using (select 1 a) u on t.i = u.a when matched then update set @v = 1, @v = 2; select @v
go
declare @v int = 1; select @v = i, @v = @v + 1 from t; select @v
go
declare @v int = 1, @w int; merge t using (select 1 a) u on t.i = u.a when matched and t.d > 1 then update set @v = 1 when not matched by source then update set @v = 2; select @v
go
declare @v int = 1; merge t using (select 1 a) u on t.i = u.a when matched then update set @V = 1, @v = 2; select @v
go

-- ## variables 11
create table t (id int primary key, g int); insert t select value, value % 5 from generate_series(1, 200)
go
declare @a int, @b int; select top 1 @a = id from t order by 1; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select top 1 @a = id from t order by 1 option (maxdop 1); select @a, @b
go
declare @a int, @b int; select @a = g from t order by 1; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select @a = g from t order by 1 option (maxdop 1); select @a, @b
go
declare @a int, @b int; select @a = g from t order by 1 desc; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select @a = g from t order by 1 desc option (maxdop 1); select @a, @b
go
declare @a int, @b int; select top 1 @a = id from t order by 1 desc; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select top 1 @a = id from t order by 1 desc option (maxdop 1); select @a, @b
go
declare @a int, @b int; select @a = @a + id from t order by 1; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select @a = @a + id from t order by 1 option (maxdop 1); select @a, @b
go
declare @a int, @b int; select top 3 @a = isnull(@a, 0) + id from t order by 1; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select top 3 @a = isnull(@a, 0) + id from t order by 1 option (maxdop 1); select @a, @b
go
declare @a int, @b int; select top 3 @a = isnull(@a, 0) + id from t order by id; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select top 3 @a = isnull(@a, 0) + id from t order by id option (maxdop 1); select @a, @b
go
declare @a int, @b int; select top 1 @a = id from t order by id; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select top 1 @a = id from t order by id option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct top 1 @a = id from t order by id; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct top 1 @a = id from t order by id option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct top 3 @a = isnull(@a, 0) + id from t order by id; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct top 3 @a = isnull(@a, 0) + id from t order by id option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = isnull(@a, 0) + id from t; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = isnull(@a, 0) + id from t option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = id, @b = isnull(@b, 0) + g from t; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = id, @b = isnull(@b, 0) + g from t option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct top 1 @a = id, @b = g from t order by g, id; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct top 1 @a = id, @b = g from t order by g, id option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct top 1 @a = id, @b = g from t order by 2, 1 desc; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct top 1 @a = id, @b = g from t order by 2, 1 desc option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = t.id from t join t u on u.id = t.id order by t.id; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = t.id from t join t u on u.id = t.id order by t.id option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = u.g from t join t u on u.id = t.id where t.id < 4; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = u.g from t join t u on u.id = t.id where t.id < 4 option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = max(id) from t group by g; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = max(id) from t group by g option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = g from t group by g; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = g from t group by g option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @b = g, @a = isnull(@a, 0) + count(*) from t group by g; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @b = g, @a = isnull(@a, 0) + count(*) from t group by g option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = 5; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = 5 option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = value from generate_series(3, 1, -1); select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = value from generate_series(3, 1, -1) option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = value from (values (3), (1), (2), (1)) v (value); select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = value from (values (3), (1), (2), (1)) v (value) option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct top 50 percent @a = g from t order by g; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct top 50 percent @a = g from t order by g option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = g from t order by g offset 1 rows fetch next 2 rows only; select @@rowcount; select @a, @b
go
select 1
go
declare @a int, @b int; select distinct top 1 with ties @a = g from t order by g; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct top 1 with ties @a = g from t order by g option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = row_number() over (order by g) from t; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = row_number() over (order by g) from t option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = g, @a = g * 2 from t; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = g, @a = g * 2 from t option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = @b, @b = g from t; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = @b, @b = g from t option (maxdop 1); select @a, @b
go
declare @a int, @b int; select distinct @a = (select max(id) from t u where u.g = t.g) from t; select @@rowcount; select @a, @b
go
declare @a int = 7, @b int = 7; select distinct @a = (select max(id) from t u where u.g = t.g) from t option (maxdop 1); select @a, @b
go

-- ## variables 12
create table t (id int primary key, g int, s varchar(5)); insert t select value, (value * 7) % 5, char(64 + value) from generate_series(1, 10)
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = id from t order by 2; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = id from t order by 2 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = id * 2 from t order by 2 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = -id from t order by 2; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = -id from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by 1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by @s + s; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by @s + s desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by @s, id desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by len(@s) + id desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by s + 'x' desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = isnull(@a, 0) + 1 from t order by 1 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = isnull(@a, 0) + 1 from t order by 2, id desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = isnull(@a, 0) + id from t order by 2 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select top 3 @s = @s + s from t order by 1 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select top 3 @s = @s + s, @a = g from t order by 2, id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select top 3 @s = @s + s, @a = g + 0 from t order by 2, id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = s from t order by 1 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select top 1 @s = s, @a = id from t order by g, 2 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by case when @s = '' then id else -id end; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = count(*), @s = @s + max(s) from t group by g order by 1, g; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = g, @s = @s + max(s) from t group by g order by 1 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = g, @s = @s + max(s) from t group by g order by g desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = row_number() over (order by g, id), @s = @s + s from t order by 1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = row_number() over (order by g, id), @s = @s + s from t order by 1 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = (@s + s) from t order by 1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s += s from t order by 1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s += s from t order by id desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = concat(@s, s) from t order by 1 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = coalesce(@s + ',', '') + s, @a = id from t order by 2 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = id from t order by 1 offset 2 rows fetch next 3 rows only; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @a = id from t order by g, 1; select @@rowcount, @a, @s
go

-- ## variables 13
create table t (id int primary key, g int, s varchar(5)); insert t select value, (value * 7) % 5, char(64 + value) from generate_series(1, 10)
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by s collate Latin1_General_BIN2 desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by cast(id as varchar(9)) desc; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by row_number() over (order by g, id); select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by row_number() over (order by g, id) + 0; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by row_number() over (order by g, id) * -1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + max(s) from t group by g order by count(*), g; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + max(s) from t group by g order by count(*) * -1, g; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + max(s) from t group by g order by max(s); select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + max(s) from t group by g order by g + 1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by g, -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by id + 1; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by (id); select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by (select 1); select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by (select max(u.id) from t u where u.g = t.g), id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + x.s from (select id, s, -id n from t) x order by x.n; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + x.s from (select top 9 id, s, -id n from t order by id) x order by x.n; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by abs(id - 5), id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t cross apply (select -id n) x order by n; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select top 3 @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s, @a = isnull(@a, 0) + id from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t where id < 0 order by -id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by g % 2, id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by isnull(g, 0), id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by nullif(g, 0), id; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + ',' + s from t order by len(s), s; select @@rowcount, @a, @s
go
declare @a int, @b int, @s varchar(max) = ''; select @s = @s + s from t order by upper(s); select @@rowcount, @a, @s
go
create table c (id int primary key, n as -id, p as -id persisted, s varchar(5)); insert c select id, s from t
go
declare @s varchar(max) = ''; select @s = @s + s from c order by n; select @s
go
declare @s varchar(max) = ''; select @s = @s + s from c order by p; select @s
go
create view v as select -id n, s from t
go
declare @s varchar(max) = ''; select @s = @s + s from v order by n; select @s
go

-- ## variables 14
create table h (id int, g int, s varchar(5), f float, dt datetime, dc decimal(9,2)); insert h select value, (value * 7) % 10, char(64 + value), value, dateadd(hour, value * 5, '2020-01-01'), value from generate_series(1, 10)
go
create table t (id int primary key, g int, s varchar(5), dt datetime); insert t select id, g, s, dt from h; create index ix on t (g)
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g + 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g + 1 desc; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g + 0; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g - 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g * 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by 2 * g; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g * -2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by 10 - g; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g * 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g / 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g / 2, id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by cast(g as bigint); select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by cast(g as int); select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by convert(date, dt), id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g + @one; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by f + 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by dc + 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by dt + 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by +g; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by - - g; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from h order by g + 1, id * 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by id * 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by id - 1 desc; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by 2 * id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by g + 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t with (index(ix)) order by g + 1; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by cast(id as bigint); select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by convert(date, dt); select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by id / 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by -id offset 0 rows; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by -id offset 0 rows fetch next 3 rows only; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 100 percent @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 50 percent @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 3 with ties @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top (@n) @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 2000000000 @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 3 @s = @s + s, @a = -id from t order by 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 3 @s = @s + s, @a = isnull(@a, 0) - id from t order by 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 3 @s = @s + s, @a = isnull(@a, 0) - id from t order by isnull(@a, 0) - id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 3 @a = isnull(@a, 0) - id, @s = @s + s from t order by 2; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select @s = @s + s from t order by 1 offset 0 rows fetch next 3 rows only; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 101 @s = @s + s from t order by -id; select @@rowcount, @a, @s
go
declare @a int, @one int = 1, @n int = 3, @s varchar(max) = ''; select top 3 @s = @s + s from h order by upper(s); select @@rowcount, @a, @s
go
create view v as select -id n, s, id from t
go
create view vt as select top 5 -id n, s, id from t order by id
go
create view vd as select distinct -id n, s from t
go
create view vg as select -g n, max(s) s from t group by g
go
create function fv() returns table as return select -id n, s from t
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from v order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from v order by id desc; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from vt order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from vd order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from vg order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from dbo.fv() order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from (select upper(s) u, s from t) x order by u; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; with c as (select -id n, s from t) select @s = @s + s from c order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + a.s from t a join v b on b.id = a.id order by b.n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from (select -id n, s from t union all select 1, 'z') x order by n; select @@rowcount, @a, @s
go
declare @a int, @s varchar(max) = ''; select @s = @s + s from (select row_number() over (order by id desc) n, s from t) x order by n; select @@rowcount, @a, @s
go

-- ## variables 15
create table t (id int primary key, g int, s varchar(5)); insert t select value, (value * 7) % 5, char(64 + value) from generate_series(1, 10)
go
declare @s varchar(max) = '', @i int = 0; select @i += 1, @s = @s + s from t order by lower(s) desc; select @i, @s
go
declare @s varchar(max); select @s = coalesce(@s + ', ', '') + s from t order by g, s; select @s
go
declare @s varchar(max); select @s = coalesce(@s + ', ', '') + s from t order by case when g > 2 then 1 else 0 end, s; select @s
go
declare @s varchar(max); select @s = coalesce(@s + ', ', '') + quotename(s) from (select distinct s from t) x order by s; select @s
go
declare @s varchar(max); select @s = isnull(@s + ',', '') + s from t group by s order by min(id); select @s
go
declare @s varchar(max); select @s = isnull(@s + ',', '') + s from t group by s order by min(id) desc; select @s
go
declare @s varchar(max); select @s = isnull(@s + ',', '') + name from sys.columns where object_id = object_id('t') order by column_id; select @s
go
declare @s varchar(max); select @s = isnull(@s + ',', '') + name from sys.columns where object_id = object_id('t') order by columnproperty(object_id, name, 'ordinal'); select @s
go
declare @a int, @b int; select @a = id, @b = g from t order by g desc, id * -1; select @a, @b
go
declare @s varchar(max) = ''; select @s = @s + s from t order by g + id; select @s
go
declare @s varchar(max) = ''; select @s = @s + s from t order by id % 3, id; select @s
go
declare @s varchar(max) = ''; select @s = @s + s from t where g = 1 order by g + 0.5, id; select @s
go
declare @s varchar(max) = ''; with c as (select s, id from t) select @s = @s + s from c order by id desc; select @s
go
declare @s varchar(max) = ''; select @s = @s + s from t order by id option (recompile); select @s
go
declare @s varchar(max) = ''; select @s = @s + t.s from t join t u on u.id = t.id order by t.id * -1; select @s
go
declare @s varchar(max) = ''; select @s = @s + s from t order by null; select @s
go
declare @s varchar(max) = ''; declare @o int = 1; select @s = @s + s from t order by case @o when 1 then id end; select @s
go
declare @s varchar(max) = ''; declare @o int = 1; select @s = @s + s from t order by case when @o = 1 then s end, case when @o = 2 then id end; select @s
go

-- ## variables 16
create table t (id int not null, acc int, amt int, tot int, constraint pk primary key clustered (acc, id)); insert t (id, acc, amt) select value, value % 3, value * 10 from generate_series(6, 1, -1); create index ix on t (id)
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (tablockx); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(1)); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(pk)); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t with (index(1)) set @r = tot = @r + amt; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t with (tablockx) set @r = tot = @r + amt; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(0)); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(ix)); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update x set @r = tot = @r + amt from t x with (index(1)); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(1)) where id > 2; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(1)) where acc = 1; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (forceseek) where acc = 1; select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(pk)) where id in (1, 6, 2); select string_agg(concat(acc, '-', id, ':', tot), ' ') within group (order by acc, id) from t; rollback
go
select id from t with (index(1))
go
select id from t with (index(pk))
go
select id, acc from t with (index(ix))
go
select id from t with (index(0))
go
select id from t
go
select top 3 id, acc, amt from t with (index(1))
go
declare @s varchar(max) = ''; select @s = @s + cast(id as varchar(9)) + ',' from t with (index(1)); select @s
go
declare @s varchar(max) = ''; select @s = @s + cast(id as varchar(9)) + ',' from t with (index(ix)); select @s
go
declare @s varchar(max) = ''; select @s = @s + cast(amt as varchar(9)) + ',' from t with (index(ix)); select @s
go
begin tran; delete top (2) t with (index(1)); select id from t order by id; rollback
go

-- ## variables 17
create table t (id int primary key, v int, s varchar(10), b bigint, c char(20), n nvarchar(50), m varchar(max), d decimal(9,2), dt datetime, f float, g int); insert t values (1, 30, 'c', 30, 'c', N'c', 'c', 30, '2020-01-03', 30, 1), (2, 10, 'a', 10, 'a', N'a', 'a', 10, '2020-01-01', 10, 2), (3, 20, 'b', 20, 'b', N'b', 'b', 20, '2020-01-02', 20, 1)
go
declare @s varchar(5) = ''; select @s = @s + s from t order by -id; select @s, 'varchar(5) @s + s'
go
declare @s varchar(10) = ''; select @s = @s + s from t order by -id; select @s, 'varchar(10) @s + s'
go
declare @s varchar(20) = ''; select @s = @s + s from t order by -id; select @s, 'varchar(20) @s + s'
go
declare @s varchar(8000) = ''; select @s = @s + s from t order by -id; select @s, 'varchar(8000) @s + s'
go
declare @s varchar(max) = ''; select @s = @s + s from t order by -id; select @s, 'varchar(max) @s + s'
go
declare @s varchar(max) = ''; select @s = @s + m from t order by -id; select @s, 'varchar(max) @s + m'
go
declare @s nvarchar(20) = ''; select @s = @s + s from t order by -id; select @s, 'nvarchar(20) @s + s'
go
declare @s nvarchar(200) = ''; select @s = @s + n from t order by -id; select @s, 'nvarchar(200) @s + n'
go
declare @s varchar(200) = ''; select @s = rtrim(@s) + rtrim(c) from t order by -id; select @s, 'varchar(200) rtrim(@s) + rtrim(c)'
go
declare @s varchar(20) = ''; select @s = concat(@s, s) from t order by -id; select @s, 'varchar(20) concat(@s, s)'
go
declare @s varchar(20) = ''; select @s = concat(@s, v) from t order by -id; select @s, 'varchar(20) concat(@s, v)'
go
declare @s varchar(20) = ''; select @s = @s + cast(v as varchar(9)) from t order by -id; select @s, 'varchar(20) @s + cast(v as varchar(9))'
go
declare @s int = 0; select @s = @s * 10 + id from t order by -id; select @s, 'int @s * 10 + id'
go
declare @s int = 0; select @s = @s + v from t order by -id; select @s, 'int @s + v'
go
declare @s bigint = 0; select @s = @s * 10 + id from t order by -id; select @s, 'bigint @s * 10 + id'
go
declare @s bigint = 0; select @s = @s * 10 + b from t order by -id; select @s, 'bigint @s * 10 + b'
go
declare @s decimal(18,2) = 0; select @s = @s * 10 + id from t order by -id; select @s, 'decimal(18,2) @s * 10 + id'
go
declare @s decimal(38,2) = 0; select @s = @s * 10 + d from t order by -id; select @s, 'decimal(38,2) @s * 10 + d'
go
declare @s float = 0; select @s = @s * 10 + id from t order by -id; select @s, 'float @s * 10 + id'
go
declare @s float = 0; select @s = @s * 10 + f from t order by -id; select @s, 'float @s * 10 + f'
go
declare @s datetime = '2020-01-01'; select @s = dateadd(day, id, @s) from t order by -id; select @s, 'datetime dateadd(day, id, @s)'
go
declare @s int = 0; select @s = @s + len(s) from t order by -id; select @s, 'int @s + len(s)'
go
declare @s int = 0; select @s = isnull(@s, 0) * 10 + id from t order by -id; select @s, 'int isnull(@s, 0) * 10 + id'
go
declare @s smallint = 0; select @s = @s * 10 + id from t order by -id; select @s, 'smallint @s * 10 + id'
go
declare @s money = 0; select @s = @s * 10 + id from t order by -id; select @s, 'money @s * 10 + id'
go
declare @s varchar(20) = ''; select @s = @s + left(s, 1) from t order by -id; select @s, 'varchar(20) @s + left(s, 1)'
go
declare @s varchar(20) = ''; select @s = case when @s = '' then s else @s + s end from t order by -id; select @s, 'varchar(20) case when @s = ~~ then s else @s + s end'
go
declare @s varchar(20) = ''; select @s = s + @s from t order by -id; select @s, 'varchar(20) s + @s'
go
declare @s varchar(20) = ''; select @s = @s + 'x' from t order by -id; select @s, 'varchar(20) @s + ~x~'
go
declare @s varchar(20) = ''; select @s = s from t order by -id; select @s, 'varchar(20) s'
go
declare @s varchar(5) = ''; select @s = @s + s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(5) @s + s'
go
declare @s varchar(10) = ''; select @s = @s + s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(10) @s + s'
go
declare @s varchar(20) = ''; select @s = @s + s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) @s + s'
go
declare @s varchar(8000) = ''; select @s = @s + s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(8000) @s + s'
go
declare @s varchar(max) = ''; select @s = @s + s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(max) @s + s'
go
declare @s varchar(max) = ''; select @s = @s + m from t where id > 0 order by -id; select @s, 'where id > 0 varchar(max) @s + m'
go
declare @s nvarchar(20) = ''; select @s = @s + s from t where id > 0 order by -id; select @s, 'where id > 0 nvarchar(20) @s + s'
go
declare @s nvarchar(200) = ''; select @s = @s + n from t where id > 0 order by -id; select @s, 'where id > 0 nvarchar(200) @s + n'
go
declare @s varchar(200) = ''; select @s = rtrim(@s) + rtrim(c) from t where id > 0 order by -id; select @s, 'where id > 0 varchar(200) rtrim(@s) + rtrim(c)'
go
declare @s varchar(20) = ''; select @s = concat(@s, s) from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) concat(@s, s)'
go
declare @s varchar(20) = ''; select @s = concat(@s, v) from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) concat(@s, v)'
go
declare @s varchar(20) = ''; select @s = @s + cast(v as varchar(9)) from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) @s + cast(v as varchar(9))'
go
declare @s int = 0; select @s = @s * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 int @s * 10 + id'
go
declare @s int = 0; select @s = @s + v from t where id > 0 order by -id; select @s, 'where id > 0 int @s + v'
go
declare @s bigint = 0; select @s = @s * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 bigint @s * 10 + id'
go
declare @s bigint = 0; select @s = @s * 10 + b from t where id > 0 order by -id; select @s, 'where id > 0 bigint @s * 10 + b'
go
declare @s decimal(18,2) = 0; select @s = @s * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 decimal(18,2) @s * 10 + id'
go
declare @s decimal(38,2) = 0; select @s = @s * 10 + d from t where id > 0 order by -id; select @s, 'where id > 0 decimal(38,2) @s * 10 + d'
go
declare @s float = 0; select @s = @s * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 float @s * 10 + id'
go
declare @s float = 0; select @s = @s * 10 + f from t where id > 0 order by -id; select @s, 'where id > 0 float @s * 10 + f'
go
declare @s datetime = '2020-01-01'; select @s = dateadd(day, id, @s) from t where id > 0 order by -id; select @s, 'where id > 0 datetime dateadd(day, id, @s)'
go
declare @s int = 0; select @s = @s + len(s) from t where id > 0 order by -id; select @s, 'where id > 0 int @s + len(s)'
go
declare @s int = 0; select @s = isnull(@s, 0) * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 int isnull(@s, 0) * 10 + id'
go
declare @s smallint = 0; select @s = @s * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 smallint @s * 10 + id'
go
declare @s money = 0; select @s = @s * 10 + id from t where id > 0 order by -id; select @s, 'where id > 0 money @s * 10 + id'
go
declare @s varchar(20) = ''; select @s = @s + left(s, 1) from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) @s + left(s, 1)'
go
declare @s varchar(20) = ''; select @s = case when @s = '' then s else @s + s end from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) case when @s = ~~ then s else @s + s end'
go
declare @s varchar(20) = ''; select @s = s + @s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) s + @s'
go
declare @s varchar(20) = ''; select @s = @s + 'x' from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) @s + ~x~'
go
declare @s varchar(20) = ''; select @s = s from t where id > 0 order by -id; select @s, 'where id > 0 varchar(20) s'
go

-- ## variables 18
create table t (id int primary key, v int, s varchar(10), t1 tinyint, b bigint, c char(4), d5 decimal(9,2), s2 varchar(2), s50 varchar(50)); insert t values (1, 30, 'c', 3, 3, 'c', 3, 'c', 'c'), (2, 10, 'a', 1, 1, 'a', 1, 'a', 'a'), (3, 20, 'b', 2, 2, 'b', 2, 'b', 'b')
go
create table u (id int primary key, v int, s varchar(10), t1 tinyint, b bigint, c char(4), d5 decimal(9,2), s2 varchar(2), s50 varchar(50)); insert u select value, value, 'a', 1, value, 'a', 1, 'a', 'a' from generate_series(1, 5000)
go
declare @s smallint = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't smallint t1'
go
declare @s smallint = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't smallint v'
go
declare @s smallint = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't smallint b'
go
declare @s smallint = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't smallint id'
go
declare @s int = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't int t1'
go
declare @s int = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't int v'
go
declare @s int = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't int b'
go
declare @s int = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't int id'
go
declare @s bigint = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't bigint t1'
go
declare @s bigint = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't bigint v'
go
declare @s bigint = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't bigint b'
go
declare @s bigint = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't bigint id'
go
declare @s float = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't float t1'
go
declare @s float = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't float v'
go
declare @s float = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't float b'
go
declare @s float = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't float id'
go
declare @s real = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't real t1'
go
declare @s real = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't real v'
go
declare @s real = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't real b'
go
declare @s real = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't real id'
go
declare @s money = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't money t1'
go
declare @s money = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't money v'
go
declare @s money = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't money b'
go
declare @s money = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't money id'
go
declare @s decimal(9,0) = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(9,0) t1'
go
declare @s decimal(9,0) = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(9,0) v'
go
declare @s decimal(9,0) = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(9,0) b'
go
declare @s decimal(9,0) = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(9,0) id'
go
declare @s decimal(19,0) = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(19,0) t1'
go
declare @s decimal(19,0) = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(19,0) v'
go
declare @s decimal(19,0) = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(19,0) b'
go
declare @s decimal(19,0) = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(19,0) id'
go
declare @s decimal(28,0) = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(28,0) t1'
go
declare @s decimal(28,0) = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(28,0) v'
go
declare @s decimal(28,0) = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(28,0) b'
go
declare @s decimal(28,0) = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(28,0) id'
go
declare @s decimal(38,0) = 0; select @s = @s + t1 * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(38,0) t1'
go
declare @s decimal(38,0) = 0; select @s = @s + v * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(38,0) v'
go
declare @s decimal(38,0) = 0; select @s = @s + b * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(38,0) b'
go
declare @s decimal(38,0) = 0; select @s = @s + id * 0 + 1 from t where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 't decimal(38,0) id'
go
declare @s varchar(8) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(8) s'
go
declare @s varchar(10) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(10) s'
go
declare @s varchar(11) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(11) s'
go
declare @s varchar(12) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(12) s'
go
declare @s varchar(14) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(14) s'
go
declare @s varchar(15) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(15) s'
go
declare @s varchar(16) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(16) s'
go
declare @s varchar(20) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(20) s'
go
declare @s varchar(40) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(40) s'
go
declare @s varchar(2) = ''; select @s = @s + s2 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(2) s2'
go
declare @s varchar(3) = ''; select @s = @s + s2 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(3) s2'
go
declare @s varchar(4) = ''; select @s = @s + s2 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(4) s2'
go
declare @s varchar(6) = ''; select @s = @s + s2 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(6) s2'
go
declare @s varchar(8) = ''; select @s = @s + s2 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(8) s2'
go
declare @s varchar(50) = ''; select @s = @s + s50 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(50) s50'
go
declare @s varchar(60) = ''; select @s = @s + s50 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(60) s50'
go
declare @s varchar(80) = ''; select @s = @s + s50 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(80) s50'
go
declare @s varchar(100) = ''; select @s = @s + s50 from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(100) s50'
go
declare @s varchar(4) = ''; select @s = @s + rtrim(c) from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(4) c'
go
declare @s varchar(6) = ''; select @s = @s + rtrim(c) from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(6) c'
go
declare @s varchar(10) = ''; select @s = @s + rtrim(c) from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(10) c'
go
declare @s varchar(10) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(10) s'
go
declare @s varchar(20) = ''; select @s = @s + s from t where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 't varchar(20) s'
go
declare @s smallint = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u smallint t1'
go
declare @s smallint = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u smallint v'
go
declare @s smallint = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u smallint b'
go
declare @s smallint = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u smallint id'
go
declare @s int = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u int t1'
go
declare @s int = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u int v'
go
declare @s int = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u int b'
go
declare @s int = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u int id'
go
declare @s bigint = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u bigint t1'
go
declare @s bigint = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u bigint v'
go
declare @s bigint = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u bigint b'
go
declare @s bigint = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u bigint id'
go
declare @s float = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u float t1'
go
declare @s float = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u float v'
go
declare @s float = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u float b'
go
declare @s float = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u float id'
go
declare @s real = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u real t1'
go
declare @s real = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u real v'
go
declare @s real = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u real b'
go
declare @s real = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u real id'
go
declare @s money = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u money t1'
go
declare @s money = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u money v'
go
declare @s money = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u money b'
go
declare @s money = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u money id'
go
declare @s decimal(9,0) = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(9,0) t1'
go
declare @s decimal(9,0) = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(9,0) v'
go
declare @s decimal(9,0) = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(9,0) b'
go
declare @s decimal(9,0) = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(9,0) id'
go
declare @s decimal(19,0) = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(19,0) t1'
go
declare @s decimal(19,0) = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(19,0) v'
go
declare @s decimal(19,0) = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(19,0) b'
go
declare @s decimal(19,0) = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(19,0) id'
go
declare @s decimal(28,0) = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(28,0) t1'
go
declare @s decimal(28,0) = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(28,0) v'
go
declare @s decimal(28,0) = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(28,0) b'
go
declare @s decimal(28,0) = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(28,0) id'
go
declare @s decimal(38,0) = 0; select @s = @s + t1 * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(38,0) t1'
go
declare @s decimal(38,0) = 0; select @s = @s + v * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(38,0) v'
go
declare @s decimal(38,0) = 0; select @s = @s + b * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(38,0) b'
go
declare @s decimal(38,0) = 0; select @s = @s + id * 0 + 1 from u where id > 0 order by -id; select iif(@s = 1, 'last', 'all'), 'u decimal(38,0) id'
go
declare @s varchar(8) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(8) s'
go
declare @s varchar(10) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(10) s'
go
declare @s varchar(11) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(11) s'
go
declare @s varchar(12) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(12) s'
go
declare @s varchar(14) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(14) s'
go
declare @s varchar(15) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(15) s'
go
declare @s varchar(16) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(16) s'
go
declare @s varchar(20) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(20) s'
go
declare @s varchar(40) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(40) s'
go
declare @s varchar(2) = ''; select @s = @s + s2 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(2) s2'
go
declare @s varchar(3) = ''; select @s = @s + s2 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(3) s2'
go
declare @s varchar(4) = ''; select @s = @s + s2 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(4) s2'
go
declare @s varchar(6) = ''; select @s = @s + s2 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(6) s2'
go
declare @s varchar(8) = ''; select @s = @s + s2 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(8) s2'
go
declare @s varchar(50) = ''; select @s = @s + s50 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(50) s50'
go
declare @s varchar(60) = ''; select @s = @s + s50 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(60) s50'
go
declare @s varchar(80) = ''; select @s = @s + s50 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(80) s50'
go
declare @s varchar(100) = ''; select @s = @s + s50 from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(100) s50'
go
declare @s varchar(4) = ''; select @s = @s + rtrim(c) from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(4) c'
go
declare @s varchar(6) = ''; select @s = @s + rtrim(c) from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(6) c'
go
declare @s varchar(10) = ''; select @s = @s + rtrim(c) from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(10) c'
go
declare @s varchar(10) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(10) s'
go
declare @s varchar(20) = ''; select @s = @s + s from u where id > 0 order by -id; select iif(len(@s) = 1, 'last', 'all'), 'u varchar(20) s'
go

-- ## variables 19
create table t (id int primary key, v int, s varchar(10), g int, s2 varchar(10), m varchar(max), c char(20), nv nvarchar(10)); insert t values (1, 30, 'c', 1, 'z', 'c', 'c', 'c'), (2, 10, 'a', 2, 'y', 'a', 'a', 'a'), (3, 20, 'b', 1, 'x', 'b', 'b', 'b'), (4, 40, 'd', 2, 'w', 'd', 'd', 'd')
go
create view vw as select -id n, s, id from t where id > 0
go
create view vn as select -id n, s, id from t
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s, @a = isnull(@a, 0) + v from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @a = isnull(@a, 0) + v, @s = @s + s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s, @a = id from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s, @b = @b + s2 from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s, @k = @k + s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s + s2 from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s + s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s14 = @s14 + s + s2 from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s14 = @s14 + s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by 1; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by @s + s desc; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by len(s), -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by s + 'x' desc; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by upper(s) desc; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select distinct @s = @s + s from t where id > 0; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select distinct @s = @s + s from t where id > 0 order by 1 desc; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + max(s) from t group by g order by -g; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + max(s) from t where id > 0 group by g order by -g; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + max(s) from t group by g having count(*) > 0 order by -g; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + max(s) from t group by g having g > 0 order by -g; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from vw order by n; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from vn where id > 0 order by n; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (select -id n, s from t where v > 0) x order by n; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where 1 = 1 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where @a is null order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where s = 'nosuch' or 1 = 1 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id = id order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where s is not null order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id is not null order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where exists (select 1 from t u where u.id = t.id) order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id in (select id from t) order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + m from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + rtrim(c) from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + nv from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @n = @n + s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @n = @n + nv from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = coalesce(@s + ',', '') + s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + cast(v as varchar(12)) + ',' from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + quotename(s) from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by case when @a is null then id end desc; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = s from t where id > 0 order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t where id > 0 order by -id option (maxdop 1); select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t with (nolock) order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t order by -id option (recompile); select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t cross join (select 1 x) y order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from t tablesample (100 percent) order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (select top 100 percent * from t) x order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (select distinct id, s from t) x order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (select top 4 id, s from t order by id) x order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (select id, s from t union all select id, s from t where 1 = 0) x order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (select id, s, row_number() over (order by id) r from t) x order by -r; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + s from (values (1, 'a'), (2, 'b')) x(id, s) order by -id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + value from string_split('a,b,c', ',', 1) order by -ordinal; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + value from string_split('a,b,c', ',', 1) where ordinal > 0 order by -ordinal; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + name from sys.columns where object_id = object_id('t') order by -column_id; select @a, @s, @s14, @b, @k, @n
go
declare @a int, @s varchar(200) = '', @s14 varchar(14) = '', @b varchar(200) = '', @k varchar(10) = '', @n nvarchar(200) = ''; select @s = @s + name from sys.columns where object_id = object_id('t') order by len(name), name; select @a, @s, @s14, @b, @k, @n
go

-- ## variables 20
create table t (id int primary key, v int, s varchar(10), dt datetime, j varchar(20), f float); insert t values (1, 30, 'c', '2020-01-01', '{"a":"c"}', 1.5), (2, 10, 'a', '2020-01-02', '{"a":"a"}', 2.5), (3, 20, 'b', '2020-01-03', '{"a":"b"}', 3.5)
go
declare @s varchar(500) = ''; select @s = concat(@s, quotename(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', quotename(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'quotename(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, replace(s, 'x', 'y')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', replace(s, 'x', 'y')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'replace(s, ~x~, ~y~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, substring(s, 1, 1)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', substring(s, 1, 1)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'substring(s, 1, 1)'
go
declare @s varchar(500) = ''; select @s = concat(@s, format(v, 'N0')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', format(v, 'N0')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'format(v, ~N0~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, convert(varchar(10), dt, 120)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', convert(varchar(10), dt, 120)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'convert(varchar(10), dt, 120)'
go
declare @s varchar(500) = ''; select @s = concat(@s, str(v, 2)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', str(v, 2)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'str(v, 2)'
go
declare @s varchar(500) = ''; select @s = concat(@s, isnull(s, '')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', isnull(s, '')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'isnull(s, ~~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, datename(year, dt)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', datename(year, dt)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'datename(year, dt)'
go
declare @s varchar(500) = ''; select @s = concat(@s, space(1) + s) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', space(1) + s) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'space(1) + s'
go
declare @s varchar(500) = ''; select @s = concat(@s, replicate(s, 1)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', replicate(s, 1)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'replicate(s, 1)'
go
declare @s varchar(500) = ''; select @s = concat(@s, stuff(s, 1, 0, '')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', stuff(s, 1, 0, '')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'stuff(s, 1, 0, ~~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, json_value(j, '$.a')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', json_value(j, '$.a')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'json_value(j, ~$.a~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, char(64 + v)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', char(64 + v)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'char(64 + v)'
go
declare @s varchar(500) = ''; select @s = concat(@s, lower(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', lower(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'lower(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, ltrim(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', ltrim(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'ltrim(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, trim(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', trim(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'trim(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, nullif(s, 'z')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', nullif(s, 'z')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'nullif(s, ~z~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, iif(v > 0, s, '')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', iif(v > 0, s, '')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'iif(v > 0, s, ~~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, concat_ws(',', s, s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', concat_ws(',', s, s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'concat_ws(~,~, s, s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(hashbytes('md5', s) as varchar(16))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(hashbytes('md5', s) as varchar(16))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(hashbytes(~md5~, s) as varchar(16))'
go
declare @s varchar(500) = ''; select @s = concat(@s, reverse(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', reverse(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'reverse(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, left(s, 1)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', left(s, 1)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'left(s, 1)'
go
declare @s varchar(500) = ''; select @s = concat(@s, right(s, 1)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', right(s, 1)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'right(s, 1)'
go
declare @s varchar(500) = ''; select @s = concat(@s, convert(varchar(30), f)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', convert(varchar(30), f)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'convert(varchar(30), f)'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(f as varchar(30))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(f as varchar(30))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(f as varchar(30))'
go
declare @s varchar(500) = ''; select @s = concat(@s, translate(s, 'x', 'y')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', translate(s, 'x', 'y')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'translate(s, ~x~, ~y~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, unicode(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', unicode(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'unicode(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, rtrim(v)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', rtrim(v)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'rtrim(v)'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(dt as varchar(20))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(dt as varchar(20))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(dt as varchar(20))'
go
declare @s varchar(500) = ''; select @s = concat(@s, format(dt, 'yyyy')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', format(dt, 'yyyy')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'format(dt, ~yyyy~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, nchar(64 + v)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', nchar(64 + v)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'nchar(64 + v)'
go
declare @s varchar(500) = ''; select @s = concat(@s, string_escape(s, 'json')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', string_escape(s, 'json')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'string_escape(s, ~json~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, try_cast(v as varchar(9))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', try_cast(v as varchar(9))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'try_cast(v as varchar(9))'
go
declare @s varchar(500) = ''; select @s = concat(@s, coalesce(s, 'q')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', coalesce(s, 'q')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'coalesce(s, ~q~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, choose(1, s, 'q')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', choose(1, s, 'q')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'choose(1, s, ~q~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, s + '') from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', s + '') from t where id = 1; select iif(@s = @one, 'last', 'all'), 's + ~~'
go
declare @s varchar(500) = ''; select @s = concat(@s, s collate Latin1_General_BIN2) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', s collate Latin1_General_BIN2) from t where id = 1; select iif(@s = @one, 'last', 'all'), 's collate Latin1_General_BIN2'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(s as nvarchar(10))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(s as nvarchar(10))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(s as nvarchar(10))'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(s as varchar(max))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(s as varchar(max))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(s as varchar(max))'
go
declare @s varchar(500) = ''; select @s = concat(@s, upper(s) + '-' + s) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', upper(s) + '-' + s) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'upper(s) + ~-~ + s'
go
declare @s varchar(500) = ''; select @s = concat(@s, (select max(u.s) from t u where u.id = t.id)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', (select max(u.s) from t u where u.id = t.id)) from t where id = 1; select iif(@s = @one, 'last', 'all'), '(select max(u.s) from t u where u.id = t.id)'
go
declare @s varchar(500) = ''; select @s = concat(@s, isnull(quotename(s), '')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', isnull(quotename(s), '')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'isnull(quotename(s), ~~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, parsename(s, 1)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', parsename(s, 1)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'parsename(s, 1)'
go
declare @s varchar(500) = ''; select @s = concat(@s, soundex(s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', soundex(s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'soundex(s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, (select s)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', (select s)) from t where id = 1; select iif(@s = @one, 'last', 'all'), '(select s)'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(v as char(5))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(v as char(5))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(v as char(5))'
go
declare @s varchar(500) = ''; select @s = concat(@s, isnull(convert(varchar(9), v), '')) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', isnull(convert(varchar(9), v), '')) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'isnull(convert(varchar(9), v), ~~)'
go
declare @s varchar(500) = ''; select @s = concat(@s, object_name(v)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', object_name(v)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'object_name(v)'
go
declare @s varchar(500) = ''; select @s = concat(@s, user_name()) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', user_name()) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'user_name()'
go
declare @s varchar(500) = ''; select @s = concat(@s, dateadd(day, 1, dt)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', dateadd(day, 1, dt)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'dateadd(day, 1, dt)'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(dateadd(day, 1, dt) as varchar(20))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(dateadd(day, 1, dt) as varchar(20))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(dateadd(day, 1, dt) as varchar(20))'
go
declare @s varchar(500) = ''; select @s = concat(@s, datediff(day, 0, dt)) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', datediff(day, 0, dt)) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'datediff(day, 0, dt)'
go
declare @s varchar(500) = ''; select @s = concat(@s, cast(datediff(day, 0, dt) as varchar(9))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', cast(datediff(day, 0, dt) as varchar(9))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'cast(datediff(day, 0, dt) as varchar(9))'
go
declare @s varchar(500) = ''; select @s = concat(@s, ltrim(str(v))) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', ltrim(str(v))) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'ltrim(str(v))'
go
declare @s varchar(500) = ''; select @s = concat(@s, char(9) + s) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', char(9) + s) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'char(9) + s'
go
declare @s varchar(500) = ''; select @s = concat(@s, case v when 1 then 'x' else s end) from t where id > 0 order by -id; declare @one varchar(500) = ''; select @one = concat('', case v when 1 then 'x' else s end) from t where id = 1; select iif(@s = @one, 'last', 'all'), 'case v when 1 then ~x~ else s end'
go

-- ## variables 21
create table t (id int primary key, v int, s varchar(10), g int, u int not null unique, w int); insert t values (1, 30, 'c', 1, 9, 1), (2, 10, 'a', 2, 8, 2), (3, 20, 'b', 1, 7, 1), (4, 40, 'd', 2, 6, 1)
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = @n * 10 + row_number() over (order by id) from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by id) from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by s) from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by s) from t order by id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by id) from t order by id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by id) from t order by id desc; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = count(*) over () from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = sum(v) over (partition by g) from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = sum(v) over (partition by g) from t order by g, s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = sum(v) over (partition by g) from t; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by s) from t; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by row_number() over (order by s); select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by row_number() over (order by s) desc; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by sum(v) over (partition by g), s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by id) from t where id > 0 order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = @n * 10 + row_number() over (order by id) from t where id > 0 order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s, @n = row_number() over (order by id) from t order by 2 desc; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select top 3 @s = @s + s, @n = row_number() over (order by id) from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + cast(row_number() over (order by id) as varchar(9)) from t order by s; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + max(s), @n = row_number() over (order by g) from t group by g order by max(v) desc; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by id, -v; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by u, -v; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by g, id, -v; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by g, -v; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by g, -v, id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by u desc, len(s); select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by -v, id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + max(s) from t group by g order by g, -max(v); select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from (select id i, s, v from t) x order by i, -v; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @s = @s + s from t order by 1, id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @s = @s + s from t order by 1, -v; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = @n from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @m = @n, @n = id from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @m = @n + 1, @n = id from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = @n + 1 from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @m = @k, @k = @n, @n = id from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = (@n) from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = isnull(@n, 5) from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = cast(@n as bigint) from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @s = @n from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = v, @m = @n from t order by id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @m = @n, @n = v from t order by id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select distinct @m = @n, @n = g from t; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = @n from t where id < 0 order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = 5 from t order by -id; select @n, @m, @k, @s
go
declare @n int = 0, @m int, @k int, @s varchar(max) = ''; select @n = id, @m = @@rowcount from t order by -id; select @n, @m, @k, @s
go
create table #x (a int)
go
alter table #x alter column a bigint with (online = on)
go
alter table #x alter column a bigint with (online = off); select 1
go
alter table #x add primary key nonclustered (a) with (online = on)
go
create index ix on #x (a) with (online = on); select 2
go
create table tc (n int)
go
insert tc select @@trancount; select n from tc
go
begin tran; insert tc select @@trancount; select max(n) from tc; rollback
go
create function ft() returns int as begin return @@trancount end
go
delete tc; insert tc select dbo.ft(); select n from tc
go
update tc set n = dbo.ft(); select n from tc
go
update tc set n = @@trancount; select n from tc
go
select @@trancount, dbo.ft()
go
declare @v table (n int); insert @v select @@trancount; select n from @v
go
insert tc values (@@trancount); select max(n) from tc
go
select text from sys.messages where message_id = 11426 and language_id = 1033
go

-- ## variables 22
create table t(id int primary key, v int, s varchar(10), g int)
go
insert t values(3,30,'cc',1),(1,70,'a',2),(5,10,'eeeee',1),(2,50,'bbbbbbb',2),(7,NULL,'dddd',1),(4,20,'ffffff',NULL),(6,60,'ggg',2)
go
create view vw as select id, v, s, g, v * 2 as dbl, id + 1 as nx from t
go
create table u(g int primary key, w int)
go
insert u values(1,100),(2,200)
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s += s, @n += id, @m = @n from t order by id * -1; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s += s, @n += id from t order by id * -1; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n += id, @m = @n from t order by id * -1; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s += s, @m = @n from t order by id * -1; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s += s from t order by id * -1; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = concat(@s, s, ';') from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = concat(@s, s) from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = @s + s + ';' from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = concat(@s, s, ';') from vw where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = @s + s from vw where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = concat(@s, s, ';'), @m = @m * 2 + id from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = @s + s, @m = @m * 2 + id from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = coalesce(@s + ',', '') + s from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @v = concat(@v, s, ';') from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = isnull(@s, '') + s from t where id > 2 order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = @s + s from t where id > 2 order by cast(id as varchar(5)) desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = concat(@s, s, ';') from t where id > 2 order by cast(id as varchar(5)) desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g order by g; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g order by g desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g order by max(id); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g order by count(*), g; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @s = @s + max(s) from t group by g order by max(id); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g order by g, max(id); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g, s order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g, s order by g; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g, id order by id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + g from t where g is not null group by g having count(*) > 0 order by max(id); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + count(*) from t group by rollup (g) order by g; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + count(*) from t group by rollup (g) order by grouping(g), g; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select top 9 @n = @n * 10 + g from t where g is not null group by g order by max(id); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from (select distinct id, s from t) x order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t where v > 0 order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n + count(*) over () from t order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n + sum(id) over (partition by g) from t order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n + sum(id) over (partition by g) from t order by g, s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n + sum(id) over (partition by g order by id) from t order by s; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n + sum(id) over (partition by g order by id) from t order by g, id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by id) from t order by id * 2; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by id) from t order by id desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by s) from t order by s desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by id) from t; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by s) from t order by id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by id) from t order by row_number() over (order by id) desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t order by row_number() over (order by s); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t order by row_number() over (order by s) desc; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t order by rank() over (order by g), id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + row_number() over (order by id) from t order by v; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t order by -id, (select max(w) from u); select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id, @m = (select max(w) from u) from t order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id, @m = (select max(w) from u where u.g = t.g) from t order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id, @m = (select 5) from t order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t where id in (select w / 100 from u) order by -id; select @n, @m, @s, @v
go
declare @n bigint = 0, @m bigint = 0, @s varchar(max) = '', @v varchar(500) = ''; select @n = @n * 10 + id from t where exists (select 1 from u) order by -id; select @n, @m, @s, @v
go

-- ## variables 23
create table t(id int primary key, v int, s varchar(10), g int, h int, big char(200))
go
insert t(id, v, s, g, h) values(3,30,'cc',1,5),(1,70,'a',2,4),(5,10,'eeeee',1,3),(2,50,'bbbbbbb',2,2),(7,5,'dddd',1,1),(4,20,'ffffff',3,7),(6,60,'ggg',2,6)
go
create index ixg on t (g)
go
create index ixhs on t (h) include (v)
go
create index ixgs on t (g, s) include (v)
go
create table hp (id int, v int, s varchar(10))
go
insert hp select id, v, s from t
go
create table c2 (a int, b int, v int, primary key clustered (a desc, b))
go
insert c2 select g, id, v from t
go
create table u(g int primary key, w int)
go
insert u values(1,100),(2,200)
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by id desc; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by id desc) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by v; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by v) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by h; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by h) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by h desc; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by h desc) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by g, s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by g, s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by g; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by g) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by g, id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by g, id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g = 1 order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g = 1 order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g = 1 order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g = 1 order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g = 1 order by v; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g = 1 order by v) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g in (1, 2) order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g in (1, 2) order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g > 1 order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g > 1 order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g > 1 order by g, s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g > 1 order by g, s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g > 1 order by g; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g > 1 order by g) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where g = @one order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where g = @one order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where id = 3 order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where id = 3 order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where id > 3 order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where id > 3 order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where id > 3 order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where id > 3 order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where id in (3, 1, 5) order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where id in (3, 1, 5) order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where h > 2 order by h; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where h > 2 order by h) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where h > 2 order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where h > 2 order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where big is null order by h; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where big is null order by h) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where big is null order by g, s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where big is null order by g, s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where big is null order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where big is null order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from hp where v > 0 order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from hp where v > 0 order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from hp where v > 0 order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from hp where v > 0 order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from hp order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from hp order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from hp where id > 0 order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from hp where id > 0 order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where v > 0 order by a desc, b; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where v > 0 order by a desc, b) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where v > 0 order by a, b; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where v > 0 order by a, b) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where v > 0 order by a desc; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where v > 0 order by a desc) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where v > 0 order by a, b desc; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where v > 0 order by a, b desc) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where v > 0 order by b; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where v > 0 order by b) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where a = 1 order by b; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where a = 1 order by b) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from c2 where a = 1 order by a, b; declare @r int = @@rowcount; select iif(@n = (select top 1 v from c2 where a = 1 order by a, b) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t with (index(ixg)) where g > 0 order by g; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t with (index(ixg)) where g > 0 order by g) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by id + 1; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by id + 1) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 order by g, h; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 order by g, h) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from (select id, v, s from t where v > 0) x order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from (select id, v, s from t where v > 0) x order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from (select id, v, s from t where v > 0) x order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from (select id, v, s from t where v > 0) x order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where s like 'b%' order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where s like 'b%' order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where s > 'b' order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where s > 'b' order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v is not null order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v is not null order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where v > 0 and s <> 'zz' order by s, id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where v > 0 and s <> 'zz' order by s, id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t x where exists (select 1 from u where u.g = x.g) order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t x where exists (select 1 from u where u.g = x.g) order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t x where exists (select 1 from u where u.g = x.g) order by id; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t x where exists (select 1 from u where u.g = x.g) order by id) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go
declare @one int = 1, @n int = 0, @m int = 0; select @n = @n + v, @m = @m + 1 from t where id in (select g from u) order by s; declare @r int = @@rowcount; select iif(@n = (select top 1 v from t where id in (select g from u) order by s) or @r < 2, '?', '') + iif(@m = 1, 'last', 'all'), @r
go

-- ## variables 24
create table t(id int primary key, v int, s varchar(10), g int, h int, big char(200))
go
insert t(id, v, s, g, h) values(3,30,'cc',1,5),(1,70,'a',2,4),(5,10,'eeeee',1,3),(2,50,'bbbbbbb',2,2),(7,5,'dddd',1,1),(4,20,'ffffff',3,7),(6,60,'ggg',2,6)
go
create index ixg on t (g)
go
create index ixhs on t (h) include (v)
go
create index ixgs on t (g, s) include (v)
go
create table hp (id int, v int, s varchar(10))
go
insert hp select id, v, s from t
go
create table c2 (a int, b int, v int, primary key clustered (a desc, b))
go
insert c2 select g, id, v from t
go
create table u(g int primary key, w int)
go
insert u values(1,100),(2,200)
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by id desc; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by v; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by h; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by h desc; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by g, s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by g; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by g, id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g = 1 order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g = 1 order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g = 1 order by v; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g in (1, 2) order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g > 1 order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g > 1 order by g, s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g > 1 order by g; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where g = @one order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where id = 3 order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where id > 3 order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where id > 3 order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where id in (3, 1, 5) order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where h > 2 order by h; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where h > 2 order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where big is null order by h; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where big is null order by g, s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where big is null order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from hp where v > 0 order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from hp where v > 0 order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from hp order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from hp where id > 0 order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where v > 0 order by a desc, b; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where v > 0 order by a, b; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where v > 0 order by a desc; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where v > 0 order by a, b desc; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where v > 0 order by b; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where a = 1 order by b; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from c2 where a = 1 order by a, b; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t with (index(ixg)) where g > 0 order by g; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by id + 1; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 order by g, h; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from (select id, v, s from t where v > 0) x order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from (select id, v, s from t where v > 0) x order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where s like 'b%' order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where s > 'b' order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v is not null order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where v > 0 and s <> 'zz' order by s, id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t x where exists (select 1 from u where u.g = x.g) order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t x where exists (select 1 from u where u.g = x.g) order by id; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go
declare @one int = 1, @n int = 0; select @n = @n * 100 + v from t where id in (select g from u) order by s; declare @r int = @@rowcount; select iif(@r < 2, '?', iif(@n < 100, 'last', 'all')), @r
go

-- ## variables 25
create table t (id int primary key, v int, x decimal(9,2), t1 tinyint, b bigint, f float, r real, m money, dt datetime, d date, u uniqueidentifier, bt bit, s varchar(10), b2 varchar(200), dc decimal(19,2), g int)
go
declare @n int = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P int v'
go
declare @n int = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P int x'
go
declare @n int = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P int t1'
go
declare @n int = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P int b'
go
declare @n int = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P int f'
go
declare @n int = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P int m'
go
declare @n int = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P int dc'
go
declare @n bigint = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P bigint v'
go
declare @n bigint = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P bigint x'
go
declare @n bigint = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P bigint t1'
go
declare @n bigint = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P bigint b'
go
declare @n bigint = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P bigint f'
go
declare @n bigint = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P bigint m'
go
declare @n bigint = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P bigint dc'
go
declare @n decimal(9,2) = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P decimal(9,2) v'
go
declare @n decimal(9,2) = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P decimal(9,2) x'
go
declare @n decimal(9,2) = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P decimal(9,2) t1'
go
declare @n decimal(9,2) = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P decimal(9,2) b'
go
declare @n decimal(9,2) = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P decimal(9,2) f'
go
declare @n decimal(9,2) = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P decimal(9,2) m'
go
declare @n decimal(9,2) = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P decimal(9,2) dc'
go
declare @n decimal(18,2) = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P decimal(18,2) v'
go
declare @n decimal(18,2) = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P decimal(18,2) x'
go
declare @n decimal(18,2) = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P decimal(18,2) t1'
go
declare @n decimal(18,2) = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P decimal(18,2) b'
go
declare @n decimal(18,2) = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P decimal(18,2) f'
go
declare @n decimal(18,2) = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P decimal(18,2) m'
go
declare @n decimal(18,2) = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P decimal(18,2) dc'
go
declare @n decimal(19,2) = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P decimal(19,2) v'
go
declare @n decimal(19,2) = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P decimal(19,2) x'
go
declare @n decimal(19,2) = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P decimal(19,2) t1'
go
declare @n decimal(19,2) = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P decimal(19,2) b'
go
declare @n decimal(19,2) = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P decimal(19,2) f'
go
declare @n decimal(19,2) = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P decimal(19,2) m'
go
declare @n decimal(19,2) = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P decimal(19,2) dc'
go
declare @n decimal(28,2) = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P decimal(28,2) v'
go
declare @n decimal(28,2) = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P decimal(28,2) x'
go
declare @n decimal(28,2) = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P decimal(28,2) t1'
go
declare @n decimal(28,2) = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P decimal(28,2) b'
go
declare @n decimal(28,2) = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P decimal(28,2) f'
go
declare @n decimal(28,2) = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P decimal(28,2) m'
go
declare @n decimal(28,2) = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P decimal(28,2) dc'
go
declare @n money = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P money v'
go
declare @n money = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P money x'
go
declare @n money = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P money t1'
go
declare @n money = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P money b'
go
declare @n money = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P money f'
go
declare @n money = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P money m'
go
declare @n money = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P money dc'
go
declare @n float = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P float v'
go
declare @n float = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P float x'
go
declare @n float = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P float t1'
go
declare @n float = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P float b'
go
declare @n float = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P float f'
go
declare @n float = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P float m'
go
declare @n float = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P float dc'
go
declare @n real = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P real v'
go
declare @n real = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P real x'
go
declare @n real = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P real t1'
go
declare @n real = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P real b'
go
declare @n real = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P real f'
go
declare @n real = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P real m'
go
declare @n real = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P real dc'
go
declare @n smallint = 0; select @n = @n + v from t where id > 0 order by -id; select iif(@n < (select sum(v) from t), 'last', 'all'), 'P smallint v'
go
declare @n smallint = 0; select @n = @n + x from t where id > 0 order by -id; select iif(@n < (select sum(x) from t), 'last', 'all'), 'P smallint x'
go
declare @n smallint = 0; select @n = @n + t1 from t where id > 0 order by -id; select iif(@n < (select sum(t1) from t), 'last', 'all'), 'P smallint t1'
go
declare @n smallint = 0; select @n = @n + b from t where id > 0 order by -id; select iif(@n < (select sum(b) from t), 'last', 'all'), 'P smallint b'
go
declare @n smallint = 0; select @n = @n + f from t where id > 0 order by -id; select iif(@n < (select sum(f) from t), 'last', 'all'), 'P smallint f'
go
declare @n smallint = 0; select @n = @n + m from t where id > 0 order by -id; select iif(@n < (select sum(m) from t), 'last', 'all'), 'P smallint m'
go
declare @n smallint = 0; select @n = @n + dc from t where id > 0 order by -id; select iif(@n < (select sum(dc) from t), 'last', 'all'), 'P smallint dc'
go
declare @n int = 0, @z int; select @n = @n + v from t where id > 0 order by -id; select @z = 0 + v from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int plus v'
go
declare @n int = 0, @z int; select @n = @n + x from t where id > 0 order by -id; select @z = 0 + x from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int plus x'
go
declare @n int = 0, @z int; select @n = case when @n > v then @n else v end from t where id > 0 order by -id; select @z = case when 0 > v then 0 else v end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int case v'
go
declare @n int = 0, @z int; select @n = case when @n > x then @n else x end from t where id > 0 order by -id; select @z = case when 0 > x then 0 else x end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int case x'
go
declare @n int = 0, @z int; select @n = isnull(@n, 0) + v from t where id > 0 order by -id; select @z = isnull(0, 0) + v from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int isnull v'
go
declare @n int = 0, @z int; select @n = isnull(@n, 0) + x from t where id > 0 order by -id; select @z = isnull(0, 0) + x from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int isnull x'
go
declare @n int = 0, @z int; select @n = iif(v > 1, @n + v, @n) from t where id > 0 order by -id; select @z = iif(v > 1, 0 + v, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int iif v'
go
declare @n int = 0, @z int; select @n = iif(x > 1, @n + x, @n) from t where id > 0 order by -id; select @z = iif(x > 1, 0 + x, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int iif x'
go
declare @n int = 0, @z int; select @n = case when v > @n then v else @n end from t where id > 0 order by -id; select @z = case when v > 0 then v else 0 end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int max2 v'
go
declare @n int = 0, @z int; select @n = case when x > @n then x else @n end from t where id > 0 order by -id; select @z = case when x > 0 then x else 0 end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int max2 x'
go
declare @n int = 0, @z int; select @n = @n + abs(v) from t where id > 0 order by -id; select @z = 0 + abs(v) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int abs v'
go
declare @n int = 0, @z int; select @n = @n + abs(x) from t where id > 0 order by -id; select @z = 0 + abs(x) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int abs x'
go
declare @n int = 0, @z int; select @n = @n * 1 + v * 2 from t where id > 0 order by -id; select @z = 0 * 1 + v * 2 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int mul v'
go
declare @n int = 0, @z int; select @n = @n * 1 + x * 2 from t where id > 0 order by -id; select @z = 0 * 1 + x * 2 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int mul x'
go
declare @n int = 0, @z int; select @n = coalesce(@n + v, 0) from t where id > 0 order by -id; select @z = coalesce(0 + v, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int coal v'
go
declare @n int = 0, @z int; select @n = coalesce(@n + x, 0) from t where id > 0 order by -id; select @z = coalesce(0 + x, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int coal x'
go
declare @n int = 0, @z int; select @n = @n + 1 from t where id > 0 order by -id; select @z = 0 + 1 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int one v'
go
declare @n int = 0, @z int; select @n = @n + 1 from t where id > 0 order by -id; select @z = 0 + 1 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int one x'
go
declare @n int = 0, @z int; select @n = @n + isnull(nullif(v, 5), 0) from t where id > 0 order by -id; select @z = 0 + isnull(nullif(v, 5), 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int nullif v'
go
declare @n int = 0, @z int; select @n = @n + isnull(nullif(x, 5), 0) from t where id > 0 order by -id; select @z = 0 + isnull(nullif(x, 5), 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F int nullif x'
go
declare @n bigint = 0, @z bigint; select @n = @n + v from t where id > 0 order by -id; select @z = 0 + v from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint plus v'
go
declare @n bigint = 0, @z bigint; select @n = @n + x from t where id > 0 order by -id; select @z = 0 + x from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint plus x'
go
declare @n bigint = 0, @z bigint; select @n = case when @n > v then @n else v end from t where id > 0 order by -id; select @z = case when 0 > v then 0 else v end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint case v'
go
declare @n bigint = 0, @z bigint; select @n = case when @n > x then @n else x end from t where id > 0 order by -id; select @z = case when 0 > x then 0 else x end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint case x'
go
declare @n bigint = 0, @z bigint; select @n = isnull(@n, 0) + v from t where id > 0 order by -id; select @z = isnull(0, 0) + v from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint isnull v'
go
declare @n bigint = 0, @z bigint; select @n = isnull(@n, 0) + x from t where id > 0 order by -id; select @z = isnull(0, 0) + x from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint isnull x'
go
declare @n bigint = 0, @z bigint; select @n = iif(v > 1, @n + v, @n) from t where id > 0 order by -id; select @z = iif(v > 1, 0 + v, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint iif v'
go
declare @n bigint = 0, @z bigint; select @n = iif(x > 1, @n + x, @n) from t where id > 0 order by -id; select @z = iif(x > 1, 0 + x, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint iif x'
go
declare @n bigint = 0, @z bigint; select @n = case when v > @n then v else @n end from t where id > 0 order by -id; select @z = case when v > 0 then v else 0 end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint max2 v'
go
declare @n bigint = 0, @z bigint; select @n = case when x > @n then x else @n end from t where id > 0 order by -id; select @z = case when x > 0 then x else 0 end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint max2 x'
go
declare @n bigint = 0, @z bigint; select @n = @n + abs(v) from t where id > 0 order by -id; select @z = 0 + abs(v) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint abs v'
go
declare @n bigint = 0, @z bigint; select @n = @n + abs(x) from t where id > 0 order by -id; select @z = 0 + abs(x) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint abs x'
go
declare @n bigint = 0, @z bigint; select @n = @n * 1 + v * 2 from t where id > 0 order by -id; select @z = 0 * 1 + v * 2 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint mul v'
go
declare @n bigint = 0, @z bigint; select @n = @n * 1 + x * 2 from t where id > 0 order by -id; select @z = 0 * 1 + x * 2 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint mul x'
go
declare @n bigint = 0, @z bigint; select @n = coalesce(@n + v, 0) from t where id > 0 order by -id; select @z = coalesce(0 + v, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint coal v'
go
declare @n bigint = 0, @z bigint; select @n = coalesce(@n + x, 0) from t where id > 0 order by -id; select @z = coalesce(0 + x, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint coal x'
go
declare @n bigint = 0, @z bigint; select @n = @n + 1 from t where id > 0 order by -id; select @z = 0 + 1 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint one v'
go
declare @n bigint = 0, @z bigint; select @n = @n + 1 from t where id > 0 order by -id; select @z = 0 + 1 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint one x'
go
declare @n bigint = 0, @z bigint; select @n = @n + isnull(nullif(v, 5), 0) from t where id > 0 order by -id; select @z = 0 + isnull(nullif(v, 5), 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint nullif v'
go
declare @n bigint = 0, @z bigint; select @n = @n + isnull(nullif(x, 5), 0) from t where id > 0 order by -id; select @z = 0 + isnull(nullif(x, 5), 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F bigint nullif x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + v from t where id > 0 order by -id; select @z = 0 + v from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) plus v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + x from t where id > 0 order by -id; select @z = 0 + x from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) plus x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = case when @n > v then @n else v end from t where id > 0 order by -id; select @z = case when 0 > v then 0 else v end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) case v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = case when @n > x then @n else x end from t where id > 0 order by -id; select @z = case when 0 > x then 0 else x end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) case x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = isnull(@n, 0) + v from t where id > 0 order by -id; select @z = isnull(0, 0) + v from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) isnull v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = isnull(@n, 0) + x from t where id > 0 order by -id; select @z = isnull(0, 0) + x from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) isnull x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = iif(v > 1, @n + v, @n) from t where id > 0 order by -id; select @z = iif(v > 1, 0 + v, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) iif v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = iif(x > 1, @n + x, @n) from t where id > 0 order by -id; select @z = iif(x > 1, 0 + x, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) iif x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = case when v > @n then v else @n end from t where id > 0 order by -id; select @z = case when v > 0 then v else 0 end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) max2 v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = case when x > @n then x else @n end from t where id > 0 order by -id; select @z = case when x > 0 then x else 0 end from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) max2 x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + abs(v) from t where id > 0 order by -id; select @z = 0 + abs(v) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) abs v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + abs(x) from t where id > 0 order by -id; select @z = 0 + abs(x) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) abs x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n * 1 + v * 2 from t where id > 0 order by -id; select @z = 0 * 1 + v * 2 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) mul v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n * 1 + x * 2 from t where id > 0 order by -id; select @z = 0 * 1 + x * 2 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) mul x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = coalesce(@n + v, 0) from t where id > 0 order by -id; select @z = coalesce(0 + v, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) coal v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = coalesce(@n + x, 0) from t where id > 0 order by -id; select @z = coalesce(0 + x, 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) coal x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + 1 from t where id > 0 order by -id; select @z = 0 + 1 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) one v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + 1 from t where id > 0 order by -id; select @z = 0 + 1 from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) one x'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + isnull(nullif(v, 5), 0) from t where id > 0 order by -id; select @z = 0 + isnull(nullif(v, 5), 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) nullif v'
go
declare @n decimal(18,2) = 0, @z decimal(18,2); select @n = @n + isnull(nullif(x, 5), 0) from t where id > 0 order by -id; select @z = 0 + isnull(nullif(x, 5), 0) from t where id = 1; select iif(@n = @z, 'last', 'all'), 'F decimal(18,2) nullif x'
go

-- ## variables 26
create table hp (id int, v int, s varchar(10), g int, z varchar(10))
go
insert hp select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)
go
create table pk (id int primary key, v int, s varchar(10), g int, z varchar(10))
go
insert pk select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)
go
create table hi (id int, v int, s varchar(10), g int, z varchar(10), index ix (g))
go
insert hi select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)
go
create table pi (id int primary key, v int, s varchar(10), g int, z varchar(10), index ix (g))
go
insert pi select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)
go
create table pc (id int primary key, v int, s varchar(10), g int, z varchar(10), index ix (g) include (v, s, z))
go
insert pc select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)
go
create table hn (id int primary key nonclustered, v int, s varchar(10), g int, z varchar(10))
go
insert hn select value, value, char(96 + (value * 3) % 7), value % 3, 'q' from generate_series(1, 7)
go
create view vp as select * from pk
go
create view vw as select * from pk where v > 0
go
declare @n int = 0; select @n = @n * 3 + v from hp order by s; select iif(@n <= 7, 'last', 'all'), 'N hp order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hp where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hp where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hp where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hp where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hp where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hp where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hp where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N hp where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hp where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N hp where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hp where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N hp where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hp where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hp where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hp where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hp where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hp where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk order by s; select iif(@n <= 7, 'last', 'all'), 'N pk order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pk where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pk where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pk where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N pk where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N pk where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pk where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N pk where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pk where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pk where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pk where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pk where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pk where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi order by s; select iif(@n <= 7, 'last', 'all'), 'N hi order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hi where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hi where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hi where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N hi where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N hi where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hi where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N hi where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hi where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hi where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hi where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hi where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hi where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi order by s; select iif(@n <= 7, 'last', 'all'), 'N pi order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pi where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pi where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pi where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N pi where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N pi where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pi where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N pi where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pi where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pi where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pi where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pi where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pi where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc order by s; select iif(@n <= 7, 'last', 'all'), 'N pc order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pc where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pc where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N pc where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N pc where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N pc where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from pc where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N pc where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W pc where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from pc where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N pc where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from pc where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W pc where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn order by s; select iif(@n <= 7, 'last', 'all'), 'N hn order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hn where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hn where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N hn where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N hn where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N hn where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from hn where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N hn where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W hn where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from hn where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N hn where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from hn where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W hn where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp order by s; select iif(@n <= 7, 'last', 'all'), 'N vp order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N vp where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N vp where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N vp where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N vp where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N vp where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vp where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N vp where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vp where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vp where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vp where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vp where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vp where g = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw order by s; select iif(@n <= 7, 'last', 'all'), 'N vw order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N vw where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw where id > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N vw where id > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where id > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw where id > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw where id > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw where id > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where id > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw where id > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw where g >= 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N vw where g >= 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where g >= 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw where g >= 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw where g >= 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw where g >= 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where g >= 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw where g >= 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw where 1 = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N vw where 1 = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where 1 = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw where 1 = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw where 1 = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw where 1 = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where 1 = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw where 1 = 1 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw where v = v order by s; select iif(@n <= 7, 'last', 'all'), 'N vw where v = v order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where v = v order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw where v = v order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw where v = v order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw where v = v order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where v = v order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw where v = v order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from vw where g = 1 order by s; select iif(@n <= 7, 'last', 'all'), 'N vw where g = 1 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where g = 1 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W vw where g = 1 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from vw where g = 1 order by -id; select iif(@n <= 7, 'last', 'all'), 'N vw where g = 1 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from vw where g = 1 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W vw where g = 1 order by -id'
go
create table #x238 (id int, v int, s varchar(10), z varchar(10)); insert #x238 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #x238 order by s; select iif(@n <= 7, 'last', 'all'), 'N #x238 order by s'
go
create table #x239 (id int, v int, s varchar(10), z varchar(10)); insert #x239 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #x239 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W #x239 order by s'
go
create table #x240 (id int, v int, s varchar(10), z varchar(10)); insert #x240 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #x240 order by -id; select iif(@n <= 7, 'last', 'all'), 'N #x240 order by -id'
go
create table #x241 (id int, v int, s varchar(10), z varchar(10)); insert #x241 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #x241 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W #x241 order by -id'
go
create table #x242 (id int, v int, s varchar(10), z varchar(10)); insert #x242 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #x242 where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N #x242 where v > 0 order by s'
go
create table #x243 (id int, v int, s varchar(10), z varchar(10)); insert #x243 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #x243 where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W #x243 where v > 0 order by s'
go
create table #x244 (id int, v int, s varchar(10), z varchar(10)); insert #x244 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #x244 where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N #x244 where v > 0 order by -id'
go
create table #x245 (id int, v int, s varchar(10), z varchar(10)); insert #x245 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #x245 where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W #x245 where v > 0 order by -id'
go
create table #y246 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y246 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #y246 order by s; select iif(@n <= 7, 'last', 'all'), 'N #y246 order by s'
go
create table #y247 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y247 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #y247 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W #y247 order by s'
go
create table #y248 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y248 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #y248 order by -id; select iif(@n <= 7, 'last', 'all'), 'N #y248 order by -id'
go
create table #y249 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y249 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #y249 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W #y249 order by -id'
go
create table #y250 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y250 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #y250 where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N #y250 where v > 0 order by s'
go
create table #y251 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y251 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #y251 where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W #y251 where v > 0 order by s'
go
create table #y252 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y252 select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from #y252 where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N #y252 where v > 0 order by -id'
go
create table #y253 (id int primary key, v int, s varchar(10), z varchar(10)); insert #y253 select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from #y253 where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W #y253 where v > 0 order by -id'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t order by s; select iif(@n <= 7, 'last', 'all'), 'N @t order by s'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t order by s; select iif(len(@n) = 1, 'last', 'all'), 'W @t order by s'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t order by -id; select iif(@n <= 7, 'last', 'all'), 'N @t order by -id'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W @t order by -id'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N @t where v > 0 order by s'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W @t where v > 0 order by s'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N @t where v > 0 order by -id'
go
declare @t table (id int, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W @t where v > 0 order by -id'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t  order by s; select iif(@n <= 7, 'last', 'all'), 'N @t  order by s'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t  order by s; select iif(len(@n) = 1, 'last', 'all'), 'W @t  order by s'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t  order by -id; select iif(@n <= 7, 'last', 'all'), 'N @t  order by -id'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t  order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W @t  order by -id'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t  where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N @t  where v > 0 order by s'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t  where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W @t  where v > 0 order by s'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n int = 0; select @n = @n * 3 + v from @t  where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N @t  where v > 0 order by -id'
go
declare @t table (id int primary key, v int, s varchar(10), z varchar(10)); insert @t select id, v, s, z from pk; declare @n varchar(50) = ''; select @n = @n + z from @t  where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W @t  where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) order by s; select iif(@n <= 7, 'last', 'all'), 'N (values ( order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) order by s; select iif(len(@n) = 1, 'last', 'all'), 'W (values ( order by s'
go
declare @n int = 0; select @n = @n * 3 + v from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) order by -id; select iif(@n <= 7, 'last', 'all'), 'N (values ( order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W (values ( order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N (values ( where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W (values ( where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N (values ( where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from (values (1, 1, 'c', 'q'), (2, 2, 'a', 'q'), (3, 3, 'b', 'q')) x(id, v, s, z) where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W (values ( where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from hp) x order by s; select iif(@n <= 7, 'last', 'all'), 'N (select i order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from hp) x order by s; select iif(len(@n) = 1, 'last', 'all'), 'W (select i order by s'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from hp) x order by -id; select iif(@n <= 7, 'last', 'all'), 'N (select i order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from hp) x order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W (select i order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from hp) x where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N (select i where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from hp) x where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W (select i where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from hp) x where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N (select i where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from hp) x where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W (select i where v > 0 order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from pk where v > 0) x order by s; select iif(@n <= 7, 'last', 'all'), 'N (select i order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from pk where v > 0) x order by s; select iif(len(@n) = 1, 'last', 'all'), 'W (select i order by s'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from pk where v > 0) x order by -id; select iif(@n <= 7, 'last', 'all'), 'N (select i order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from pk where v > 0) x order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W (select i order by -id'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from pk where v > 0) x where v > 0 order by s; select iif(@n <= 7, 'last', 'all'), 'N (select i where v > 0 order by s'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from pk where v > 0) x where v > 0 order by s; select iif(len(@n) = 1, 'last', 'all'), 'W (select i where v > 0 order by s'
go
declare @n int = 0; select @n = @n * 3 + v from (select id, v, s, z from pk where v > 0) x where v > 0 order by -id; select iif(@n <= 7, 'last', 'all'), 'N (select i where v > 0 order by -id'
go
declare @n varchar(50) = ''; select @n = @n + z from (select id, v, s, z from pk where v > 0) x where v > 0 order by -id; select iif(len(@n) = 1, 'last', 'all'), 'W (select i where v > 0 order by -id'
go

-- ## variables 27
create table t(id int primary key, v int, s varchar(10), g int)
go
insert t values(3,30,'cc',1),(1,70,'a',2),(5,10,'eeeee',1),(2,50,'bbbbbbb',2),(7,NULL,'dddd',1),(4,20,'ffffff',NULL),(6,60,'ggg',2)
go
create view vd as select id, v, s, g from t
go
declare @n int = 0; select @n = @n * 10 + id from vd where id > 2 order by id; select iif(@n < 10, 'last', 'all'), 'vd where id > 2 id'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id; select iif(@n < 10, 'last', 'all'), 'vd where v > 0 id'
go
declare @n int = 0; select @n = @n * 10 + id from vd where id > 2 order by id desc; select iif(@n < 10, 'last', 'all'), 'vd where id > 2 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id desc; select iif(@n < 10, 'last', 'all'), 'vd where v > 0 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where id > 2 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 'vd where id > 2 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 'vd where v > 0 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where id > 2 order by s; select iif(@n < 10, 'last', 'all'), 'vd where id > 2 s'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by s; select iif(@n < 10, 'last', 'all'), 'vd where v > 0 s'
go
declare @n int = 0; select @n = @n * 10 + id from vd where id > 2 order by g, id; select iif(@n < 10, 'last', 'all'), 'vd where id > 2 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by g, id; select iif(@n < 10, 'last', 'all'), 'vd where v > 0 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from t where id > 2 order by id; select iif(@n < 10, 'last', 'all'), 't where id > 2 id'
go
declare @n int = 0; select @n = @n * 10 + id from t where v > 0 order by id; select iif(@n < 10, 'last', 'all'), 't where v > 0 id'
go
declare @n int = 0; select @n = @n * 10 + id from t where id > 2 order by id desc; select iif(@n < 10, 'last', 'all'), 't where id > 2 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from t where v > 0 order by id desc; select iif(@n < 10, 'last', 'all'), 't where v > 0 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from t where id > 2 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 't where id > 2 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from t where v > 0 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 't where v > 0 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from t where id > 2 order by s; select iif(@n < 10, 'last', 'all'), 't where id > 2 s'
go
declare @n int = 0; select @n = @n * 10 + id from t where v > 0 order by s; select iif(@n < 10, 'last', 'all'), 't where v > 0 s'
go
declare @n int = 0; select @n = @n * 10 + id from t where id > 2 order by g, id; select iif(@n < 10, 'last', 'all'), 't where id > 2 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from t where v > 0 order by g, id; select iif(@n < 10, 'last', 'all'), 't where v > 0 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where id > 2 order by id; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where id > 2 id'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where v > 0 id'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where id > 2 order by id desc; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where id > 2 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id desc; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where v > 0 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where id > 2 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where id > 2 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where v > 0 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where id > 2 order by s; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where id > 2 s'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by s; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where v > 0 s'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where id > 2 order by g, id; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where id > 2 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by g, id; select iif(@n < 10, 'last', 'all'), '(select id, v, s, g from t) q where v > 0 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where id > 2 order by id; select iif(@n < 10, 'last', 'all'), 'vd x where id > 2 id'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where v > 0 order by id; select iif(@n < 10, 'last', 'all'), 'vd x where v > 0 id'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where id > 2 order by id desc; select iif(@n < 10, 'last', 'all'), 'vd x where id > 2 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where v > 0 order by id desc; select iif(@n < 10, 'last', 'all'), 'vd x where v > 0 id desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where id > 2 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 'vd x where id > 2 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where v > 0 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 'vd x where v > 0 id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where id > 2 order by s; select iif(@n < 10, 'last', 'all'), 'vd x where id > 2 s'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where v > 0 order by s; select iif(@n < 10, 'last', 'all'), 'vd x where v > 0 s'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where id > 2 order by g, id; select iif(@n < 10, 'last', 'all'), 'vd x where id > 2 g, id'
go
declare @n int = 0; select @n = @n * 10 + id from vd x where v > 0 order by g, id; select iif(@n < 10, 'last', 'all'), 'vd x where v > 0 g, id'
go

-- ## variables 28
create table t(id int primary key, v int, s varchar(10), g int)
go
insert t values(3,30,'cc',1),(1,70,'a',2),(5,10,'eeeee',1),(2,50,'bbbbbbb',2)
go
create view vd as select id, v, s, g from t
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id + 1; select iif(@n < 10, 'last', 'all'), 'vd id + 1'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), 'vd id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id - 1 desc; select iif(@n < 10, 'last', 'all'), 'vd id - 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by id * 2 desc; select iif(@n < 10, 'last', 'all'), 'vd id * 2 desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by cast(id as bigint) desc; select iif(@n < 10, 'last', 'all'), 'vd cast(id as bigint) desc'
go
declare @n int = 0; select @n = @n * 10 + id from vd where v > 0 order by 1 + id; select iif(@n < 10, 'last', 'all'), 'vd 1 + id'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id + 1; select iif(@n < 10, 'last', 'all'), '(sel id + 1'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id + 1 desc; select iif(@n < 10, 'last', 'all'), '(sel id + 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id - 1 desc; select iif(@n < 10, 'last', 'all'), '(sel id - 1 desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by id * 2 desc; select iif(@n < 10, 'last', 'all'), '(sel id * 2 desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by cast(id as bigint) desc; select iif(@n < 10, 'last', 'all'), '(sel cast(id as bigint) desc'
go
declare @n int = 0; select @n = @n * 10 + id from (select id, v, s, g from t) q where v > 0 order by 1 + id; select iif(@n < 10, 'last', 'all'), '(sel 1 + id'
go

-- ## variables 29
create table t(id int primary key, v int, g int)
go
insert t values(1,70,2),(2,50,2),(3,30,1),(4,20,1),(5,10,1),(6,60,2),(7,5,1)
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by sum(v) * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by sum(v), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by sum(v) * 2'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by min(v), max(id)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by count(*) + 1, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by g, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by g * 2'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by g * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by sum(v) + 1, min(v) + 1'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by max(id), count(*), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by -sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by sum(v) * 2, sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by abs(sum(v)), min(id)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) by avg(v), g'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by sum(v) * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by sum(v), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'int min(v) by sum(v) * 2'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by min(v), max(id)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by count(*) + 1, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by g, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'int min(v) by g * 2'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by g * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'int min(v) by sum(v) + 1, min(v) + 1'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by max(id), count(*), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by -sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by sum(v) * 2, sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'int min(v) by abs(sum(v)), min(id)'
go
declare @n int = 0; select @n = @n + 1000000 + min(v) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'int min(v) by avg(v), g'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by sum(v) * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by sum(v), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'int max(id) by sum(v) * 2'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by min(v), max(id)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by count(*) + 1, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by g, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'int max(id) by g * 2'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by g * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'int max(id) by sum(v) + 1, min(v) + 1'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by max(id), count(*), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by -sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by sum(v) * 2, sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'int max(id) by abs(sum(v)), min(id)'
go
declare @n int = 0; select @n = @n + 1000000 + max(id) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'int max(id) by avg(v), g'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by sum(v) * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by sum(v), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'int count(*) by sum(v) * 2'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by min(v), max(id)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by count(*) + 1, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by g, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'int count(*) by g * 2'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by g * 2, min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'int count(*) by sum(v) + 1, min(v) + 1'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by max(id), count(*), min(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by -sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by sum(v) * 2, sum(v)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'int count(*) by abs(sum(v)), min(id)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'int count(*) by avg(v), g'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by sum(v) * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by sum(v), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by sum(v) * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by min(v), max(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by count(*) + 1, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by g, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by g * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by g * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by sum(v) + 1, min(v) + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by max(id), count(*), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by -sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by sum(v) * 2, sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by abs(sum(v)), min(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) by avg(v), g'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by sum(v) * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by sum(v), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by sum(v) * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by min(v), max(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by count(*) + 1, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by g, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by g * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by g * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by sum(v) + 1, min(v) + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by max(id), count(*), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by -sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by sum(v) * 2, sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by abs(sum(v)), min(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + min(v) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'bigint min(v) by avg(v), g'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by sum(v) * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by sum(v), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by sum(v) * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by min(v), max(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by count(*) + 1, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by g, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by g * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by g * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by sum(v) + 1, min(v) + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by max(id), count(*), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by -sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by sum(v) * 2, sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by abs(sum(v)), min(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + max(id) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'bigint max(id) by avg(v), g'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by sum(v) * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by sum(v), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by sum(v) * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by min(v), max(id); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by min(v), max(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by count(*) + 1, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by count(*) + 1, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by g, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by g, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by g * 2; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by g * 2'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by g * 2, min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by g * 2, min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) + 1, min(v) + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by sum(v) + 1, min(v) + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by max(id), count(*), min(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by max(id), count(*), min(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by -sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by -sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by sum(v) * 2, sum(v); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by sum(v) * 2, sum(v)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by abs(sum(v)), min(id); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by abs(sum(v)), min(id)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) from t group by g order by avg(v), g; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) by avg(v), g'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by sum(v) * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by sum(v) * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by sum(v), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by sum(v), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by sum(v) * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by sum(v) * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by min(v), max(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by min(v), max(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by count(*) + 1, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by count(*) + 1, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by g, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by g, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by g * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by g * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by g * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by g * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by sum(v) + 1, min(v) + 1; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by sum(v) + 1, min(v) + 1'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by max(id), count(*), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by max(id), count(*), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by -sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by -sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by sum(v) * 2, sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by sum(v) * 2, sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by abs(sum(v)), min(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by abs(sum(v)), min(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, sum(v), ',') from t group by g order by avg(v), g; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) sum(v) by avg(v), g'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by sum(v) * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by sum(v) * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by sum(v), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by sum(v), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by sum(v) * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by sum(v) * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by min(v), max(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by min(v), max(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by count(*) + 1, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by count(*) + 1, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by g, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by g, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by g * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by g * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by g * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by g * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by sum(v) + 1, min(v) + 1; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by sum(v) + 1, min(v) + 1'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by max(id), count(*), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by max(id), count(*), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by -sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by -sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by sum(v) * 2, sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by sum(v) * 2, sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by abs(sum(v)), min(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by abs(sum(v)), min(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, min(v), ',') from t group by g order by avg(v), g; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) min(v) by avg(v), g'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by sum(v) * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by sum(v) * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by sum(v), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by sum(v), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by sum(v) * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by sum(v) * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by min(v), max(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by min(v), max(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by count(*) + 1, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by count(*) + 1, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by g, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by g, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by g * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by g * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by g * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by g * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by sum(v) + 1, min(v) + 1; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by sum(v) + 1, min(v) + 1'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by max(id), count(*), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by max(id), count(*), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by -sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by -sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by sum(v) * 2, sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by sum(v) * 2, sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by abs(sum(v)), min(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by abs(sum(v)), min(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, max(id), ',') from t group by g order by avg(v), g; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) max(id) by avg(v), g'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by sum(v) * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by sum(v) * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by sum(v), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by sum(v), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by sum(v) * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by sum(v) * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by min(v), max(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by min(v), max(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by count(*) + 1, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by count(*) + 1, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by g, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by g, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by g * 2; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by g * 2'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by g * 2, min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by g * 2, min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by sum(v) + 1, min(v) + 1; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by sum(v) + 1, min(v) + 1'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by max(id), count(*), min(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by max(id), count(*), min(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by -sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by -sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by sum(v) * 2, sum(v); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by sum(v) * 2, sum(v)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by abs(sum(v)), min(id); select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by abs(sum(v)), min(id)'
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*), ',') from t group by g order by avg(v), g; select iif(len(replace(@s, ',', '')) = len(@s) - 1, 'last', 'all'), 'varchar(max) count(*) by avg(v), g'
go

-- ## variables 30
create table t(id int primary key, v int, g int, w smallint, b bigint, d decimal(9,2), s4 varchar(4), s6 varchar(6), s8 varchar(8), s12 varchar(12), s20 varchar(20), c6 char(6), n6 nvarchar(6), y tinyint)
go
insert t(id,v,g,w,b,d,s4,s6,s8,s12,s20,c6,n6,y) values(1,70,2,1,1,1,'d','d','d','d','d','d','d',1),(2,50,3,2,2,2,'c','c','c','c','c','c','c',2),(3,30,1,3,3,3,'b','b','b','b','b','b','b',3),(4,20,5,4,4,4,'e','e','e','e','e','e','e',4),(5,10,4,5,5,5,'a','a','a','a','a','a','a',5)
go
declare @n int = 0; select @n = @n + 1000 + v from t order by w + 1; select iif(@n < 2000, 'last', 'all'), 'int v where  by w + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by y + 1; select iif(@n < 2000, 'last', 'all'), 'int v where  by y + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by b + 1; select iif(@n < 2000, 'last', 'all'), 'int v where  by b + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by g + cast(1 as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where  by g + cast(1 as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by g * 1.5; select iif(@n < 2000, 'last', 'all'), 'int v where  by g * 1.5'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by d + 1; select iif(@n < 2000, 'last', 'all'), 'int v where  by d + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by d * 2; select iif(@n < 2000, 'last', 'all'), 'int v where  by d * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w as int) + 1; select iif(@n < 2000, 'last', 'all'), 'int v where  by cast(w as int) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where  by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by y * 2; select iif(@n < 2000, 'last', 'all'), 'int v where  by y * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by w * 2; select iif(@n < 2000, 'last', 'all'), 'int v where  by w * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w + 1 as int); select iif(@n < 2000, 'last', 'all'), 'int v where  by cast(w + 1 as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by 1 + w; select iif(@n < 2000, 'last', 'all'), 'int v where  by 1 + w'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by w - 1; select iif(@n < 2000, 'last', 'all'), 'int v where  by w - 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by w + cast(1 as smallint); select iif(@n < 2000, 'last', 'all'), 'int v where  by w + cast(1 as smallint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(g as decimal(12,2)); select iif(@n < 2000, 'last', 'all'), 'int v where  by cast(g as decimal(12,2))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(g as float); select iif(@n < 2000, 'last', 'all'), 'int v where  by cast(g as float)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by w; select iif(@n < 2000, 'last', 'all'), 'int v where  by w'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by y; select iif(@n < 2000, 'last', 'all'), 'int v where  by y'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v * 2; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v * 2'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v * 2; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1, g; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1, g; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by g, v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by g, v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by g, v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by g, v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by g, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by g, cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by g, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by g, cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v, cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v, cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1, v; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v + 1, v'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1, v; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v + 1, v'
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v, v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where id > 0 by v, v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by v, v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where id > 0 by v, v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v * 2; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v * 2'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v * 2; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v + 1, g; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v + 1, g; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by g, v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by g, v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by g, v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by g, v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by g, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by g, cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by g, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by g, cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v, cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v, cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v + 1, v; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v + 1, v'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v + 1, v; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v + 1, v'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v, v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where v > 0 by v, v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by v, v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where v > 0 by v, v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v * 2; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v * 2'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v * 2; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v + 1, g; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v + 1, g; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by g, v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by g, v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by g, v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by g, v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by g, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by g, cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by g, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by g, cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v, cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v, cast(v as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v, cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v + 1, v; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v + 1, v'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v + 1, v; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v + 1, v'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by v, v + 1; select iif(@n < 2000, 'last', 'all'), 'int v where g > 0 by v, v + 1'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by v, v + 1; select iif(@n < 2000, 'last', 'all'), 'bigint v where g > 0 by v, v + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where s4 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where s4 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s4 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s4 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s4 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s4 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s4 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s4 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s4 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s4 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where s6 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where s6 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s6 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s6 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s6 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s6 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s6 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s6 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s6 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s6 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where s8 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where s8 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s8 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s8 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s8 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s8 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s8 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s8 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s8 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s8 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where s12 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where s12 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s12 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s12 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s12 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s12 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s12 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s12 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s12 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s12 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where s20 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where s20 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s20 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s20 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where s20 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s20 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s20 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s20 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where s20 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where s20 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where c6 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where c6 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where c6 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where c6 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where c6 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where c6 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where c6 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where c6 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where c6 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where c6 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by g; select iif(@n < 2000, 'last', 'all'), 'int v where n6 > char(32) by g'
go
declare @n int = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by cast(w as int); select iif(@n < 2000, 'last', 'all'), 'int v where n6 > char(32) by cast(w as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where n6 > char(32) by cast(g as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where n6 > char(32) by cast(w as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'int v where n6 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where n6 > char(32) by cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by 1 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where n6 > char(32) by 1 + g, cast(g as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by 1 + w, 2 + w, cast(w as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where n6 > char(32) by 1 + w, 2 + w, cast(w as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where n6 > char(32) order by 1 + g, 2 + g, 3 + g, cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'bigint v where n6 > char(32) by 1 + g, 2 + g, 3 + g, cast(g as bigint)'
go

-- ## variables 31
create table t(id int primary key, v int, g int, gn int not null, w smallint, b bigint, y tinyint, d decimal(9,2), m money, sm smallmoney, f float, r real, dt datetime, d2 datetime2, da date, ti time, sd smalldatetime, s varchar(10), n nvarchar(10), c char(5), bi bit, u uniqueidentifier, vb varbinary(8))
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + 1 + 1; select iif(@n < 2000, 'last', 'all'), 'g + 1 + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by (g + 1) * 2; select iif(@n < 2000, 'last', 'all'), '(g + 1) * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 2 + 1; select iif(@n < 2000, 'last', 'all'), 'g * 2 + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 2 * g - 1; select iif(@n < 2000, 'last', 'all'), '2 * g - 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g + 1 as bigint); select iif(@n < 2000, 'last', 'all'), 'cast(g + 1 as bigint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as bigint) + 1; select iif(@n < 2000, 'last', 'all'), 'cast(g as bigint) + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by -g; select iif(@n < 2000, 'last', 'all'), '-g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * -2; select iif(@n < 2000, 'last', 'all'), 'g * -2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g / 2; select iif(@n < 2000, 'last', 'all'), 'g / 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g % 2; select iif(@n < 2000, 'last', 'all'), 'g % 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 10 - g; select iif(@n < 2000, 'last', 'all'), '10 - g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + @x; select iif(@n < 2000, 'last', 'all'), 'g + @x'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * @x; select iif(@n < 2000, 'last', 'all'), 'g * @x'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b + 1; select iif(@n < 2000, 'last', 'all'), 'b + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b * 2; select iif(@n < 2000, 'last', 'all'), 'b * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b + cast(1 as bigint); select iif(@n < 2000, 'last', 'all'), 'b + cast(1 as bigint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f + 1; select iif(@n < 2000, 'last', 'all'), 'f + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f * 2; select iif(@n < 2000, 'last', 'all'), 'f * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f + 1.5; select iif(@n < 2000, 'last', 'all'), 'f + 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f * 1.5e0; select iif(@n < 2000, 'last', 'all'), 'f * 1.5e0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by r + 1; select iif(@n < 2000, 'last', 'all'), 'r + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by r + cast(1 as real); select iif(@n < 2000, 'last', 'all'), 'r + cast(1 as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m + 1; select iif(@n < 2000, 'last', 'all'), 'm + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m * 2; select iif(@n < 2000, 'last', 'all'), 'm * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m + 1.5; select iif(@n < 2000, 'last', 'all'), 'm + 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by sm + 1; select iif(@n < 2000, 'last', 'all'), 'sm + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d + 1.5; select iif(@n < 2000, 'last', 'all'), 'd + 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d * 1.5; select iif(@n < 2000, 'last', 'all'), 'd * 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d + cast(1 as decimal(9,2)); select iif(@n < 2000, 'last', 'all'), 'd + cast(1 as decimal(9,2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d - 1; select iif(@n < 2000, 'last', 'all'), 'd - 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + cast(1 as smallint); select iif(@n < 2000, 'last', 'all'), 'g + cast(1 as smallint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + cast(1 as tinyint); select iif(@n < 2000, 'last', 'all'), 'g + cast(1 as tinyint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + y; select iif(@n < 2000, 'last', 'all'), 'g + y'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dt + 1; select iif(@n < 2000, 'last', 'all'), 'dt + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dateadd(day, 1, dt); select iif(@n < 2000, 'last', 'all'), 'dateadd(day, 1, dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as date); select iif(@n < 2000, 'last', 'all'), 'cast(dt as date)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(date, dt); select iif(@n < 2000, 'last', 'all'), 'convert(date, dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(dt as datetime2)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as date); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as date)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(da as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(da as datetime2)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sd as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(sd as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as smalldatetime); select iif(@n < 2000, 'last', 'all'), 'cast(dt as smalldatetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as time); select iif(@n < 2000, 'last', 'all'), 'cast(dt as time)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by year(dt); select iif(@n < 2000, 'last', 'all'), 'year(dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(v as smallint); select iif(@n < 2000, 'last', 'all'), 'cast(v as smallint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as tinyint); select iif(@n < 2000, 'last', 'all'), 'cast(g as tinyint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as int); select iif(@n < 2000, 'last', 'all'), 'cast(b as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as int); select iif(@n < 2000, 'last', 'all'), 'cast(d as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as decimal(12,2)); select iif(@n < 2000, 'last', 'all'), 'cast(d as decimal(12,2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as decimal(12,4)); select iif(@n < 2000, 'last', 'all'), 'cast(d as decimal(12,4))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as decimal(9,1)); select iif(@n < 2000, 'last', 'all'), 'cast(d as decimal(9,1))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as float); select iif(@n < 2000, 'last', 'all'), 'cast(d as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as money); select iif(@n < 2000, 'last', 'all'), 'cast(d as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(m as decimal(19,4)); select iif(@n < 2000, 'last', 'all'), 'cast(m as decimal(19,4))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(m as float); select iif(@n < 2000, 'last', 'all'), 'cast(m as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(m as int); select iif(@n < 2000, 'last', 'all'), 'cast(m as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sm as money); select iif(@n < 2000, 'last', 'all'), 'cast(sm as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(f as real); select iif(@n < 2000, 'last', 'all'), 'cast(f as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(f as int); select iif(@n < 2000, 'last', 'all'), 'cast(f as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(f as decimal(12,2)); select iif(@n < 2000, 'last', 'all'), 'cast(f as decimal(12,2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(r as float); select iif(@n < 2000, 'last', 'all'), 'cast(r as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as money); select iif(@n < 2000, 'last', 'all'), 'cast(g as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(g as smallmoney)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as real); select iif(@n < 2000, 'last', 'all'), 'cast(g as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as float); select iif(@n < 2000, 'last', 'all'), 'cast(g as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as decimal(5,2)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(5,2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as decimal(12,0)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(12,0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as numeric(18,2)); select iif(@n < 2000, 'last', 'all'), 'cast(g as numeric(18,2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as varchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(g as varchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as float); select iif(@n < 2000, 'last', 'all'), 'cast(b as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as decimal(19,0)); select iif(@n < 2000, 'last', 'all'), 'cast(b as decimal(19,0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(y as int); select iif(@n < 2000, 'last', 'all'), 'cast(y as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(y as smallint); select iif(@n < 2000, 'last', 'all'), 'cast(y as smallint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(y as decimal(5,0)); select iif(@n < 2000, 'last', 'all'), 'cast(y as decimal(5,0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(bi as int); select iif(@n < 2000, 'last', 'all'), 'cast(bi as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(bi as bigint); select iif(@n < 2000, 'last', 'all'), 'cast(bi as bigint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as varchar(20)); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(20))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as varchar(5)); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(5))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as varchar(max)); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(max))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as nvarchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(s as nvarchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(n as varchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(n as varchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(n as nvarchar(20)); select iif(@n < 2000, 'last', 'all'), 'cast(n as nvarchar(20))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(c as varchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(c as varchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(c as char(10)); select iif(@n < 2000, 'last', 'all'), 'cast(c as char(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as char(10)); select iif(@n < 2000, 'last', 'all'), 'cast(s as char(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by s + 'x'; select iif(@n < 2000, 'last', 'all'), 's + 'x''
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 'x' + s; select iif(@n < 2000, 'last', 'all'), ''x' + s'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by s collate Latin1_General_BIN; select iif(@n < 2000, 'last', 'all'), 's collate Latin1_General_BIN'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as varchar(30)); select iif(@n < 2000, 'last', 'all'), 'cast(dt as varchar(30))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(u as varchar(36)); select iif(@n < 2000, 'last', 'all'), 'cast(u as varchar(36))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(vb as varbinary(20)); select iif(@n < 2000, 'last', 'all'), 'cast(vb as varbinary(20))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(vb as int); select iif(@n < 2000, 'last', 'all'), 'cast(vb as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by round(d, 0); select iif(@n < 2000, 'last', 'all'), 'round(d, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by abs(g); select iif(@n < 2000, 'last', 'all'), 'abs(g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'isnull(g, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'coalesce(g, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(gn, 0); select iif(@n < 2000, 'last', 'all'), 'isnull(gn, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by coalesce(gn, 0); select iif(@n < 2000, 'last', 'all'), 'coalesce(gn, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by (g); select iif(@n < 2000, 'last', 'all'), '(g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by +g; select iif(@n < 2000, 'last', 'all'), '+g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by floor(d); select iif(@n < 2000, 'last', 'all'), 'floor(d)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as sql_variant); select iif(@n < 2000, 'last', 'all'), 'cast(g as sql_variant)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by try_cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'try_cast(g as bigint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(bigint, g); select iif(@n < 2000, 'last', 'all'), 'convert(bigint, g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(decimal(18,2), g); select iif(@n < 2000, 'last', 'all'), 'convert(decimal(18,2), g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by iif(1 = 1, g, 0); select iif(@n < 2000, 'last', 'all'), 'iif(1 = 1, g, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(gn, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'isnull(gn, 0) + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by gn + 1; select iif(@n < 2000, 'last', 'all'), 'gn + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + 0; select iif(@n < 2000, 'last', 'all'), 'g + 0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 1; select iif(@n < 2000, 'last', 'all'), 'g * 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 0; select iif(@n < 2000, 'last', 'all'), 'g * 0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as int); select iif(@n < 2000, 'last', 'all'), 'cast(g as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(cast(g as bigint) as decimal(19,0)); select iif(@n < 2000, 'last', 'all'), 'cast(cast(g as bigint) as decimal(19,0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(cast(g as float) as int); select iif(@n < 2000, 'last', 'all'), 'cast(cast(g as float) as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by ~g; select iif(@n < 2000, 'last', 'all'), '~g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g & 7; select iif(@n < 2000, 'last', 'all'), 'g & 7'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g ^ 0; select iif(@n < 2000, 'last', 'all'), 'g ^ 0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by datediff(day, 0, dt); select iif(@n < 2000, 'last', 'all'), 'datediff(day, 0, dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(ti as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(ti as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(ti as time(0)); select iif(@n < 2000, 'last', 'all'), 'cast(ti as time(0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(ti as time(7)); select iif(@n < 2000, 'last', 'all'), 'cast(ti as time(7))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as datetime2(3)); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as datetime2(3))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as datetimeoffset); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as datetimeoffset)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as datetimeoffset); select iif(@n < 2000, 'last', 'all'), 'cast(da as datetimeoffset)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dt - 1; select iif(@n < 2000, 'last', 'all'), 'dt - 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dt + 0.5; select iif(@n < 2000, 'last', 'all'), 'dt + 0.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by w * w; select iif(@n < 2000, 'last', 'all'), 'w * w'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(w as decimal(9,2)) + 1; select iif(@n < 2000, 'last', 'all'), 'cast(w as decimal(9,2)) + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + 1.0; select iif(@n < 2000, 'last', 'all'), 'g + 1.0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g - 1.0; select iif(@n < 2000, 'last', 'all'), 'g - 1.0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 2.0; select iif(@n < 2000, 'last', 'all'), 'g * 2.0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(1 as bigint) * g; select iif(@n < 2000, 'last', 'all'), 'cast(1 as bigint) * g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b - g; select iif(@n < 2000, 'last', 'all'), 'b - g'
go

-- ## variables 32
create table t(id int primary key, v int, y tinyint, w smallint, g int, b bigint, bi bit, d5 decimal(5,0), d9 decimal(9,2), sm smallmoney, m money, r real, f float, sd smalldatetime, da date, d23 datetime2(3), d27 datetime2, t3 time(3), dto3 datetimeoffset(3), nc nchar(5), n nvarchar(10), b4 binary(4), vb varbinary(8), sw varchar(10) collate Latin1_General_CI_AS, s varchar(10), nm nvarchar(max), sm2 varchar(max))
go
insert t select value, value * 10, k, k, k, k, value % 2, k, k, k, k, k, k, dateadd(day, k, '20200101'), dateadd(day, k, '20200101'), dateadd(day, k, '20200101'), dateadd(day, k, '20200101'), dateadd(minute, k, 0), dateadd(day, k, '20200101'), char(97 + k), char(97 + k), cast(k as binary(4)), cast(k as binary(4)), char(97 + k), char(97 + k), char(97 + k), char(97 + k) from generate_series(1, 6) cross apply (select value * 3 % 7 + 1 as k) q
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sm as float); select iif(@n < 2000, 'last', 'all'), 'cast(sm as float)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(y as real); select iif(@n < 2000, 'last', 'all'), 'cast(y as real)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w as real); select iif(@n < 2000, 'last', 'all'), 'cast(w as real)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(y as float); select iif(@n < 2000, 'last', 'all'), 'cast(y as float)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w as float); select iif(@n < 2000, 'last', 'all'), 'cast(w as float)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(bi as float); select iif(@n < 2000, 'last', 'all'), 'cast(bi as float)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(bi as decimal(1,0)); select iif(@n < 2000, 'last', 'all'), 'cast(bi as decimal(1,0))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d5 as float); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as float)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d5 as real); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as real)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d9 as decimal(9,2)); select iif(@n < 2000, 'last', 'all'), 'cast(d9 as decimal(9,2))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d9 as decimal(38,10)); select iif(@n < 2000, 'last', 'all'), 'cast(d9 as decimal(38,10))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d9 as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(d9 as smallmoney)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d5 as int); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as int)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d5 as bigint); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sd as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(sd as datetime2)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sd as datetimeoffset); select iif(@n < 2000, 'last', 'all'), 'cast(sd as datetimeoffset)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sd as date); select iif(@n < 2000, 'last', 'all'), 'cast(sd as date)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(da as smalldatetime); select iif(@n < 2000, 'last', 'all'), 'cast(da as smalldatetime)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d23 as datetime2(7)); select iif(@n < 2000, 'last', 'all'), 'cast(d23 as datetime2(7))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d23 as datetime2(3)); select iif(@n < 2000, 'last', 'all'), 'cast(d23 as datetime2(3))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d23 as datetimeoffset(7)); select iif(@n < 2000, 'last', 'all'), 'cast(d23 as datetimeoffset(7))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(d23 as datetimeoffset(1)); select iif(@n < 2000, 'last', 'all'), 'cast(d23 as datetimeoffset(1))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(t3 as time(7)); select iif(@n < 2000, 'last', 'all'), 'cast(t3 as time(7))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(dto3 as datetimeoffset(7)); select iif(@n < 2000, 'last', 'all'), 'cast(dto3 as datetimeoffset(7))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(dto3 as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(dto3 as datetime2)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(nc as nvarchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(nc as nvarchar(10))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(nc as nvarchar(3)); select iif(@n < 2000, 'last', 'all'), 'cast(nc as nvarchar(3))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(b4 as varbinary(8)); select iif(@n < 2000, 'last', 'all'), 'cast(b4 as varbinary(8))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(vb as binary(8)); select iif(@n < 2000, 'last', 'all'), 'cast(vb as binary(8))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(vb as varbinary(4)); select iif(@n < 2000, 'last', 'all'), 'cast(vb as varbinary(4))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sw as nvarchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(sw as nvarchar(10))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sw as varchar(20)); select iif(@n < 2000, 'last', 'all'), 'cast(sw as varchar(20))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(s as varchar(20)) collate Latin1_General_CI_AS; select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(20)) collate Latin1_General_CI_AS'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(s as varchar); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(n as nvarchar(max)); select iif(@n < 2000, 'last', 'all'), 'cast(n as nvarchar(max))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(sm as decimal(10,4)); select iif(@n < 2000, 'last', 'all'), 'cast(sm as decimal(10,4))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(m as decimal(19,2)); select iif(@n < 2000, 'last', 'all'), 'cast(m as decimal(19,2))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(m as decimal(20,4)); select iif(@n < 2000, 'last', 'all'), 'cast(m as decimal(20,4))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(y as money); select iif(@n < 2000, 'last', 'all'), 'cast(y as money)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(y as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(y as smallmoney)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(w as smallmoney)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(w as money); select iif(@n < 2000, 'last', 'all'), 'cast(w as money)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(b as money); select iif(@n < 2000, 'last', 'all'), 'cast(b as money)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(b as decimal(18,0)); select iif(@n < 2000, 'last', 'all'), 'cast(b as decimal(18,0))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(g as decimal(9,0)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(9,0))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(g as decimal(10,0)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(10,0))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(g as decimal(11,2)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(11,2))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(b as varchar(20)); select iif(@n < 2000, 'last', 'all'), 'cast(b as varchar(20))'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(bi as tinyint); select iif(@n < 2000, 'last', 'all'), 'cast(bi as tinyint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by m * 1; select iif(@n < 2000, 'last', 'all'), 'm * 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by sm * 2; select iif(@n < 2000, 'last', 'all'), 'sm * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by sm - 1; select iif(@n < 2000, 'last', 'all'), 'sm - 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by m - 1; select iif(@n < 2000, 'last', 'all'), 'm - 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by w + cast(1 as tinyint); select iif(@n < 2000, 'last', 'all'), 'w + cast(1 as tinyint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by r + 1.5e0; select iif(@n < 2000, 'last', 'all'), 'r + 1.5e0'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by r * 2; select iif(@n < 2000, 'last', 'all'), 'r * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by f - 1; select iif(@n < 2000, 'last', 'all'), 'f - 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by sd + 1; select iif(@n < 2000, 'last', 'all'), 'sd + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by d9 * 2; select iif(@n < 2000, 'last', 'all'), 'd9 * 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by d9 * 10.5; select iif(@n < 2000, 'last', 'all'), 'd9 * 10.5'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by d9 / 2; select iif(@n < 2000, 'last', 'all'), 'd9 / 2'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by 2 + d9; select iif(@n < 2000, 'last', 'all'), '2 + d9'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by b * 2.0; select iif(@n < 2000, 'last', 'all'), 'b * 2.0'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by b + 1.0; select iif(@n < 2000, 'last', 'all'), 'b + 1.0'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by y + cast(1 as tinyint); select iif(@n < 2000, 'last', 'all'), 'y + cast(1 as tinyint)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by max(g) over (); select iif(@n < 2000, 'last', 'all'), 'max(g) over ()'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by g + $1; select iif(@n < 2000, 'last', 'all'), 'g + $1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by m + $1; select iif(@n < 2000, 'last', 'all'), 'm + $1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by d9 + $1; select iif(@n < 2000, 'last', 'all'), 'd9 + $1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by m + cast(1 as smallmoney); select iif(@n < 2000, 'last', 'all'), 'm + cast(1 as smallmoney)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by convert(varchar(20), s); select iif(@n < 2000, 'last', 'all'), 'convert(varchar(20), s)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by convert(datetime2, da); select iif(@n < 2000, 'last', 'all'), 'convert(datetime2, da)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by try_convert(bigint, g); select iif(@n < 2000, 'last', 'all'), 'try_convert(bigint, g)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by cast(g as bigint) * 1; select iif(@n < 2000, 'last', 'all'), 'cast(g as bigint) * 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by isnull(cast(g as bigint), 0); select iif(@n < 2000, 'last', 'all'), 'isnull(cast(g as bigint), 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t order by r + g * 0; select iif(@n < 2000, 'last', 'all'), 'r + g * 0'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by sum(v) + 1; select iif(@n < 2000, 'last', 'all'), 'G sum(v) + 1'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by sum(v) * 2; select iif(@n < 2000, 'last', 'all'), 'G sum(v) * 2'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by sum(v) * 1.5; select iif(@n < 2000, 'last', 'all'), 'G sum(v) * 1.5'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by sum(v) + 1 + 1; select iif(@n < 2000, 'last', 'all'), 'G sum(v) + 1 + 1'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by cast(sum(v) as bigint); select iif(@n < 2000, 'last', 'all'), 'G cast(sum(v) as bigint)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by cast(sum(v) as float); select iif(@n < 2000, 'last', 'all'), 'G cast(sum(v) as float)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by cast(sum(v) as varchar(20)); select iif(@n < 2000, 'last', 'all'), 'G cast(sum(v) as varchar(20))'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by cast(sum(v) as smallint); select iif(@n < 2000, 'last', 'all'), 'G cast(sum(v) as smallint)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by avg(b) + 1; select iif(@n < 2000, 'last', 'all'), 'G avg(b) + 1'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by max(da); select iif(@n < 2000, 'last', 'all'), 'G max(da)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by cast(max(da) as datetime2); select iif(@n < 2000, 'last', 'all'), 'G cast(max(da) as datetime2)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by cast(max(da) as datetime); select iif(@n < 2000, 'last', 'all'), 'G cast(max(da) as datetime)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by sum(m) * 2; select iif(@n < 2000, 'last', 'all'), 'G sum(m) * 2'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by -sum(v); select iif(@n < 2000, 'last', 'all'), 'G -sum(v)'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by y % 3 + 1; select iif(@n < 2000, 'last', 'all'), 'G y % 3 + 1'
go
declare @n int = 0; select @n = @n + 1000 + min(id) from t group by y % 3 order by count(*) + 1.0; select iif(@n < 2000, 'last', 'all'), 'G count(*) + 1.0'
go

-- ## variables 33
create table t6(id int primary key, v int, g int, k int, s varchar(20), nl int)
go
insert t6 select value, value, value * 7 % 7 , value * 3 % 7, concat('n', value * 3 % 6), nullif(value, 1) from generate_series(1, 6)
go
update statistics t6
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by v|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 1 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by v|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 2 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by v|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 3 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by v|3'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 4 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by v|4'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 5 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by v|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where g > 0 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where g by g|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where g > 1 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where g by g|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where g > 2 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where g by g|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where g > 3 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where g by g|3'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where g > 4 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where g by g|4'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where g > 5 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where g by g|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 0 order by k; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by k|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 1 order by k; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by k|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 2 order by k; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by k|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 3 order by k; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by k|3'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 4 order by k; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by k|4'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 5 order by k; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v where v by k|5'
go
declare @n int = 0; select @n = @n + 100000 + v from t6 where v > 0 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T6|int v where v by cast(k as bigint)|0'
go
declare @n int = 0; select @n = @n + 100000 + v from t6 where v > 1 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T6|int v where v by cast(k as bigint)|1'
go
declare @n int = 0; select @n = @n + 100000 + v from t6 where v > 2 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T6|int v where v by cast(k as bigint)|2'
go
declare @n int = 0; select @n = @n + 100000 + v from t6 where v > 3 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T6|int v where v by cast(k as bigint)|3'
go
declare @n int = 0; select @n = @n + 100000 + v from t6 where v > 4 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T6|int v where v by cast(k as bigint)|4'
go
declare @n int = 0; select @n = @n + 100000 + v from t6 where v > 5 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T6|int v where v by cast(k as bigint)|5'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t6 where v > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|decimal(38,2) cast(v as decimal(38,2)) where v by v|0'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t6 where v > 1 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|decimal(38,2) cast(v as decimal(38,2)) where v by v|1'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t6 where v > 2 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|decimal(38,2) cast(v as decimal(38,2)) where v by v|2'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t6 where v > 3 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|decimal(38,2) cast(v as decimal(38,2)) where v by v|3'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t6 where v > 4 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|decimal(38,2) cast(v as decimal(38,2)) where v by v|4'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t6 where v > 5 order by v; select iif(@n < 200000, 'last', 'all'), 'T6|decimal(38,2) cast(v as decimal(38,2)) where v by v|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t6 where v > 0 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v + g where v by g|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t6 where v > 1 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v + g where v by g|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t6 where v > 2 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v + g where v by g|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t6 where v > 3 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v + g where v by g|3'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t6 where v > 4 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v + g where v by g|4'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t6 where v > 5 order by g; select iif(@n < 200000, 'last', 'all'), 'T6|bigint v + g where v by g|5'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t6 where g > 0 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T6|varchar(8000) S where g by s|0'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t6 where g > 1 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T6|varchar(8000) S where g by s|1'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t6 where g > 2 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T6|varchar(8000) S where g by s|2'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t6 where g > 3 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T6|varchar(8000) S where g by s|3'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t6 where g > 4 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T6|varchar(8000) S where g by s|4'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t6 where g > 5 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T6|varchar(8000) S where g by s|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where nl is not null order by v; select iif(@n < 200000, 'last', 'all'), 'W6|nl is not null|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where s like 'n%' order by v; select iif(@n < 200000, 'last', 'all'), 'W6|s like 'n%'|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v <> 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v <> 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v <> 1 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v <> 1|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v in (1,2,3,4,5,6) order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v in (1,2,3,4,5,6)|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where s <> '' order by v; select iif(@n < 200000, 'last', 'all'), 'W6|s <> ''|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v between 1 and 5000 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v between 1 and 5000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v + 0 > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v + 0 > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v % 1 = 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v % 1 = 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v < 100000 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v < 100000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v <= 6 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v <= 6|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v < 6 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v < 6|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where abs(v) > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|abs(v) > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where len(s) > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|len(s) > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where s like '%n%' order by v; select iif(@n < 200000, 'last', 'all'), 'W6|s like '%n%'|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 0 or g > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v > 0 or g > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v > 0 and g > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v > 0 and g > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where v >= 1 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|v >= 1|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t6 where isnull(nl,0) >= 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W6|isnull(nl,0) >= 0|0'
go
create table t100(id int primary key, v int, g int, k int, s varchar(20), nl int)
go
insert t100 select value, value, value * 7 % 101 , value * 3 % 101, concat('n', value * 3 % 100), nullif(value, 1) from generate_series(1, 100)
go
update statistics t100
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 1 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 2 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 5 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 20 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 50 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|50'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 90 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by v|90'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 0 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 1 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 2 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 5 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 20 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 50 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|50'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where g > 90 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where g by g|90'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 0 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 1 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 2 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 5 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 20 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 50 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|50'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 90 order by k; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v where v by k|90'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 0 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|0'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 1 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|1'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 2 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|2'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 5 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|5'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 20 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|20'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 50 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|50'
go
declare @n int = 0; select @n = @n + 100000 + v from t100 where v > 90 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T100|int v where v by cast(k as bigint)|90'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|0'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 1 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|1'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 2 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|2'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 5 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|5'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 20 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|20'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 50 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|50'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t100 where v > 90 order by v; select iif(@n < 200000, 'last', 'all'), 'T100|decimal(38,2) cast(v as decimal(38,2)) where v by v|90'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 0 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 1 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 2 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 5 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 20 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 50 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|50'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t100 where v > 90 order by g; select iif(@n < 200000, 'last', 'all'), 'T100|bigint v + g where v by g|90'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 0 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|0'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 1 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|1'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 2 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|2'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 5 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|5'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 20 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|20'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 50 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|50'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t100 where g > 90 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T100|varchar(8000) S where g by s|90'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where nl is not null order by v; select iif(@n < 200000, 'last', 'all'), 'W100|nl is not null|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where s like 'n%' order by v; select iif(@n < 200000, 'last', 'all'), 'W100|s like 'n%'|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v <> 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v <> 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v <> 1 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v <> 1|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v in (1,2,3,4,5,6) order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v in (1,2,3,4,5,6)|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where s <> '' order by v; select iif(@n < 200000, 'last', 'all'), 'W100|s <> ''|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v between 1 and 5000 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v between 1 and 5000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v + 0 > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v + 0 > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v % 1 = 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v % 1 = 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v < 100000 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v < 100000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v <= 100 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v <= 100|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v < 100 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v < 100|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where abs(v) > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|abs(v) > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where len(s) > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|len(s) > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where s like '%n%' order by v; select iif(@n < 200000, 'last', 'all'), 'W100|s like '%n%'|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 0 or g > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v > 0 or g > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v > 0 and g > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v > 0 and g > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where v >= 1 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|v >= 1|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t100 where isnull(nl,0) >= 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W100|isnull(nl,0) >= 0|0'
go
create table t2000(id int primary key, v int, g int, k int, s varchar(20), nl int)
go
insert t2000 select value, value, value * 7 % 2001 , value * 3 % 2001, concat('n', value * 3 % 2000), nullif(value, 1) from generate_series(1, 2000)
go
update statistics t2000
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 1 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 2 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 5 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 10 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|10'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 20 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 100 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|100'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 1000 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|1000'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 1900 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by v|1900'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 0 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 1 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 2 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 5 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 10 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|10'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 20 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 100 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|100'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 1000 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|1000'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where g > 1900 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where g by g|1900'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 0 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 1 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 2 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 5 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 10 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|10'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 20 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 100 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|100'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 1000 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|1000'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 1900 order by k; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v where v by k|1900'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 0 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|0'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 1 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|1'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 2 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|2'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 5 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|5'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 10 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|10'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 20 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|20'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 100 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|100'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 1000 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|1000'
go
declare @n int = 0; select @n = @n + 100000 + v from t2000 where v > 1900 order by cast(k as bigint); select iif(@n < 200000, 'last', 'all'), 'T2000|int v where v by cast(k as bigint)|1900'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|0'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 1 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|1'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 2 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|2'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 5 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|5'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 10 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|10'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 20 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|20'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 100 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|100'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 1000 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|1000'
go
declare @n decimal(38,2) = 0; select @n = @n + 100000 + cast(v as decimal(38,2)) from t2000 where v > 1900 order by v; select iif(@n < 200000, 'last', 'all'), 'T2000|decimal(38,2) cast(v as decimal(38,2)) where v by v|1900'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 0 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 1 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|1'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 2 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|2'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 5 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|5'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 10 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|10'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 20 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|20'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 100 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|100'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 1000 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|1000'
go
declare @n bigint = 0; select @n = @n + 100000 + v + g from t2000 where v > 1900 order by g; select iif(@n < 200000, 'last', 'all'), 'T2000|bigint v + g where v by g|1900'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 0 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|0'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 1 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|1'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 2 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|2'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 5 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|5'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 10 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|10'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 20 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|20'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 100 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|100'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 1000 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|1000'
go
declare @n varchar(8000) = ''; select @n = @n + replace(s, 'n', ',') from t2000 where g > 1900 order by s; select iif(len(@n) - len(replace(@n, ',', '')) <= 1, 'last', 'all'), 'T2000|varchar(8000) S where g by s|1900'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where nl is not null order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|nl is not null|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where s like 'n%' order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|s like 'n%'|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v <> 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v <> 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v <> 1 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v <> 1|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v in (1,2,3,4,5,6) order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v in (1,2,3,4,5,6)|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where s <> '' order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|s <> ''|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v between 1 and 5000 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v between 1 and 5000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v + 0 > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v + 0 > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v % 1 = 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v % 1 = 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v < 100000 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v < 100000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v <= 2000 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v <= 2000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v < 2000 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v < 2000|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where abs(v) > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|abs(v) > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where len(s) > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|len(s) > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where s like '%n%' order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|s like '%n%'|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 0 or g > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v > 0 or g > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v > 0 and g > 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v > 0 and g > 0|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where v >= 1 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|v >= 1|0'
go
declare @n bigint = 0; select @n = @n + 100000 + v from t2000 where isnull(nl,0) >= 0 order by v; select iif(@n < 200000, 'last', 'all'), 'W2000|isnull(nl,0) >= 0|0'
go

-- ## variables 34
create table t(id int primary key, v int, g int, s varchar(10))
go
insert t select value, value * 3 % 7 + 1, value % 5 + 1, char(97 + value % 5) from generate_series(1, 11)
go
insert t values (12, 3, null, 'z')
go
declare @n int = 0; select @n = @n + 1000 + v from t  order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v /  / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t  order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v /  / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t  order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v /  / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t  order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v /  / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t  order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v /  / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t  order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v /  / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t  order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v /  / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t  order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v /  / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t  order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v /  / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t  order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v /  / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g is not null order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g is not null / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g is not null order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g is not null / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g is not null order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g is not null / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g is not null order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g is not null / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g is not null order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g is not null / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g is not null order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g is not null / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g is not null order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g is not null / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g is not null order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g is not null / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g is not null order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g is not null / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g is not null order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g is not null / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g = g order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g = g / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g = g order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g = g / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g = g order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g = g / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g = g order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g = g / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g = g order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g = g / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g = g order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g = g / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g = g order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g = g / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g = g order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g = g / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g = g order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g = g / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g = g order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g = g / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 or g is null / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 or g is null / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 or g is null / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 or g is null / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 or g is null / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 or g is null / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 or g is null / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 or g is null / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 or g is null / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 or g is null order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 or g is null / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 and v > 0 / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 and v > 0 / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 and v > 0 / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 and v > 0 / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 and v > 0 / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 and v > 0 / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 and v > 0 / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 and v > 0 / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g > 0 and v > 0 / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g > 0 and v > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g > 0 and v > 0 / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / v > 0 / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where v > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / v > 0 / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / v > 0 / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where v > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / v > 0 / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / v > 0 / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where v > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / v > 0 / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / v > 0 / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where v > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / v > 0 / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / v > 0 / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where v > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / v > 0 / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g in (1, 2, 3, 4, 5) / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g in (1, 2, 3, 4, 5) / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g in (1, 2, 3, 4, 5) / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g in (1, 2, 3, 4, 5) / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g in (1, 2, 3, 4, 5) / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g in (1, 2, 3, 4, 5) / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g in (1, 2, 3, 4, 5) / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g in (1, 2, 3, 4, 5) / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g in (1, 2, 3, 4, 5) / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g in (1, 2, 3, 4, 5) order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g in (1, 2, 3, 4, 5) / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g <> 9 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g <> 9 / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g <> 9 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g <> 9 / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g <> 9 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g <> 9 / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g <> 9 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g <> 9 / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g <> 9 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g <> 9 / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g <> 9 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g <> 9 / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g <> 9 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g <> 9 / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g <> 9 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g <> 9 / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g <> 9 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g <> 9 / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g <> 9 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g <> 9 / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g like '%' order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g like % / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g like '%' order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g like % / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g like '%' order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / g like % / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g like '%' order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / g like % / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g like '%' order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / g like % / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g like '%' order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / g like % / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g like '%' order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / g like % / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g like '%' order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / g like % / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where g like '%' order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / g like % / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where g like '%' order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / g like % / case when g is null then 0 else g end'
go
declare @n int = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / isnull(g, 0) > 0 / isnull(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / isnull(g, 0) > 0 / isnull(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'int / v / isnull(g, 0) > 0 / coalesce(g, 0)'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by coalesce(g, 0); select iif(@n < 2000, 'last', 'all'), 'dec / v / isnull(g, 0) > 0 / coalesce(g, 0)'
go
declare @n int = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'int / v / isnull(g, 0) > 0 / isnull(g, 0) + 1'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by isnull(g, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'dec / v / isnull(g, 0) > 0 / isnull(g, 0) + 1'
go
declare @n int = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'int / v / isnull(g, 0) > 0 / isnull(g, 0), id'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by isnull(g, 0), id; select iif(@n < 2000, 'last', 'all'), 'dec / v / isnull(g, 0) > 0 / isnull(g, 0), id'
go
declare @n int = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'int / v / isnull(g, 0) > 0 / case when g is null then 0 else g end'
go
declare @n decimal(18,2) = 0; select @n = @n + 1000 + v from t where isnull(g, 0) > 0 order by case when g is null then 0 else g end; select iif(@n < 2000, 'last', 'all'), 'dec / v / isnull(g, 0) > 0 / case when g is null then 0 else g end'
go

-- ## variables 35
create table hc1 (id int identity primary key, k int)
go
insert hc1 values (1), (2), (3), (4)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|0|1-1-1-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|1|1-1-1-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|2|1-1-1-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|3|1-1-1-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|4|1-1-1-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|5|1-1-1-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc1 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|4|6|1-1-1-1'
go
create table hc2 (id int identity primary key, k int)
go
insert hc2 values (1), (1), (2), (2), (3), (3), (4), (4)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|0|2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|1|2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|2|2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|3|2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|4|2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|5|2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc2 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|8|6|2-2-2-2'
go
create table hc3 (id int identity primary key, k int)
go
insert hc3 values (1), (1), (1), (2), (2), (2), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|0|3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|1|3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|2|3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|3|3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|4|3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|5|3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc3 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|9|6|3-3-3'
go
create table hc4 (id int identity primary key, k int)
go
insert hc4 values (1), (1), (1), (2), (2), (2), (3), (3), (3), (4), (4), (4)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|0|3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|1|3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|2|3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|3|3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|4|3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|5|3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc4 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|12|6|3-3-3-3'
go
create table hc5 (id int identity primary key, k int)
go
insert hc5 values (1), (1), (1), (2), (2), (2), (3), (3), (3), (4), (4), (4), (5), (5), (5), (6), (6), (6), (7), (7), (7), (8), (8), (8)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|0|3-3-3-3-3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|1|3-3-3-3-3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|2|3-3-3-3-3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|3|3-3-3-3-3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|4|3-3-3-3-3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|5|3-3-3-3-3-3-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc5 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|24|6|3-3-3-3-3-3-3-3'
go
create table hc6 (id int identity primary key, k int)
go
insert hc6 values (1), (1), (1), (2), (2), (2), (2), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|0|3-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|1|3-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|2|3-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|3|3-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|4|3-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|5|3-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc6 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|6|3-4-3'
go
create table hc7 (id int identity primary key, k int)
go
insert hc7 values (1), (1), (1), (1), (2), (2), (2), (2), (3), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|0|4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|1|4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|2|4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|3|4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|4|4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|5|4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc7 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|12|6|4-4-4'
go
create table hc8 (id int identity primary key, k int)
go
insert hc8 values (1), (1), (1), (1), (2), (2), (2), (2), (3), (3), (3), (3), (4), (4), (4), (4), (5), (5), (5), (5), (6), (6), (6), (6)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|0|4-4-4-4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|1|4-4-4-4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|2|4-4-4-4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|3|4-4-4-4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|4|4-4-4-4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|5|4-4-4-4-4-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc8 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '6|24|6|4-4-4-4-4-4'
go
create table hc9 (id int identity primary key, k int)
go
insert hc9 values (1), (1), (1), (1), (1), (2), (2), (2), (2), (2), (3), (3), (3), (3), (3), (4), (4), (4), (4), (4)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|0|5-5-5-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|1|5-5-5-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|2|5-5-5-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|3|5-5-5-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|4|5-5-5-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|5|5-5-5-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc9 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|20|6|5-5-5-5'
go
create table hc10 (id int identity primary key, k int)
go
insert hc10 values (1), (1), (2), (2), (2)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|0|2-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|1|2-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|2|2-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|3|2-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|4|2-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|5|2-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc10 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '2|5|6|2-3'
go
create table hc11 (id int identity primary key, k int)
go
insert hc11 values (1), (1), (2), (2), (2), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|0|2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|1|2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|2|2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|3|2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|4|2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|5|2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc11 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|7|6|2-3-2'
go
create table hc12 (id int identity primary key, k int)
go
insert hc12 values (1), (1), (2), (2), (3), (3), (3), (4), (4), (4)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|0|2-2-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|1|2-2-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|2|2-2-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|3|2-2-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|4|2-2-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|5|2-2-3-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc12 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|10|6|2-2-3-3'
go
create table hc13 (id int identity primary key, k int)
go
insert hc13 values (1), (1), (1), (2), (2), (2), (3), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|0|3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|1|3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|2|3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|3|3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|4|3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|5|3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc13 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|10|6|3-3-4'
go
create table hc14 (id int identity primary key, k int)
go
insert hc14 values (1), (1), (1), (2), (2), (2), (3), (3), (3), (4), (4), (4), (4)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|0|3-3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|1|3-3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|2|3-3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|3|3-3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|4|3-3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|5|3-3-3-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc14 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '4|13|6|3-3-3-4'
go
create table hc15 (id int identity primary key, k int)
go
insert hc15 values (1), (2), (2), (3), (3), (3), (4), (4), (4), (4), (5), (5), (5), (5), (5)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|0|1-2-3-4-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|1|1-2-3-4-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|2|1-2-3-4-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|3|1-2-3-4-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|4|1-2-3-4-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|5|1-2-3-4-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc15 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|15|6|1-2-3-4-5'
go
create table hc16 (id int identity primary key, k int)
go
insert hc16 values (1), (1), (1), (1), (1), (1), (2), (2), (2), (2), (2), (2), (3), (3), (3), (3), (3), (3), (4), (4), (4), (4), (4), (4), (5), (5), (5), (5), (5), (5)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|0|6-6-6-6-6'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|1|6-6-6-6-6'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|2|6-6-6-6-6'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|3|6-6-6-6-6'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|4|6-6-6-6-6'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|5|6-6-6-6-6'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc16 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '5|30|6|6-6-6-6-6'
go
create table hc17 (id int identity primary key, k int)
go
insert hc17 values (1), (1), (2), (2), (3), (3), (4), (4), (5), (5), (6), (6), (7), (7), (8), (8), (9), (9), (10), (10)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|0|2-2-2-2-2-2-2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|1|2-2-2-2-2-2-2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|2|2-2-2-2-2-2-2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|3|2-2-2-2-2-2-2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|4|2-2-2-2-2-2-2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|5|2-2-2-2-2-2-2-2-2-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc17 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '10|20|6|2-2-2-2-2-2-2-2-2-2'
go
create table hc18 (id int identity primary key, k int)
go
insert hc18 values (1), (2), (2), (3), (4), (4), (5), (6), (6), (7), (8), (8)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|0|1-2-1-2-1-2-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|1|1-2-1-2-1-2-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|2|1-2-1-2-1-2-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|3|1-2-1-2-1-2-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|4|1-2-1-2-1-2-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|5|1-2-1-2-1-2-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc18 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|12|6|1-2-1-2-1-2-1-2'
go
create table hc19 (id int identity primary key, k int)
go
insert hc19 values (1), (1), (1), (2), (2), (3), (3), (3), (4), (4), (5), (5), (5), (6), (6), (7), (7), (7), (8), (8)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|0|3-2-3-2-3-2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|1|3-2-3-2-3-2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|2|3-2-3-2-3-2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|3|3-2-3-2-3-2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|4|3-2-3-2-3-2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|5|3-2-3-2-3-2-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc19 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '8|20|6|3-2-3-2-3-2-3-2'
go
create table hc20 (id int identity primary key, k int)
go
insert hc20 values (1), (1), (1), (1), (1), (1), (1), (2), (2), (2), (2), (2), (2), (2), (3), (3), (3), (3), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|0|7-7-7'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|1|7-7-7'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|2|7-7-7'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|3|7-7-7'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|4|7-7-7'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|5|7-7-7'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc20 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|21|6|7-7-7'
go
create table hc21 (id int identity primary key, k int)
go
insert hc21 values (1), (1), (1), (1), (1), (1), (1), (1), (1), (1), (2), (2), (2), (2), (2), (2), (2), (2), (2), (2), (3), (3), (3), (3), (3), (3), (3), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|0|10-10-10'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|1|10-10-10'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|2|10-10-10'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|3|10-10-10'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|4|10-10-10'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|5|10-10-10'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc21 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|30|6|10-10-10'
go
create table hc22 (id int identity primary key, k int)
go
insert hc22 values (1), (2), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|0|1-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|1|1-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|2|1-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|3|1-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|4|1-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|5|1-1-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc22 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|4|6|1-1-2'
go
create table hc23 (id int identity primary key, k int)
go
insert hc23 values (1), (1), (2), (2), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|0|2-2-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|1|2-2-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|2|2-2-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|3|2-2-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|4|2-2-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|5|2-2-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc23 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|5|6|2-2-1'
go
create table hc24 (id int identity primary key, k int)
go
insert hc24 values (1), (1), (1), (2), (2), (2), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|0|3-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|1|3-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|2|3-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|3|3-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|4|3-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|5|3-3-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc24 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|8|6|3-3-2'
go
create table hc25 (id int identity primary key, k int)
go
insert hc25 values (1), (1), (1), (1), (2), (2), (2), (2), (3), (3), (3)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 0 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|0|4-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 1 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|1|4-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 2 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|2|4-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 3 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|3|4-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 4 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|4|4-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 5 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|5|4-4-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hc25 group by k having count(*) > 6 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all'), '3|11|6|4-4-3'
go

-- ## variables 36
create table hl1 (id int identity primary key, k int)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 841 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|841|-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 873 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|873|-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 905 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|905|-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 920 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|920|-2.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 936 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|936|-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 944 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|944|-1.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 952 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|952|-1.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 960 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|960|-1.25'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 968 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|968|-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 976 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|976|-0.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 984 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|984|-0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 1000 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|1000|0'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 1015 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|1015|0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl1 group by k having count(*) > 1063 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|1000|1063|2'
go
create table hl2 (id int identity primary key, k int)
go
insert hl2 select (value - 1) % 3 + 1 from generate_series(1, 3000)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 841 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|841|-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 873 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|873|-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 905 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|905|-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 920 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|920|-2.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 936 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|936|-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 944 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|944|-1.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 952 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|952|-1.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 960 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|960|-1.25'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 968 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|968|-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 976 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|976|-0.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 984 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|984|-0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 1000 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|1000|0'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 1015 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|1015|0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl2 group by k having count(*) > 1063 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '3|1000|1063|2'
go
create table hl3 (id int identity primary key, k int)
go
insert hl3 select (value - 1) % 40 + 1 from generate_series(1, 8000)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 129 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|129|-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 143 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|143|-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 157 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|157|-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 164 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|164|-2.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 171 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|171|-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 175 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|175|-1.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 178 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|178|-1.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 182 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|182|-1.25'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 185 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|185|-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 189 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|189|-0.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 192 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|192|-0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 200 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|200|0'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 207 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|207|0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl3 group by k having count(*) > 228 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '40|200|228|2'
go
create table hl4 (id int identity primary key, k int)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 50 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|50|-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 60 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|60|-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 70 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|70|-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 75 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|75|-2.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 80 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|80|-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 82 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|82|-1.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 85 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|85|-1.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 87 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|87|-1.25'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 90 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|90|-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 92 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|92|-0.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 95 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|95|-0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 100 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|100|0'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 105 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|105|0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl4 group by k having count(*) > 120 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '100|100|120|2'
go
create table hl5 (id int identity primary key, k int)
go
insert hl5 select (value - 1) % 10 + 1 from generate_series(1, 8000)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 658 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|658|-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 686 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|686|-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 715 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|715|-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 729 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|729|-2.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 743 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|743|-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 750 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|750|-1.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 757 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|757|-1.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 764 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|764|-1.25'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 771 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|771|-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 778 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|778|-0.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 785 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|785|-0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 800 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|800|0'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 814 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|814|0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl5 group by k having count(*) > 856 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '10|800|856|2'
go
create table hl6 (id int identity primary key, k int)
go
insert hl6 select (value - 1) % 2 + 1 from generate_series(1, 6000)
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2726 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2726|-5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2780 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2780|-4'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2835 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2835|-3'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2863 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2863|-2.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2890 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2890|-2'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2904 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2904|-1.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2917 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2917|-1.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2931 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2931|-1.25'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2945 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2945|-1'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2958 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2958|-0.75'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 2972 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|2972|-0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 3000 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|3000|0'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 3027 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|3027|0.5'
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from hl6 group by k having count(*) > 3109 order by max(id), k; select iif(@s = '', 'none', iif(len(@s) - len(replace(@s, ',', '')) <= 1, 'last', 'all')), '2|3000|3109|2'
go

-- ## variables 37
create table t (id int primary key, v int, g int, gn int not null, w smallint, y tinyint, b bigint, bi bit, d5 decimal(5, 0), d decimal(9, 2), m money, sm smallmoney, f float, r real, dt datetime, sd smalldatetime, da date, d2 datetime2, d23 datetime2(3), ti time, dto datetimeoffset(3), s varchar(10), sw varchar(10) collate Latin1_General_CI_AS, n nvarchar(10), c char(5), vb varbinary(8))
go
insert t select value, value * 10, k, k, k, k, k, value % 2, k, k, k, k, k, k, o, o, o, o, o, dateadd(minute, k, 0), o, char(97 + k), char(97 + k), char(97 + k), char(97 + k), cast(k as binary(4)) from generate_series(1, 6) cross apply (select value * 3 % 7 + 1 as k) q cross apply (select dateadd(day, k, cast('20200101' as datetime)) as o) p
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b + 1; select iif(@n < 2000, 'last', 'all'), 'b + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b * 2; select iif(@n < 2000, 'last', 'all'), 'b * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f + 1; select iif(@n < 2000, 'last', 'all'), 'f + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f * 2; select iif(@n < 2000, 'last', 'all'), 'f * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by f * 1.5e0; select iif(@n < 2000, 'last', 'all'), 'f * 1.5e0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by r + 1; select iif(@n < 2000, 'last', 'all'), 'r + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by r * 2; select iif(@n < 2000, 'last', 'all'), 'r * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m + 1; select iif(@n < 2000, 'last', 'all'), 'm + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m - 1; select iif(@n < 2000, 'last', 'all'), 'm - 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m + $1; select iif(@n < 2000, 'last', 'all'), 'm + $1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by sm + 1; select iif(@n < 2000, 'last', 'all'), 'sm + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d + 1.5; select iif(@n < 2000, 'last', 'all'), 'd + 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d * 1.5; select iif(@n < 2000, 'last', 'all'), 'd * 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 2 + d; select iif(@n < 2000, 'last', 'all'), '2 + d'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dt + 1; select iif(@n < 2000, 'last', 'all'), 'dt + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dt + 0.5; select iif(@n < 2000, 'last', 'all'), 'dt + 0.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by sd + 1; select iif(@n < 2000, 'last', 'all'), 'sd + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + 0; select iif(@n < 2000, 'last', 'all'), 'g + 0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 1; select iif(@n < 2000, 'last', 'all'), 'g * 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by gn + 1; select iif(@n < 2000, 'last', 'all'), 'gn + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by (g); select iif(@n < 2000, 'last', 'all'), '(g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by +g; select iif(@n < 2000, 'last', 'all'), '+g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(gn, 0); select iif(@n < 2000, 'last', 'all'), 'isnull(gn, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(gn, 0) + 1; select iif(@n < 2000, 'last', 'all'), 'isnull(gn, 0) + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by try_cast(g as bigint); select iif(@n < 2000, 'last', 'all'), 'try_cast(g as bigint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(bigint, g); select iif(@n < 2000, 'last', 'all'), 'convert(bigint, g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(decimal(18, 2), g); select iif(@n < 2000, 'last', 'all'), 'convert(decimal(18, 2), g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by try_convert(bigint, g); select iif(@n < 2000, 'last', 'all'), 'try_convert(bigint, g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as money); select iif(@n < 2000, 'last', 'all'), 'cast(g as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as float); select iif(@n < 2000, 'last', 'all'), 'cast(g as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as decimal(10, 0)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(10, 0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as decimal(19, 0)); select iif(@n < 2000, 'last', 'all'), 'cast(b as decimal(19, 0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(y as int); select iif(@n < 2000, 'last', 'all'), 'cast(y as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(y as real); select iif(@n < 2000, 'last', 'all'), 'cast(y as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(w as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(w as smallmoney)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(bi as tinyint); select iif(@n < 2000, 'last', 'all'), 'cast(bi as tinyint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(bi as float); select iif(@n < 2000, 'last', 'all'), 'cast(bi as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(bi as decimal(1, 0)); select iif(@n < 2000, 'last', 'all'), 'cast(bi as decimal(1, 0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d5 as float); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d5 as real); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d5 as int); select iif(@n < 2000, 'last', 'all'), 'cast(d5 as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as decimal(12, 4)); select iif(@n < 2000, 'last', 'all'), 'cast(d as decimal(12, 4))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as money); select iif(@n < 2000, 'last', 'all'), 'cast(d as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(m as decimal(19, 4)); select iif(@n < 2000, 'last', 'all'), 'cast(m as decimal(19, 4))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sm as money); select iif(@n < 2000, 'last', 'all'), 'cast(sm as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sm as decimal(10, 4)); select iif(@n < 2000, 'last', 'all'), 'cast(sm as decimal(10, 4))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(r as float); select iif(@n < 2000, 'last', 'all'), 'cast(r as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(da as datetime2)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as datetimeoffset); select iif(@n < 2000, 'last', 'all'), 'cast(da as datetimeoffset)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sd as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(sd as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sd as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(sd as datetime2)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d23 as datetime2(7)); select iif(@n < 2000, 'last', 'all'), 'cast(d23 as datetime2(7))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as datetimeoffset); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as datetimeoffset)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(ti as time(7)); select iif(@n < 2000, 'last', 'all'), 'cast(ti as time(7))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dto as datetimeoffset(7)); select iif(@n < 2000, 'last', 'all'), 'cast(dto as datetimeoffset(7))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as varchar(20)); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(20))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as varchar(max)); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(max))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as char(10)); select iif(@n < 2000, 'last', 'all'), 'cast(s as char(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(varchar(20), s); select iif(@n < 2000, 'last', 'all'), 'convert(varchar(20), s)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sw as nvarchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(sw as nvarchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(n as nvarchar(max)); select iif(@n < 2000, 'last', 'all'), 'cast(n as nvarchar(max))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(c as varchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(c as varchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(vb as varbinary(20)); select iif(@n < 2000, 'last', 'all'), 'cast(vb as varbinary(20))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(vb as binary(8)); select iif(@n < 2000, 'last', 'all'), 'cast(vb as binary(8))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + 1 + 1; select iif(@n < 2000, 'last', 'all'), 'g + 1 + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by (g + 1) * 2; select iif(@n < 2000, 'last', 'all'), '(g + 1) * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 2 * g - 1; select iif(@n < 2000, 'last', 'all'), '2 * g - 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g + 1 as bigint); select iif(@n < 2000, 'last', 'all'), 'cast(g + 1 as bigint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as bigint) + 1; select iif(@n < 2000, 'last', 'all'), 'cast(g as bigint) + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as bigint) * 1; select iif(@n < 2000, 'last', 'all'), 'cast(g as bigint) * 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(cast(g as bigint), 0); select iif(@n < 2000, 'last', 'all'), 'isnull(cast(g as bigint), 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by -g; select iif(@n < 2000, 'last', 'all'), '-g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * -2; select iif(@n < 2000, 'last', 'all'), 'g * -2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g / 2; select iif(@n < 2000, 'last', 'all'), 'g / 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g % 2; select iif(@n < 2000, 'last', 'all'), 'g % 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 10 - g; select iif(@n < 2000, 'last', 'all'), '10 - g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 0; select iif(@n < 2000, 'last', 'all'), 'g * 0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + @x; select iif(@n < 2000, 'last', 'all'), 'g + @x'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + y; select iif(@n < 2000, 'last', 'all'), 'g + y'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b - g; select iif(@n < 2000, 'last', 'all'), 'b - g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by w * w; select iif(@n < 2000, 'last', 'all'), 'w * w'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by w + 1; select iif(@n < 2000, 'last', 'all'), 'w + 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by 1 + w; select iif(@n < 2000, 'last', 'all'), '1 + w'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by w * 2; select iif(@n < 2000, 'last', 'all'), 'w * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by y - 1; select iif(@n < 2000, 'last', 'all'), 'y - 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + 1.0; select iif(@n < 2000, 'last', 'all'), 'g + 1.0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g * 2.0; select iif(@n < 2000, 'last', 'all'), 'g * 2.0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by b + 1.0; select iif(@n < 2000, 'last', 'all'), 'b + 1.0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g + $1; select iif(@n < 2000, 'last', 'all'), 'g + $1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m * 2; select iif(@n < 2000, 'last', 'all'), 'm * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m * 1; select iif(@n < 2000, 'last', 'all'), 'm * 1'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by sm * 2; select iif(@n < 2000, 'last', 'all'), 'sm * 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by m + 1.5; select iif(@n < 2000, 'last', 'all'), 'm + 1.5'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by r + 1.5e0; select iif(@n < 2000, 'last', 'all'), 'r + 1.5e0'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by d / 2; select iif(@n < 2000, 'last', 'all'), 'd / 2'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(1 as bigint) * g; select iif(@n < 2000, 'last', 'all'), 'cast(1 as bigint) * g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as real); select iif(@n < 2000, 'last', 'all'), 'cast(g as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as tinyint); select iif(@n < 2000, 'last', 'all'), 'cast(g as tinyint)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(g as smallmoney)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as decimal(9, 0)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(9, 0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as decimal(11, 2)); select iif(@n < 2000, 'last', 'all'), 'cast(g as decimal(11, 2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(g as varchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(g as varchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as float); select iif(@n < 2000, 'last', 'all'), 'cast(b as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as money); select iif(@n < 2000, 'last', 'all'), 'cast(b as money)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(b as int); select iif(@n < 2000, 'last', 'all'), 'cast(b as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as float); select iif(@n < 2000, 'last', 'all'), 'cast(d as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as int); select iif(@n < 2000, 'last', 'all'), 'cast(d as int)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as decimal(9, 1)); select iif(@n < 2000, 'last', 'all'), 'cast(d as decimal(9, 1))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d as smallmoney); select iif(@n < 2000, 'last', 'all'), 'cast(d as smallmoney)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(m as float); select iif(@n < 2000, 'last', 'all'), 'cast(m as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(m as decimal(19, 2)); select iif(@n < 2000, 'last', 'all'), 'cast(m as decimal(19, 2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sm as float); select iif(@n < 2000, 'last', 'all'), 'cast(sm as float)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(f as real); select iif(@n < 2000, 'last', 'all'), 'cast(f as real)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(f as decimal(12, 2)); select iif(@n < 2000, 'last', 'all'), 'cast(f as decimal(12, 2))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as date); select iif(@n < 2000, 'last', 'all'), 'cast(dt as date)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by convert(date, dt); select iif(@n < 2000, 'last', 'all'), 'convert(date, dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dt as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(dt as datetime2)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(da as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(da as smalldatetime); select iif(@n < 2000, 'last', 'all'), 'cast(da as smalldatetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as datetime); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as datetime)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d2 as datetime2(3)); select iif(@n < 2000, 'last', 'all'), 'cast(d2 as datetime2(3))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(sd as date); select iif(@n < 2000, 'last', 'all'), 'cast(sd as date)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(d23 as datetimeoffset(1)); select iif(@n < 2000, 'last', 'all'), 'cast(d23 as datetimeoffset(1))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(dto as datetime2); select iif(@n < 2000, 'last', 'all'), 'cast(dto as datetime2)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(ti as time(0)); select iif(@n < 2000, 'last', 'all'), 'cast(ti as time(0))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by year(dt); select iif(@n < 2000, 'last', 'all'), 'year(dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by dateadd(day, 1, dt); select iif(@n < 2000, 'last', 'all'), 'dateadd(day, 1, dt)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as varchar(5)); select iif(@n < 2000, 'last', 'all'), 'cast(s as varchar(5))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(s as nvarchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(s as nvarchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(n as varchar(10)); select iif(@n < 2000, 'last', 'all'), 'cast(n as varchar(10))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by s collate Latin1_General_BIN; select iif(@n < 2000, 'last', 'all'), 's collate Latin1_General_BIN'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by cast(vb as varbinary(4)); select iif(@n < 2000, 'last', 'all'), 'cast(vb as varbinary(4))'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by abs(g); select iif(@n < 2000, 'last', 'all'), 'abs(g)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by isnull(g, 0); select iif(@n < 2000, 'last', 'all'), 'isnull(g, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by coalesce(gn, 0); select iif(@n < 2000, 'last', 'all'), 'coalesce(gn, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by round(d, 0); select iif(@n < 2000, 'last', 'all'), 'round(d, 0)'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by ~g; select iif(@n < 2000, 'last', 'all'), '~g'
go
declare @n int = 0, @x int = 2; select @n = @n + 1000 + v from t order by g ^ 0; select iif(@n < 2000, 'last', 'all'), 'g ^ 0'
go
drop table t
go
create table t (id int primary key, v int, g int, d datetime, s varchar(10))
go
insert t select value, value * 10, value * 3 % 7 + 1, dateadd(month, value * 3 % 7 * 7, '20200101'), char(97 + value * 3 % 7) from generate_series(1, 6)
go
declare @s varchar(max) = ''; select @s = concat(@s, year(d), ',') from t group by year(d) order by year(d); select @s, iif(@s = '2020,2021,2022,2023,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, year(d), ',') from t group by year(d) order by year(d) desc; select @s, iif(@s = '2023,2022,2021,2020,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = @s + quotename(year(d)) from t group by year(d) order by year(d) + 1; select @s, iif(@s = '[2020][2021][2022][2023]', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, year(d), '-', month(d), ',') from t where v > 0 group by year(d), month(d) order by year(d), month(d); select @s, iif(@s = '2020-1,2020-8,2021-3,2021-10,2022-12,2023-7,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, left(s, 1), ',') from t group by left(s, 1) order by count(*), left(s, 1); select @s, iif(@s = 'a,b,c,d,f,g,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, g % 5, ',') from t group by g % 5 order by g % 5 desc; select @s, iif(@s = '4,3,2,1,0,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from (select cast(g as bigint) as k from t) q order by k; select @s, iif(@s = '1,2,3,4,6,7,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from (select cast(g as bigint) as k from t) q order by k + 1; select @s, iif(@s = '7,', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from (select year(d) as k from t) q group by k order by k; select @s, iif(@s = '2020,2021,2022,2023,', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by v; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + v from t where v > 0 order by cast(g as bigint); select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + v from t where g > 0 order by g + 1; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + v from t where id > 0 order by v + 1, v; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 10 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by g; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 50 order by v; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where g > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where abs(v) > 0 order by v; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where id > 0 order by cast(id as bigint) desc, v; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + g from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n decimal(18, 2) = 0; select @n = @n + 1000 + g from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n decimal(18, 2) = 0; select @n = @n + 1000 + g from t where id > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + v from t where v > 0 order by -id; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + row_number() over (order by id) from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + rank() over (order by v) from t where v > 0 order by v, g; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + row_number() over (partition by g order by id) from t where v > 0 order by g, id; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + count(*) over (partition by g) from t where v > 0 order by v; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 1000 + count(*) over (partition by g) from t where v > 0 order by v; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 1000 + count(*) over () from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
drop table t
go
create table t (id int primary key, v int, g int)
go
insert t select value, value * 3 % 7 + 1, value % 4 + 1 from generate_series(1, 11)
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g  order by sum(v) * 2, min(id); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by sum(v) * 2; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by min(id); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + min(id) from t group by g  order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + min(id) from t group by g having min(id) > 1 order by sum(v) * 2, sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + min(id) from t group by g having sum(v) > 0 order by count(*) + 1; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + g from t group by g  order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + g from t group by g  order by g; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + g from t group by g  order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + g from t group by g having count(*) > 2 order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + g from t group by g having count(*) > 2 order by cast(sum(v) as bigint); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go

-- ## variables 38
create table za0 (id int identity primary key, k int); insert za0 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za0 group by k having count(*) > 1 order by count(*) desc, max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za1 (id int identity primary key, k int); insert za1 select s.ordinal from string_split('4,3,2,1', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za1 group by k having count(*) > 1 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za2 (id int identity primary key, k int); insert za2 select s.ordinal from string_split('2,2,2,2,2,2,2,1', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za2 group by k having count(*) > 1 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za3 (id int identity primary key, k int); insert za3 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za3 group by k having count(*) > 2 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za4 (id int identity primary key, k int); insert za4 select s.ordinal from string_split('3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za4 group by k having count(*) > 1 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za5 (id int identity primary key, k int); insert za5 select s.ordinal from string_split('3,4,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za5 group by k having count(*) > 2 order by sum(id) desc; select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za6 (id int identity primary key, k int); insert za6 select s.ordinal from string_split('1,1,1,1', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za6 group by k having count(id) > 0 order by count(*), max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za7 (id int identity primary key, k int); insert za7 select s.ordinal from string_split('3,3,3,3,3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za7 group by k having count(*) > 1 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za8 (id int identity primary key, k int); insert za8 select s.ordinal from string_split('900,900,900', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za8 group by k having count(*) > 880 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za9 (id int identity primary key, k int); insert za9 select s.ordinal from string_split('900,900,900', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za9 group by k having count(*) > 895 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za10 (id int identity primary key, k int); insert za10 select s.ordinal from string_split('900,900,900,900,900,900,900,900,900,900', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za10 group by k having count(*) > 845 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za11 (id int identity primary key, k int); insert za11 select s.ordinal from string_split('900,900,900,900,900,900,900,900,900,900', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za11 group by k having count(*) > 860 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za12 (id int identity primary key, k int); insert za12 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za12 group by k having count(*) = 3 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za13 (id int identity primary key, k int); insert za13 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za13 group by k having max(id) > 0 order by max(id); select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table za14 (id int identity primary key, k int); insert za14 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za14 group by k having max(id) > 9 order by max(id), k; select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'last'
go
create table za15 (id int identity primary key, k int); insert za15 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from za15 group by k having count(*) > 2 order by k desc; select iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all'), 'all'
go
create table zb1 (v varchar(20) collate Latin1_General_100_BIN2_UTF8)
go
insert zb1 values (N'a😀b')
go
select concat(translate(v, N'😀', N'yz'), ' ', translate(v, v, 'xyz')) from zb1
go

-- ## variables 39
create table t (id int primary key, v int, s varchar(20), active bit, w varchar(200))
go
create view vw as select * from t
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where active = 1 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
delete t where id = 5
go
declare @n bigint = 0; select @n = @n + v from t where active = 1 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
delete t where id = 200
go
declare @n bigint = 0; select @n = @n + v from t where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
begin tran; insert t values (999, 1, 'zz', 1, 'w'); rollback
go
declare @n bigint = 0; select @n = @n + v from t where active = 1 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
update t set s = replicate('long', 5) where id < 50
go
declare @n bigint = 0; select @n = @n + v from t where active = 1 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
delete t where id = 5; update t set active = 0 where id = 9
go
declare @n bigint = 0; select @n = @n + v from t where active = 1 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from (select * from t) q where v > 0 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from (select * from t) q where v > 50 order by s; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from vw where v > 0 order by cast(v as bigint); select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
delete t where id = 5
go
declare @n bigint = 0; select @n = @n + v from vw where active = 1 order by s desc; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from (select top 150 * from t order by id) q where v > 50 order by id; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where s <> '' order by v + 1; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where s > 'a' order by cast(v as bigint); select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where s is not null order by v; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where s like 'n%' order by v; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where s like 'n%' order by s; select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
declare @n bigint = 0; select @n = @n + v from t where w <> '' and s <> '' order by cast(v as bigint); select iif(iif(@n < 2000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
truncate table t
go
insert t select value, value * 7 % 101 + 1, concat('n', value % 23), 1, concat('w', value % 9) from generate_series(1, 200)
go
update t set w = replicate('w', 20)
go
declare @n bigint = 0; select @n = @n + v from t where w <> '' order by v + 1; select iif(iif(@n < 2000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
create table c (id int primary key, v int)
go
insert c values (1, 10), (2, 20), (3, 30)
go
declare @n int = 0, @m int = 5; select @n = len(cast(@m as varchar)) + id, @m = @n from c order by len(cast(@m as varchar)) + id desc offset 0 rows; select concat(@n, ',', @m), iif(concat(@n, ',', @m) = '2,2', 'ok', 'WRONG')
go
declare @n int = 0, @m int = 5; select top 2 @n = -id, @m = @m + @n from c order by -id; select concat(@n, ',', @m), iif(concat(@n, ',', @m) = '-2,0', 'ok', 'WRONG')
go
declare @n int = 0, @m int = 5; select top 2 @n = @n - id, @m = @m + @n from c order by @n - id; select concat(@n, ',', @m), iif(concat(@n, ',', @m) = '-2,0', 'ok', 'WRONG')
go
declare @n int = 0, @m int = 5; select top 2 @n = abs(id - 2), @m = @m * 10 + @n from c order by abs(id - 2), id; select concat(@n, ',', @m), iif(concat(@n, ',', @m) = '1,501', 'ok', 'WRONG')
go

-- ## variables 40
create table t (id int primary key, v int, g int)
go
insert t select value, value * 3 % 7 + 1, value % 4 + 1 from generate_series(1, 11)
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g  order by sum(v) * 2, min(id); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by sum(v) * 2; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by min(id); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + min(id) from t group by g  order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + min(id) from t group by g having min(id) > 1 order by sum(v) * 2, sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + min(id) from t group by g having sum(v) > 0 order by count(*) + 1; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + g from t group by g  order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + g from t group by g  order by g; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + g from t group by g  order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + g from t group by g having count(*) > 2 order by sum(v); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + g from t group by g having count(*) > 2 order by cast(sum(v) as bigint); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + sum(v) from t group by g  order by isnull(g, 0); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by isnull(g, 0), min(v); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by isnull(g, 0); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by -count(*); select iif(iif(@n < 200000, 'last', 'all') = 'last', 'ok', 'WRONG')
go
declare @n bigint = 0; select @n = @n + 100000 + sum(v) from t group by g having count(*) > 2 order by case when g = 1 then 0 else 1 end, g; select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
declare @n int = 0; select @n = @n + 100000 + sum(v) from t group by g having g > 0 order by isnull(g, 0); select iif(iif(@n < 200000, 'last', 'all') = 'all', 'ok', 'WRONG')
go
drop table t
go
create table t (id int, s varchar(10), f float)
go
create index ix on t (s)
go
insert t select value, concat(char(97 + value % 26), char(97 + value * 7 % 26), value), value * 0.5 from generate_series(1, 60)
go
declare @x float = 0; select @x = @x + f from t where id > 0 order by s; select iif(@x = (select sum(f) from t), 'ok', 'WRONG')
go
delete t where id % 3 = 2
go
declare @x float = 0; select @x = @x + f from t where id > 0 order by s; select iif(@x = (select sum(f) from t), 'ok', 'WRONG')
go

-- ## variables 41
create table g1 (id int identity primary key, k int)
go
insert g1 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g1 group by k having count(*) > 1 order by count(*) desc, max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'all', 'ok', 'WRONG')
go
create table g2 (id int identity primary key, k int)
go
insert g2 select s.ordinal from string_split('4,3,2,1', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g2 group by k having count(*) > 1 order by max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'all', 'ok', 'WRONG')
go
create table g3 (id int identity primary key, k int)
go
insert g3 select s.ordinal from string_split('2,2,2,2,2,2,2,1', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g3 group by k having count(*) > 1 order by max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'last', 'ok', 'WRONG')
go
create table g4 (id int identity primary key, k int)
go
insert g4 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g4 group by k having count(*) > 2 order by max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'last', 'ok', 'WRONG')
go
create table g5 (id int identity primary key, k int)
go
insert g5 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g5 group by k having count(*) = 3 order by max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'last', 'ok', 'WRONG')
go
create table g6 (id int identity primary key, k int)
go
insert g6 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g6 group by k having max(id) > 0 order by max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'all', 'ok', 'WRONG')
go
create table g7 (id int identity primary key, k int)
go
insert g7 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g7 group by k having max(id) > 3 order by max(id); select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'last', 'ok', 'WRONG')
go
create table g8 (id int identity primary key, k int)
go
insert g8 select s.ordinal from string_split('3,3,3,3', ',', 1) s cross apply generate_series(1, cast(s.value as int)) g order by s.ordinal
go
declare @s varchar(max) = ''; select @s = concat(@s, k, ',') from g8 group by k having count(*) > 2 order by k desc; select @s, iif(iif(len(@s) - len(replace(@s, ',', '')) = 1, 'last', 'all') = 'all', 'ok', 'WRONG')
go
create table t (id int primary key, v int, g int)
go
insert t select value, value * 3 % 7 + 1, value % 4 + 1 from generate_series(1, 11)
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*)) from t group by rollup(g) having sum(v) > 0 order by isnull(g, 0); select @s, iif(@s = '3', 'ok', 'WRONG')
go
declare @s varchar(max) = ''; select @s = concat(@s, count(*)) from t group by rollup(g) having sum(v) > 0 order by g; select @s, iif(@s = '11332', 'ok', 'WRONG')
go

