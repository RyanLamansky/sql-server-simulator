-- ## cursors 1
select 1 a null
go
select 1 as a null
go
select 1 'x' null
go
l : select 1
go
l: select 1
go
goto l; select 0; l : select 1
go
begin l : select 1 end
go
select 1 from zzx join zzx
go
select 1 from zzx join zzx where 1 = 1
go
select 1 from zzx a join zzx b
go
select 1 from zzx left join zzx b
go
select 1 from zzx (select 1 c)
go
select 1 from zzx a (select 1 c)
go
select 1 from dbo.zzf(c) ( )
go
select 1 from zzx a (nolock)
go
select 1 from sys.objects a join sys.objects b
go
select 1 from sys.objects a (select 1 c)
go
insert zzx output select 1, 2
go
insert zzx output default values
go
insert zzx output inserted.a select 1, 2
go
insert zzx output , select 1
go
insert zzx (a) select 1, 2
go
insert zzx (a, b) values (1)
go
insert zzx (a, b) values (1, 2), (3)
go
delete zzx output deleted.a from sys.objects
go
delete zzx output deleted.a from sys.objects zzx
go
update zzx set a = 1 output deleted.a from sys.objects
go
delete zzx output from sys.objects
go
delete zzx output where 1 = 1
go
fetch next
go
fetch first
go
fetch absolute
go
fetch next from next
go
declare next cursor for select 1; open next; fetch next; close next; deallocate next
go
fetch
go
open next
go

-- ## cursors 2
select a from zz_t order by a order by a
go
select 1 a order by a order by a
go
(select top 1 a from zz_t order by a) order by a
go
(select top 1 a from zz_t order by a) order by a order by a
go
select a from zz_t union select 1 order by a order by a
go
select top 1 a from zz_t order by a union select 1
go
select a from zz_t order by a offset 0 rows order by a
go
select * from (select top 1 a from zz_t order by a order by a) d
go
declare c cursor for select 1; open c; select a from zz_t order by a fetch c
go
close c; deallocate c
go
select a from zz_t order by a fetch next rows only
go
select a from zz_t order by a fetch first 1 rows only
go
select a from zz_t order by a fetch next from c
go
select a from zz_t order by a desc fetch from c
go
select a from zz_t fetch next from c
go
select a from zz_t fetch c
go

-- ## cursors 3
create table a (p int, q int, primary key (p, q)); insert a values (0, 0), (1, 0), (1, 1), (2, 1), (2, 2), (3, 0)
go
create view v as select p, q from a
go
declare c cursor local static for with w as (select t1.q p from a join (select p, isnull(t0.p, 2) q from v t0) t1 on t1.p = t1.q) select t1.q p, t0.p v from w t0 full join v t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for with w as (select t1.q p from a join (select p, isnull(t0.p, 2) q from v t0) t1 on t1.p = t1.q) select t1.q p, t0.p v from w t0 full join v t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for with w as (select t1.q p from a join (select p, isnull(t0.p, 2) q from v t0) t1 on t1.p = t1.q) select t1.q p, t0.p v from w t0 full join v t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.q v from (select p, isnull(p, 2) q from a) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.q v from (select p, isnull(p, 2) q from a) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.q v from (select p, isnull(p, 2) q from a) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.p v from (select p, q from a) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.p v from (select p, q from a) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.p v from (select p, q from a) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.p v from a t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.p v from a t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.p v from a t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.p v from (select x.p from a join a x on x.p = a.p) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.p v from (select x.p from a join a x on x.p = a.p) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.p v from (select x.p from a join a x on x.p = a.p) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.q v from (select x.p, isnull(x.p, 2) q from a join a x on x.p = a.p) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.q v from (select x.p, isnull(x.p, 2) q from a join a x on x.p = a.p) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.q v from (select x.p, isnull(x.p, 2) q from a join a x on x.p = a.p) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.q v from (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.q v from (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.q v from (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 full join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.q v from (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.q v from (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.q v from (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 join a t1 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select t1.q p, t0.q v from a t1 left join (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select t1.q p, t0.q v from a t1 left join (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select t1.q p, t0.q v from a t1 left join (select x.q from a join (select p, isnull(p, 2) q from a) x on x.p = x.q) t0 on t1.p = 2; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local static for select x.q p, x.q v from a join (select p, isnull(p, 2) q from a) x on x.p = x.q; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local keyset for select x.q p, x.q v from a join (select p, isnull(p, 2) q from a) x on x.p = x.q; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go
declare c cursor local dynamic for select x.q p, x.q v from a join (select p, isnull(p, 2) q from a) x on x.p = x.q; declare @p int, @v bigint, @n int = 0, @s varchar(400) = ''; open c; fetch c into @p, @v; while @@fetch_status = 0 begin select @n += 1, @s += concat('(', @p, ',', @v, ')'); fetch c into @p, @v end; select @n, (select string_agg(value, ')') within group (order by value) from string_split(@s, ')'))
go

