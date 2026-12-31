-- ## tables 1
create table zz_u (k int, e int); insert zz_u values (1, 1)
go
create proc #p @a int as print 'a'; if @a = 2 select e from zz_u; print 'b'
go
exec #p 0
go
alter table zz_u drop column e
go
exec #p 0
go
exec #p 2
print 'on'
go
begin try exec #p 2 end try begin catch print concat('c ', error_number()) end catch
go
exec #p 0 with recompile
go
exec sp_recompile 'zz_u'
go
exec #p 0
go
alter table zz_u add e int
go
exec #p 2
go
drop table zz_u
go
-- reconnect
create table zz_u (k int, e int); insert zz_u values (1, 1)
go
declare @a int = 0; if @a = 2 select e from zz_u; print 'ran /*zzk1*/'
go
declare @a int = 0; if @a = 2 select e from zz_u; print 'ran /*zzk1*/'
go
alter table zz_u drop column e
go
declare @a int = 0; if @a = 2 select e from zz_u; print 'ran /*zzk1*/'
go
drop table zz_u
go
-- reconnect
create table zz_u (k int, e int); insert zz_u values (1, 1)
go
exec sp_executesql N'if @a = 2 select e from zz_u; print ''ran zzk2''', N'@a int', 0
go
alter table zz_u drop column e
go
exec sp_executesql N'if @a = 2 select e from zz_u; print ''ran zzk2''', N'@a int', 0
go
exec sp_executesql N'if @a = 2 select e from zz_u; print ''ran zzk2''', N'@a int', 2
go
drop table zz_u
go
-- reconnect
create table zz_u (k int, e int); insert zz_u values (1, 1)
go
create table zz_v (k int)
go
create trigger zz_tv on zz_v after insert as if (select max(k) from inserted) = 2 select e from zz_u; print 'trigger ran'
go
insert zz_v values (1)
go
alter table zz_u drop column e
go
insert zz_v values (1)
go
insert zz_v values (2)
go
drop table zz_v; drop table zz_u
go
-- reconnect
create table zz_u (k int, e int); insert zz_u values (1, 1)
go
create proc #p @a int as if @a = 2 select k from zz_u; if @a = 3 insert zz_u values (1, 2); print 'ran'
go
exec #p 0
go
drop table zz_u
go
exec #p 0
go
create table zz_u (x int)
go
exec #p 0
go
exec #p 3
go
exec #p 2
go
drop table zz_u
go
-- reconnect
create table zz_u (k int, e int); insert zz_u values (1, 1)
go
create proc #p @a int as if @a = 2 select k from zz_u where e = 1; print 'ran'
go
create proc #q @a int as exec #p @a; print 'q ran'
go
exec #q 0
go
alter table zz_u alter column e varchar(5)
go
exec #q 2
go
alter table zz_u drop column e
go
exec #q 0
go
exec #q 2
go
drop table zz_u
go
-- reconnect
create table zz_u (a int); insert zz_u values (1)
go
print 'first /*zzk3*/'; select a from zz_u; print 'last'
go
exec sp_rename 'zz_u.a', 'b', 'column'
go
print 'first /*zzk3*/'; select a from zz_u; print 'last'
go
print 'first /*zzk3*/'; select a from zz_u; print 'last'
go
begin try print 'first /*zzk4*/'; select b from zz_u; print 'last' end try begin catch print 'c' end catch
go
exec sp_rename 'zz_u.b', 'a', 'column'
go
begin try print 'first /*zzk4*/'; select b from zz_u; print 'last' end try begin catch print 'c' end catch
go
set xact_abort on
go
begin tran; print 'first /*zzk5*/'; select a from zz_u; commit
go
exec sp_rename 'zz_u.a', 'b', 'column'
go
begin tran; print 'first /*zzk5*/'; select a from zz_u; commit
go
print @@trancount
go
drop table zz_u
go
-- reconnect
create table zz_u (a int, b int); insert zz_u values (1, 1)
go
create proc #p as select a, b from zz_u; select count(*) c from zz_u where a = 1 and b = 1; print 'last'
go
exec #p
go
alter table zz_u drop column a; alter table zz_u drop column b; alter table zz_u add c int
go
exec #p
go
alter table zz_u add a int, b int
go
exec #p
go
drop table zz_u
go

-- ## tables 2
create table a1 (x int, primary key (y), y int not null, unique (z), z as x + 1, constraint fk1 foreign key (w) references a1 (y), w int)
go
select col_name(object_id, column_id), index_id from sys.index_columns where object_id = object_id('a1') order by 2, 1
go
declare @t table (primary key (y), y int not null, unique (z), z int); insert @t values (1, 2); select * from @t
go
create type tt1 as table (primary key (y), y int not null)
go
create table a2 (x int, y nvarchar(9), c as (case when y > 'a' then 1 else 0 end) primary key)
go
select name, is_persisted, (select is_nullable from sys.columns c where c.object_id = k.object_id and c.name = k.name) from sys.computed_columns k where object_id = object_id('a2')
go
insert a2 (x, y) values (1, 'b'); insert a2 (x, y) values (2, 'c')
go
create table a3 (x int not null, c as x * 2 primary key)
go
create table a4 (x int not null, c as isnull(x * 2, 0) primary key)
go
create table a5 (x float not null, c as isnull(x * 2, 0) primary key)
go
create table a6 (x int not null, c as isnull(x * 2, 0), constraint k6 primary key (c))
go
create table a7 (x int not null, c as isnull(x * 2, 0)); alter table a7 add constraint k7 primary key (c)
go
select name, is_persisted from sys.computed_columns where object_id in (object_id('a4'), object_id('a6'), object_id('a7'))
go
create table a8 (x int, c as isnull(x * 2, 0) primary key); insert a8 (x) values (1), (2); insert a8 (x) values (1)
go
create table b1 (x int not null, y int); create clustered index ci on b1 (x)
go
alter table b1 add z int not null primary key
go
select name, type_desc, is_primary_key from sys.indexes where object_id = object_id('b1') and name = 'ci' or object_id = object_id('b1') and is_primary_key = 1 and type = 2 order by index_id
go
create table b2 (x int not null, y int); create clustered index ci on b2 (x); alter table b2 add constraint pk2 primary key (x)
go
select name, type_desc from sys.indexes where object_id = object_id('b2')
go
create table b3 (x int not null, y int); create clustered index ci on b3 (x); alter table b3 add z int not null constraint pk3 primary key clustered
go
create table b4 (x int not null, y int); create clustered index ci on b4 (x); alter table b4 add z int not null, constraint pk4 primary key (z)
go
select name, type_desc from sys.indexes where object_id = object_id('b4')
go
create table b5 (x int not null constraint uq5 unique clustered, y int); alter table b5 add z int not null constraint pk5 primary key
go
select name, type_desc from sys.indexes where object_id = object_id('b5')
go
create table d1 (i int, g uniqueidentifier, f float, s int sparse, r rowversion, c as i + 1, k int identity, v vector(3), x xml, vc varchar(5), dt date)
go
alter table d1 add default getdate() for g
go
alter table d1 add default getdate() for f
go
alter table d1 add default 1 for s
go
alter table d1 add default 1 for r
go
alter table d1 add default 1 for c
go
alter table d1 add default 1 for k
go
alter table d1 add default 'toolongtext' for vc
go
alter table d1 add default 5 for dt
go
alter table d1 add default 5 for x
go
alter table d1 add n1 rowversion default 1
go
alter table d1 add n2 int sparse default 1
go
alter table d1 add n3 uniqueidentifier default getdate()
go
alter table d1 add n4 int check (i > 0)
go
alter table d1 add n5 int, n6 int check (n5 > 0)
go
alter table d1 add n7 int, check (n7 > i)
go
alter table d1 add n8 sysname sparse
go
alter table d1 add n9 sysname
go
create table e1 (x sysname sparse)
go
create table e2 (x int, index i unique clustered (x) where x > 1)
go
create table e3 (v sql_variant, c as convert(varchar(10), v) unique)
go
create table e4 (v sql_variant, c as convert(varchar(10), v) persisted)
go
create table e5 (v sql_variant, c as convert(int, v) persisted, d as cast(v as bigint) persisted)
go
create table e6 (v sql_variant, c as convert(datetime, v) persisted)
go
create table e7 (x int, y as concat(x, '-', x), r rowversion, z as concat(r, 'a'), d decimal(9, 2), w as concat(d, 'a'), dt date, u as concat(dt, 'a'), g uniqueidentifier, h as concat(g, 'a'), b varbinary(16), k as concat(b, 'a'), m money, n as concat(m, 'a'), f float, o as concat(f, 'a'), bi bit, p as concat(bi, 'a'), q as concat(getdate(), 'a'), s nvarchar(5), t as concat(s, x), j as concat(null, 'a'), sv sql_variant, sw as concat(sv, 'a'))
go
select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('e7') and is_computed = 1 order by column_id
go

-- ## tables 3
create table e7 (x int, y as concat(x, '-', x), r rowversion, z as concat(r, 'a'), d decimal(9, 2), w as concat(d, 'a'), dt date, u as concat(dt, 'a'), g uniqueidentifier, h as concat(g, 'a'), b varbinary(16), k as concat(b, 'a'), m money, n as concat(m, 'a'), f float, o as concat(f, 'a'), bi bit, p as concat(bi, 'a'), q as concat(getdate(), 'a'), s nvarchar(5), t as concat(s, x), j as concat(null, 'a'), bb binary(5), kk as concat(bb, 'a'), d2 decimal(38, 0), w2 as concat(d2, 'a'), tt time(2), t2 as concat(tt, 'a'), ds datetimeoffset, d3 as concat(ds, 'a'), sd smalldatetime, s2 as concat(sd, 'a'), re real, r2 as concat(re, 'a'), ti tinyint, t3 as concat(ti, 'a'), bg bigint, b2 as concat(bg, 'a'), sm smallmoney, s3 as concat(sm, 'a'), nu numeric(5, 5), n2 as concat(nu, 'a'), ns as concat(r, s), nb as concat(b, s), n3 as concat(d, s))
go
select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('e7') and is_computed = 1 order by column_id
go
declare @t table (x int, c as isnull(x * 2, 0) primary key); insert @t (x) values (1), (2); insert @t (x) values (1)
go
declare @t table (x int, c as x * 2 primary key)
go
create type tq as table (x int, c as isnull(x * 2, 0) primary key)
go
declare @t tq; insert @t (x) values (1), (2); insert @t (x) values (1)
go
create table g1 (x int); alter table g1 add c as isnull(x * 2, 0) primary key
go
create table g2 (x int); alter table g2 add c as x * 2 primary key
go
create table g3 (x int not null, y int not null, index ci clustered (x)); alter table g3 add z int not null constraint q3 unique clustered
go
create table g4 (x int); alter table g4 add a int unique clustered, b int not null primary key
go
select name, type_desc from sys.indexes where object_id = object_id('g4') and type = 1 and is_primary_key = 0 or object_id = object_id('g4') and type = 2 and is_primary_key = 1
go
create table g5 (x int, r rowversion default 1)
go
create table g6 (x int, c as x + 1, cs xml column_set for all_sparse_columns, s int sparse); alter table g6 add default 'x' for cs
go
create table g7 (x int sparse constraint d7 default 5)
go
create table g8 (x sysname null sparse, y sysname sparse null)
go
create table g9 (r rowversion); alter table g9 add r2 rowversion
go
create table h1 (x int, c as x + 1 persisted, constraint ph primary key (c), y as x + 2 persisted not null)
go
create table h2 (a int, b int, c as a + b persisted, check (d > 0), d int, foreign key (nosuch) references h2 (a))
go
create table #h3 (a int, primary key (b), b int not null, foreign key (c) references h2 (a), c int); insert #h3 values (1, 1, 1); insert #h3 values (1, 1, 1)
go

-- ## tables 4
create type tnn from int not null
go
create type tnl from int null
go
create type vv from varchar(5) not null
go
create table n1 (a sysname, b tnn, c tnl, d int, e vv); alter table n1 add a2 sysname, b2 tnn, c2 tnl, d2 int, e2 vv
go
select name, is_nullable from sys.columns where object_id = object_id('n1') order by column_id
go
create table n2 (a int); insert n2 values (1); alter table n2 add b tnn
go
create table n3 (a int); alter table n3 alter column a tnn
go
select is_nullable from sys.columns where object_id = object_id('n3')
go
create table n4 (a int); alter table n4 alter column a sysname
go
select is_nullable from sys.columns where object_id = object_id('n4')
go
create table n5 (a int); alter table n5 add b sysname primary key
go
create table n6 (a int); alter table n6 add b tnn, primary key (b)
go
create table n7 (a int); alter table n7 add b sysname identity
go
declare @t table (a sysname, b tnn); insert @t default values
go
create table #n8 (a sysname); insert #n8 default values
go
create table fx (i int not null, s varchar(20), f float, d datetime, sv sql_variant)
go
alter table fx add c0 as datepart(year, s)
go
alter table fx add c1 as year(s)
go
alter table fx add c2 as month(s)
go
alter table fx add c3 as day(s)
go
alter table fx add c4 as datediff(day, s, s)
go
alter table fx add c5 as datediff(day, d, s)
go
alter table fx add c6 as dateadd(day, 1, s)
go
alter table fx add c7 as eomonth(s)
go
alter table fx add c8 as datename(month, d)
go
alter table fx add c9 as datename(year, d)
go
alter table fx add c10 as datepart(weekday, d)
go
alter table fx add c11 as datepart(week, d)
go
alter table fx add c12 as datepart(iso_week, d)
go
alter table fx add c13 as datediff(day, d, d)
go
alter table fx add c14 as dateadd(day, 1, d)
go
alter table fx add c15 as datetrunc(day, d)
go
alter table fx add c16 as isdate(s)
go
alter table fx add c17 as datepart(hour, '10:00')
go
alter table fx add c18 as year('20200101')
go
alter table fx add c19 as datediff(day, '20200101', d)
go
alter table fx add c20 as dateadd(day, 1, '20200101')
go
alter table fx add c21 as year(convert(date, s))
go
alter table fx add c22 as year(convert(date, s, 112))
go
alter table fx add c23 as year(isnull(s, 'x'))
go
alter table fx add c24 as year(sv)
go
alter table fx add c25 as year(i)
go
alter table fx add c26 as datefromparts(i, i, i)
go
alter table fx add c27 as switchoffset(s, '+01:00')
go
alter table fx add c28 as dateadd(day, s, d)
go
alter table fx add c29 as day(d)
go
alter table fx add c30 as abs(s)
go
alter table fx add c31 as sqrt(i)
go
alter table fx add c32 as power(i, 2)
go
alter table fx add c33 as power(f, 2)
go
alter table fx add c34 as s * 1
go
alter table fx add c35 as s * 1.0e0
go
alter table fx add c36 as convert(float, s)
go
alter table fx add c37 as convert(float, i)
go
alter table fx add c38 as convert(int, f)
go
alter table fx add c39 as round(f, 2)
go
alter table fx add c40 as ceiling(s)
go
alter table fx add c41 as floor(s)
go
alter table fx add c42 as sign(s)
go
alter table fx add c43 as exp(i)
go
alter table fx add c44 as log(i)
go
alter table fx add c45 as rand(i)
go
alter table fx add c46 as isnumeric(s)
go
alter table fx add c47 as str(i)
go
alter table fx add c48 as str(f)
go
alter table fx add c49 as convert(varchar(9), f)
go
alter table fx add c50 as abs(f)
go
alter table fx add c51 as cast(i as real)
go
alter table fx add c52 as i * 1e0
go
alter table fx add c53 as case when f > 1 then 1 else 0 end
go
alter table fx add c54 as isnull(f, 0)
go
alter table fx add c55 as len(f)
go
alter table fx add c56 as radians(i)
go
alter table fx add c57 as sin(s)
go
alter table fx add c58 as square(i)
go
alter table fx add c59 as pi()
go
alter table fx add c60 as checksum(f)
go
alter table fx add c61 as concat(f, 'a')
go
alter table fx add c62 as upper(s)
go
alter table fx add c63 as convert(decimal(9, 2), f)
go
alter table fx add c64 as -convert(float, i)
go
alter table fx add c65 as coalesce(f, i)
go
select name, columnproperty(object_id, name, 'IsDeterministic') d, columnproperty(object_id, name, 'IsPrecise') p, columnproperty(object_id, name, 'IsIndexable') x from sys.computed_columns where object_id = object_id('fx') order by column_id
go

-- ## tables 5
create table r1 (r rowversion, i int, u as upper(r), l as lower(r), lt as left(r, 3), rt as right(r, 3), s as substring(r, 1, 3), lr as ltrim(r), rr as rtrim(r), rv as reverse(r), rp as replicate(r, 2), rc as replace(r, 'a', 'b'), st as stuff(r, 1, 1, 'a'), t as trim(r), tr as translate(r, 'a', 'b'), q as quotename(r), ln as len(r), ch as charindex('a', r), sx as soundex(r), un as unicode(r), a as ascii(r))
go
select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('r1') and is_computed = 1 order by column_id
go
create table r2 (r rowversion, u as upper(r))
go
create table r3 (r rowversion, l as lower(r))
go
create table r4 (r rowversion, l as left(r, 3))
go
create table r5 (r rowversion, l as right(r, 3))
go
create table r6 (r rowversion, l as substring(r, 1, 3))
go
create table r7 (r rowversion, l as ltrim(r))
go
create table r8 (r rowversion, l as reverse(r))
go
create table r9 (r rowversion, l as replicate(r, 2))
go
create table ra (r rowversion, l as replace(r, 'a', 'b'))
go
create table rb (r rowversion, l as stuff(r, 1, 1, 'a'))
go
create table rc (r rowversion, l as trim(r))
go
create table rd (r rowversion, l as isnull(r, 0x01))
go
create table re (r rowversion, l as coalesce(r, 0x01))
go
create table rf (r rowversion, l as case when 1 = 1 then r end)
go
create table rg (r rowversion, l as r + 0x01)
go
create table rh (r rowversion, l as r + 'a')
go
create table ri (r rowversion, l as cast(r as varchar))
go
create table rj (b varbinary(16), c binary(4), u as upper(b), l as lower(c), lt as left(b, 3), lr as ltrim(b), rp as replicate(b, 2))
go
select object_name(object_id), name, type_name(user_type_id), max_length from sys.columns where object_id in (object_id('r2'), object_id('r3'), object_id('r4'), object_id('r5'), object_id('r6'), object_id('r7'), object_id('r8'), object_id('r9'), object_id('ra'), object_id('rb'), object_id('rc'), object_id('rd'), object_id('re'), object_id('rf'), object_id('rg'), object_id('rh'), object_id('ri'), object_id('rj')) and is_computed = 1 order by 1, column_id
go
create table k1 (a int sparse, b int unique with (data_compression = page))
go
create table k2 (a int sparse, b int primary key nonclustered with (data_compression = row))
go
create table k3 (a int sparse, b int, index i (b) with (data_compression = page))
go
create table k4 (a int sparse, b int); create index i on k4 (b) with (data_compression = page)
go
create table k5 (a int sparse, b int); alter table k5 add constraint q unique (b) with (data_compression = page)
go
create table k6 (a int, b int); create index i on k6 (b) with (data_compression = page); alter table k6 add c int sparse
go
create table k7 (a int sparse, b int) with (data_compression = page)
go
create table k8 (a varchar(5) collate Latin1_General_CS_AS, b varchar(5)); alter table k8 add c as concat(a, b)
go
alter table k8 add c as a + b
go
create table k9 (a varchar(5) collate Latin1_General_CS_AS, b varchar(5), c as concat(a, b))
go
create table l1 (f float, c as f * f, index ix (c))
go
create table l2 (f float, c as f * f unique)
go
create table l3 (f datetime, c as datename(month, f), index ix (c))
go
create table l4 (g uniqueidentifier, b varbinary(16), d decimal(9, 2), f float, dt date, i int, v varchar(5), n nvarchar(5), t bit)
go
create index i1 on l4 (i) where g = 5
go
create index i2 on l4 (i) where g <> 5 and g >= 1
go
create index i3 on l4 (i) where b = 3
go
create index i4 on l4 (i) where d = 'x'
go
create index i5 on l4 (i) where f = 'x'
go
create index i6 on l4 (i) where dt = 'x'
go
create index i7 on l4 (i) where i = 'x'
go
create index i8 on l4 (i) where i = '5'
go
create index i9 on l4 (i) where g = 'x'
go
create index ia on l4 (i) where dt = 5
go
create index ib on l4 (i) where i = 5000000000
go
create index ic on l4 (i) where t = 5
go
create index id on l4 (i) where d in (1, 'x')
go
create index ie on l4 (i) where v = 5
go
create index if1 on l4 (i) where b = 'x'
go
create index ig on l4 (i) where dt = '20200101'
go
create index ih on l4 (i) where i = 1.5
go

-- ## tables 6
create table fx (i int not null, s varchar(20), f float, d datetime, dec decimal(9, 2), m money, n nvarchar(9), b varbinary(9), dt date, tm time)
go
alter table fx add c0 as power(dec, 2)
go
alter table fx add c1 as degrees(i)
go
alter table fx add c2 as degrees(dec)
go
alter table fx add c3 as radians(dec)
go
alter table fx add c4 as radians(m)
go
alter table fx add c5 as abs(dec)
go
alter table fx add c6 as sign(i)
go
alter table fx add c7 as ceiling(dec)
go
alter table fx add c8 as round(dec, 1)
go
alter table fx add c9 as round(s, 1)
go
alter table fx add c10 as abs(s) + 1
go
alter table fx add c11 as -abs(s)
go
alter table fx add c12 as abs(isnull(s, '1'))
go
alter table fx add c13 as power(s, 2)
go
alter table fx add c14 as radians(s)
go
alter table fx add c15 as degrees(s)
go
alter table fx add c16 as abs(n)
go
alter table fx add c17 as sign(n)
go
alter table fx add c18 as abs(s) * 2
go
alter table fx add c19 as convert(int, abs(s))
go
alter table fx add c20 as ceiling(abs(s))
go
alter table fx add c21 as abs(ceiling(n))
go
alter table fx add c22 as round(abs(s), 1)
go
alter table fx add c23 as isnull(abs(s), 0)
go
alter table fx add c24 as case when abs(s) > 1 then 1 else 0 end
go
alter table fx add c25 as power(i, i)
go
alter table fx add c26 as power(2, i)
go
alter table fx add c27 as power(m, 2)
go
alter table fx add c28 as convert(int, power(i, 2))
go
alter table fx add c29 as abs(m)
go
alter table fx add c30 as round(m, 1)
go
alter table fx add c31 as sign(dec)
go
alter table fx add c32 as log(i, 2)
go
alter table fx add c33 as log10(i)
go
alter table fx add c34 as convert(varchar(30), abs(s))
go
alter table fx add c35 as concat(abs(s), 'a')
go
alter table fx add c36 as abs('5')
go
alter table fx add c37 as abs(i)
go
alter table fx add c38 as round(i, -1)
go
alter table fx add c39 as datediff(hour, tm, s)
go
alter table fx add c40 as todatetimeoffset(s, 0)
go
alter table fx add c41 as todatetimeoffset(d, 0)
go
alter table fx add c42 as datediff_big(day, s, d)
go
alter table fx add c43 as dateadd(day, datediff(day, 0, d), 0)
go
alter table fx add c44 as datediff(day, 0, d)
go
alter table fx add c45 as dateadd(month, 1, n)
go
alter table fx add c46 as datepart(year, dt)
go
alter table fx add c47 as date_bucket(day, 1, dt)
go
alter table fx add c48 as datetrunc(day, s)
go
alter table fx add c49 as dateadd(day, 1, isnull(d, s))
go
alter table fx add c50 as dateadd(day, 1, convert(date, d))
go
alter table fx add c51 as year(coalesce(s, d))
go
alter table fx add c52 as year(b)
go
alter table fx add c53 as datediff(day, convert(datetime, s, 120), d)
go
alter table fx add c54 as day(case when i = 1 then s else s end)
go
alter table fx add c55 as datepart(year, left(s, 4))
go
alter table fx add c56 as datediff(day, i, d)
go
alter table fx add c57 as year(dec)
go
alter table fx add c58 as eomonth(d, 1)
go
alter table fx add c59 as eomonth(n, 1)
go
alter table fx add c60 as least(d, s)
go
alter table fx add c61 as isdate(n)
go
alter table fx add c62 as format(d, 'd')
go
alter table fx add c63 as try_convert(date, s, 112)
go
alter table fx add c64 as convert(datetime2, n)
go
alter table fx add c65 as cast(d as varchar(20))
go
alter table fx add c66 as str(i)
go
alter table fx add c67 as str(dec, 5, 1)
go
alter table fx add c68 as len(s)
go
alter table fx add c69 as greatest(f, 1)
go
alter table fx add c70 as nullif(f, 1)
go
alter table fx add c71 as iif(i = 1, 1e0, 2)
go
alter table fx add c72 as sum(1) over ()
go
select name, columnproperty(object_id, name, 'IsDeterministic') d, columnproperty(object_id, name, 'IsPrecise') p, columnproperty(object_id, name, 'IsIndexable') x from sys.computed_columns where object_id = object_id('fx') order by column_id
go

-- ## tables 7
create table r (id int, r rowversion); insert r (id) values (1)
go
select datalength(upper(r)), datalength(lower(r)), datalength(left(r, 3)), datalength(right(r, 3)), datalength(ltrim(r)), datalength(reverse(r)), datalength(replicate(r, 2)), datalength(replace(r, 'a', 'b')), len(r) from r
go
select datalength(substring(r, 1, 3)), convert(int, substring(r, 1, 1)) from r
go
select datalength(stuff(r, 1, 1, 'a')) from r
go
select datalength(concat(r, 'a')), datalength(concat_ws('-', r, r)) from r
go
select charindex('zz', r), patindex('%zz%', r) from r
go
select substring(r, 1, 2) as s, upper(r) as u, left(r, 2) as l into r2 from r; select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('r2')
go
create table c1 (a int sparse, b int); alter table c1 rebuild with (data_compression = page)
go
create table c2 (a int sparse, b int, index i (b)); alter index i on c2 rebuild with (data_compression = page)
go
create table c3 (a int sparse, b int) with (data_compression = row)
go
create table c4 (a int, b int) with (data_compression = row); alter table c4 add c int sparse
go
create table c5 (a int, b int) with (data_compression = row); alter table c5 add c int sparse, d int
go
create table c6 (a int, b int); alter table c6 alter column b int sparse; alter table c6 rebuild with (data_compression = page)
go
create table c7 (a int, b int) with (data_compression = page); alter table c7 alter column b add sparse
go
create table c8 (a int, b int sparse); alter table c8 alter column b drop sparse; alter table c8 rebuild with (data_compression = page)
go
create table c9 (id int primary key, x xml column_set for all_sparse_columns) with (data_compression = page)
go

-- ## tables 8
create table t (e int, f int not null)
go
create index i1 on t (e) where e > 0
if not exists (select 1 from t) select 1
go
create index i2 on t (e) where e > 0
drop table if exists u
go
create index i3 on t (e) where e > 0
create table u (a int not null)
go
create index i4 on t (e) where e > 0
select 1 where 1 not in (2)
go
create index i5 on t (e) where e > 0
with c as (select 1 a) select * from c
go
create index i6 on t (e)
with c as (select 1 a) select * from c
go
create index i7 on t (e) where e > 0 with (fillfactor = 80)
if exists (select 1 from t) select 2
go
create index i8 on t (e) where e in (1, 2)
declare @x int = 1; if not @x = 2 select 3
go
create table u2 (a int, index i (a) where a > 0)
if not exists (select 1 from t) select 4
go
declare @t table (a int, index i (a) where a > 0)
if not exists (select 1 from @t) select 5
go
create index i9 on t (e) where e > 0
update t set e = 1 where e not in (2)
go
create statistics s1 on t (e) where e > 0
if not exists (select 1 from t) select 6
go
create index ia on t (e) where e is not null
begin try select 1 where not 1 = 2 end try begin catch end catch
go
create index ib on t (e) where e > 0
while not exists (select 1 from t) break
go
create index ic on t (e) where e > 0
exec sp_executesql N'select 7'
go
create index id on t (e) where e > 0 or e < 5
go
create index ie on t (e) where not e > 0
go
create index ig on t (e) where e > 0 and not e = 5
go
create index ih on t (e) where e between 1 and 5
go
create index ij on t (e) where e like 'x'
go
create index ik on t (e) where e not in (1)
go

-- ## tables 9
create table n1 (b int); create table n2 (b int); create table n3 (b int); create table n4 (b int); create table n5 (b int); create table n6 (b int, c as b + 1); create table n7 (b int not null constraint pk7 primary key); create table n8 (b int)
go
select 'ran'; alter table n1 alter column b int not null; alter table n1 add constraint k1 primary key (b); select 'done'
go
select 'ran'; if 1 = 0 alter table n2 add constraint k2 primary key (b); select 'done'
go
select 'ran'; drop table n3; create table n3 (b int not null); alter table n3 add constraint k3 primary key (b); select 'done'
go
select 'ran'; create table m1 (b int not null); alter table m1 add constraint km1 primary key (b); select 'done'
go
select 'ran'; create table m2 (b int); alter table m2 add constraint km2 primary key (b); select 'done'
go
select 'ran'; alter table n4 alter column b int not null; exec ('alter table n4 add constraint k4 primary key (b)'); select 'done'
go
select 'ran'; alter table n5 add constraint ck5 check (nosuch > 1); select 'done'
go
select 'ran'; alter table n5 add z int; alter table n5 add constraint ck5 check (z > 1); select 'done'
go
select 'ran'; if 1 = 0 alter table n5 add constraint ck6 check (nosuch > 1); select 'done'
go
select 'ran'; alter table n6 drop column c; alter table n6 add c int not null default 1; alter table n6 add constraint k6 primary key (c); select 'done'
go
select 'ran'; alter table n7 drop constraint pk7; alter table n7 add constraint pk7b primary key (b); select 'done'
go
select 'ran'; alter table n8 add constraint d8 default getdate() for b; select 'done'
go
create table n9 (x xml); select 1
go
select 'ran'; alter table n9 add constraint d9 default getdate() for x; select 'done'
go
select 'ran'; alter table n9 add constraint d9 default 'a' for nosuch; select 'done'
go
select 'ran'; alter table n9 add y int; alter table n9 add constraint d9 default 'a' for y; select 'done'
go
select 'ran'; alter table nosuch add constraint d9 default 'a' for y; select 'done'
go
create procedure q1 as begin alter table n8 add constraint k8 primary key (b) end
go
exec q1
go
create procedure q2 as begin alter table n8 add constraint c8 check (nosuch > 1) end
go
exec q2
go
create procedure q3 as begin alter table n8 add g xml unique end
go
exec q3
go
select 'ran'; alter table n8 add g int null, constraint k8 primary key (g); select 'done'
go
select 'ran'; alter table n8 add h int, constraint k8 primary key (h); select 'done'
go

-- ## tables 10
create table p1 (b int); create table #p2 (b int); create table p3 (b int)
go
select 'ran'; alter table #p2 alter column b int not null; alter table #p2 add primary key (b); select 'done'
go
create procedure mp as begin select 'ran'; alter table p1 alter column b int not null; alter table p1 add primary key (b); select 'done' end
go
exec mp
go
create procedure mq as begin select 'ran'; create table #q (b int); alter table #q alter column b int not null; alter table #q add primary key (b); select 'done' end
go
exec mq
go
create trigger tg on p3 after insert as begin alter table p1 alter column b int not null; alter table p1 add primary key (b) end
go
insert p3 values (1)
go
select 'ran'; exec ('alter table p1 alter column b int not null; alter table p1 add primary key (b)'); select 'done'
go
select 'ran'; if object_id('p1') is null begin create table p1 (b int not null); end; alter table p1 add constraint kp primary key (b); select 'done'
go
select 'ran'; if object_id('nosuch') is not null alter table nosuch add constraint kp primary key (b); select 'done'
go
select 'ran'; begin try alter table p1 add constraint kp primary key (b) end try begin catch select 'caught' end catch; select 'done'
go
sp_executesql N'select ''ran''; alter table p1 add constraint kp primary key (b)'
go

-- ## tables 11
create table al (id int not null, b int, x xml, vc varchar(9), t text)
go
create procedure r1 as begin alter table al add g nosuchtype end
go
create procedure r2 as begin create index i on al (nosuch) end
go
create procedure r3 as begin alter table al add g int check (nosuch > 1) end
go
create procedure r4 as begin alter table al add constraint d default getdate() for x end
go
create procedure r5 as begin alter table al alter column b nosuchtype end
go
create procedure r6 as begin alter table al add b2 as nosuch + 1; select nosuch2 from al end
go
create procedure r7 as begin alter table al add constraint u unique (id, id); select nosuch2 from al end
go
create procedure r8 as begin alter table al drop column b, b; select nosuch2 from al end
go
create procedure r9 as begin create statistics s on al (id, id) end
go
create procedure ra as begin alter table al add g int, g int end
go
create procedure rb as begin alter table al add g varchar(5) collate nosuch end
go
create procedure rc as begin alter table al add g int identity null end
go
create procedure rd as begin create unique index i on al (id) include (id) end
go
create procedure re as begin alter table al add g varchar(9000) end
go
create procedure rf as begin alter table al add g int default nosuch end
go
create procedure rg as begin alter table al add g int default (select 1) end
go
alter table al add constraint c1 check (convert(xml, b) is null)
go
alter table al add constraint c1 check (x = x)
go
alter table al add constraint c1 check (x + 1 > 2)
go
alter table al add constraint c1 check (convert(int, x) > 2)
go
alter table al add constraint c1 check (len(t) > 2)
go
alter table al add constraint c1 check (abs(x) > 2)
go
alter table al add constraint c1 check (b = getdate())
go
alter table al add constraint c1 check (b between 1 and x)
go
alter table al add constraint c1 check (dbo.nosuch(b) = 1)
go
alter table al add constraint c1 check (nosuch(b) = 1)
go
alter table al add constraint c1 check (vc = vc collate Latin1_General_CS_AS and vc collate Greek_CI_AS = vc collate Latin1_General_CS_AS)
go
alter table al add g int, check (nosuch > 0)
go
alter table al add g int, check (g > getdate() + x)
go

-- ## tables 12
create table rf (id int primary key); create table rn (id int primary key)
go
create table f1 (i int identity references rf on delete cascade)
go
create table f2 (i int identity references rf on update cascade)
go
create table f3 (i int identity references rf on delete set null)
go
create table f4 (i int identity references rf on delete set default)
go
create table f5 (i int identity references rf on update set null)
go
create table f6 (i int identity not null constraint fk6 references rf on update set default)
go
create table f7 (i int identity); alter table f7 add constraint fk7 foreign key (i) references rf on update cascade
go
create table f8 (i int not null references rf on delete set null)
go
create table f9 (i int not null references rf on delete set default)
go
create table g1 (i int identity not null, j int); alter table g1 alter column i int null
go
alter table g1 alter column i bigint
go
select name, is_nullable, is_identity, type_name(user_type_id) from sys.columns where object_id = object_id('g1')
go
alter table g1 alter column i varchar(9)
go
alter table g1 alter column i decimal(9, 2)
go
alter table g1 alter column i decimal(9, 0)
go
alter table g1 alter column i sysname
go
create table g2 (i int, r rowversion, c as i + 1, x xml, t text); alter table g2 alter column r int
go
alter table g2 alter column t varchar(9)
go
alter table g2 alter column i rowversion
go
alter table g2 alter column i text
go
alter table g2 alter column i xml
go
alter table g2 alter column x nvarchar(max)
go
alter table g2 alter column i int not null default 1
go
alter table g2 alter column i int collate Latin1_General_CI_AS
go
alter table g2 alter column i sql_variant null
go
alter table g2 alter column i int
go

-- ## tables 13
create table v1 (a int, b varchar(9), d float, c1 as datepart(year, b), c2 as d * 2, c3 as datename(month, a))
go
create index i1 on v1 (a) include (c1)
go
create index i2 on v1 (a) include (c2)
go
create index i3 on v1 (a) include (c3)
go
create table v2 (a int, b varchar(9), c1 as datepart(year, b), index i (a) include (c1))
go
create table v3 (a int, d float, c2 as d * 2, index i (a) include (c2))
go
create index i4 on v1 (c1)
go

-- ## tables 14
create table t (id int not null primary key, v int null constraint df default 9); create table u (id int)
go
select 'first';
begin try alter table u add constraint pku primary key (id); end try begin catch select 'caught' end catch;
select 'after'
go
select 'first';
begin try alter table t add constraint pk2 primary key (v); end try begin catch select 'caught' end catch;
select 'after'
go
-- reconnect
create table t (id int not null primary key, v int null constraint df default 9)
go
create table u (id int); select 'first';
begin try alter table u add constraint pku primary key (id); end try begin catch select 'caught' end catch;
select 'after'
go

-- ## tables 15
create table a (x int not null, y int not null, z int)
go
alter table a add constraint k1 primary key (x), constraint k2 primary key (y)
go
select count(*) from sys.key_constraints where parent_object_id = object_id('a')
go
alter table a add constraint k1 primary key (x), constraint k2 primary key (z)
go
alter table a add g int not null primary key, constraint k2 primary key (y)
go

-- ## tables 16
create table #u (k int)
go
alter table #u add e int null
if 1 = 0 insert #u values (1)
select 'on' x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
if 1 = 1 select 'then' x else insert #u values (1)
select 'on' x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
while 1 = 0 insert #u values (1)
select 'on' x
go
-- reconnect
create table #u (k int, d int)
go
alter table #u drop column d
if 1 = 0 insert #u values (1, 2)
if 1 = 0 update #u set d = 1
if 1 = 0 select d from #u
if 1 = 0 insert #u (d) values (1)
if 1 = 0 delete #u where d = 1
if 1 = 0 insert #u (k, d) select 1, 2
if 1 = 0 insert #u select 1, 2
select 'on' x
go
-- reconnect
create table #u (k int, d int)
go
begin try select 1/0; end try begin catch alter table #u drop column d; if 1 = 0 insert #u values (1, 2); select 'c' x end catch
select 'on' x
go
-- reconnect
create table #u (k int, d int)
go
alter table #u drop column d
begin try select 1 a end try begin catch insert #u values (1, 2) end catch
select 'on' x
go
-- reconnect
create table #u (k int, d int)
go
drop table #u
create table #u (z varchar(9))
if 1 = 0 insert #u values (1, 2)
if 1 = 0 select k + 1 from #u
insert #u values ('a'); select * from #u
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
goto done
insert #u values (1)
done: select 'on' x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
select 'on' x
return
insert #u values (1)
go
-- reconnect
create table #u (k int, d int)
go
alter table #u alter column d xml
if 1 = 0 select 1 from #u where d = 1
if 1 = 0 select distinct d from #u
select 'on' x
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
insert #u values (@i, 2)
select 1
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
insert #u values (@i, 2)
go
-- reconnect
create table #u (k int)
go
insert #u values ((select 1), 2)

select 1
go
-- reconnect
create table #u (k int)
go
insert #u values (abs(1), 2) select 1
go
-- reconnect
create table #u (k int)
go
insert #u values (abs(1), 2);
select 1
go
-- reconnect
create table #u (k int)
go
insert #u
values (abs(1),
2)
select 1
go
-- reconnect
create table #u (k int)
go
if 1 = 1
begin
insert #u values (abs(1), 2)
end
go

-- ## tables 17
create table t (a int); insert t values (1), (2), (3)
go
select count(distinct g), count(distinct r), count(distinct c), count(distinct d), count(distinct n), count(distinct w), count(distinct h), count(distinct q), count(distinct k), count(distinct s) from t
go
select x, datalength(x) from (select translate(0x41620063FF, 'A', 'B') x) z
go
select datalength(replace(cast(0x4100 as varbinary(10)), 0x41, 0x42)), replace(0x4142, 'A', 'C'), datalength(replace(0x4142, N'A', N'C'))
go
select datalength(reverse(0x410042)), datalength(upper(0x610062)), datalength(left(0x6100, 2)), datalength(stuff(0x410042, 1, 1, 'x')), datalength(translate(0x4100, 0x41, 0x42)), datalength(ltrim(0x2041)), datalength(replicate(0x4100, 2))
go
create table z1 (a int)
go
alter table z1 add z int; create index ix1 on z1 (z)
go
select 'ran'; alter table z1 add y int; create index ix2 on z1 (y); select 'done'
go
select 'ran'; create index ix3 on z1 (nosuch); select 'done'
go
select 'ran'; if 1 = 0 create index ix3 on z1 (nosuch); select 'done'
go
select 'ran'; create index ix3 on z1 (a) include (nosuch); select 'done'
go
select 'ran'; create index ix3 on z1 (a) where nosuch > 1; select 'done'
go
select 'ran'; create table z2 (a int); create index ix4 on z2 (nosuch); select 'done'
go
select 'ran'; create statistics st on z1 (nosuch); select 'done'
go
select 'ran'; create unique clustered index ix5 on z1 (nosuch); select 'done'
go
create type ty from varchar(9)
go
create table z3 (a ty collate Latin1_General_CS_AS)
go
create table z4 (a int, constraint dz default 1 for a)
go
create table z5 (a int constraint dz5 default 1); alter table z5 add b int constraint dz5 default 2
go
alter table z5 add b int constraint uz5 unique; alter table z5 add c int constraint uz5 unique
go
alter table z5 add x int, constraint u unique clustered (a, b), constraint pk primary key clustered (a)
go
alter table z5 add x int unique clustered, constraint u unique clustered (a, b)
go

-- ## tables 18
create table a1 (a int)
go
alter table a1 add x int not null default 'y'
go
alter table a1 add b datetime not null constraint df1 default '0001-01-01T00:00:00.000'
go
create table a2 (a int); insert a2 values (1); delete a2
go
alter table a2 add x int not null default 'y'
go
create table a3 (a int constraint dfq default 1)
go
alter table a3 add x int not null default 'y'
go
create table a4 (a int not null primary key)
go
alter table a4 add x int not null default 'y'
go
create table a5 (a int); alter table a5 add x int not null default 'y'
go
create table a6 (a int)
go
alter table a6 add x int not null default 'y', y int null
go
create table a7 (a int)
go
alter table a7 add x int not null default 'y' check (x > 0)
go
create table a8 (a int)
go
alter table a8 add x int not null default 'y' unique
go
create table a9 (a int)
go
alter table a9 add x int null default 'y' with values
go
create table b1 (a int)
go
alter table b1 add x tinyint not null default 300
go
create table b2 (a varchar(5) sparse null)
go
alter table b2 add x int not null default 'y'
go
create table b3 (a int); insert b3 values (1)
go
alter table b3 add x tinyint not null default 300
go
alter table b3 add x tinyint not null default -1
go
alter table b3 add x smallint not null default 70000
go
alter table b3 add x varchar(2) not null default 'abc'
go
alter table b3 add x nchar(2) not null default 'abc'
go
alter table b3 add x varbinary(2) not null default 0x010203
go
alter table b3 add x varchar(2) null default 'abc'
go
alter table b3 add y varchar(2) null default 'abc' with values
go
alter table b3 add z decimal(3, 1) not null default 123.45
go
select name from sys.columns where object_id = object_id('b3') order by column_id
go
insert a1 (a) values (1)
go

-- ## tables 19
create table e1 (a int); insert e1 values (1)
go
alter table e1 add x int not null default null
go
alter table e1 add y int not null default nullif(1, 1)
go
select count(*) from sys.columns where object_id = object_id('e1')
go
create table e2 (a int)
go
alter table e2 add x int not null default null
go
create table e3 (a int); insert e3 values (null), (2)
go
begin try alter table e3 add q as a + 1 persisted not null end try begin catch select error_number(), error_state(), xact_state() end catch; select count(*) from sys.columns where object_id = object_id('e3')
go
begin tran; begin try alter table e3 add q int not null default 'x' end try begin catch select error_number(), error_state(), xact_state() end catch; if @@trancount > 0 rollback; select count(*) from sys.columns where object_id = object_id('e3')
go
begin tran; begin try alter table e3 add q varchar(1) not null default 'xy' end try begin catch select error_number(), error_state(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table e3 add q as a + 1 persisted not null end try begin catch select error_number(), error_state(), xact_state() end catch; if @@trancount > 0 rollback
go
alter table e3 add q as a / 0 persisted; select 1
go
begin tran; alter table e3 add q int not null default 'x'; select @@trancount
go
if @@trancount > 0 rollback
go
alter table e3 add q varchar(3) not null default 1234
go
alter table e3 add q2 varchar(3) not null default 'ab     '
go
select q, datalength(q2) from e3
go
alter table e3 add q3 money not null default 'x'
go
alter table e3 add q4 char(5) not null default 'ab', q5 binary(3) not null default 0x01; select datalength(q4), q5 from e3
go

-- ## tables 20
create table e1 (a int); insert e1 values (1)
go
alter table e1 add x int not null default null
go
alter table e1 add y int not null default nullif(1, 1)
go
select count(*) from sys.columns where object_id = object_id('e1')
go
-- reconnect
create table e2 (a int)
go
alter table e2 add x int not null default null
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
begin try alter table e3 add q as a + 1 persisted not null end try begin catch select error_number(), error_state(), xact_state() end catch; select count(*) from sys.columns where object_id = object_id('e3')
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
begin tran; begin try alter table e3 add q int not null default 'x' end try begin catch select error_number(), error_state(), xact_state() end catch; if @@trancount > 0 rollback; select count(*) from sys.columns where object_id = object_id('e3')
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
begin tran; begin try alter table e3 add q varchar(1) not null default 'xy' end try begin catch select error_number(), error_state(), xact_state() end catch; if @@trancount > 0 rollback
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
begin tran; begin try alter table e3 add q as a + 1 persisted not null end try begin catch select error_number(), error_state(), xact_state() end catch; if @@trancount > 0 rollback
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
alter table e3 add q as a / 0 persisted; select 1
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
begin tran; alter table e3 add q int not null default 'x'; select @@trancount
go
if @@trancount > 0 rollback
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
alter table e3 add q varchar(3) not null default 1234
go
alter table e3 add q2 varchar(3) not null default 'ab     '
go
select q, datalength(q2) from e3
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
alter table e3 add q3 money not null default 'x'
go
-- reconnect
create table e3 (a int); insert e3 values (null), (2)
go
alter table e3 add q4 char(5) not null default 'ab', q5 binary(3) not null default 0x01; select datalength(q4), q5 from e3
go

-- ## tables 21
create table #a (id int constraint zzpk primary key, b int)
go
create table #b (id int constraint zzpk primary key)
go
create table #c (id int not null); alter table #c add constraint zzpk primary key (id)
go
alter table #c add q int constraint zzpk default 1
go
alter table #a add constraint zzck check (b > 0)
go
alter table #c add constraint zzck check (id > 0)
go
create table p1 (id int constraint zzpk primary key)
go
create table #d (id int constraint zzdf default 1); create table #e (id int constraint zzdf default 1)
go
create type al from varchar(9)
go
create table u (a int)
go
alter table u add b al collate database_default
go
create table u2 (b al collate database_default)
go
alter table u add c varchar(9) collate database_default; select collation_name from sys.columns where object_id = object_id('u') and name = 'c'
go
declare @t table (b al collate database_default)
go

-- ## tables 22
create table zz_g1 (a int, b text) on 'PRIMARY' textimage_on 'PRIMARY'
go
create table zz_g2 (a int constraint zz_g2p primary key nonclustered on 'PRIMARY', b int unique with (fillfactor = 90) on 'default') on N'default'
go
create table zz_g3 (a int, b text) on 'zzno'
go
create table zz_g3 (a int, b text) textimage_on 'zzno'
go
create table zz_g3 (a int, b text) on [PRIMARY] textimage_on 'PRIMARY'
go
create index zz_gx on zz_g1(a) with (fillfactor = 80) on 'PRIMARY'
go
create index zz_gy on zz_g1(a) on 'zzno'
go
create clustered index zz_gz on zz_g1(a) on 'primary'
go
alter table zz_g1 add constraint zz_gp unique (a) on 'PRIMARY'
go
drop index zz_gz on zz_g1 with (move to 'PRIMARY')
go
create table zz_g4 (a int) on 'PRIMARY'(a)
go
create table zz_g4 (a int) on ''
go
create table zz_g4 (a int) on 'primary' with (data_compression = none)
go
create table zz_g5 (a int) on "PRIMARY"
go
create columnstore index zz_gc on zz_g1(a) on 'PRIMARY'
go
alter table zz_g2 drop constraint zz_g2p
go
drop table if exists zz_g1, zz_g2, zz_g3, zz_g4, zz_g5
go
create table #zz_g (a int) on 'PRIMARY'
go
declare @t table (a int primary key on 'PRIMARY')
go

-- ## tables 23
create table a1 (a int); insert a1 values (1)
go
alter table a1 add c sysname default null not null; select c from a1
go
alter table a1 add d sysname not null default null; select d from a1
go
alter table a1 add e int default null not null; select e from a1
go
alter table a1 add f nvarchar(128) not null default null
go
alter table a1 add g sysname not null
go
alter table a1 add h varchar(9) not null default cast(null as varchar(9))
go
create table a2 (a bit not null, b int); insert a2 values (0, 3), (0, 'x')
go
select count(*) from a2
go
alter table a2 add c4 sysname default null not null
go
select name, is_nullable from sys.columns where object_id in (object_id('a1'), object_id('a2'))
go
create type nn from int not null
go
alter table a1 add i nn default null; select i from a1
go
insert a1 (a) values (2)
go

-- ## tables 24
create table e1 (a int)
go
begin try alter table e1 add b int not null default 1/0; select 'after' end try begin catch select error_number(), error_state(), xact_state() end catch
go
begin tran; begin try alter table e1 add b int not null default 1/0 end try begin catch select error_number(), xact_state(), @@trancount end catch; select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; alter table e1 add b int not null default 1/0; select 'on', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin try exec('alter table e1 add b int not null default 1/0'); select 'after' end try begin catch select error_number(), error_state(), xact_state() end catch
go
insert e1 values (1)
go
begin try alter table e1 add b int not null default 1/0; select 'after' end try begin catch select error_number(), error_state(), xact_state() end catch
go
alter table e1 add b int not null default 1/0
go
alter table e1 add b int null default 1/0 with values
go
alter table e1 add b1 int null default 1/0
go
alter table e1 add c varchar(3) not null default left('abc', -1)
go

-- ## tables 25
create table p (id int constraint pk_p primary key nonclustered, n int, m int not null)
go
select 'before'; create table z (a int primary key clustered, index c clustered columnstore); select 'after'
go
select 'before'; create table z (a int, index j clustered (a), index c clustered columnstore); select 'after'
go
select 'before'; create table z (a int, index c clustered columnstore, index d clustered columnstore); select 'after'
go
select 'before'; create table z (a int, b xml, index c columnstore (b)); select 'after'
go
select 'before'; create table z (a int, index c columnstore (nosuch)); select 'after'
go
select 'before'; create table z (a int, index c columnstore (a, a)); select 'after'
go
select 'before'; alter table p add x int primary key clustered, y int unique clustered; select 'after'
go
select 'before'; alter table p add x int unique clustered, y int unique clustered; select 'after'
go
begin tran
go
create table z (a int, unique (a, a))
go
select @@trancount
go
create table z (a int primary key clustered, b int unique clustered)
go
select @@trancount
go
create table z (a int, index i (a), index i (a))
go
select @@trancount
go
create table z (a varchar(max) primary key)
go
select @@trancount
go
create table z (a int, index i (a) where b > 1)
go
select @@trancount
go
create table z (a int, foreign key (a) references p (id, m))
go
select @@trancount
go
alter table p add constraint q unique (n, n)
go
select @@trancount
go
alter table p add constraint q foreign key (n) references p (id, m)
go
select @@trancount
go
alter table p add constraint q foreign key (n, n) references p (id, m)
go
select @@trancount
go
alter table p add constraint q foreign key (n, m) references p (id, id)
go
select @@trancount; rollback
go
create table z (a int, b int, foreign key (a, b) references p (id, id))
go
create table z (a int, constraint i unique (a), index i (a))
go
create table #z (a int, foreign key (a, a) references p (id, id))
go
create table #z2 (a int, foreign key (a) references p (id, id))
go
create table z (a int, c as a * 2, index i (a) where c > 1)
go
select 'before'; if 1 = 0 create table z (a int, c as a * 2, index i (a) where c > 1)
go
select 'before'; if 1 = 0 create table z (a text, b int, index i (b) include (a))
go

-- ## tables 26
create table p (id int constraint pk_p primary key, n int)
go
create table z (a int, b int, constraint fk foreign key (a, b) references p)
go
create table z (a int, b int, foreign key (a, b) references p)
go
create table z (a int foreign key (a, b) references p (id))
go
create table z (a int foreign key references p (id, n))
go
create table z (a int references p (id, n))
go
alter table p add x int references p (id, n)
go
create table z (a varchar(max), index c columnstore (a))
go
create table z (a geometry, index c columnstore (a))
go
create table z (a sql_variant, index c columnstore (a))
go
create table z (a text, index c columnstore (a))
go
create table z (a rowversion, index c columnstore (a))
go
create table z (a hierarchyid, index c columnstore (a))
go
create table z (a int, b as a * 2, index c columnstore (b))
go
create table z (a xml, index c clustered columnstore)
go
create table z (a int, index c columnstore (a), index d columnstore (a))
go
alter table p add constraint pk_p foreign key (n, n) references p (id)
go
alter table p add constraint pk_p unique (n, n)
go
alter table p add constraint fk9 foreign key (n, id) references p
go
if 1 = 0 alter table p add constraint q9 unique (n, n)
go
if 1 = 0 alter table p add constraint q9 unique (nosuch)
go
if 1 = 0 create table z (a int, b int, foreign key (a, b) references p)
go
if 1 = 0 create type tz as table (a int, unique (a, a))
go
create table zc (a int, c as a * 2, index i (a) where c > 1)
go
create table zd (a int, c as a * 2 persisted, index i (a) where c > 1)
go
select o.name, i.name, i.has_filter, i.filter_definition from sys.indexes i join sys.objects o on o.object_id = i.object_id where o.name in ('zc', 'zd') and i.name is not null
go

-- ## tables 27
create table p (id int constraint pk_p primary key, n int constraint df default 1 constraint ck check (n > 0))
go
begin tran
go
alter table p drop constraint ck, ck
go
select @@trancount
go
alter table p add constraint c2 check (n > 1), constraint c2 check (n > 2)
go
select @@trancount
go
begin try exec ('alter table p add constraint c2 check (n > 1), constraint c2 check (n > 2)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount
go
begin try exec ('create table zz (a int, foreign key (a, a) references p (id, n))') end try begin catch select error_number(), xact_state() end catch
go
begin try exec ('create table zz (a int, unique (a, a))') end try begin catch select error_number(), xact_state() end catch
go
create table zz (a int, index i (a) include (nosuch))
go
select @@trancount
go

-- ## tables 28
alter table t alter column b add not for replication
go
alter table t alter column b add sparse
go
alter table t alter column b drop sparse
go
alter table t alter column r drop rowguidcol
go
alter table t alter column r add rowguidcol
go
alter table t alter column i drop not for replication
go
alter table t alter column i add not for replication
go
alter table t alter column a int not null
go
select name, is_sparse, is_rowguidcol from sys.columns where object_id = object_id('t') order by column_id; select is_not_for_replication from sys.identity_columns where object_id = object_id('t')
go
alter table t add p as a * 2; alter table t alter column p add persisted
go
select is_persisted from sys.computed_columns where object_id = object_id('t')
go
alter table t alter column p drop persisted
go
alter table t alter column a add hidden
go
-- reconnect
create sequence sq as int start with 5
go
create table t (a int primary key, b int)
go
insert t values (1 / 0, next value for sq)
go
select current_value from sys.sequences where name = 'sq'
go
insert t values (1, next value for sq)
go
insert t values (1, next value for sq)
go
insert t values (2, next value for sq)
go
select * from t order by a
go
-- reconnect
create table t (a int)
go
alter sequence nosuch restart with 1; print 'on'
go
drop sequence nosuch; print 'on'
go
alter table nosuch add x int; print 'on'
go
alter index nosuch on t rebuild; print 'on'
go
alter view nosuch as select 1 a
go
drop view nosuch; print 'on'
go
exec ('alter procedure nosuch as select 1'); print 'on'
go
alter schema dbo transfer nosuch.t; print 'on'
go
create index ix on nosuch (a); print 'on'
go
drop index nosuch on t; print 'on'
go
truncate table nosuch; print 'on'
go
create table t (a int); print 'on'
go
create synonym sy for t; create synonym sy for t; print 'on'
go
drop synonym nosuch; print 'on'
go
create type ty from int; create type ty from int; print 'on'
go
drop type nosuch; print 'on'
go
alter trigger nosuch on t after insert as select 1
go
enable trigger nosuch on t; print 'on'
go
create statistics st on t (nosuch); print 'on'
go
alter table t drop constraint nosuch, column nosuch; print 'on'
go

-- ## tables 29
create table t (a int, i int identity)
go
begin tran; alter table t alter column i add not for replication; select is_not_for_replication r from sys.identity_columns where object_id = object_id('t'); rollback; select is_not_for_replication r from sys.identity_columns where object_id = object_id('t')
go
alter table t alter column i add not for replication; alter table t alter column i add not for replication; select columnproperty(object_id('t'), 'i', 'IsIdNotForRepl') p
go
alter table t alter column i drop not for replication; select columnproperty(object_id('t'), 'i', 'IsIdNotForRepl') p; insert t values (1); select i from t
go
alter table t alter column a drop not for replication; print 'on'
go
alter table t alter column nosuch add not for replication
go
alter table t alter column i add not null
go
create sequence sq; alter sequence nosuch restart; print 'on'
go
begin tran; alter sequence nosuch restart
go
select @@trancount c; if @@trancount > 0 rollback
go
begin try alter sequence nosuch restart end try begin catch print error_number() end catch; print 'on'
go

-- ## tables 30
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(30) not null default (0x41000000)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(30) not null default (0x000000)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(30) not null default (0x)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(max) not null default (0x410000)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v binary(4) not null default (0x4100)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('   ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(max) not null default ('a  ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v nvarchar(10) not null default (N'a  ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v nvarchar(max) not null default (N'a  ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v char(4) not null default ('a ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v nchar(4) not null default (N'a ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a' + '  ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default (concat('a', '  '))
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default (cast('a  ' as varchar(10)))
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a	')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default (replicate('a ', 2))
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v sql_variant not null default ('a  ')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v sql_variant not null default (0x4100)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v xml not null default ('<a> b  </a>')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(9) not null default (256)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varbinary(9) not null default (cast(256 as varbinary(9)))
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v datetime2(3) not null default ('2020-01-01')
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v decimal(9,3) not null default (1.5)
go
select datalength(v), v from zz_g
go
insert zz_g (k) values (2); select k, datalength(v) from zz_g order by k
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) null default ('a  ') with values
go
select datalength(v), v from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) null default ('a  ')
go
select datalength(v), v from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  '), w varchar(10) not null default ('b  ')
go
select datalength(v), datalength(w) from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ')
go
alter table zz_g rebuild; select datalength(v) from zz_g; update zz_g set k = 2; select datalength(v) from zz_g; select k, v + '|' from zz_g where v = 'a'
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
set ansi_padding off; alter table zz_g add v varchar(10) not null default ('a  ')
go
select datalength(v), v from zz_g
go
set ansi_padding on
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null constraint zz_uq default ('a  ') check (len(v) > 0)
go
select datalength(v), v from zz_g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) not null default ('a  ') unique
go
select datalength(v), v from zz_g
go
create table #g (k int); insert #g values (1); alter table #g add v varchar(10) not null default ('a  '); exec('select datalength(v) from #g'); drop table #g
go
drop table if exists zz_g; create table zz_g (k int); insert zz_g values (1)
go
alter table zz_g add v varchar(10) collate Latin1_General_100_CI_AS_SC_UTF8 not null default ('a  ')
go
select datalength(v), v from zz_g
go
drop table if exists zz_g
go

-- ## tables 31
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create function dbo.ck() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select count(*) from dbo.zk) end
go
create function dbo.cu() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select count(*) from dbo.zu) end
go
create function dbo.cn() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select count(*) from dbo.zn) end
go
create function dbo.rv() returns varchar(20) as begin declare @i int = 0; while @i < 1 set @i += 1; declare @r varchar(20); select @r = 'zz' from dbo.t; return @r end
go
create function dbo.ri() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; declare @r int; select @r = 7 from dbo.t; return @r end
go
create function dbo.mx() returns int as begin declare @i int = 0; while @i < 1 set @i += 1; return (select max(v) from dbo.t) end
go
create synonym sn for dbo.mx
go
create function dbo.viasn() returns int as begin return dbo.sn() end
go
insert zk values (1, dbo.ck()), (1, dbo.ck()), (2, dbo.ck()), (3, dbo.ck()); select * from zk order by id
go
insert zu values (1, dbo.cu()), (1, dbo.cu()), (2, dbo.cu()), (3, dbo.cu()); select * from zu order by id
go
insert zn values (1, dbo.cn()), (2, dbo.cn()), (3, dbo.cn()); select * from zn order by id
go
insert m(s) values (1), (dbo.rv())
go
select s from m; delete m
go
insert m(sv) values (cast(1 as bigint)), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(sv) values (cast('2020-01-01' as date)), (dbo.rv())
go
insert m(sv) values (1e0), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(sv) values (dbo.ri()), (cast(1 as bigint)), (null), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(s) values (1.5), (dbo.ri()); select s from m; delete m
go
insert m(s, sv) values (default, dbo.ri()), (dbo.ri(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m
go
delete m; insert m(s, sv) values (default, dbo.ri()), (dbo.rv(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
delete t; insert t values (1, 1), (2, 2), (3, 3), (4, 4); merge t using (values (1), (2), (3), (4)) s(id) on t.id = s.id when matched then update set v = dbo.viasn() + 1; select * from t order by id
go
update t set v = id; update t set v = dbo.viasn() + 1 output inserted.v; select * from t order by id
go
insert t values (9, dbo.viasn() + 1), (10, dbo.viasn() + 1), (11, dbo.viasn() + 1); select * from t order by id
go
create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select top (-1) v from t select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 insert t(id, v) values(1) select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select v from t where (v) select 'after'
go
create table #x(a int) alter table #x add b int insert u values(1) if 1 = 0 select @nope select * from u
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select nosuch from #x select 'after'
go
create table #x(a int) alter table #x add b int; if 1 = 0 insert #x values (1); select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 insert #x values (1) select 'after'
go
create table #x(a int) if 1 = 0 select max(a) from #x group by max(a) select 'after'
go

-- ## tables 32
create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on)
go
insert zk values (1, 1), (1, 2), (2, 3)
go
insert zk values (1, 1), (5, 2), (5, 3); select * from zk
go
insert zu values (1, 1), (1, 2), (2, 3)
go
insert zu values (1, 1), (1, 2), (2, 3); select * from zu
go
insert zk select 1, 1; select 1
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go
create table #x(a int); alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go
create table #x(a int); alter table #x add b int; if 1 = 0 select b from #x; select 'after'
go
create table #x(a int); alter table #x add b int; if 1 = 0 select nosuch from #x where a = 1; select 'after'
go
create table #x(a int); alter table #x add b int; if 1 = 0 begin select nosuch from #x end; select 'after'
go
create table #x(a int); if 1 = 0 select nosuch from #x; select 'after'
go
create table #x(a int); alter table #x add b int; if 1 = 0 insert #x values (1, 2, 3); select 'after'
go
create table #x(a int); alter table #x add b int; if 1 = 0 update #x set nosuch = 1; select 'after'
go
create table #x(a int); alter table #x add b int; select 1; if 1 = 0 select nosuch from #x; select 'after'
go
create table #x(a int); create index ix on #x(a); if 1 = 0 select nosuch from #x; select 'after'
go
create table px(a int); alter table px add b int; if 1 = 0 select nosuch from px; select 'after'; drop table px
go

-- ## tables 33
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 34
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 35
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create table #x(a int) alter table #x add b int if 1 = 0 select top (-1) v from t select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 insert t(id, v) values(1) select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select v from t where (v) select 'after'
go
create table #x(a int) alter table #x add b int insert u values(1) if 1 = 0 select @nope select * from u
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 36
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 37
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
insert m(s, sv) values (default, dbo.ri()), (dbo.ri(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m
go
delete m; insert m(s, sv) values (default, dbo.ri()), (dbo.rv(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
delete t; insert t values (1, 1), (2, 2), (3, 3), (4, 4); merge t using (values (1), (2), (3), (4)) s(id) on t.id = s.id when matched then update set v = dbo.viasn() + 1; select * from t order by id
go
update t set v = id; update t set v = dbo.viasn() + 1 output inserted.v; select * from t order by id
go
insert t values (9, dbo.viasn() + 1), (10, dbo.viasn() + 1), (11, dbo.viasn() + 1); select * from t order by id
go
create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select top (-1) v from t select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 insert t(id, v) values(1) select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select v from t where (v) select 'after'
go
create table #x(a int) alter table #x add b int insert u values(1) if 1 = 0 select @nope select * from u
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 38
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
select s from m; delete m
go
insert m(sv) values (cast(1 as bigint)), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(sv) values (cast('2020-01-01' as date)), (dbo.rv())
go
insert m(sv) values (1e0), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(sv) values (dbo.ri()), (cast(1 as bigint)), (null), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(s) values (1.5), (dbo.ri()); select s from m; delete m
go
insert m(s, sv) values (default, dbo.ri()), (dbo.ri(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m
go
delete m; insert m(s, sv) values (default, dbo.ri()), (dbo.rv(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
delete t; insert t values (1, 1), (2, 2), (3, 3), (4, 4); merge t using (values (1), (2), (3), (4)) s(id) on t.id = s.id when matched then update set v = dbo.viasn() + 1; select * from t order by id
go
update t set v = id; update t set v = dbo.viasn() + 1 output inserted.v; select * from t order by id
go
insert t values (9, dbo.viasn() + 1), (10, dbo.viasn() + 1), (11, dbo.viasn() + 1); select * from t order by id
go
create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select top (-1) v from t select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 insert t(id, v) values(1) select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select v from t where (v) select 'after'
go
create table #x(a int) alter table #x add b int insert u values(1) if 1 = 0 select @nope select * from u
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 39
create table t(id int, v int); create table u(id int); create table zk(id int primary key with (ignore_dup_key = on), n int); create table zu(id int, n int); create unique index ux on zu(id) with (ignore_dup_key = on); create table zn(id int primary key, n int); create table m(s varchar(20), sv sql_variant); insert t values (1, 1)
go
create synonym sn for dbo.mx
go
create function dbo.viasn() returns int as begin return dbo.sn() end
go
insert zk values (1, dbo.ck()), (1, dbo.ck()), (2, dbo.ck()), (3, dbo.ck()); select * from zk order by id
go
insert zu values (1, dbo.cu()), (1, dbo.cu()), (2, dbo.cu()), (3, dbo.cu()); select * from zu order by id
go
insert zn values (1, dbo.cn()), (2, dbo.cn()), (3, dbo.cn()); select * from zn order by id
go
insert m(s) values (1), (dbo.rv())
go
select s from m; delete m
go
insert m(sv) values (cast(1 as bigint)), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(sv) values (cast('2020-01-01' as date)), (dbo.rv())
go
insert m(sv) values (1e0), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(sv) values (dbo.ri()), (cast(1 as bigint)), (null), (dbo.ri()); select sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
insert m(s) values (1.5), (dbo.ri()); select s from m; delete m
go
insert m(s, sv) values (default, dbo.ri()), (dbo.ri(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m
go
delete m; insert m(s, sv) values (default, dbo.ri()), (dbo.rv(), 1.25), (dbo.rv(), default); select s, sv, sql_variant_property(sv, 'BaseType') from m; delete m
go
delete t; insert t values (1, 1), (2, 2), (3, 3), (4, 4); merge t using (values (1), (2), (3), (4)) s(id) on t.id = s.id when matched then update set v = dbo.viasn() + 1; select * from t order by id
go
update t set v = id; update t set v = dbo.viasn() + 1 output inserted.v; select * from t order by id
go
insert t values (9, dbo.viasn() + 1), (10, dbo.viasn() + 1), (11, dbo.viasn() + 1); select * from t order by id
go
create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select top (-1) v from t select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 insert t(id, v) values(1) select 'after'
go
create table #x(a int) alter table #x add b int if 1 = 0 select v from t where (v) select 'after'
go
create table #x(a int) alter table #x add b int insert u values(1) if 1 = 0 select @nope select * from u
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
declare @p nvarchar(200) = N'create table #x(a int) alter table #x add b int if 1 = 0 select @nope select 1'; exec sp_executesql @p
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
if 1 = 0 select * from missing cross join u if 1 = 0 select @nope select 'after'
go
create procedure pz as create table #x(a int) alter table #x add b int if 1 = 0 insert u values (1, 2) select 'after'
go
exec pz
go
exec pz
go
create procedure py as if 1 = 0 select * from missing cross join u if 1 = 0 insert u values (1, 2) select 'after'
go
exec py
go
exec py
go
create table #x(a int) alter table #x add b int; if 1 = 0 select nosuch from #x; select 'after'
go

-- ## tables 40
create table t(id int primary key, v int)
go
create table #x (a int) alter table #x add b int if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add b int if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x add b int select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x add b int set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add b int declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x add b int select 'fine' drop table #x
go
create table #x (a int) alter table #x add constraint df default 1 for a if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add constraint df default 1 for a if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x add constraint df default 1 for a select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x add constraint df default 1 for a set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add constraint df default 1 for a declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x add constraint df default 1 for a select 'fine' drop table #x
go
create table #x (a int) alter table #x drop column if exists c if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x drop column if exists c if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x drop column if exists c select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x drop column if exists c set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x drop column if exists c declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x drop column if exists c select 'fine' drop table #x
go
create table #x (a int) alter table #x alter column a bigint if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x alter column a bigint if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x alter column a bigint select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x alter column a bigint set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x alter column a bigint declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x alter column a bigint select 'fine' drop table #x
go
create table #x (a int) create index ix on #x (a) if 1 = 0 select @nope select 'after'
go
create table #x (a int) create index ix on #x (a) if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) create index ix on #x (a) select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) create index ix on #x (a) set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) create index ix on #x (a) declare @q int select nosuch from t select 'after'
go
create table #x (a int) create index ix on #x (a) select 'fine' drop table #x
go
create table #x (a int) create unique clustered index ix on #x (a) with (fillfactor = 80) if 1 = 0 select @nope select 'after'
go
create table #x (a int) create unique clustered index ix on #x (a) with (fillfactor = 80) if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) create unique clustered index ix on #x (a) with (fillfactor = 80) select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) create unique clustered index ix on #x (a) with (fillfactor = 80) set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) create unique clustered index ix on #x (a) with (fillfactor = 80) declare @q int select nosuch from t select 'after'
go
create table #x (a int) create unique clustered index ix on #x (a) with (fillfactor = 80) select 'fine' drop table #x
go
create table #x (a int) alter table #x add b int references t (id) on delete set null if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add b int references t (id) on delete set null if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x add b int references t (id) on delete set null select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x add b int references t (id) on delete set null set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add b int references t (id) on delete set null declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x add b int references t (id) on delete set null select 'fine' drop table #x
go
create table #x (a int) alter table #x add b int default 1 with values if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add b int default 1 with values if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x add b int default 1 with values select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x add b int default 1 with values set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x add b int default 1 with values declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x add b int default 1 with values select 'fine' drop table #x
go
create table #x (a int) alter table #x with nocheck add check (a > 0) if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x with nocheck add check (a > 0) if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x with nocheck add check (a > 0) select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x with nocheck add check (a > 0) set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x with nocheck add check (a > 0) declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x with nocheck add check (a > 0) select 'fine' drop table #x
go
create table #x (a int) alter table #x nocheck constraint all if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x nocheck constraint all if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x nocheck constraint all select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x nocheck constraint all set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x nocheck constraint all declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x nocheck constraint all select 'fine' drop table #x
go
create table #x (a int) alter table #x rebuild with (data_compression = page) if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x rebuild with (data_compression = page) if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter table #x rebuild with (data_compression = page) select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter table #x rebuild with (data_compression = page) set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter table #x rebuild with (data_compression = page) declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter table #x rebuild with (data_compression = page) select 'fine' drop table #x
go
create table #x (a int) alter index all on #x rebuild if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter index all on #x rebuild if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) alter index all on #x rebuild select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) alter index all on #x rebuild set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) alter index all on #x rebuild declare @q int select nosuch from t select 'after'
go
create table #x (a int) alter index all on #x rebuild select 'fine' drop table #x
go
create table #x (a int) drop index if exists ix on #x if 1 = 0 select @nope select 'after'
go
create table #x (a int) drop index if exists ix on #x if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) drop index if exists ix on #x select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) drop index if exists ix on #x set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) drop index if exists ix on #x declare @q int select nosuch from t select 'after'
go
create table #x (a int) drop index if exists ix on #x select 'fine' drop table #x
go
create table #x (a int) truncate table #x if 1 = 0 select @nope select 'after'
go
create table #x (a int) truncate table #x if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) truncate table #x select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) truncate table #x set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) truncate table #x declare @q int select nosuch from t select 'after'
go
create table #x (a int) truncate table #x select 'fine' drop table #x
go
create table #x (a int) create statistics st on #x (a) if 1 = 0 select @nope select 'after'
go
create table #x (a int) create statistics st on #x (a) if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) create statistics st on #x (a) select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) create statistics st on #x (a) set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) create statistics st on #x (a) declare @q int select nosuch from t select 'after'
go
create table #x (a int) create statistics st on #x (a) select 'fine' drop table #x
go
create table #x (a int) update statistics #x if 1 = 0 select @nope select 'after'
go
create table #x (a int) update statistics #x if 1 = 0 insert t values (1) select 'after'
go
create table #x (a int) update statistics #x select 1 update t set v = 1 where id = 1 delete t where @nope = 1 select 'after'
go
create table #x (a int) update statistics #x set nocount on if 1 = 0 select @nope select 'after'
go
create table #x (a int) update statistics #x declare @q int select nosuch from t select 'after'
go
create table #x (a int) update statistics #x select 'fine' drop table #x
go

-- ## tables 41
create table t (id int primary key, v int)
go
create table #a (a int references t (id)); select 1
go
create table #b (a int, constraint fk foreign key (a) references t (id), b int references t (id)); select 1
go
create table #c (a int); alter table #c add constraint fk foreign key (a) references t (id); select 1
go
alter table #c add b int references t (id), c int references t (id); select 1
go
create table #d (a int references nosuch (id)); select 1
go
create table #e (a int references t (v)); select 1
go
alter table #c add d int references nosuch (id); select 1
go
declare @p nvarchar(100) = 'create table #z (a int references t (id)); select 2'; exec (@p)
go
create procedure p as create table #y (a int references t (id)); select 3
go
exec p
go
exec p
go
create table #f (a int primary key, b int references #f (a)); select 1
go
create table #g (a int, constraint fk2 foreign key (a) references #f (a)); alter table #g drop constraint fk2; select 1
go

-- ## tables 42
create table t(id int primary key, v int)
go
create table x (a int not null) alter table x add s datetime2 generated always as row start not null default '2020-01-01', e datetime2 generated always as row end not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add s datetime2 generated always as row start not null default '2020-01-01', e datetime2 generated always as row end not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) if 1 = 0 select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add s datetime2 generated always as row start not null default '2020-01-01', e datetime2 generated always as row end not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) if 1 = 1 begin print 'x' end else print 'y' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add s datetime2 generated always as row start not null default '2020-01-01', e datetime2 generated always as row end not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) end else print 'no' select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add s datetime2 generated always as row start not null default '2020-01-01', e datetime2 generated always as row end not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) end select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add s datetime2 generated always as row start hidden not null default '2020-01-01', e datetime2 generated always as row end hidden not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add s datetime2 generated always as row start hidden not null default '2020-01-01', e datetime2 generated always as row end hidden not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) if 1 = 0 select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add s datetime2 generated always as row start hidden not null default '2020-01-01', e datetime2 generated always as row end hidden not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) if 1 = 1 begin print 'x' end else print 'y' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add s datetime2 generated always as row start hidden not null default '2020-01-01', e datetime2 generated always as row end hidden not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) end else print 'no' select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add s datetime2 generated always as row start hidden not null default '2020-01-01', e datetime2 generated always as row end hidden not null default '9999-12-31 23:59:59.9999999', period for system_time (s, e) end select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add constraint pk primary key (a) select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add constraint pk primary key (a) if 1 = 0 select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add constraint pk primary key (a) if 1 = 1 begin print 'x' end else print 'y' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add constraint pk primary key (a) end else print 'no' select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add constraint pk primary key (a) end select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add row int select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add row int if 1 = 0 select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add row int if 1 = 1 begin print 'x' end else print 'y' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add row int end else print 'no' select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add row int end select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add b int select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add b int if 1 = 0 select @nope drop table x
go
drop table if exists x
go
create table x (a int not null) alter table x add b int if 1 = 1 begin print 'x' end else print 'y' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add b int end else print 'no' select 'fine' drop table x
go
drop table if exists x
go
create table x (a int not null) if 1 = 1 begin alter table x add b int end select @nope drop table x
go
drop table if exists x
go

-- ## tables 43
create table t (id int not null, a int, b int, s varchar(10), constraint k1 check (a > 0), constraint k2 check (b > 0)); insert t values (1, 1, 1, 'x')
go
alter table t alter column a bigint with (online = off)
go
alter table t alter column a int null with (online = on)
go
alter table t alter column s varchar(20) not null with (online = on (wait_at_low_priority (max_duration = 0 minutes, abort_after_wait = none)))
go
alter table t alter column s varchar(20) with (nosuch = off)
go
alter table t alter column s varchar(20) with (online = maybe)
go
alter table t drop constraint if exists nosuch, k1; select 1
go
alter table t drop constraint k2, nosuch
go
alter table t drop constraint if exists nosuch, constraint nosuch2
go
alter table t add d int, e int, f int, g int
go
alter table t drop column d, column if exists nosuch, column if exists e; select 1
go
alter table t drop column if exists nosuch, f; select 1
go
alter table t drop column if exists f, nosuch
go
alter table t drop column g with (online = off)
go
select name from sys.columns where object_id = object_id('t') order by column_id
go
create table z (id int primary key with (ignore_dup_key = on), v int)
go
insert z output inserted.id values (1, 1), (1, 2), (2, 3)
go
insert z output inserted.id select 3, 1 union all select 1, 1
go
create function nn(@x int) returns int with inline = off as begin declare @r int; select @r = max(a) from t where id = @x; return isnull(@r, 0) end
go
create function nm() returns int with inline = off as begin declare @r int; select @r = sum(v) from (values (1), (null)) x(v); return @r end
go
select dbo.nm()
go
select sum(v), dbo.nm() from (values (1), (null)) x(v)
go
select max(dbo.nm()) from t
go
declare @i int = dbo.nm(); select @i
go
declare @a int; select distinct top 1 @a = id from t order by id; select @a
go
declare @a int; select distinct @a = id from t order by a; select @a
go
declare @a int; select distinct @a = id + 1 from t order by id + 1; select @a
go
declare @a int; select distinct @a = id from t order by 1; select @a
go

-- ## tables 44
create table t (id int not null constraint pk primary key, a int, b int constraint kb check (b > 0), c int constraint kc check (c > 0), d int, e int, f int constraint df default 1, g int, h int, i int); insert t (id) values (1)
go
alter table t alter column a int with (online = on, maxdop = 2)
go
alter table t alter column a int with (maxdop = 2)
go
alter table t alter column a int with (online = on, online = off)
go
alter table t alter column a int with ()
go
alter table t alter column a int with online = on
go
alter table t alter column a varchar(20) collate Latin1_General_BIN2 not null with (online = on)
go
alter table t alter column a varchar(20) null with (ONLINE = OFF); select 1
go
alter table t alter column a add sparse with (online = on)
go
alter table t alter column nosuch int with (online = on)
go
alter table t alter column a int with (online = on) select 2
go
alter table t alter column a int with (online on)
go
alter table t alter column a int with (online = 'on')
go
alter table t alter column a int with (online = 1)
go
alter table t drop column b, constraint kb
go
alter table t drop constraint kb, column b; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop column d, constraint kc; select name from sys.columns where object_id = object_id('t') order by column_id; select name from sys.objects where parent_object_id = object_id('t') order by name
go
alter table t drop constraint if exists kc, column if exists d, column e, g; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop constraint df, constraint if exists zz, column if exists zz, if exists h
go
alter table t drop constraint df, constraint if exists zz, column if exists zz, h; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop column i, constraint if exists zz, constraint pk with (online = off); select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop column i, i
go
alter table t drop column i, column if exists i
go
alter table t drop constraint nosuch, column nosuch2
go
alter table t drop column nosuch2, constraint nosuch
go
alter table t drop column if exists nosuch, constraint nosuch
go
alter table t drop column if exists nosuch, column if exists nosuch3, i; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop if exists nosuch
go
alter table t drop constraint if exists nosuch, constraint if exists nosuch4; select 1
go
create table w (a int, b int); insert w values (1, 1)
go
create trigger wt on w after insert as print 'fired'
go
create unique index wx on w (a) with (ignore_dup_key = on)
go
insert w values (1, 1), (2, 2), (2, 3)
go
create table wo (a int)
go
insert w output inserted.a into wo values (1, 1), (4, 2), (4, 3); select * from wo
go
create table w2 (a int primary key with (ignore_dup_key = on))
go
insert w2 output inserted.a into wo output inserted.a values (1), (1), (2)
go
begin try insert w2 output inserted.a values (5), (5), (6) end try begin catch print 'c' end catch
go
insert w2 output 10 / inserted.a values (7), (7), (0)
go

-- ## tables 45
create table t (id int not null constraint pk primary key, a int, b int, c int, d int, e int, g uniqueidentifier, constraint ka check (a > 0), constraint kb check (b > 0), constraint u unique (c)); insert t (id) values (1)
go
alter table t drop constraint u with (online = off), column c
go
alter table t drop constraint u with (maxdop = 1), constraint ka, column a; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop pk with (online = off), column d; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop kb, b; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop column b, kb
go
alter table t drop column d, constraint kb, column if exists b; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t alter column g add rowguidcol with (online = on)
go
alter table t alter column g drop rowguidcol with (online = on)
go
alter table t alter column g drop rowguidcol with (nosuch = on)
go
alter table t drop column e extra
go
alter table t drop column e, period for system_time
go
alter table t drop column e, index ix
go
alter table t drop column e, constraint if exists zz
go
create table s (id int, a int, b int); insert s values (1, 1, 1)
go
alter table s drop column a, column b, constraint nosuch
go
select name from sys.columns where object_id = object_id('s') order by column_id
go
alter table s drop column if exists zz, column id, column a, column b
go
alter table s drop column if exists zz, constraint if exists yy; select 1
go

-- ## tables 46
create table t (id int, a int, c as a + 1, b int, d int); insert t (id, a) values (1, 1)
go
alter table t drop column a, c
go
alter table t drop column c, a; select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop column b, nosuch
go
alter table t drop column nosuch, b
go
select name from sys.columns where object_id = object_id('t') order by column_id
go
create index ix on t (b)
go
alter table t drop column d, b
go
select name from sys.columns where object_id = object_id('t') order by column_id
go
alter table t drop column b, nosuch
go
alter table t drop column d, b, id
go

-- ## tables 47
create table t (id int not null, a int, b int, c int, d int, constraint u1 unique (a), constraint u2 unique (b), constraint u3 unique nonclustered (c), constraint u4 unique (d), constraint pk primary key nonclustered (id)); insert t (id) values (1)
go
alter table t drop constraint u1 with (online = on)
go
alter table t drop constraint u1 with (online = off)
go
alter table t drop constraint u2 with (maxdop = 1)
go
alter table t drop constraint u3 with (move to [primary])
go
alter table t drop constraint u3 with (online = on, maxdop = 1)
go
alter table t drop constraint u3, u4 with (online = on)
go
alter table t drop constraint u4, u3 with (online = off)
go
alter table t drop constraint pk with (online = on)
go
alter table t drop constraint pk with (data_compression = none)
go
select name from sys.objects where parent_object_id = object_id('t') order by name
go
create table c (id int not null constraint cpk primary key, a int constraint cu unique, k int constraint ck check (k > 0))
go
alter table c drop constraint ck with (online = off)
go
alter table c drop constraint cu, cpk with (online = off)
go
select name from sys.objects where parent_object_id = object_id('c') order by name
go
begin tran; begin try alter table c drop column a, column nosuch end try begin catch select error_number(), xact_state() end catch; select count(*) from sys.columns where object_id = object_id('c'); if @@trancount > 0 rollback
go
select count(*) from sys.columns where object_id = object_id('c')
go
alter table c add x int, y int constraint dup default 1, z int constraint dup default 2
go
select count(*) from sys.columns where object_id = object_id('c')
go

-- ## tables 48
create table t (id int primary key, g int, s varchar(5)); insert t select value, (value * 7) % 5, char(64 + value) from generate_series(1, 10)
go
declare @a int; select top 1 @a = id from t order by 1; select @a
go
declare @s varchar(max); select @s = isnull(@s + ',', '') + s from t group by s order by min(id) desc; select @s
go
declare @s varchar(max) = ''; select @s = @s + s from t order by -id; select @s
go
create table #t (a int); alter table #t add foreign key (a) references t (id); insert #t values (99); select count(*) from #t
go
alter table t alter column g bigint null with (online = on)
go
create table z (a int, b int); alter table z drop column a, column if exists nosuch
go

-- ## tables 49
create table i(id int identity primary key, v int)
go
insert i default values insert i default values
go
delete i
go
create index iv on i(v)
go
select @@identity, scope_identity()
go
select indexproperty(object_id('i'), 'iv', 'IndexDepth'), indexproperty(object_id('i'), 'PK', 'IndexDepth')
go
insert i(v) values (5), (6)
go
create index iv2 on i(v desc)
go
select @@identity, scope_identity()
go
delete i where v = 5
go
select max(v) from i where v > 1
go
select st.name, p.rows from sys.stats st cross apply sys.dm_db_stats_properties(st.object_id, st.stats_id) p where st.object_id = object_id('i') and st.name in ('iv', 'iv2')
go

-- ## tables 50
create table o1(id int, s varchar(10), f float)
go
create index ix1 on o1(s)
go
insert o1 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 60)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o1 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o1), 'all', 'last'), 'narrow 60 '
go
create table o2(id int, s varchar(10), f float)
go
create index ix2 on o2(s)
go
insert o2 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 60)
go
delete o2 where id % 3 = 2
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o2 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o2), 'all', 'last'), 'narrow 60 id % 3 = 2'
go
create table o3(id int, s varchar(10), f float)
go
create index ix3 on o3(s)
go
insert o3 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 40)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o3 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o3), 'all', 'last'), 'narrow 40 '
go
create table o4(id int, s varchar(10), f float)
go
create index ix4 on o4(s)
go
insert o4 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 20)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o4 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o4), 'all', 'last'), 'narrow 20 '
go
create table o5(id int, s varchar(10), f float)
go
create index ix5 on o5(s)
go
insert o5 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 30)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o5 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o5), 'all', 'last'), 'narrow 30 '
go
create table o6(id int, s varchar(10), f float)
go
create index ix6 on o6(s)
go
insert o6 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 90)
go
delete o6 where id % 3 <> 1
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o6 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o6), 'all', 'last'), 'narrow 90 id % 3 <> 1'
go
create table o7(id int, s varchar(10), f float)
go
create index ix7 on o7(s)
go
insert o7 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 90)
go
delete o7 where id > 40
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o7 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o7), 'all', 'last'), 'narrow 90 id > 40'
go
create table o8(id int, s varchar(10), f float)
go
create index ix8 on o8(s)
go
insert o8 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 90)
go
delete o8 where id <= 50
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o8 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o8), 'all', 'last'), 'narrow 90 id <= 50'
go
create table o9(id int, s varchar(10), f float)
go
create index ix9 on o9(s)
go
insert o9 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 60)
go
delete o9 where id % 2 = 1
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o9 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o9), 'all', 'last'), 'narrow 60 id % 2 = 1'
go
create table o10(id int, s varchar(10), f float)
go
create index ix10 on o10(s)
go
insert o10 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 10)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o10 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o10), 'all', 'last'), 'narrow 10 '
go
create table o11(id int, s varchar(10), f float)
go
create index ix11 on o11(s)
go
insert o11 select value, concat(char(97+value%26), char(97+value*7%26), value), value*0.5 from generate_series(1, 60)
go
delete o11 where id > 10
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o11 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o11), 'all', 'last'), 'narrow 60 id > 10'
go
create table o12(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix12 on o12(s)
go
insert o12 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 60)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o12 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o12), 'all', 'last'), 'wide 60 '
go
create table o13(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix13 on o13(s)
go
insert o13 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 60)
go
delete o13 where id % 3 = 2
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o13 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o13), 'all', 'last'), 'wide 60 id % 3 = 2'
go
create table o14(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix14 on o14(s)
go
insert o14 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 40)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o14 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o14), 'all', 'last'), 'wide 40 '
go
create table o15(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix15 on o15(s)
go
insert o15 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 20)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o15 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o15), 'all', 'last'), 'wide 20 '
go
create table o16(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix16 on o16(s)
go
insert o16 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 30)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o16 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o16), 'all', 'last'), 'wide 30 '
go
create table o17(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix17 on o17(s)
go
insert o17 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 90)
go
delete o17 where id % 3 <> 1
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o17 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o17), 'all', 'last'), 'wide 90 id % 3 <> 1'
go
create table o18(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix18 on o18(s)
go
insert o18 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 90)
go
delete o18 where id > 40
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o18 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o18), 'all', 'last'), 'wide 90 id > 40'
go
create table o19(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix19 on o19(s)
go
insert o19 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 90)
go
delete o19 where id <= 50
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o19 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o19), 'all', 'last'), 'wide 90 id <= 50'
go
create table o20(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix20 on o20(s)
go
insert o20 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 60)
go
delete o20 where id % 2 = 1
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o20 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o20), 'all', 'last'), 'wide 60 id % 2 = 1'
go
create table o21(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix21 on o21(s)
go
insert o21 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 10)
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o21 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o21), 'all', 'last'), 'wide 10 '
go
create table o22(id int, s varchar(10), m varchar(max), v int, f float, g int)
go
create index ix22 on o22(s)
go
insert o22 select value, concat(char(97+value%26), char(97+value*7%26), value), char(97+value%26), value*37%1009, value*0.5, value%4 from generate_series(1, 60)
go
delete o22 where id > 10
go
declare @x float = 0; select @x = @x + isnull(f, 0) from o22 where id > 0 order by s; select iif(@x > 45.1 or @x = (select sum(f) from o22), 'all', 'last'), 'wide 60 id > 10'
go

