-- ## corners 1 the compound concatenation
declare @v varchar(10) = 'a'; set @v ||= 'b'; select @v
go
declare @v varchar(10) = 'a'; select @v ||= 'b'; select @v
go
declare @v varchar(10); set @v ||= 'b'; select @v
go
declare @v varchar(3) = 'ab'; set @v ||= 'cdef'; select @v
go
declare @v varbinary(10) = 0x1a; set @v ||= 0x2b; select convert(varchar(20), @v, 1)
go
declare @v int = 1; set @v ||= 2; select @v
go
declare @v varchar(5) = '1'; set @v ||= 2; select @v
go
declare @v nvarchar(5) = N'1'; set @v ||= N'é'; select @v
go
create table t (a int, s varchar(10), n int); insert t values (1, 'x', 1), (2, null, 2)
go
update t set s ||= 'y'; select * from t
go
update t set s ||= 'y' + cast(a as varchar(3)) where a = 1; select * from t
go
update t set n ||= 1
go
declare @v varchar(10) = 'a'; update t set @v = s ||= 'z' where a = 1; select @v; select * from t
go
declare @v varchar(10) = 'a'; update t set @v ||= s where a = 1; select @v
go
merge t using (select 1 k) q on t.a = q.k when matched then update set s ||= '!';
go
select * from t
go
declare @v varchar(10) = 'a'; set @v || = 'b'; select @v
go
declare @v varchar(10) = 'a'; set @v |
|= 'b'; select @v
go
declare @v varchar(10) = 'a'; select @v ||= s from t; select @v
go
declare @v varchar(10) = 'a'; select @v || = s from t
go
declare @v varchar(max) = 'a'; set @v ||= null; select @v
go
set concat_null_yields_null off; declare @v varchar(10) = 'a'; set @v ||= null; select @v
go
set concat_null_yields_null on
go
declare @v bit = 1; set @v |= 0; select @v
go
declare @x varchar(10) = 'a', @i int = 1; set @x ||= @i; select @x
go
select 'a' || 'b', 'a' || 1
go
declare @c cursor; set @c ||= 'a'
go
update t set t.s ||= 'q' from t where a = 1; select s from t
go
declare @j json = '{}'; set @j ||= 'x'
go
declare @v varchar(10) = 'a' set @v ||= 'b' + 'c' || 'd' select @v
go
create table d (s varchar(9) default 'x'); insert d values ('a'); update d set s ||= default
go
select 1 where 'a' ||= 'b'
go
declare @v varchar(9); update d set @v ||= s ||= 'b'
go
create function fc (@a varchar(10)) returns varchar(99) as begin declare @r varchar(99) = ''; select @r ||= s from d; set @r ||= @a; return @r end
go
select dbo.fc('q')
go
create procedure pc as begin declare @s varchar(20) = ''; select @s ||= s + ',' from d; select @s end
go
exec pc
go
declare @v varchar(9) = 'a'; select @v ||= 'b', @v ||= 'c'; select @v
go
declare @v varchar(9) = 'a'; select @v || 'b'
go
update d set s ||= s where s ||= 'b'
go

-- ## corners 2 the compound concatenation with a DEFAULT
create table d (s varchar(9) default 'x', n int default 5); insert d values ('a', 1)
go
update d set s ||= default; select * from d
go
update d set s ||= 'b'; select * from d
go
update d set n += default
go
update d set s += default
go
select 1 where 'a' ||= 'b'
go
declare @v varchar(9); update d set @v ||= s ||= 'b'
go
create function fc (@a varchar(10)) returns varchar(99) as begin declare @r varchar(99) = ''; select @r ||= s from d; set @r ||= @a; return @r end
go
select dbo.fc('q')
go
create procedure pc as begin declare @s varchar(20) = ''; select @s ||= s + ',' from d; select @s end
go
exec pc
go
merge d using (select 1 k) q on 1 = 1 when matched then update set s ||= default;
go
select * from d
go
declare @v varchar(9) = 'a'; select @v ||= 'b', @v ||= 'c'; select @v
go
update d set s ||= s where s ||= 'b'
go

-- ## corners 3 a MERGE over a table its batch makes
declare @v int; create table #m (a int); insert #m values (5); merge #m t using (select 1 k) q on 1 = 1 when matched then update set @v = a, a -= 1; select a, @v from #m
go
create table #m2 (a int); insert #m2 values (5); merge #m2 t using (select 1 k) q on 1 = 1 when matched then update set a += 1, a = a; select a from #m2
go
create table #m3 (a int); insert #m3 values (5); merge #m3 t using (select 1 k) q on 1 = 1 when matched then update set a += default; select a from #m3
go
declare @v int = 1; create table #m4 (a int); insert #m4 values (5); merge #m4 t using (select 1 k) q on 1 = 1 when matched then update set @v += a; select a, @v from #m4
go

-- ## corners 4 FORMATMESSAGE, each specifier with each type
select formatmessage('<%d>', 5) /* d 5 */
go
select formatmessage('<%d>', -5) /* d -5 */
go
select formatmessage('<%d>', cast(5 as smallint)) /* d si */
go
select formatmessage('<%d>', cast(5 as tinyint)) /* d ti */
go
select formatmessage('<%d>', cast(5 as bigint)) /* d bi */
go
select formatmessage('<%d>', cast(-5 as bigint)) /* d nbi */
go
select formatmessage('<%d>', 3000000000) /* d lit */
go
select formatmessage('<%d>', -3000000000) /* d nlit */
go
select formatmessage('<%d>', 'xy') /* d v */
go
select formatmessage('<%d>', N'xy') /* d n */
go
select formatmessage('<%d>', null) /* d null */
go
select formatmessage('<%d>', cast('xy' as char(5))) /* d c */
go
select formatmessage('<%d>', cast(1 as bit)) /* d bit */
go
select formatmessage('<%d>', cast(5 as decimal(5,0))) /* d dec */
go
select formatmessage('<%d>', 5.5) /* d dec2 */
go
select formatmessage('<%d>', cast(5 as float)) /* d f */
go
select formatmessage('<%d>', 0x05) /* d bin */
go
select formatmessage('<%d>', 0x0000000000000005) /* d bin8 */
go
select formatmessage('<%d>', cast(5 as money)) /* d m */
go
select formatmessage('<%d>') /* d none */
go
select formatmessage('<%d>', cast('xy' as varchar(max))) /* d max */
go
select formatmessage('<%d>', 12345678901234567890) /* d big */
go
select formatmessage('<%d>', cast(N'xy' as nvarchar(max))) /* d nc */
go
select formatmessage('<%d>', cast(0 as datetime)) /* d dt */
go
select formatmessage('<%d>', cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)) /* d g */
go
select formatmessage('<%s>', 5) /* s 5 */
go
select formatmessage('<%s>', -5) /* s -5 */
go
select formatmessage('<%s>', cast(5 as smallint)) /* s si */
go
select formatmessage('<%s>', cast(5 as tinyint)) /* s ti */
go
select formatmessage('<%s>', cast(5 as bigint)) /* s bi */
go
select formatmessage('<%s>', cast(-5 as bigint)) /* s nbi */
go
select formatmessage('<%s>', 3000000000) /* s lit */
go
select formatmessage('<%s>', -3000000000) /* s nlit */
go
select formatmessage('<%s>', 'xy') /* s v */
go
select formatmessage('<%s>', N'xy') /* s n */
go
select formatmessage('<%s>', null) /* s null */
go
select formatmessage('<%s>', cast('xy' as char(5))) /* s c */
go
select formatmessage('<%s>', cast(1 as bit)) /* s bit */
go
select formatmessage('<%s>', cast(5 as decimal(5,0))) /* s dec */
go
select formatmessage('<%s>', 5.5) /* s dec2 */
go
select formatmessage('<%s>', cast(5 as float)) /* s f */
go
select formatmessage('<%s>', 0x05) /* s bin */
go
select formatmessage('<%s>', 0x0000000000000005) /* s bin8 */
go
select formatmessage('<%s>', cast(5 as money)) /* s m */
go
select formatmessage('<%s>') /* s none */
go
select formatmessage('<%s>', cast('xy' as varchar(max))) /* s max */
go
select formatmessage('<%s>', 12345678901234567890) /* s big */
go
select formatmessage('<%s>', cast(N'xy' as nvarchar(max))) /* s nc */
go
select formatmessage('<%s>', cast(0 as datetime)) /* s dt */
go
select formatmessage('<%s>', cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)) /* s g */
go
select formatmessage('<%c>', 5) /* c 5 */
go
select formatmessage('<%c>', -5) /* c -5 */
go
select formatmessage('<%c>', cast(5 as smallint)) /* c si */
go
select formatmessage('<%c>', cast(5 as tinyint)) /* c ti */
go
select formatmessage('<%c>', cast(5 as bigint)) /* c bi */
go
select formatmessage('<%c>', cast(-5 as bigint)) /* c nbi */
go
select formatmessage('<%c>', 3000000000) /* c lit */
go
select formatmessage('<%c>', -3000000000) /* c nlit */
go
select formatmessage('<%c>', 'xy') /* c v */
go
select formatmessage('<%c>', N'xy') /* c n */
go
select formatmessage('<%c>', null) /* c null */
go
select formatmessage('<%c>', cast('xy' as char(5))) /* c c */
go
select formatmessage('<%c>', cast(1 as bit)) /* c bit */
go
select formatmessage('<%c>', cast(5 as decimal(5,0))) /* c dec */
go
select formatmessage('<%c>', 5.5) /* c dec2 */
go
select formatmessage('<%c>', cast(5 as float)) /* c f */
go
select formatmessage('<%c>', 0x05) /* c bin */
go
select formatmessage('<%c>', 0x0000000000000005) /* c bin8 */
go
select formatmessage('<%c>', cast(5 as money)) /* c m */
go
select formatmessage('<%c>') /* c none */
go
select formatmessage('<%c>', cast('xy' as varchar(max))) /* c max */
go
select formatmessage('<%c>', 12345678901234567890) /* c big */
go
select formatmessage('<%c>', cast(N'xy' as nvarchar(max))) /* c nc */
go
select formatmessage('<%c>', cast(0 as datetime)) /* c dt */
go
select formatmessage('<%c>', cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)) /* c g */
go
/* d 5,-5,si,ti,bi */ select case when formatmessage('<%d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%d>', 5) end [5], case when formatmessage('<%d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%d>', -5) end [-5], case when formatmessage('<%d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast(5 as smallint)) end [si], case when formatmessage('<%d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast(5 as bigint)) end [bi]
go
/* d nbi,lit,nlit,v,n */ select case when formatmessage('<%d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%d>', 3000000000) end [lit], case when formatmessage('<%d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%d>', -3000000000) end [nlit], case when formatmessage('<%d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%d>', 'xy') end [v], case when formatmessage('<%d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%d>', N'xy') end [n]
go
/* d null,c,dec,bin,bin8 */ select case when formatmessage('<%d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%d>', null) end [null], case when formatmessage('<%d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast('xy' as char(5))) end [c], case when formatmessage('<%d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%d>', 0x05) end [bin], case when formatmessage('<%d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%d>', 0x0000000000000005) end [bin8]
go
/* d none,max,big,nc */ select case when formatmessage('<%d>') like 'Error: 50000%' then 'E' else formatmessage('<%d>') end [none], case when formatmessage('<%d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%d>', 12345678901234567890) end [big], case when formatmessage('<%d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* i 5,-5,si,ti,bi */ select case when formatmessage('<%i>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%i>', 5) end [5], case when formatmessage('<%i>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%i>', -5) end [-5], case when formatmessage('<%i>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast(5 as smallint)) end [si], case when formatmessage('<%i>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast(5 as tinyint)) end [ti], case when formatmessage('<%i>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast(5 as bigint)) end [bi]
go
/* i nbi,lit,nlit,v,n */ select case when formatmessage('<%i>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%i>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%i>', 3000000000) end [lit], case when formatmessage('<%i>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%i>', -3000000000) end [nlit], case when formatmessage('<%i>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%i>', 'xy') end [v], case when formatmessage('<%i>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%i>', N'xy') end [n]
go
/* i null,c,dec,bin,bin8 */ select case when formatmessage('<%i>', null) like 'Error: 50000%' then 'E' else formatmessage('<%i>', null) end [null], case when formatmessage('<%i>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast('xy' as char(5))) end [c], case when formatmessage('<%i>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%i>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%i>', 0x05) end [bin], case when formatmessage('<%i>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%i>', 0x0000000000000005) end [bin8]
go
/* i none,max,big,nc */ select case when formatmessage('<%i>') like 'Error: 50000%' then 'E' else formatmessage('<%i>') end [none], case when formatmessage('<%i>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%i>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%i>', 12345678901234567890) end [big], case when formatmessage('<%i>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%i>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* u 5,-5,si,ti,bi */ select case when formatmessage('<%u>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%u>', 5) end [5], case when formatmessage('<%u>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%u>', -5) end [-5], case when formatmessage('<%u>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast(5 as smallint)) end [si], case when formatmessage('<%u>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast(5 as tinyint)) end [ti], case when formatmessage('<%u>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast(5 as bigint)) end [bi]
go
/* u nbi,lit,nlit,v,n */ select case when formatmessage('<%u>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%u>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%u>', 3000000000) end [lit], case when formatmessage('<%u>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%u>', -3000000000) end [nlit], case when formatmessage('<%u>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%u>', 'xy') end [v], case when formatmessage('<%u>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%u>', N'xy') end [n]
go
/* u null,c,dec,bin,bin8 */ select case when formatmessage('<%u>', null) like 'Error: 50000%' then 'E' else formatmessage('<%u>', null) end [null], case when formatmessage('<%u>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast('xy' as char(5))) end [c], case when formatmessage('<%u>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%u>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%u>', 0x05) end [bin], case when formatmessage('<%u>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%u>', 0x0000000000000005) end [bin8]
go
/* u none,max,big,nc */ select case when formatmessage('<%u>') like 'Error: 50000%' then 'E' else formatmessage('<%u>') end [none], case when formatmessage('<%u>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%u>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%u>', 12345678901234567890) end [big], case when formatmessage('<%u>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%u>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* o 5,-5,si,ti,bi */ select case when formatmessage('<%o>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%o>', 5) end [5], case when formatmessage('<%o>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%o>', -5) end [-5], case when formatmessage('<%o>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast(5 as smallint)) end [si], case when formatmessage('<%o>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast(5 as tinyint)) end [ti], case when formatmessage('<%o>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast(5 as bigint)) end [bi]
go
/* o nbi,lit,nlit,v,n */ select case when formatmessage('<%o>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%o>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%o>', 3000000000) end [lit], case when formatmessage('<%o>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%o>', -3000000000) end [nlit], case when formatmessage('<%o>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%o>', 'xy') end [v], case when formatmessage('<%o>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%o>', N'xy') end [n]
go
/* o null,c,dec,bin,bin8 */ select case when formatmessage('<%o>', null) like 'Error: 50000%' then 'E' else formatmessage('<%o>', null) end [null], case when formatmessage('<%o>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast('xy' as char(5))) end [c], case when formatmessage('<%o>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%o>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%o>', 0x05) end [bin], case when formatmessage('<%o>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%o>', 0x0000000000000005) end [bin8]
go
/* o none,max,big,nc */ select case when formatmessage('<%o>') like 'Error: 50000%' then 'E' else formatmessage('<%o>') end [none], case when formatmessage('<%o>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%o>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%o>', 12345678901234567890) end [big], case when formatmessage('<%o>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%o>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* x 5,-5,si,ti,bi */ select case when formatmessage('<%x>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%x>', 5) end [5], case when formatmessage('<%x>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%x>', -5) end [-5], case when formatmessage('<%x>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast(5 as smallint)) end [si], case when formatmessage('<%x>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast(5 as tinyint)) end [ti], case when formatmessage('<%x>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast(5 as bigint)) end [bi]
go
/* x nbi,lit,nlit,v,n */ select case when formatmessage('<%x>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%x>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%x>', 3000000000) end [lit], case when formatmessage('<%x>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%x>', -3000000000) end [nlit], case when formatmessage('<%x>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%x>', 'xy') end [v], case when formatmessage('<%x>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%x>', N'xy') end [n]
go
/* x null,c,dec,bin,bin8 */ select case when formatmessage('<%x>', null) like 'Error: 50000%' then 'E' else formatmessage('<%x>', null) end [null], case when formatmessage('<%x>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast('xy' as char(5))) end [c], case when formatmessage('<%x>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%x>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%x>', 0x05) end [bin], case when formatmessage('<%x>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%x>', 0x0000000000000005) end [bin8]
go
/* x none,max,big,nc */ select case when formatmessage('<%x>') like 'Error: 50000%' then 'E' else formatmessage('<%x>') end [none], case when formatmessage('<%x>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%x>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%x>', 12345678901234567890) end [big], case when formatmessage('<%x>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%x>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* X 5,-5,si,ti,bi */ select case when formatmessage('<%X>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%X>', 5) end [5], case when formatmessage('<%X>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%X>', -5) end [-5], case when formatmessage('<%X>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast(5 as smallint)) end [si], case when formatmessage('<%X>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast(5 as tinyint)) end [ti], case when formatmessage('<%X>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast(5 as bigint)) end [bi]
go
/* X nbi,lit,nlit,v,n */ select case when formatmessage('<%X>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%X>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%X>', 3000000000) end [lit], case when formatmessage('<%X>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%X>', -3000000000) end [nlit], case when formatmessage('<%X>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%X>', 'xy') end [v], case when formatmessage('<%X>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%X>', N'xy') end [n]
go
/* X null,c,dec,bin,bin8 */ select case when formatmessage('<%X>', null) like 'Error: 50000%' then 'E' else formatmessage('<%X>', null) end [null], case when formatmessage('<%X>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast('xy' as char(5))) end [c], case when formatmessage('<%X>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%X>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%X>', 0x05) end [bin], case when formatmessage('<%X>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%X>', 0x0000000000000005) end [bin8]
go
/* X none,max,big,nc */ select case when formatmessage('<%X>') like 'Error: 50000%' then 'E' else formatmessage('<%X>') end [none], case when formatmessage('<%X>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%X>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%X>', 12345678901234567890) end [big], case when formatmessage('<%X>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%X>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* s 5,-5,si,ti,bi */ select case when formatmessage('<%s>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%s>', 5) end [5], case when formatmessage('<%s>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%s>', -5) end [-5], case when formatmessage('<%s>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast(5 as smallint)) end [si], case when formatmessage('<%s>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast(5 as tinyint)) end [ti], case when formatmessage('<%s>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast(5 as bigint)) end [bi]
go
/* s nbi,lit,nlit,v,n */ select case when formatmessage('<%s>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%s>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%s>', 3000000000) end [lit], case when formatmessage('<%s>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%s>', -3000000000) end [nlit], case when formatmessage('<%s>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%s>', 'xy') end [v], case when formatmessage('<%s>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%s>', N'xy') end [n]
go
/* s null,c,dec,bin,bin8 */ select case when formatmessage('<%s>', null) like 'Error: 50000%' then 'E' else formatmessage('<%s>', null) end [null], case when formatmessage('<%s>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast('xy' as char(5))) end [c], case when formatmessage('<%s>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%s>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%s>', 0x05) end [bin], case when formatmessage('<%s>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%s>', 0x0000000000000005) end [bin8]
go
/* s none,max,big,nc */ select case when formatmessage('<%s>') like 'Error: 50000%' then 'E' else formatmessage('<%s>') end [none], case when formatmessage('<%s>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%s>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%s>', 12345678901234567890) end [big], case when formatmessage('<%s>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%s>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* ld 5,-5,si,ti,bi */ select case when formatmessage('<%ld>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', 5) end [5], case when formatmessage('<%ld>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', -5) end [-5], case when formatmessage('<%ld>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast(5 as smallint)) end [si], case when formatmessage('<%ld>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast(5 as tinyint)) end [ti], case when formatmessage('<%ld>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast(5 as bigint)) end [bi]
go
/* ld nbi,lit,nlit,v,n */ select case when formatmessage('<%ld>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%ld>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', 3000000000) end [lit], case when formatmessage('<%ld>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', -3000000000) end [nlit], case when formatmessage('<%ld>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%ld>', 'xy') end [v], case when formatmessage('<%ld>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%ld>', N'xy') end [n]
go
/* ld null,c,dec,bin,bin8 */ select case when formatmessage('<%ld>', null) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', null) end [null], case when formatmessage('<%ld>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast('xy' as char(5))) end [c], case when formatmessage('<%ld>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%ld>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', 0x05) end [bin], case when formatmessage('<%ld>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', 0x0000000000000005) end [bin8]
go
/* ld none,max,big,nc */ select case when formatmessage('<%ld>') like 'Error: 50000%' then 'E' else formatmessage('<%ld>') end [none], case when formatmessage('<%ld>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%ld>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', 12345678901234567890) end [big], case when formatmessage('<%ld>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%ld>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* li 5,-5,si,ti,bi */ select case when formatmessage('<%li>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%li>', 5) end [5], case when formatmessage('<%li>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%li>', -5) end [-5], case when formatmessage('<%li>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast(5 as smallint)) end [si], case when formatmessage('<%li>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast(5 as tinyint)) end [ti], case when formatmessage('<%li>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast(5 as bigint)) end [bi]
go
/* li nbi,lit,nlit,v,n */ select case when formatmessage('<%li>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%li>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%li>', 3000000000) end [lit], case when formatmessage('<%li>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%li>', -3000000000) end [nlit], case when formatmessage('<%li>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%li>', 'xy') end [v], case when formatmessage('<%li>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%li>', N'xy') end [n]
go
/* li null,c,dec,bin,bin8 */ select case when formatmessage('<%li>', null) like 'Error: 50000%' then 'E' else formatmessage('<%li>', null) end [null], case when formatmessage('<%li>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast('xy' as char(5))) end [c], case when formatmessage('<%li>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%li>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%li>', 0x05) end [bin], case when formatmessage('<%li>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%li>', 0x0000000000000005) end [bin8]
go
/* li none,max,big,nc */ select case when formatmessage('<%li>') like 'Error: 50000%' then 'E' else formatmessage('<%li>') end [none], case when formatmessage('<%li>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%li>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%li>', 12345678901234567890) end [big], case when formatmessage('<%li>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%li>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* hd 5,-5,si,ti,bi */ select case when formatmessage('<%hd>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', 5) end [5], case when formatmessage('<%hd>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', -5) end [-5], case when formatmessage('<%hd>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast(5 as smallint)) end [si], case when formatmessage('<%hd>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast(5 as tinyint)) end [ti], case when formatmessage('<%hd>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast(5 as bigint)) end [bi]
go
/* hd nbi,lit,nlit,v,n */ select case when formatmessage('<%hd>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%hd>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', 3000000000) end [lit], case when formatmessage('<%hd>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', -3000000000) end [nlit], case when formatmessage('<%hd>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hd>', 'xy') end [v], case when formatmessage('<%hd>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hd>', N'xy') end [n]
go
/* hd null,c,dec,bin,bin8 */ select case when formatmessage('<%hd>', null) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', null) end [null], case when formatmessage('<%hd>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast('xy' as char(5))) end [c], case when formatmessage('<%hd>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%hd>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', 0x05) end [bin], case when formatmessage('<%hd>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', 0x0000000000000005) end [bin8]
go
/* hd none,max,big,nc */ select case when formatmessage('<%hd>') like 'Error: 50000%' then 'E' else formatmessage('<%hd>') end [none], case when formatmessage('<%hd>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%hd>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', 12345678901234567890) end [big], case when formatmessage('<%hd>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hd>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* hu 5,-5,si,ti,bi */ select case when formatmessage('<%hu>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', 5) end [5], case when formatmessage('<%hu>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', -5) end [-5], case when formatmessage('<%hu>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast(5 as smallint)) end [si], case when formatmessage('<%hu>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast(5 as tinyint)) end [ti], case when formatmessage('<%hu>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast(5 as bigint)) end [bi]
go
/* hu nbi,lit,nlit,v,n */ select case when formatmessage('<%hu>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%hu>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', 3000000000) end [lit], case when formatmessage('<%hu>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', -3000000000) end [nlit], case when formatmessage('<%hu>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hu>', 'xy') end [v], case when formatmessage('<%hu>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hu>', N'xy') end [n]
go
/* hu null,c,dec,bin,bin8 */ select case when formatmessage('<%hu>', null) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', null) end [null], case when formatmessage('<%hu>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast('xy' as char(5))) end [c], case when formatmessage('<%hu>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%hu>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', 0x05) end [bin], case when formatmessage('<%hu>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', 0x0000000000000005) end [bin8]
go
/* hu none,max,big,nc */ select case when formatmessage('<%hu>') like 'Error: 50000%' then 'E' else formatmessage('<%hu>') end [none], case when formatmessage('<%hu>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%hu>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', 12345678901234567890) end [big], case when formatmessage('<%hu>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hu>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* lu 5,-5,si,ti,bi */ select case when formatmessage('<%lu>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', 5) end [5], case when formatmessage('<%lu>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', -5) end [-5], case when formatmessage('<%lu>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast(5 as smallint)) end [si], case when formatmessage('<%lu>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast(5 as tinyint)) end [ti], case when formatmessage('<%lu>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast(5 as bigint)) end [bi]
go
/* lu nbi,lit,nlit,v,n */ select case when formatmessage('<%lu>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%lu>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', 3000000000) end [lit], case when formatmessage('<%lu>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', -3000000000) end [nlit], case when formatmessage('<%lu>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%lu>', 'xy') end [v], case when formatmessage('<%lu>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%lu>', N'xy') end [n]
go
/* lu null,c,dec,bin,bin8 */ select case when formatmessage('<%lu>', null) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', null) end [null], case when formatmessage('<%lu>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast('xy' as char(5))) end [c], case when formatmessage('<%lu>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%lu>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', 0x05) end [bin], case when formatmessage('<%lu>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', 0x0000000000000005) end [bin8]
go
/* lu none,max,big,nc */ select case when formatmessage('<%lu>') like 'Error: 50000%' then 'E' else formatmessage('<%lu>') end [none], case when formatmessage('<%lu>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%lu>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', 12345678901234567890) end [big], case when formatmessage('<%lu>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%lu>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* lld 5,-5,si,ti,bi */ select case when formatmessage('<%lld>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', 5) end [5], case when formatmessage('<%lld>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', -5) end [-5], case when formatmessage('<%lld>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast(5 as smallint)) end [si], case when formatmessage('<%lld>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast(5 as tinyint)) end [ti], case when formatmessage('<%lld>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast(5 as bigint)) end [bi]
go
/* lld nbi,lit,nlit,v,n */ select case when formatmessage('<%lld>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%lld>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', 3000000000) end [lit], case when formatmessage('<%lld>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', -3000000000) end [nlit], case when formatmessage('<%lld>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%lld>', 'xy') end [v], case when formatmessage('<%lld>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%lld>', N'xy') end [n]
go
/* lld null,c,dec,bin,bin8 */ select case when formatmessage('<%lld>', null) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', null) end [null], case when formatmessage('<%lld>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast('xy' as char(5))) end [c], case when formatmessage('<%lld>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%lld>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', 0x05) end [bin], case when formatmessage('<%lld>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', 0x0000000000000005) end [bin8]
go
/* lld none,max,big,nc */ select case when formatmessage('<%lld>') like 'Error: 50000%' then 'E' else formatmessage('<%lld>') end [none], case when formatmessage('<%lld>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%lld>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', 12345678901234567890) end [big], case when formatmessage('<%lld>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%lld>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* hhd 5,-5,si,ti,bi */ select case when formatmessage('<%hhd>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', 5) end [5], case when formatmessage('<%hhd>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', -5) end [-5], case when formatmessage('<%hhd>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast(5 as smallint)) end [si], case when formatmessage('<%hhd>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast(5 as tinyint)) end [ti], case when formatmessage('<%hhd>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast(5 as bigint)) end [bi]
go
/* hhd nbi,lit,nlit,v,n */ select case when formatmessage('<%hhd>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%hhd>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', 3000000000) end [lit], case when formatmessage('<%hhd>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', -3000000000) end [nlit], case when formatmessage('<%hhd>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', 'xy') end [v], case when formatmessage('<%hhd>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', N'xy') end [n]
go
/* hhd null,c,dec,bin,bin8 */ select case when formatmessage('<%hhd>', null) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', null) end [null], case when formatmessage('<%hhd>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast('xy' as char(5))) end [c], case when formatmessage('<%hhd>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%hhd>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', 0x05) end [bin], case when formatmessage('<%hhd>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', 0x0000000000000005) end [bin8]
go
/* hhd none,max,big,nc */ select case when formatmessage('<%hhd>') like 'Error: 50000%' then 'E' else formatmessage('<%hhd>') end [none], case when formatmessage('<%hhd>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%hhd>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', 12345678901234567890) end [big], case when formatmessage('<%hhd>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hhd>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* hs 5,-5,si,ti,bi */ select case when formatmessage('<%hs>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', 5) end [5], case when formatmessage('<%hs>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', -5) end [-5], case when formatmessage('<%hs>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast(5 as smallint)) end [si], case when formatmessage('<%hs>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast(5 as tinyint)) end [ti], case when formatmessage('<%hs>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast(5 as bigint)) end [bi]
go
/* hs nbi,lit,nlit,v,n */ select case when formatmessage('<%hs>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%hs>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', 3000000000) end [lit], case when formatmessage('<%hs>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', -3000000000) end [nlit], case when formatmessage('<%hs>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hs>', 'xy') end [v], case when formatmessage('<%hs>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%hs>', N'xy') end [n]
go
/* hs null,c,dec,bin,bin8 */ select case when formatmessage('<%hs>', null) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', null) end [null], case when formatmessage('<%hs>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast('xy' as char(5))) end [c], case when formatmessage('<%hs>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%hs>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', 0x05) end [bin], case when formatmessage('<%hs>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', 0x0000000000000005) end [bin8]
go
/* hs none,max,big,nc */ select case when formatmessage('<%hs>') like 'Error: 50000%' then 'E' else formatmessage('<%hs>') end [none], case when formatmessage('<%hs>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%hs>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', 12345678901234567890) end [big], case when formatmessage('<%hs>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%hs>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* ls 5,-5,si,ti,bi */ select case when formatmessage('<%ls>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', 5) end [5], case when formatmessage('<%ls>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', -5) end [-5], case when formatmessage('<%ls>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast(5 as smallint)) end [si], case when formatmessage('<%ls>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast(5 as tinyint)) end [ti], case when formatmessage('<%ls>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast(5 as bigint)) end [bi]
go
/* ls nbi,lit,nlit,v,n */ select case when formatmessage('<%ls>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%ls>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', 3000000000) end [lit], case when formatmessage('<%ls>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', -3000000000) end [nlit], case when formatmessage('<%ls>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%ls>', 'xy') end [v], case when formatmessage('<%ls>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%ls>', N'xy') end [n]
go
/* ls null,c,dec,bin,bin8 */ select case when formatmessage('<%ls>', null) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', null) end [null], case when formatmessage('<%ls>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast('xy' as char(5))) end [c], case when formatmessage('<%ls>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%ls>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', 0x05) end [bin], case when formatmessage('<%ls>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', 0x0000000000000005) end [bin8]
go
/* ls none,max,big,nc */ select case when formatmessage('<%ls>') like 'Error: 50000%' then 'E' else formatmessage('<%ls>') end [none], case when formatmessage('<%ls>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%ls>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', 12345678901234567890) end [big], case when formatmessage('<%ls>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%ls>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I64d 5,-5,si,ti,bi */ select case when formatmessage('<%I64d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', 5) end [5], case when formatmessage('<%I64d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', -5) end [-5], case when formatmessage('<%I64d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast(5 as smallint)) end [si], case when formatmessage('<%I64d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I64d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast(5 as bigint)) end [bi]
go
/* I64d nbi,lit,nlit,v,n */ select case when formatmessage('<%I64d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I64d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', 3000000000) end [lit], case when formatmessage('<%I64d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', -3000000000) end [nlit], case when formatmessage('<%I64d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', 'xy') end [v], case when formatmessage('<%I64d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', N'xy') end [n]
go
/* I64d null,c,dec,bin,bin8 */ select case when formatmessage('<%I64d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', null) end [null], case when formatmessage('<%I64d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast('xy' as char(5))) end [c], case when formatmessage('<%I64d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I64d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', 0x05) end [bin], case when formatmessage('<%I64d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', 0x0000000000000005) end [bin8]
go
/* I64d none,max,big,nc */ select case when formatmessage('<%I64d>') like 'Error: 50000%' then 'E' else formatmessage('<%I64d>') end [none], case when formatmessage('<%I64d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I64d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', 12345678901234567890) end [big], case when formatmessage('<%I64d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I64i 5,-5,si,ti,bi */ select case when formatmessage('<%I64i>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', 5) end [5], case when formatmessage('<%I64i>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', -5) end [-5], case when formatmessage('<%I64i>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast(5 as smallint)) end [si], case when formatmessage('<%I64i>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I64i>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast(5 as bigint)) end [bi]
go
/* I64i nbi,lit,nlit,v,n */ select case when formatmessage('<%I64i>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I64i>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', 3000000000) end [lit], case when formatmessage('<%I64i>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', -3000000000) end [nlit], case when formatmessage('<%I64i>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', 'xy') end [v], case when formatmessage('<%I64i>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', N'xy') end [n]
go
/* I64i null,c,dec,bin,bin8 */ select case when formatmessage('<%I64i>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', null) end [null], case when formatmessage('<%I64i>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast('xy' as char(5))) end [c], case when formatmessage('<%I64i>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I64i>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', 0x05) end [bin], case when formatmessage('<%I64i>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', 0x0000000000000005) end [bin8]
go
/* I64i none,max,big,nc */ select case when formatmessage('<%I64i>') like 'Error: 50000%' then 'E' else formatmessage('<%I64i>') end [none], case when formatmessage('<%I64i>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I64i>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', 12345678901234567890) end [big], case when formatmessage('<%I64i>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64i>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I64u 5,-5,si,ti,bi */ select case when formatmessage('<%I64u>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', 5) end [5], case when formatmessage('<%I64u>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', -5) end [-5], case when formatmessage('<%I64u>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast(5 as smallint)) end [si], case when formatmessage('<%I64u>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I64u>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast(5 as bigint)) end [bi]
go
/* I64u nbi,lit,nlit,v,n */ select case when formatmessage('<%I64u>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I64u>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', 3000000000) end [lit], case when formatmessage('<%I64u>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', -3000000000) end [nlit], case when formatmessage('<%I64u>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', 'xy') end [v], case when formatmessage('<%I64u>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', N'xy') end [n]
go
/* I64u null,c,dec,bin,bin8 */ select case when formatmessage('<%I64u>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', null) end [null], case when formatmessage('<%I64u>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast('xy' as char(5))) end [c], case when formatmessage('<%I64u>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I64u>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', 0x05) end [bin], case when formatmessage('<%I64u>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', 0x0000000000000005) end [bin8]
go
/* I64u none,max,big,nc */ select case when formatmessage('<%I64u>') like 'Error: 50000%' then 'E' else formatmessage('<%I64u>') end [none], case when formatmessage('<%I64u>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I64u>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', 12345678901234567890) end [big], case when formatmessage('<%I64u>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64u>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I64x 5,-5,si,ti,bi */ select case when formatmessage('<%I64x>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', 5) end [5], case when formatmessage('<%I64x>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', -5) end [-5], case when formatmessage('<%I64x>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast(5 as smallint)) end [si], case when formatmessage('<%I64x>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I64x>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast(5 as bigint)) end [bi]
go
/* I64x nbi,lit,nlit,v,n */ select case when formatmessage('<%I64x>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I64x>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', 3000000000) end [lit], case when formatmessage('<%I64x>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', -3000000000) end [nlit], case when formatmessage('<%I64x>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', 'xy') end [v], case when formatmessage('<%I64x>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', N'xy') end [n]
go
/* I64x null,c,dec,bin,bin8 */ select case when formatmessage('<%I64x>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', null) end [null], case when formatmessage('<%I64x>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast('xy' as char(5))) end [c], case when formatmessage('<%I64x>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I64x>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', 0x05) end [bin], case when formatmessage('<%I64x>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', 0x0000000000000005) end [bin8]
go
/* I64x none,max,big,nc */ select case when formatmessage('<%I64x>') like 'Error: 50000%' then 'E' else formatmessage('<%I64x>') end [none], case when formatmessage('<%I64x>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I64x>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', 12345678901234567890) end [big], case when formatmessage('<%I64x>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64x>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I64o 5,-5,si,ti,bi */ select case when formatmessage('<%I64o>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', 5) end [5], case when formatmessage('<%I64o>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', -5) end [-5], case when formatmessage('<%I64o>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast(5 as smallint)) end [si], case when formatmessage('<%I64o>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I64o>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast(5 as bigint)) end [bi]
go
/* I64o nbi,lit,nlit,v,n */ select case when formatmessage('<%I64o>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I64o>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', 3000000000) end [lit], case when formatmessage('<%I64o>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', -3000000000) end [nlit], case when formatmessage('<%I64o>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', 'xy') end [v], case when formatmessage('<%I64o>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', N'xy') end [n]
go
/* I64o null,c,dec,bin,bin8 */ select case when formatmessage('<%I64o>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', null) end [null], case when formatmessage('<%I64o>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast('xy' as char(5))) end [c], case when formatmessage('<%I64o>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I64o>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', 0x05) end [bin], case when formatmessage('<%I64o>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', 0x0000000000000005) end [bin8]
go
/* I64o none,max,big,nc */ select case when formatmessage('<%I64o>') like 'Error: 50000%' then 'E' else formatmessage('<%I64o>') end [none], case when formatmessage('<%I64o>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I64o>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', 12345678901234567890) end [big], case when formatmessage('<%I64o>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64o>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I64s 5,-5,si,ti,bi */ select case when formatmessage('<%I64s>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', 5) end [5], case when formatmessage('<%I64s>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', -5) end [-5], case when formatmessage('<%I64s>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast(5 as smallint)) end [si], case when formatmessage('<%I64s>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I64s>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast(5 as bigint)) end [bi]
go
/* I64s nbi,lit,nlit,v,n */ select case when formatmessage('<%I64s>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I64s>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', 3000000000) end [lit], case when formatmessage('<%I64s>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', -3000000000) end [nlit], case when formatmessage('<%I64s>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', 'xy') end [v], case when formatmessage('<%I64s>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', N'xy') end [n]
go
/* I64s null,c,dec,bin,bin8 */ select case when formatmessage('<%I64s>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', null) end [null], case when formatmessage('<%I64s>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast('xy' as char(5))) end [c], case when formatmessage('<%I64s>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I64s>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', 0x05) end [bin], case when formatmessage('<%I64s>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', 0x0000000000000005) end [bin8]
go
/* I64s none,max,big,nc */ select case when formatmessage('<%I64s>') like 'Error: 50000%' then 'E' else formatmessage('<%I64s>') end [none], case when formatmessage('<%I64s>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I64s>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', 12345678901234567890) end [big], case when formatmessage('<%I64s>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I64s>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* I32d 5,-5,si,ti,bi */ select case when formatmessage('<%I32d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', 5) end [5], case when formatmessage('<%I32d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', -5) end [-5], case when formatmessage('<%I32d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast(5 as smallint)) end [si], case when formatmessage('<%I32d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%I32d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast(5 as bigint)) end [bi]
go
/* I32d nbi,lit,nlit,v,n */ select case when formatmessage('<%I32d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%I32d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', 3000000000) end [lit], case when formatmessage('<%I32d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', -3000000000) end [nlit], case when formatmessage('<%I32d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', 'xy') end [v], case when formatmessage('<%I32d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', N'xy') end [n]
go
/* I32d null,c,dec,bin,bin8 */ select case when formatmessage('<%I32d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', null) end [null], case when formatmessage('<%I32d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast('xy' as char(5))) end [c], case when formatmessage('<%I32d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%I32d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', 0x05) end [bin], case when formatmessage('<%I32d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', 0x0000000000000005) end [bin8]
go
/* I32d none,max,big,nc */ select case when formatmessage('<%I32d>') like 'Error: 50000%' then 'E' else formatmessage('<%I32d>') end [none], case when formatmessage('<%I32d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%I32d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', 12345678901234567890) end [big], case when formatmessage('<%I32d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%I32d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* 5d 5,-5,si,ti,bi */ select case when formatmessage('<%5d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', 5) end [5], case when formatmessage('<%5d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', -5) end [-5], case when formatmessage('<%5d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast(5 as smallint)) end [si], case when formatmessage('<%5d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%5d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast(5 as bigint)) end [bi]
go
/* 5d nbi,lit,nlit,v,n */ select case when formatmessage('<%5d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%5d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', 3000000000) end [lit], case when formatmessage('<%5d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', -3000000000) end [nlit], case when formatmessage('<%5d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%5d>', 'xy') end [v], case when formatmessage('<%5d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%5d>', N'xy') end [n]
go
/* 5d null,c,dec,bin,bin8 */ select case when formatmessage('<%5d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', null) end [null], case when formatmessage('<%5d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast('xy' as char(5))) end [c], case when formatmessage('<%5d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%5d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', 0x05) end [bin], case when formatmessage('<%5d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', 0x0000000000000005) end [bin8]
go
/* 5d none,max,big,nc */ select case when formatmessage('<%5d>') like 'Error: 50000%' then 'E' else formatmessage('<%5d>') end [none], case when formatmessage('<%5d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%5d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', 12345678901234567890) end [big], case when formatmessage('<%5d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%5d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* -5d 5,-5,si,ti,bi */ select case when formatmessage('<%-5d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', 5) end [5], case when formatmessage('<%-5d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', -5) end [-5], case when formatmessage('<%-5d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast(5 as smallint)) end [si], case when formatmessage('<%-5d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%-5d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast(5 as bigint)) end [bi]
go
/* -5d nbi,lit,nlit,v,n */ select case when formatmessage('<%-5d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%-5d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', 3000000000) end [lit], case when formatmessage('<%-5d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', -3000000000) end [nlit], case when formatmessage('<%-5d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', 'xy') end [v], case when formatmessage('<%-5d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', N'xy') end [n]
go
/* -5d null,c,dec,bin,bin8 */ select case when formatmessage('<%-5d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', null) end [null], case when formatmessage('<%-5d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast('xy' as char(5))) end [c], case when formatmessage('<%-5d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%-5d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', 0x05) end [bin], case when formatmessage('<%-5d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', 0x0000000000000005) end [bin8]
go
/* -5d none,max,big,nc */ select case when formatmessage('<%-5d>') like 'Error: 50000%' then 'E' else formatmessage('<%-5d>') end [none], case when formatmessage('<%-5d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%-5d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', 12345678901234567890) end [big], case when formatmessage('<%-5d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%-5d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* 05d 5,-5,si,ti,bi */ select case when formatmessage('<%05d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', 5) end [5], case when formatmessage('<%05d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', -5) end [-5], case when formatmessage('<%05d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast(5 as smallint)) end [si], case when formatmessage('<%05d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%05d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast(5 as bigint)) end [bi]
go
/* 05d nbi,lit,nlit,v,n */ select case when formatmessage('<%05d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%05d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', 3000000000) end [lit], case when formatmessage('<%05d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', -3000000000) end [nlit], case when formatmessage('<%05d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%05d>', 'xy') end [v], case when formatmessage('<%05d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%05d>', N'xy') end [n]
go
/* 05d null,c,dec,bin,bin8 */ select case when formatmessage('<%05d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', null) end [null], case when formatmessage('<%05d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast('xy' as char(5))) end [c], case when formatmessage('<%05d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%05d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', 0x05) end [bin], case when formatmessage('<%05d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', 0x0000000000000005) end [bin8]
go
/* 05d none,max,big,nc */ select case when formatmessage('<%05d>') like 'Error: 50000%' then 'E' else formatmessage('<%05d>') end [none], case when formatmessage('<%05d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%05d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', 12345678901234567890) end [big], case when formatmessage('<%05d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%05d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* +d 5,-5,si,ti,bi */ select case when formatmessage('<%+d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', 5) end [5], case when formatmessage('<%+d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', -5) end [-5], case when formatmessage('<%+d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast(5 as smallint)) end [si], case when formatmessage('<%+d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%+d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast(5 as bigint)) end [bi]
go
/* +d nbi,lit,nlit,v,n */ select case when formatmessage('<%+d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%+d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', 3000000000) end [lit], case when formatmessage('<%+d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', -3000000000) end [nlit], case when formatmessage('<%+d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%+d>', 'xy') end [v], case when formatmessage('<%+d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%+d>', N'xy') end [n]
go
/* +d null,c,dec,bin,bin8 */ select case when formatmessage('<%+d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', null) end [null], case when formatmessage('<%+d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast('xy' as char(5))) end [c], case when formatmessage('<%+d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%+d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', 0x05) end [bin], case when formatmessage('<%+d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', 0x0000000000000005) end [bin8]
go
/* +d none,max,big,nc */ select case when formatmessage('<%+d>') like 'Error: 50000%' then 'E' else formatmessage('<%+d>') end [none], case when formatmessage('<%+d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%+d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', 12345678901234567890) end [big], case when formatmessage('<%+d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%+d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* .3d 5,-5,si,ti,bi */ select case when formatmessage('<%.3d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', 5) end [5], case when formatmessage('<%.3d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', -5) end [-5], case when formatmessage('<%.3d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast(5 as smallint)) end [si], case when formatmessage('<%.3d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%.3d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast(5 as bigint)) end [bi]
go
/* .3d nbi,lit,nlit,v,n */ select case when formatmessage('<%.3d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%.3d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', 3000000000) end [lit], case when formatmessage('<%.3d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', -3000000000) end [nlit], case when formatmessage('<%.3d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', 'xy') end [v], case when formatmessage('<%.3d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', N'xy') end [n]
go
/* .3d null,c,dec,bin,bin8 */ select case when formatmessage('<%.3d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', null) end [null], case when formatmessage('<%.3d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast('xy' as char(5))) end [c], case when formatmessage('<%.3d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%.3d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', 0x05) end [bin], case when formatmessage('<%.3d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', 0x0000000000000005) end [bin8]
go
/* .3d none,max,big,nc */ select case when formatmessage('<%.3d>') like 'Error: 50000%' then 'E' else formatmessage('<%.3d>') end [none], case when formatmessage('<%.3d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%.3d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', 12345678901234567890) end [big], case when formatmessage('<%.3d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%.3d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* .3s 5,-5,si,ti,bi */ select case when formatmessage('<%.3s>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', 5) end [5], case when formatmessage('<%.3s>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', -5) end [-5], case when formatmessage('<%.3s>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast(5 as smallint)) end [si], case when formatmessage('<%.3s>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast(5 as tinyint)) end [ti], case when formatmessage('<%.3s>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast(5 as bigint)) end [bi]
go
/* .3s nbi,lit,nlit,v,n */ select case when formatmessage('<%.3s>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%.3s>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', 3000000000) end [lit], case when formatmessage('<%.3s>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', -3000000000) end [nlit], case when formatmessage('<%.3s>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', 'xy') end [v], case when formatmessage('<%.3s>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', N'xy') end [n]
go
/* .3s null,c,dec,bin,bin8 */ select case when formatmessage('<%.3s>', null) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', null) end [null], case when formatmessage('<%.3s>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast('xy' as char(5))) end [c], case when formatmessage('<%.3s>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%.3s>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', 0x05) end [bin], case when formatmessage('<%.3s>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', 0x0000000000000005) end [bin8]
go
/* .3s none,max,big,nc */ select case when formatmessage('<%.3s>') like 'Error: 50000%' then 'E' else formatmessage('<%.3s>') end [none], case when formatmessage('<%.3s>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%.3s>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', 12345678901234567890) end [big], case when formatmessage('<%.3s>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%.3s>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* *d 5,-5,si,ti,bi */ select case when formatmessage('<%*d>', 4, 5) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, 5) end [5], case when formatmessage('<%*d>', 4, -5) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, -5) end [-5], case when formatmessage('<%*d>', 4, cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast(5 as smallint)) end [si], case when formatmessage('<%*d>', 4, cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast(5 as tinyint)) end [ti], case when formatmessage('<%*d>', 4, cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast(5 as bigint)) end [bi]
go
/* *d nbi,lit,nlit,v,n */ select case when formatmessage('<%*d>', 4, cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast(-5 as bigint)) end [nbi], case when formatmessage('<%*d>', 4, 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, 3000000000) end [lit], case when formatmessage('<%*d>', 4, -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, -3000000000) end [nlit], case when formatmessage('<%*d>', 4, 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, 'xy') end [v], case when formatmessage('<%*d>', 4, N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, N'xy') end [n]
go
/* *d null,c,dec,bin,bin8 */ select case when formatmessage('<%*d>', 4, null) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, null) end [null], case when formatmessage('<%*d>', 4, cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast('xy' as char(5))) end [c], case when formatmessage('<%*d>', 4, cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%*d>', 4, 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, 0x05) end [bin], case when formatmessage('<%*d>', 4, 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, 0x0000000000000005) end [bin8]
go
/* *d none,max,big,nc */ select case when formatmessage('<%*d>', 4) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4) end [none], case when formatmessage('<%*d>', 4, cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast('xy' as varchar(max))) end [max], case when formatmessage('<%*d>', 4, 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, 12345678901234567890) end [big], case when formatmessage('<%*d>', 4, cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%*d>', 4, cast(N'xy' as nvarchar(max))) end [nc]
go
/* #x 5,-5,si,ti,bi */ select case when formatmessage('<%#x>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', 5) end [5], case when formatmessage('<%#x>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', -5) end [-5], case when formatmessage('<%#x>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast(5 as smallint)) end [si], case when formatmessage('<%#x>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast(5 as tinyint)) end [ti], case when formatmessage('<%#x>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast(5 as bigint)) end [bi]
go
/* #x nbi,lit,nlit,v,n */ select case when formatmessage('<%#x>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%#x>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', 3000000000) end [lit], case when formatmessage('<%#x>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', -3000000000) end [nlit], case when formatmessage('<%#x>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%#x>', 'xy') end [v], case when formatmessage('<%#x>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%#x>', N'xy') end [n]
go
/* #x null,c,dec,bin,bin8 */ select case when formatmessage('<%#x>', null) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', null) end [null], case when formatmessage('<%#x>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast('xy' as char(5))) end [c], case when formatmessage('<%#x>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%#x>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', 0x05) end [bin], case when formatmessage('<%#x>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', 0x0000000000000005) end [bin8]
go
/* #x none,max,big,nc */ select case when formatmessage('<%#x>') like 'Error: 50000%' then 'E' else formatmessage('<%#x>') end [none], case when formatmessage('<%#x>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%#x>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', 12345678901234567890) end [big], case when formatmessage('<%#x>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%#x>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* #o 5,-5,si,ti,bi */ select case when formatmessage('<%#o>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', 5) end [5], case when formatmessage('<%#o>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', -5) end [-5], case when formatmessage('<%#o>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast(5 as smallint)) end [si], case when formatmessage('<%#o>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast(5 as tinyint)) end [ti], case when formatmessage('<%#o>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast(5 as bigint)) end [bi]
go
/* #o nbi,lit,nlit,v,n */ select case when formatmessage('<%#o>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%#o>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', 3000000000) end [lit], case when formatmessage('<%#o>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', -3000000000) end [nlit], case when formatmessage('<%#o>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%#o>', 'xy') end [v], case when formatmessage('<%#o>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%#o>', N'xy') end [n]
go
/* #o null,c,dec,bin,bin8 */ select case when formatmessage('<%#o>', null) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', null) end [null], case when formatmessage('<%#o>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast('xy' as char(5))) end [c], case when formatmessage('<%#o>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%#o>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', 0x05) end [bin], case when formatmessage('<%#o>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', 0x0000000000000005) end [bin8]
go
/* #o none,max,big,nc */ select case when formatmessage('<%#o>') like 'Error: 50000%' then 'E' else formatmessage('<%#o>') end [none], case when formatmessage('<%#o>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%#o>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', 12345678901234567890) end [big], case when formatmessage('<%#o>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%#o>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* Ld 5,-5,si,ti,bi */ select case when formatmessage('<%Ld>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', 5) end [5], case when formatmessage('<%Ld>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', -5) end [-5], case when formatmessage('<%Ld>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast(5 as smallint)) end [si], case when formatmessage('<%Ld>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast(5 as tinyint)) end [ti], case when formatmessage('<%Ld>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast(5 as bigint)) end [bi]
go
/* Ld nbi,lit,nlit,v,n */ select case when formatmessage('<%Ld>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%Ld>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', 3000000000) end [lit], case when formatmessage('<%Ld>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', -3000000000) end [nlit], case when formatmessage('<%Ld>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', 'xy') end [v], case when formatmessage('<%Ld>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', N'xy') end [n]
go
/* Ld null,c,dec,bin,bin8 */ select case when formatmessage('<%Ld>', null) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', null) end [null], case when formatmessage('<%Ld>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast('xy' as char(5))) end [c], case when formatmessage('<%Ld>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%Ld>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', 0x05) end [bin], case when formatmessage('<%Ld>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', 0x0000000000000005) end [bin8]
go
/* Ld none,max,big,nc */ select case when formatmessage('<%Ld>') like 'Error: 50000%' then 'E' else formatmessage('<%Ld>') end [none], case when formatmessage('<%Ld>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%Ld>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', 12345678901234567890) end [big], case when formatmessage('<%Ld>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%Ld>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* c 5,-5,si,ti,bi */ select case when formatmessage('<%c>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%c>', 5) end [5], case when formatmessage('<%c>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%c>', -5) end [-5], case when formatmessage('<%c>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast(5 as smallint)) end [si], case when formatmessage('<%c>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast(5 as tinyint)) end [ti], case when formatmessage('<%c>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast(5 as bigint)) end [bi]
go
/* c nbi,lit,nlit,v,n */ select case when formatmessage('<%c>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%c>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%c>', 3000000000) end [lit], case when formatmessage('<%c>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%c>', -3000000000) end [nlit], case when formatmessage('<%c>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%c>', 'xy') end [v], case when formatmessage('<%c>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%c>', N'xy') end [n]
go
/* c null,c,dec,bin,bin8 */ select case when formatmessage('<%c>', null) like 'Error: 50000%' then 'E' else formatmessage('<%c>', null) end [null], case when formatmessage('<%c>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast('xy' as char(5))) end [c], case when formatmessage('<%c>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%c>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%c>', 0x05) end [bin], case when formatmessage('<%c>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%c>', 0x0000000000000005) end [bin8]
go
/* c none,max,big,nc */ select case when formatmessage('<%c>') like 'Error: 50000%' then 'E' else formatmessage('<%c>') end [none], case when formatmessage('<%c>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%c>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%c>', 12345678901234567890) end [big], case when formatmessage('<%c>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%c>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* f 5,-5,si,ti,bi */ select case when formatmessage('<%f>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%f>', 5) end [5], case when formatmessage('<%f>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%f>', -5) end [-5], case when formatmessage('<%f>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast(5 as smallint)) end [si], case when formatmessage('<%f>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast(5 as tinyint)) end [ti], case when formatmessage('<%f>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast(5 as bigint)) end [bi]
go
/* f nbi,lit,nlit,v,n */ select case when formatmessage('<%f>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%f>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%f>', 3000000000) end [lit], case when formatmessage('<%f>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%f>', -3000000000) end [nlit], case when formatmessage('<%f>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%f>', 'xy') end [v], case when formatmessage('<%f>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%f>', N'xy') end [n]
go
/* f null,c,dec,bin,bin8 */ select case when formatmessage('<%f>', null) like 'Error: 50000%' then 'E' else formatmessage('<%f>', null) end [null], case when formatmessage('<%f>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast('xy' as char(5))) end [c], case when formatmessage('<%f>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%f>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%f>', 0x05) end [bin], case when formatmessage('<%f>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%f>', 0x0000000000000005) end [bin8]
go
/* f none,max,big,nc */ select case when formatmessage('<%f>') like 'Error: 50000%' then 'E' else formatmessage('<%f>') end [none], case when formatmessage('<%f>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%f>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%f>', 12345678901234567890) end [big], case when formatmessage('<%f>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%f>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* p 5,-5,si,ti,bi */ select case when formatmessage('<%p>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%p>', 5) end [5], case when formatmessage('<%p>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%p>', -5) end [-5], case when formatmessage('<%p>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast(5 as smallint)) end [si], case when formatmessage('<%p>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast(5 as tinyint)) end [ti], case when formatmessage('<%p>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast(5 as bigint)) end [bi]
go
/* p nbi,lit,nlit,v,n */ select case when formatmessage('<%p>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%p>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%p>', 3000000000) end [lit], case when formatmessage('<%p>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%p>', -3000000000) end [nlit], case when formatmessage('<%p>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%p>', 'xy') end [v], case when formatmessage('<%p>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%p>', N'xy') end [n]
go
/* p null,c,dec,bin,bin8 */ select case when formatmessage('<%p>', null) like 'Error: 50000%' then 'E' else formatmessage('<%p>', null) end [null], case when formatmessage('<%p>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast('xy' as char(5))) end [c], case when formatmessage('<%p>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%p>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%p>', 0x05) end [bin], case when formatmessage('<%p>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%p>', 0x0000000000000005) end [bin8]
go
/* p none,max,big,nc */ select case when formatmessage('<%p>') like 'Error: 50000%' then 'E' else formatmessage('<%p>') end [none], case when formatmessage('<%p>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%p>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%p>', 12345678901234567890) end [big], case when formatmessage('<%p>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%p>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* % 5,-5,si,ti,bi */ select case when formatmessage('<%%>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%%>', 5) end [5], case when formatmessage('<%%>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%%>', -5) end [-5], case when formatmessage('<%%>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast(5 as smallint)) end [si], case when formatmessage('<%%>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast(5 as tinyint)) end [ti], case when formatmessage('<%%>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast(5 as bigint)) end [bi]
go
/* % nbi,lit,nlit,v,n */ select case when formatmessage('<%%>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%%>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%%>', 3000000000) end [lit], case when formatmessage('<%%>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%%>', -3000000000) end [nlit], case when formatmessage('<%%>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%%>', 'xy') end [v], case when formatmessage('<%%>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%%>', N'xy') end [n]
go
/* % null,c,dec,bin,bin8 */ select case when formatmessage('<%%>', null) like 'Error: 50000%' then 'E' else formatmessage('<%%>', null) end [null], case when formatmessage('<%%>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast('xy' as char(5))) end [c], case when formatmessage('<%%>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%%>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%%>', 0x05) end [bin], case when formatmessage('<%%>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%%>', 0x0000000000000005) end [bin8]
go
/* % none,max,big,nc */ select case when formatmessage('<%%>') like 'Error: 50000%' then 'E' else formatmessage('<%%>') end [none], case when formatmessage('<%%>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%%>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%%>', 12345678901234567890) end [big], case when formatmessage('<%%>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%%>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* 5s 5,-5,si,ti,bi */ select case when formatmessage('<%5s>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', 5) end [5], case when formatmessage('<%5s>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', -5) end [-5], case when formatmessage('<%5s>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast(5 as smallint)) end [si], case when formatmessage('<%5s>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast(5 as tinyint)) end [ti], case when formatmessage('<%5s>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast(5 as bigint)) end [bi]
go
/* 5s nbi,lit,nlit,v,n */ select case when formatmessage('<%5s>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%5s>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', 3000000000) end [lit], case when formatmessage('<%5s>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', -3000000000) end [nlit], case when formatmessage('<%5s>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%5s>', 'xy') end [v], case when formatmessage('<%5s>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%5s>', N'xy') end [n]
go
/* 5s null,c,dec,bin,bin8 */ select case when formatmessage('<%5s>', null) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', null) end [null], case when formatmessage('<%5s>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast('xy' as char(5))) end [c], case when formatmessage('<%5s>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%5s>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', 0x05) end [bin], case when formatmessage('<%5s>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', 0x0000000000000005) end [bin8]
go
/* 5s none,max,big,nc */ select case when formatmessage('<%5s>') like 'Error: 50000%' then 'E' else formatmessage('<%5s>') end [none], case when formatmessage('<%5s>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%5s>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', 12345678901234567890) end [big], case when formatmessage('<%5s>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%5s>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* -5s 5,-5,si,ti,bi */ select case when formatmessage('<%-5s>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', 5) end [5], case when formatmessage('<%-5s>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', -5) end [-5], case when formatmessage('<%-5s>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast(5 as smallint)) end [si], case when formatmessage('<%-5s>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast(5 as tinyint)) end [ti], case when formatmessage('<%-5s>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast(5 as bigint)) end [bi]
go
/* -5s nbi,lit,nlit,v,n */ select case when formatmessage('<%-5s>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%-5s>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', 3000000000) end [lit], case when formatmessage('<%-5s>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', -3000000000) end [nlit], case when formatmessage('<%-5s>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', 'xy') end [v], case when formatmessage('<%-5s>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', N'xy') end [n]
go
/* -5s null,c,dec,bin,bin8 */ select case when formatmessage('<%-5s>', null) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', null) end [null], case when formatmessage('<%-5s>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast('xy' as char(5))) end [c], case when formatmessage('<%-5s>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%-5s>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', 0x05) end [bin], case when formatmessage('<%-5s>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', 0x0000000000000005) end [bin8]
go
/* -5s none,max,big,nc */ select case when formatmessage('<%-5s>') like 'Error: 50000%' then 'E' else formatmessage('<%-5s>') end [none], case when formatmessage('<%-5s>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%-5s>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', 12345678901234567890) end [big], case when formatmessage('<%-5s>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%-5s>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* .0s 5,-5,si,ti,bi */ select case when formatmessage('<%.0s>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', 5) end [5], case when formatmessage('<%.0s>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', -5) end [-5], case when formatmessage('<%.0s>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast(5 as smallint)) end [si], case when formatmessage('<%.0s>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast(5 as tinyint)) end [ti], case when formatmessage('<%.0s>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast(5 as bigint)) end [bi]
go
/* .0s nbi,lit,nlit,v,n */ select case when formatmessage('<%.0s>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%.0s>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', 3000000000) end [lit], case when formatmessage('<%.0s>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', -3000000000) end [nlit], case when formatmessage('<%.0s>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', 'xy') end [v], case when formatmessage('<%.0s>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', N'xy') end [n]
go
/* .0s null,c,dec,bin,bin8 */ select case when formatmessage('<%.0s>', null) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', null) end [null], case when formatmessage('<%.0s>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast('xy' as char(5))) end [c], case when formatmessage('<%.0s>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%.0s>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', 0x05) end [bin], case when formatmessage('<%.0s>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', 0x0000000000000005) end [bin8]
go
/* .0s none,max,big,nc */ select case when formatmessage('<%.0s>') like 'Error: 50000%' then 'E' else formatmessage('<%.0s>') end [none], case when formatmessage('<%.0s>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%.0s>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', 12345678901234567890) end [big], case when formatmessage('<%.0s>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%.0s>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* 12I64d 5,-5,si,ti,bi */ select case when formatmessage('<%12I64d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', 5) end [5], case when formatmessage('<%12I64d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', -5) end [-5], case when formatmessage('<%12I64d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast(5 as smallint)) end [si], case when formatmessage('<%12I64d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%12I64d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast(5 as bigint)) end [bi]
go
/* 12I64d nbi,lit,nlit,v,n */ select case when formatmessage('<%12I64d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%12I64d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', 3000000000) end [lit], case when formatmessage('<%12I64d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', -3000000000) end [nlit], case when formatmessage('<%12I64d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', 'xy') end [v], case when formatmessage('<%12I64d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', N'xy') end [n]
go
/* 12I64d null,c,dec,bin,bin8 */ select case when formatmessage('<%12I64d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', null) end [null], case when formatmessage('<%12I64d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast('xy' as char(5))) end [c], case when formatmessage('<%12I64d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%12I64d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', 0x05) end [bin], case when formatmessage('<%12I64d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', 0x0000000000000005) end [bin8]
go
/* 12I64d none,max,big,nc */ select case when formatmessage('<%12I64d>') like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>') end [none], case when formatmessage('<%12I64d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%12I64d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', 12345678901234567890) end [big], case when formatmessage('<%12I64d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%12I64d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* -12I64d 5,-5,si,ti,bi */ select case when formatmessage('<%-12I64d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', 5) end [5], case when formatmessage('<%-12I64d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', -5) end [-5], case when formatmessage('<%-12I64d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast(5 as smallint)) end [si], case when formatmessage('<%-12I64d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%-12I64d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast(5 as bigint)) end [bi]
go
/* -12I64d nbi,lit,nlit,v,n */ select case when formatmessage('<%-12I64d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%-12I64d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', 3000000000) end [lit], case when formatmessage('<%-12I64d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', -3000000000) end [nlit], case when formatmessage('<%-12I64d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', 'xy') end [v], case when formatmessage('<%-12I64d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', N'xy') end [n]
go
/* -12I64d null,c,dec,bin,bin8 */ select case when formatmessage('<%-12I64d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', null) end [null], case when formatmessage('<%-12I64d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast('xy' as char(5))) end [c], case when formatmessage('<%-12I64d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%-12I64d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', 0x05) end [bin], case when formatmessage('<%-12I64d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', 0x0000000000000005) end [bin8]
go
/* -12I64d none,max,big,nc */ select case when formatmessage('<%-12I64d>') like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>') end [none], case when formatmessage('<%-12I64d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%-12I64d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', 12345678901234567890) end [big], case when formatmessage('<%-12I64d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%-12I64d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* 012I64d 5,-5,si,ti,bi */ select case when formatmessage('<%012I64d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', 5) end [5], case when formatmessage('<%012I64d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', -5) end [-5], case when formatmessage('<%012I64d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast(5 as smallint)) end [si], case when formatmessage('<%012I64d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%012I64d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast(5 as bigint)) end [bi]
go
/* 012I64d nbi,lit,nlit,v,n */ select case when formatmessage('<%012I64d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%012I64d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', 3000000000) end [lit], case when formatmessage('<%012I64d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', -3000000000) end [nlit], case when formatmessage('<%012I64d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', 'xy') end [v], case when formatmessage('<%012I64d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', N'xy') end [n]
go
/* 012I64d null,c,dec,bin,bin8 */ select case when formatmessage('<%012I64d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', null) end [null], case when formatmessage('<%012I64d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast('xy' as char(5))) end [c], case when formatmessage('<%012I64d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%012I64d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', 0x05) end [bin], case when formatmessage('<%012I64d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', 0x0000000000000005) end [bin8]
go
/* 012I64d none,max,big,nc */ select case when formatmessage('<%012I64d>') like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>') end [none], case when formatmessage('<%012I64d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%012I64d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', 12345678901234567890) end [big], case when formatmessage('<%012I64d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%012I64d>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* ld% 5,-5,si,ti,bi */ select case when formatmessage('<%ld%>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', 5) end [5], case when formatmessage('<%ld%>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', -5) end [-5], case when formatmessage('<%ld%>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast(5 as smallint)) end [si], case when formatmessage('<%ld%>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast(5 as tinyint)) end [ti], case when formatmessage('<%ld%>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast(5 as bigint)) end [bi]
go
/* ld% nbi,lit,nlit,v,n */ select case when formatmessage('<%ld%>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%ld%>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', 3000000000) end [lit], case when formatmessage('<%ld%>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', -3000000000) end [nlit], case when formatmessage('<%ld%>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', 'xy') end [v], case when formatmessage('<%ld%>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', N'xy') end [n]
go
/* ld% null,c,dec,bin,bin8 */ select case when formatmessage('<%ld%>', null) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', null) end [null], case when formatmessage('<%ld%>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast('xy' as char(5))) end [c], case when formatmessage('<%ld%>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%ld%>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', 0x05) end [bin], case when formatmessage('<%ld%>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', 0x0000000000000005) end [bin8]
go
/* ld% none,max,big,nc */ select case when formatmessage('<%ld%>') like 'Error: 50000%' then 'E' else formatmessage('<%ld%>') end [none], case when formatmessage('<%ld%>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%ld%>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', 12345678901234567890) end [big], case when formatmessage('<%ld%>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%ld%>', cast(N'xy' as nvarchar(max))) end [nc]
go
/* 1$d 5,-5,si,ti,bi */ select case when formatmessage('<%1$d>', 5) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', 5) end [5], case when formatmessage('<%1$d>', -5) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', -5) end [-5], case when formatmessage('<%1$d>', cast(5 as smallint)) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast(5 as smallint)) end [si], case when formatmessage('<%1$d>', cast(5 as tinyint)) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast(5 as tinyint)) end [ti], case when formatmessage('<%1$d>', cast(5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast(5 as bigint)) end [bi]
go
/* 1$d nbi,lit,nlit,v,n */ select case when formatmessage('<%1$d>', cast(-5 as bigint)) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast(-5 as bigint)) end [nbi], case when formatmessage('<%1$d>', 3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', 3000000000) end [lit], case when formatmessage('<%1$d>', -3000000000) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', -3000000000) end [nlit], case when formatmessage('<%1$d>', 'xy') like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', 'xy') end [v], case when formatmessage('<%1$d>', N'xy') like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', N'xy') end [n]
go
/* 1$d null,c,dec,bin,bin8 */ select case when formatmessage('<%1$d>', null) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', null) end [null], case when formatmessage('<%1$d>', cast('xy' as char(5))) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast('xy' as char(5))) end [c], case when formatmessage('<%1$d>', cast(5 as decimal(5,0))) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast(5 as decimal(5,0))) end [dec], case when formatmessage('<%1$d>', 0x05) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', 0x05) end [bin], case when formatmessage('<%1$d>', 0x0000000000000005) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', 0x0000000000000005) end [bin8]
go
/* 1$d none,max,big,nc */ select case when formatmessage('<%1$d>') like 'Error: 50000%' then 'E' else formatmessage('<%1$d>') end [none], case when formatmessage('<%1$d>', cast('xy' as varchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast('xy' as varchar(max))) end [max], case when formatmessage('<%1$d>', 12345678901234567890) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', 12345678901234567890) end [big], case when formatmessage('<%1$d>', cast(N'xy' as nvarchar(max))) like 'Error: 50000%' then 'E' else formatmessage('<%1$d>', cast(N'xy' as nvarchar(max))) end [nc]
go

-- ## corners 5 FORMATMESSAGE, its corners
select formatmessage('%I64d', 5.5)
go
select formatmessage('%I64d', 5.0)
go
select formatmessage('%I64d', 3000000000.0)
go
select formatmessage('%I64d', 3000000000 + 0)
go
select formatmessage('%I64d', (3000000000))
go
select formatmessage('%I64d', -(3000000000))
go
select formatmessage('%I64d', +3000000000)
go
select formatmessage('%I64d', 9223372036854775807)
go
select formatmessage('%I64d', 9223372036854775808)
go
select formatmessage('%I64d', -9223372036854775808)
go
select formatmessage('%I64d', 99999999999999999999999)
go
select formatmessage('%d', 2147483648)
go
select formatmessage('%d', 2147483647)
go
select formatmessage('%I64d', 5)
go
select formatmessage('%s', 5.5)
go
select formatmessage('%I64d', 1e3)
go
select formatmessage('%d', 1e3)
go
select formatmessage('x', cast(1 as bit))
go
select formatmessage('x', cast(1 as decimal(3)))
go
select formatmessage('x', 1e3)
go
select formatmessage('%d', 1, cast(1 as bit))
go
select formatmessage('%5s|', null)
go
select formatmessage('%-8d|', null)
go
select formatmessage('%08d|', null)
go
select formatmessage('%5s|')
go
select formatmessage('%--5d', 5)
go
select formatmessage('%00d', 5)
go
select formatmessage('%+ d', 5)
go
select formatmessage('% +d', 5)
go
select formatmessage('%-05d|', 5)
go
select formatmessage('%*d|', -5, 5)
go
select formatmessage('%*d|', null, 5)
go
select formatmessage('%*s|', 5, 'x')
go
select formatmessage('%.*s|', 2, 'xyz')
go
select formatmessage('%.*s|', -2, 'xyz')
go
select formatmessage('%.*d|', 4, 5)
go
select formatmessage('%*.*d|', 6, 4, 5)
go
select formatmessage('%.s|', 'xyz')
go
select formatmessage('%.d|', 5)
go
select formatmessage('%5.3d|', 5)
go
select formatmessage('%05.3d|', 5)
go
select formatmessage('%#o', 8)
go
select formatmessage('%#.5o', 8)
go
select formatmessage('%#x', 0)
go
select formatmessage('%#08x', 255)
go
select formatmessage('%#X', 255)
go
select formatmessage('%.0d|', 0)
go
select formatmessage('%05s|', 'x')
go
select formatmessage('%')
go
select formatmessage('100%%')
go
select formatmessage('100% sure')
go
select formatmessage('a%')
go
select formatmessage('')
go
select formatmessage(' ')
go
select formatmessage('%hs', 'x')
go
select formatmessage('%Ls', 'x')
go
select formatmessage('%I6', 5)
go
select formatmessage('%d', 0x0102030405)
go
select formatmessage('%x', 0xFFFFFFFF)
go
select formatmessage('%u', 0xFFFFFFFF)
go
select formatmessage('%I64d', 0x05)
go
select formatmessage('%hd', 0x05)
go
select formatmessage('%hu', cast(-5 as smallint))
go
select formatmessage('%hx', cast(-5 as smallint))
go
select formatmessage('%x', cast(-5 as smallint))
go
select formatmessage(N'é %s', N'日')
go
select formatmessage('%s', N'日')
go
select formatmessage('%s %s', 'a')
go
select formatmessage('%1!', 'a')
go
select formatmessage(null, 'a')
go
select formatmessage('%s', cast('x' as xml))
go
select formatmessage('%s', cast('x' as text))
go
select formatmessage('%d', '5')
go
select formatmessage('%ld %li %lu', 1, 2, 3)
go
select formatmessage('%d', cast(1 as sql_variant))
go
select formatmessage('%30.20d|', 5)
go
select formatmessage('%300d', 5)
go
select len(formatmessage('%3000d', 5))
go
select formatmessage('%s', $5)
go
select formatmessage('%d', $5)
go
declare @d decimal(10) = 3000000000; select formatmessage('%I64d', @d)
go
create table t (d decimal(10), b bit); insert t values (5, 1)
go
select formatmessage('%I64d', d) from t
go
select formatmessage('%d', b) from t where 1 = 0
go
select formatmessage('x', b) from t
go
select formatmessage('%d', d) from t where 1 = 0
go

-- ## corners 6 FORMATMESSAGE and RAISERROR over numeric and decimal
select formatmessage('%I64d', cast(5 as numeric(5)))
go
select formatmessage('%I64d', cast(5.7 as numeric(5, 1)))
go
select formatmessage('%I64d', cast(-5.7 as numeric(5, 1)))
go
select formatmessage('%I64d', cast(5 as numeric(5)) + 1)
go
select formatmessage('%I64d', cast(1e18 as numeric(38)))
go
select formatmessage('%I64d', cast(1e19 as numeric(38)))
go
declare @n numeric(10) = 3000000000; select formatmessage('%I64d', @n)
go
declare @n numeric(10); select formatmessage('%I64d', @n)
go
create table t (n numeric(10), d decimal(10), s varchar(5)); insert t values (5, 5, 'x')
go
select formatmessage('%I64d', n) from t
go
select formatmessage('%s', n) from t
go
select formatmessage('x', d) from t
go
if 1 = 0 select formatmessage('x', d) from t
go
select formatmessage('x', cast(1 as bit), 1e0)
go
begin try select formatmessage('x', 1, d) from t end try begin catch select error_message() end catch
go
begin try select formatmessage('%d', n, d) from t end try begin catch select error_message() end catch
go
begin try exec ('select formatmessage(''%d'', d) from t') end try begin catch select error_message(), xact_state() end catch
go
create procedure pf as select formatmessage('x', d) from t
go
exec pf
go
select formatmessage(50001, d) from t
go
select formatmessage(50001, cast(1 as bit))
go
select formatmessage(1, n) from t
go
declare @v numeric(10) = 3000000000; raiserror('%I64d|%s', 10, 1, @v)
go
declare @v decimal(10) = 3000000000; raiserror('%I64d|%s', 10, 1, @v)
go
declare @v numeric(5,1) = 5.7; raiserror('%I64d|%s', 10, 1, @v)
go
declare @v money = 5; raiserror('%I64d|%s', 10, 1, @v)
go
declare @v bit = 1; raiserror('%I64d|%s', 10, 1, @v)
go
declare @v varchar(max) = 'xy'; raiserror('%I64d|%s', 10, 1, @v)
go
raiserror('%-8d|', 10, 1, null)
go
select formatmessage('%-8d|', null)
go
raiserror('%8d|', 10, 1, null)
go
select formatmessage('%8d|', null)
go
raiserror('%08d|', 10, 1, null)
go
select formatmessage('%08d|', null)
go
raiserror('%05s|', 10, 1, 'x')
go
select formatmessage('%05s|', 'x')
go
raiserror('%-05s|', 10, 1, 'x')
go
select formatmessage('%-05s|', 'x')
go
raiserror('%010s|', 10, 1, null)
go
select formatmessage('%010s|', null)
go
raiserror('%5s|', 10, 1, null)
go
select formatmessage('%5s|', null)
go
raiserror('%8s|', 10, 1, null)
go
select formatmessage('%8s|', null)
go
raiserror('%I64d', 10, 1, 5.5)
go
select formatmessage('%I64d', 5.5)
go
raiserror('%I64d', 10, 1, 9223372036854775808)
go
select formatmessage('%I64d', 9223372036854775808)
go
raiserror('%I64d', 10, 1, -9223372036854775808)
go
select formatmessage('%I64d', -9223372036854775808)
go
raiserror('%d', 10, 1, 5.5)
go
select formatmessage('%d', 5.5)
go
raiserror('%*d|', 10, 1, -5, 5)
go
select formatmessage('%*d|', -5, 5)
go
raiserror('%.5s|', 10, 1, 'xyzzyx')
go
select formatmessage('%.5s|', 'xyzzyx')
go
raiserror('%08.5s|', 10, 1, 'xyzzyx')
go
select formatmessage('%08.5s|', 'xyzzyx')
go
raiserror('%#.5o', 10, 1, 8)
go
select formatmessage('%#.5o', 8)
go
raiserror('%8d|', 10, 1)
go
select formatmessage('%8d|')
go
declare @m varchar(20); raiserror(@m, 10, 1)
go

-- ## corners 7 a time zone offset from text, and a long message
select right(formatmessage('%s', replicate('x', 5000)), 6), len(formatmessage('%s', replicate('x', 5000)))
go
select right(formatmessage('%s', replicate('x', 2047)), 6), right(formatmessage('%s', replicate('x', 2048)), 6), right(formatmessage(replicate('y', 3000)), 6)
go
select datepart(tz, '2007-05-10 00:00 +14:00'), datepart(tz, '2007-05-10T00:00:00Z'), datepart(tz, '2007-05-10 00:00 -00:30')
go
select datepart(tz, '2007-05-10 00:00:00.12345678 +05:10')
go
select datepart(tz, 'x')
go
select datepart(tz, null)
go
select datepart(tz, '2007-05-10 00:00 +15:00')
go
select datepart(tz, N'20070510 10:00 +01:00'), datename(tz, '20070510'), datename(hour, '2007-05-10 10:00 +01:00')
go
select datepart(iso_week, '2007-05-10 00:00 +05:10'), datepart(weekday, '2007-05-10 23:00 -05:10'), datepart(day, '2007-05-10 23:00 -05:10')
go
select datepart(tz, c) from (values ('2007-05-10 00:00 +05:10'), (null), ('12:00')) q (c)
go
select len(formatmessage('%s', replicate('x', 4000)))
go
select len(formatmessage('%s', replicate('x', 4001)))
go
select len(formatmessage('%s', replicate(cast('x' as varchar(max)), 4001)))
go
select len(formatmessage('%s', replicate(cast('x' as varchar(max)), 9000)))
go
select len(formatmessage('%s', replicate(N'x', 4000)))
go
declare @v varchar(8000) = replicate('x', 5000); raiserror('%s', 10, 1, @v)
go
select len(formatmessage(replicate('x', 5000)))
go
select len(formatmessage('a', replicate('x', 5000)))
go
select len(formatmessage('%.5s', replicate('x', 5000)))
go

-- ## corners 8 a cursor, where its errors are
create table t (a int)
go
declare c cursor for
select zz
from t
go
declare c cursor for
  select a
from nosuch
go
declare c cursor global for select a from t

declare c
cursor for
select a
from t
go
deallocate c
go
declare c
cursor for
with q as (
select zz from t)
select * from q
go
declare @c cursor
set @c =
cursor for
select zz from t
go
select 1

open
nosuch
go
declare c cursor for
select a from t
open c
fetch c
into @zz
go
declare c cursor local for
select a from t
open c
open
c
go
declare c cursor local for
select 1/0
open c
fetch
c
go
declare c cursor local static for
select
1/0
open
c
go
declare c cursor for
selec a from t
go
declare c cursor for
select a from t where
b = 1
go
declare c insensitive cursor
for
select a from t for update
go
declare c cursor for
select a, a from t
for update of
zz
go

-- ## corners 9 FETCH into what is not declared
create table t (a int); insert t values (1)
go
declare c cursor for select a from t; open c; fetch c into @zz
go
deallocate c
go
declare c cursor for select a from t
go
open c
go
fetch c into @zz
go
fetch next from c into @a, @b; select 1
go
declare @a int; fetch next from c into @a, @b; select 1
go
declare @a int; fetch next from c into @b, @a; select 1
go
if 1 = 0 fetch c into @zz
go
create procedure p as fetch c into @zz
go
declare @t table (a int); fetch c into @t
go
declare @x cursor; fetch @x into @zz
go
fetch @nope into @zz
go
fetch nosuch into @zz
go
deallocate c
go

-- ## corners 10 a structure refused compiling, in a TRY and in a call
create table t (a int, b int, s varchar(10), c as a + 1, d datetime2 null, e datetime2 null, index ix (b)); create table k (a int) with (data_compression = page); create table tt (a int primary key, s datetime2 generated always as row start not null, e datetime2 generated always as row end not null, period for system_time (s, e)); create table #t (a int)
go
create view v as select a from t
go
create partition function pf (int) as range left for values (1)
go
create partition scheme ps as partition pf all to ([primary])
go
begin try alter table t add a int; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add a int; select ''in'''); select @@error
go
begin tran; begin try alter table t add a int end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p0 as alter table t add a int; select 'in'
go
exec p0; select @@error
go
begin try exec p0 end try begin catch select error_number() end catch
go
alter table t add a int; select 'after'
go
begin try alter table nothere add c int; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table nothere add c int; select ''in'''); select @@error
go
begin tran; begin try alter table nothere add c int end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p1 as alter table nothere add c int; select 'in'
go
exec p1; select @@error
go
begin try exec p1 end try begin catch select error_number() end catch
go
alter table nothere add c int; select 'after'
go
begin try alter table t alter column b nosuch; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t alter column b nosuch; select ''in'''); select @@error
go
begin tran; begin try alter table t alter column b nosuch end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p2 as alter table t alter column b nosuch; select 'in'
go
exec p2; select @@error
go
begin try exec p2 end try begin catch select error_number() end catch
go
alter table t alter column b nosuch; select 'after'
go
begin try alter table v add z int; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table v add z int; select ''in'''); select @@error
go
begin tran; begin try alter table v add z int end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p3 as alter table v add z int; select 'in'
go
exec p3; select @@error
go
begin try exec p3 end try begin catch select error_number() end catch
go
alter table v add z int; select 'after'
go
begin try alter table t add c sysname identity; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add c sysname identity; select ''in'''); select @@error
go
begin tran; begin try alter table t add c sysname identity end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p4 as alter table t add c sysname identity; select 'in'
go
exec p4; select @@error
go
begin try exec p4 end try begin catch select error_number() end catch
go
alter table t add c sysname identity; select 'after'
go
begin try alter table t add r2 rowversion sparse; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add r2 rowversion sparse; select ''in'''); select @@error
go
begin tran; begin try alter table t add r2 rowversion sparse end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p5 as alter table t add r2 rowversion sparse; select 'in'
go
exec p5; select @@error
go
begin try exec p5 end try begin catch select error_number() end catch
go
alter table t add r2 rowversion sparse; select 'after'
go
begin try alter table t add period for system_time (a, b); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add period for system_time (a, b); select ''in'''); select @@error
go
begin tran; begin try alter table t add period for system_time (a, b) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p6 as alter table t add period for system_time (a, b); select 'in'
go
exec p6; select @@error
go
begin try exec p6 end try begin catch select error_number() end catch
go
alter table t add period for system_time (a, b); select 'after'
go
begin try alter table t add period for system_time (d, e); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add period for system_time (d, e); select ''in'''); select @@error
go
begin tran; begin try alter table t add period for system_time (d, e) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p7 as alter table t add period for system_time (d, e); select 'in'
go
exec p7; select @@error
go
begin try exec p7 end try begin catch select error_number() end catch
go
alter table t add period for system_time (d, e); select 'after'
go
begin try alter table t alter column a drop masked; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t alter column a drop masked; select ''in'''); select @@error
go
begin tran; begin try alter table t alter column a drop masked end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p8 as alter table t alter column a drop masked; select 'in'
go
exec p8; select @@error
go
begin try exec p8 end try begin catch select error_number() end catch
go
alter table t alter column a drop masked; select 'after'
go
begin try alter table tt alter column s int; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table tt alter column s int; select ''in'''); select @@error
go
begin tran; begin try alter table tt alter column s int end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p9 as alter table tt alter column s int; select 'in'
go
exec p9; select @@error
go
begin try exec p9 end try begin catch select error_number() end catch
go
alter table tt alter column s int; select 'after'
go
begin try alter table tt add period for system_time (s, e); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table tt add period for system_time (s, e); select ''in'''); select @@error
go
begin tran; begin try alter table tt add period for system_time (s, e) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p10 as alter table tt add period for system_time (s, e); select 'in'
go
exec p10; select @@error
go
begin try exec p10 end try begin catch select error_number() end catch
go
alter table tt add period for system_time (s, e); select 'after'
go
begin try alter table tt set (system_versioning = on (data_consistency_check = on, history_retention_period = 1 zz)); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table tt set (system_versioning = on (data_consistency_check = on, history_retention_period = 1 zz)); select ''in'''); select @@error
go
begin tran; begin try alter table tt set (system_versioning = on (data_consistency_check = on, history_retention_period = 1 zz)) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p11 as alter table tt set (system_versioning = on (data_consistency_check = on, history_retention_period = 1 zz)); select 'in'
go
exec p11; select @@error
go
begin try exec p11 end try begin catch select error_number() end catch
go
alter table tt set (system_versioning = on (data_consistency_check = on, history_retention_period = 1 zz)); select 'after'
go
begin try create index i on t (a) where b + 1 = 1; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index i on t (a) where b + 1 = 1; select ''in'''); select @@error
go
begin tran; begin try create index i on t (a) where b + 1 = 1 end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p12 as create index i on t (a) where b + 1 = 1; select 'in'
go
exec p12; select @@error
go
begin try exec p12 end try begin catch select error_number() end catch
go
create index i on t (a) where b + 1 = 1; select 'after'
go
begin try create index i on t (a) where a = 'x'; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index i on t (a) where a = ''x''; select ''in'''); select @@error
go
begin tran; begin try create index i on t (a) where a = 'x' end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p13 as create index i on t (a) where a = 'x'; select 'in'
go
exec p13; select @@error
go
begin try exec p13 end try begin catch select error_number() end catch
go
create index i on t (a) where a = 'x'; select 'after'
go
begin try create index i on t (a) where s = 1; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index i on t (a) where s = 1; select ''in'''); select @@error
go
begin tran; begin try create index i on t (a) where s = 1 end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p14 as create index i on t (a) where s = 1; select 'in'
go
exec p14; select @@error
go
begin try exec p14 end try begin catch select error_number() end catch
go
create index i on t (a) where s = 1; select 'after'
go
begin try create index i on t (a) where zz = 1; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index i on t (a) where zz = 1; select ''in'''); select @@error
go
begin tran; begin try create index i on t (a) where zz = 1 end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p15 as create index i on t (a) where zz = 1; select 'in'
go
exec p15; select @@error
go
begin try exec p15 end try begin catch select error_number() end catch
go
create index i on t (a) where zz = 1; select 'after'
go
begin try create index i on t (a) where c > 1; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index i on t (a) where c > 1; select ''in'''); select @@error
go
begin tran; begin try create index i on t (a) where c > 1 end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p16 as create index i on t (a) where c > 1; select 'in'
go
exec p16; select @@error
go
begin try exec p16 end try begin catch select error_number() end catch
go
create index i on t (a) where c > 1; select 'after'
go
begin try alter table #t alter column a bigint with (online = on); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table #t alter column a bigint with (online = on); select ''in'''); select @@error
go
begin tran; begin try alter table #t alter column a bigint with (online = on) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p17 as alter table #t alter column a bigint with (online = on); select 'in'
go
exec p17; select @@error
go
begin try exec p17 end try begin catch select error_number() end catch
go
alter table #t alter column a bigint with (online = on); select 'after'
go
begin try alter table k add s int sparse; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table k add s int sparse; select ''in'''); select @@error
go
begin tran; begin try alter table k add s int sparse end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p18 as alter table k add s int sparse; select 'in'
go
exec p18; select @@error
go
begin try exec p18 end try begin catch select error_number() end catch
go
alter table k add s int sparse; select 'after'
go
begin try create table q (a int, b int) on ps(a, a); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create table q (a int, b int) on ps(a, a); select ''in'''); select @@error
go
begin tran; begin try create table q (a int, b int) on ps(a, a) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p19 as create table q (a int, b int) on ps(a, a); select 'in'
go
exec p19; select @@error
go
begin try exec p19 end try begin catch select error_number() end catch
go
create table q (a int, b int) on ps(a, a); select 'after'
go
begin try create table q (a int, a int); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create table q (a int, a int); select ''in'''); select @@error
go
begin tran; begin try create table q (a int, a int) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p20 as create table q (a int, a int); select 'in'
go
exec p20; select @@error
go
begin try exec p20 end try begin catch select error_number() end catch
go
create table q (a int, a int); select 'after'
go
begin try create table q (a nosuch); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create table q (a nosuch); select ''in'''); select @@error
go
begin tran; begin try create table q (a nosuch) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p21 as create table q (a nosuch); select 'in'
go
exec p21; select @@error
go
begin try exec p21 end try begin catch select error_number() end catch
go
create table q (a nosuch); select 'after'
go
begin try alter table t add constraint c1 check (zz > 1); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add constraint c1 check (zz > 1); select ''in'''); select @@error
go
begin tran; begin try alter table t add constraint c1 check (zz > 1) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p22 as alter table t add constraint c1 check (zz > 1); select 'in'
go
exec p22; select @@error
go
begin try exec p22 end try begin catch select error_number() end catch
go
alter table t add constraint c1 check (zz > 1); select 'after'
go
begin try alter table t add x as zz; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add x as zz; select ''in'''); select @@error
go
begin tran; begin try alter table t add x as zz end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p23 as alter table t add x as zz; select 'in'
go
exec p23; select @@error
go
begin try exec p23 end try begin catch select error_number() end catch
go
alter table t add x as zz; select 'after'
go
begin try alter table t drop column zz; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t drop column zz; select ''in'''); select @@error
go
begin tran; begin try alter table t drop column zz end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p24 as alter table t drop column zz; select 'in'
go
exec p24; select @@error
go
begin try exec p24 end try begin catch select error_number() end catch
go
alter table t drop column zz; select 'after'
go
begin try alter table t add constraint pk primary key (a), constraint pk2 primary key (b); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter table t add constraint pk primary key (a), constraint pk2 primary key (b); select ''in'''); select @@error
go
begin tran; begin try alter table t add constraint pk primary key (a), constraint pk2 primary key (b) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p25 as alter table t add constraint pk primary key (a), constraint pk2 primary key (b); select 'in'
go
exec p25; select @@error
go
begin try exec p25 end try begin catch select error_number() end catch
go
alter table t add constraint pk primary key (a), constraint pk2 primary key (b); select 'after'
go
begin try create index ix on t (b); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index ix on t (b); select ''in'''); select @@error
go
begin tran; begin try create index ix on t (b) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p26 as create index ix on t (b); select 'in'
go
exec p26; select @@error
go
begin try exec p26 end try begin catch select error_number() end catch
go
create index ix on t (b); select 'after'
go
begin try create index i on t (zz); select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('create index i on t (zz); select ''in'''); select @@error
go
begin tran; begin try create index i on t (zz) end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p27 as create index i on t (zz); select 'in'
go
exec p27; select @@error
go
begin try exec p27 end try begin catch select error_number() end catch
go
create index i on t (zz); select 'after'
go
begin try alter index zz on t rebuild; select 'after' end try begin catch select error_number(), xact_state() end catch; select 'end'
go
exec ('alter index zz on t rebuild; select ''in'''); select @@error
go
begin tran; begin try alter index zz on t rebuild end try begin catch select error_number(), xact_state() end catch; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure p28 as alter index zz on t rebuild; select 'in'
go
exec p28; select @@error
go
begin try exec p28 end try begin catch select error_number() end catch
go
alter index zz on t rebuild; select 'after'
go

-- ## corners 11 a sequence refused, an INSTEAD OF insert, a default through a join view
create sequence sq as int start with 10 minvalue 1 maxvalue 100; create table t (a int identity, v int, c as v + 1, r rowversion); create table u (a int primary key, b int, d int default 7)
go
select next value for sq
go
create view vio as select a, v, c from t
go
create trigger tio on vio instead of insert as select * from inserted
go
create view vio2 as select a, v, c, r, v + 1 z from t
go
create trigger tio2 on vio2 instead of insert as select a, v, c, z from inserted
go
create view j as select u.a, u.b, u.d, t.v from u join t on t.v = u.a
go
begin try create sequence s increment by 0 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s increment by 0; select 'after'
go
begin tran; begin try create sequence s increment by 0 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s increment by 0
go
create procedure px as create sequence s increment by 0
go
drop procedure if exists px
go
begin try create sequence s as decimal(5, 2) end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s as decimal(5, 2); select 'after'
go
begin tran; begin try create sequence s as decimal(5, 2) end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s as decimal(5, 2)
go
create procedure px as create sequence s as decimal(5, 2)
go
drop procedure if exists px
go
begin try create sequence s as nosuch end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s as nosuch; select 'after'
go
begin tran; begin try create sequence s as nosuch end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s as nosuch
go
create procedure px as create sequence s as nosuch
go
drop procedure if exists px
go
begin try create sequence s start with 1 minvalue 5 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s start with 1 minvalue 5; select 'after'
go
begin tran; begin try create sequence s start with 1 minvalue 5 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s start with 1 minvalue 5
go
create procedure px as create sequence s start with 1 minvalue 5
go
drop procedure if exists px
go
begin try create sequence s minvalue 10 maxvalue 5 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s minvalue 10 maxvalue 5; select 'after'
go
begin tran; begin try create sequence s minvalue 10 maxvalue 5 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s minvalue 10 maxvalue 5
go
create procedure px as create sequence s minvalue 10 maxvalue 5
go
drop procedure if exists px
go
begin try create sequence s cache 0 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s cache 0; select 'after'
go
begin tran; begin try create sequence s cache 0 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s cache 0
go
create procedure px as create sequence s cache 0
go
drop procedure if exists px
go
begin try create sequence s as tinyint start with 300 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s as tinyint start with 300; select 'after'
go
begin tran; begin try create sequence s as tinyint start with 300 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s as tinyint start with 300
go
create procedure px as create sequence s as tinyint start with 300
go
drop procedure if exists px
go
begin try alter sequence sq increment by 0 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence sq increment by 0; select 'after'
go
begin tran; begin try alter sequence sq increment by 0 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence sq increment by 0
go
create procedure px as alter sequence sq increment by 0
go
drop procedure if exists px
go
begin try alter sequence sq restart with 500 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence sq restart with 500; select 'after'
go
begin tran; begin try alter sequence sq restart with 500 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence sq restart with 500
go
create procedure px as alter sequence sq restart with 500
go
drop procedure if exists px
go
begin try alter sequence sq minvalue 50 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence sq minvalue 50; select 'after'
go
begin tran; begin try alter sequence sq minvalue 50 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence sq minvalue 50
go
create procedure px as alter sequence sq minvalue 50
go
drop procedure if exists px
go
begin try alter sequence sq maxvalue 5 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence sq maxvalue 5; select 'after'
go
begin tran; begin try alter sequence sq maxvalue 5 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence sq maxvalue 5
go
create procedure px as alter sequence sq maxvalue 5
go
drop procedure if exists px
go
begin try alter sequence sq cache 0 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence sq cache 0; select 'after'
go
begin tran; begin try alter sequence sq cache 0 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence sq cache 0
go
create procedure px as alter sequence sq cache 0
go
drop procedure if exists px
go
begin try create sequence s as int start with 1.5 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s as int start with 1.5; select 'after'
go
begin tran; begin try create sequence s as int start with 1.5 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s as int start with 1.5
go
create procedure px as create sequence s as int start with 1.5
go
drop procedure if exists px
go
begin try alter sequence nosuch restart end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence nosuch restart; select 'after'
go
begin tran; begin try alter sequence nosuch restart end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence nosuch restart
go
create procedure px as alter sequence nosuch restart
go
drop procedure if exists px
go
begin try alter sequence sq end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; alter sequence sq; select 'after'
go
begin tran; begin try alter sequence sq end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 alter sequence sq
go
create procedure px as alter sequence sq
go
drop procedure if exists px
go
begin try create sequence s cycle cycle end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s cycle cycle; select 'after'
go
begin tran; begin try create sequence s cycle cycle end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s cycle cycle
go
create procedure px as create sequence s cycle cycle
go
drop procedure if exists px
go
begin try create sequence s as int maxvalue 99999999999 end try begin catch select error_number(), xact_state() end catch; select 'end'
go
select 'before'; create sequence s as int maxvalue 99999999999; select 'after'
go
begin tran; begin try create sequence s as int maxvalue 99999999999 end try begin catch select error_number(), xact_state() end catch
go
if @@trancount > 0 rollback
go
if 1 = 0 create sequence s as int maxvalue 99999999999
go
create procedure px as create sequence s as int maxvalue 99999999999
go
drop procedure if exists px
go
insert vio values (1, 2, 3)
go
insert vio values (1, 2)
go
insert vio values (2)
go
insert vio (v) values (2)
go
insert vio select 1, 2, 3
go
insert vio (a, v, c) values (1, 2, 3)
go
insert vio default values
go
insert vio2 values (1, 2, 3, 0x01, 4)
go
insert vio2 values (1, 2, 3, default, 4)
go
insert vio2 values (1, 2, 3, 4)
go
merge vio using (select 1 k) s on 1 = 0 when not matched then insert values (1, 2, 3);
go
insert vio exec ('select 1, 2, 3')
go
insert t (v) values (1); insert u values (1, 1, 1)
go
update j set d = default; select * from u
go
update j set b = default; select * from u
go
update j set v = default; select v from t
go
update j set d = default, b = 5 output inserted.d; select * from u
go
with q as (select u.d from u join t on t.v = u.a) update q set d = default
go
update q set d = default from (select u.d from u join t on t.v = u.a) q
go
merge j using (select 1 k) s on j.a = s.k when matched then update set d = default;
go

-- ## corners 12 an INSTEAD OF insert, which columns it fills
create table t (a int identity, v int, w int, c as v + 1, r rowversion); create table u (k int)
go
create view i1 as select a, v from t
go
create trigger tr_i1 on i1 instead of insert as select * from inserted
go
create view i2 as select a, v, c from t
go
create trigger tr_i2 on i2 instead of insert as select * from inserted
go
create view i3 as select a, v, v + 1 z from t
go
create trigger tr_i3 on i3 instead of insert as select * from inserted
go
create view i4 as select v, a from t
go
create trigger tr_i4 on i4 instead of insert as select * from inserted
go
create view i5 as select a, v, r from t
go
create trigger tr_i5 on i5 instead of insert as select * from inserted
go
create view i6 as select top 5 a, v from t
go
create trigger tr_i6 on i6 instead of insert as select * from inserted
go
create view i7 as select distinct a, v from t
go
create trigger tr_i7 on i7 instead of insert as select * from inserted
go
create view i8 as select t.a, t.v from t join u on u.k = t.v
go
create trigger tr_i8 on i8 instead of insert as select * from inserted
go
create view i9 as select a from t
go
create trigger tr_i9 on i9 instead of insert as select * from inserted
go
create view i10 as select a, v from t where a > 0
go
create trigger tr_i10 on i10 instead of insert as select * from inserted
go
create view i11 as select a + 0 a, v from t
go
create trigger tr_i11 on i11 instead of insert as select * from inserted
go
create view i12 as select a b, v from t
go
create trigger tr_i12 on i12 instead of insert as select * from inserted
go
create view i13 as select a, a a2, v from t
go
create trigger tr_i13 on i13 instead of insert as select * from inserted
go
create view i14 as select a, v from t union all select k, k from u
go
create trigger tr_i14 on i14 instead of insert as select * from inserted
go
create view i15 as select c, v from t
go
create trigger tr_i15 on i15 instead of insert as select * from inserted
go
insert i1 values (1)
go
insert i1 values (1, 2)
go
insert i1 values (1, 2, 3)
go
insert i1 values (default, 2, 3)
go
insert i1 values (1, 2, default)
go
insert i2 values (1)
go
insert i2 values (1, 2)
go
insert i2 values (1, 2, 3)
go
insert i2 values (default, 2, 3)
go
insert i2 values (1, 2, default)
go
insert i3 values (1)
go
insert i3 values (1, 2)
go
insert i3 values (1, 2, 3)
go
insert i3 values (default, 2, 3)
go
insert i3 values (1, 2, default)
go
insert i4 values (1)
go
insert i4 values (1, 2)
go
insert i4 values (1, 2, 3)
go
insert i4 values (default, 2, 3)
go
insert i4 values (1, 2, default)
go
insert i5 values (1)
go
insert i5 values (1, 2)
go
insert i5 values (1, 2, 3)
go
insert i5 values (default, 2, 3)
go
insert i5 values (1, 2, default)
go
insert i6 values (1)
go
insert i6 values (1, 2)
go
insert i6 values (1, 2, 3)
go
insert i6 values (default, 2, 3)
go
insert i6 values (1, 2, default)
go
insert i7 values (1)
go
insert i7 values (1, 2)
go
insert i7 values (1, 2, 3)
go
insert i7 values (default, 2, 3)
go
insert i7 values (1, 2, default)
go
insert i8 values (1)
go
insert i8 values (1, 2)
go
insert i8 values (1, 2, 3)
go
insert i8 values (default, 2, 3)
go
insert i8 values (1, 2, default)
go
insert i9 values (1)
go
insert i9 values (1, 2)
go
insert i9 values (1, 2, 3)
go
insert i9 values (default, 2, 3)
go
insert i9 values (1, 2, default)
go
insert i10 values (1)
go
insert i10 values (1, 2)
go
insert i10 values (1, 2, 3)
go
insert i10 values (default, 2, 3)
go
insert i10 values (1, 2, default)
go
insert i11 values (1)
go
insert i11 values (1, 2)
go
insert i11 values (1, 2, 3)
go
insert i11 values (default, 2, 3)
go
insert i11 values (1, 2, default)
go
insert i12 values (1)
go
insert i12 values (1, 2)
go
insert i12 values (1, 2, 3)
go
insert i12 values (default, 2, 3)
go
insert i12 values (1, 2, default)
go
insert i13 values (1)
go
insert i13 values (1, 2)
go
insert i13 values (1, 2, 3)
go
insert i13 values (default, 2, 3)
go
insert i13 values (1, 2, default)
go
insert i14 values (1)
go
insert i14 values (1, 2)
go
insert i14 values (1, 2, 3)
go
insert i14 values (default, 2, 3)
go
insert i14 values (1, 2, default)
go
insert i15 values (1)
go
insert i15 values (1, 2)
go
insert i15 values (1, 2, 3)
go
insert i15 values (default, 2, 3)
go
insert i15 values (1, 2, default)
go

-- ## corners 13 an INSTEAD OF insert through another view
create table t (id int identity primary key, v int not null, g int not null default 3); create table h (what varchar(99))
go
create view w as select id, v, g from t
go
create view o as select id, v from w
go
create view j as select w.id, w.v from w left join t on t.id = w.id
go
create trigger tr on w instead of insert as insert h select string_agg(concat(id, '/', isnull(cast(v as varchar), '~'), '/', isnull(cast(g as varchar), '~')), ';') from inserted
go
insert w (v) values (7)
go
select string_agg(what, '|') from h; delete h
go
insert w default values
go
select string_agg(what, '|') from h; delete h
go
insert w values (7, 8)
go
select string_agg(what, '|') from h; delete h
go
insert w values (5, 7, 8)
go
select string_agg(what, '|') from h; delete h
go
insert w select 5, 7, 8
go
select string_agg(what, '|') from h; delete h
go
insert w values (7)
go
select string_agg(what, '|') from h; delete h
go
insert o values (7)
go
select string_agg(what, '|') from h; delete h
go
insert o values (5, 7)
go
select string_agg(what, '|') from h; delete h
go
insert j select 7
go
select string_agg(what, '|') from h; delete h
go
insert j values (5, 7)
go
select string_agg(what, '|') from h; delete h
go
with q as (select id, v from w) insert q values (7)
go
select string_agg(what, '|') from h; delete h
go
with q as (select id, v from w) insert q values (5, 7)
go
select string_agg(what, '|') from h; delete h
go
insert o (id, v) exec('select 5, 7 union all select 6, 8')
go
select string_agg(what, '|') from h; delete h
go
insert o exec('select 7')
go
select string_agg(what, '|') from h; delete h
go
insert o exec('select 5, 7')
go
select string_agg(what, '|') from h; delete h
go
insert w exec('select 5, 7, 8')
go
select string_agg(what, '|') from h; delete h
go
insert w exec('select 7, 8')
go
select string_agg(what, '|') from h; delete h
go
merge w using (values (7)) x (a) on 1 = 0 when not matched then insert values (x.a, 8);
go
select string_agg(what, '|') from h; delete h
go
merge w using (values (7)) x (a) on 1 = 0 when not matched then insert values (5, x.a, 8);
go
select string_agg(what, '|') from h; delete h
go
insert w values (1, 2, 3), (4, 5, 6)
go
select string_agg(what, '|') from h; delete h
go
insert w values (1, 2), (4, 5)
go
select string_agg(what, '|') from h; delete h
go

-- ## corners 14 modules over a disabled clustered index
create table t (a int not null constraint pk primary key, b int); alter index pk on t disable
go
create procedure p as select * from t
go
exec p
go
create view v as select * from t
go
create function f () returns table as return select * from t
go
create function g () returns int as begin return (select max(a) from t) end
go
select * from v
go
if 1 = 0 select * from t
go
create procedure q as insert t values (1, 1)
go
exec q
go
create procedure r as update t set b = 1
go
create trigger tr on t after insert as select * from t
go
select 1; select * from t
go
begin try select * from t end try begin catch select error_number() end catch
go

-- ## corners 15 base64 in OPENJSON
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"!!"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"!!!!"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"zz"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"zzzz"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"z"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"zzz"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"zz!"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"z!z!"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJj"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJj!!"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YW Jj"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJ"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWI="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWI"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YQ=="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YQ="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YQ"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"Y"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"===="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJj="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJjY"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"Y\nWJj"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"é"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJj\u00e9"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"-_-_"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YW=Jj"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWI=YWI="}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":" "}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":""}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJjYWJjYWJjYWJj"}') with (a varbinary(10))
go
select datalength(a), convert(varchar(40), a, 1) from openjson(N'{"a":"YWJj"}') with (a varbinary(2))
go
select datalength(a) from openjson(N'{"a":"!!"}') with (a varbinary(max))
go
select convert(varchar(40), a, 1) from openjson(N'{"a":"YWJj"}') with (a binary(5))
go

-- ## corners 16 base64 in OPENJSON, its states
select datalength(a) from openjson(N'{"a":"zz"}') with (a rowversion)
go
select datalength(a) from openjson(N'{"a":"!!"}') with (a rowversion)
go
select datalength(a) from openjson(N'{"a":"YWJj"}') with (a rowversion)
go
select datalength(a) from openjson(N'{"a":"AAAAAAAAAAE="}') with (a rowversion)
go
select datalength(a) from openjson(N'{"a":"AAAAAAAAAAEA"}') with (a rowversion)
go
select datalength(a) from openjson(N'{"a":"AAAAAAAAAAEAAAAA"}') with (a binary(2))
go
declare @j varchar(max) = '{"a":"AAAAAAAAAAEAAAAA"}'; select datalength(a) from openjson(@j) with (a varbinary(2))
go
declare @j varchar(99) = '{"a":"AAAAAAAAAAEAAAAA"}'; select datalength(a) from openjson(@j) with (a varbinary(2))
go
declare @j nvarchar(99) = '{"a":"AAAAAAAAAAEAAAAA"}'; select datalength(a) from openjson(@j) with (a varbinary(2))
go
declare @j nvarchar(99) = '{"b":{"a":"AAAAAAAAAAEAAAAA"}}'; select datalength(a) from openjson(@j) with (a varbinary(2) '$.b.a')
go
declare @j nvarchar(99) = '{"b":{"a":"AAAAAAAAAAEAAAAA"}}'; select datalength(a) from openjson(@j, '$.b') with (a varbinary(2))
go

-- ## corners 17 an insert through a view with a computed column
create table t (a int primary key, b int, comp as a + 1); create table r (a int, rv rowversion, b int); create table i (id int identity, a int); create table u (k int, c int, x as c * 2); create table p (a int not null primary key, s datetime2 generated always as row start hidden not null, e datetime2 generated always as row end not null, period for system_time (s, e))
go
create view v as select a, comp, b from t
go
create view vv as select * from v
go
create view d as select a, b + 1 z from t
go
create view vr as select a, rv, b from r
go
create view vi as select id, a from i
go
create view vj as select u.k, u.c, u.x, t.b from u join t on t.a = u.k
go
create view vp as select a, s, e from p
go
insert v values (1, 2)
go
insert v values (1, default, 2)
go
insert v values (1, 5, 2)
go
insert v select 1, 2
go
insert v select 1, 2, 3
go
insert vv values (1, 2)
go
insert vv values (1, 2, 3)
go
insert vr values (1, 2)
go
insert vr values (1, default, 2)
go
insert vi values (5)
go
set identity_insert i on; insert vi values (5, 6); set identity_insert i off
go
set identity_insert i off
go
merge v using (select 7 k) s on v.a = s.k when not matched then insert values (k, 1);
go
merge v using (select 7 k) s on v.a = s.k when not matched then insert values (k, 1, 1);
go
merge v using (select 7 k) s on v.a = s.k when not matched then insert values (k, default, 1);
go
merge vr using (select 7 k) s on vr.a = s.k when not matched then insert values (k, 1);
go
merge vr using (select 7 k) s on vr.a = s.k when not matched then insert values (k, default, 1);
go
merge vi using (select 7 k) s on vi.a = s.k when not matched then insert values (k);
go
merge vi using (select 7 k) s on vi.a = s.k when not matched then insert values (1, k);
go
merge d using (select 7 k) s on d.a = s.k when not matched then insert values (k);
go
merge d using (select 7 k) s on d.a = s.k when not matched then insert values (k, 1);
go
insert vj values (1, 2)
go
insert vj (k, c) values (1, 2)
go
insert vj values (1, 2, 3, 4)
go
insert vp values (1, default)
go
insert vp values (1, default, default)
go
insert vp values (1)
go
with c as (select a, comp, b from t) insert c values (21, 2)
go
with c as (select a, comp, b from t) insert c values (22, 2, 3)
go
with c as (select * from v) insert c values (23, 2)
go
with c as (select * from v) insert c values (23, 2, 3)
go
with c as (select a, comp, b from t) merge c using (select 31 k) s on c.a = s.k when not matched then insert values (k, 1);
go
insert q select 41, 2 from (select 1 a) q
go
insert v values (24, 2), (25, 3)
go
declare @t table (a int, b int); insert v output inserted.a into @t (a) values (26, 2)
go
create procedure pv as insert v values (1, 2)
go
exec pv
go
insert v exec ('select 51, 2')
go
insert v exec ('select 52, 2, 3')
go
insert v default values
go
select * from t
go
select a, b from r
go
select * from i
go
create function f (@a int) returns table as return select a, comp, b from t where a > @a
go
insert f(0) values (61, 2)
go
insert f(0) values (62, 2, 3)
go
insert r values (1, 2)
go
insert r values (1, 2, 3, 4)
go
insert r (a, rv) values (1, 2, 3)
go
insert r select 1, 2
go
insert r select 1, 2, 3
go
insert p values (1, 2)
go
insert p values (1, 2, 3)
go
merge i using (select 7 k) s on i.a = s.k when not matched then insert values (1, k);
go
merge i using (select 7 k) s on i.a = s.k when not matched then insert values ();
go
create table m (a int identity, b int, c int)
go
merge m using (select 7 k) s on m.b = s.k when not matched then insert values (k);
go
with c as (select a, b + 1 z from t) merge c using (select 71 k) s on c.a = s.k when not matched then insert values (k);
go
with c as (select a, b + 1 z from t) merge c using (select 71 k) s on c.a = s.k when not matched then insert values (k, 1);
go
with c as (select a, rv, b from r) merge c using (select 71 k) s on c.a = s.k when not matched then insert values (k, 1);
go
with c as (select a, rv, b from r) merge c using (select 71 k) s on c.a = s.k when not matched then insert values (k, default, 1);
go

-- ## corners 18 an update through a join view, its types
create table t (a int primary key, b int, d date); create table s (a int, c int, e date, x as c + 1, v varbinary(5)); insert t values (1, 1, null)
go
create view j as select t.a, t.b, t.d, s.c, s.e, s.x, s.v from t join s on s.a = t.a
go
update j set d = 2
go
update j set d = b
go
update j set e = 2
go
update j set v = 'x'
go
update j set b = '2020-01-01'
go
update j set b = d
go
update t set d = 2
go
update t set d = 2 from t join s on s.a = t.a
go
update q set d = 2 from (select t.d from t join s on s.a = t.a) q
go
with q as (select t.d from t join s on s.a = t.a) update q set d = 2
go
update j set d = 2 from j join s z on z.a = j.a
go
update j set x = 2
go
insert j (a, d) values (5, 2)
go
insert j (a, d) select 5, 2
go
merge j using (select 1 k) z on z.k = j.a when matched then update set d = 2;
go
merge j using (select 1 k) z on z.k = j.a when not matched then insert (a, d) values (k, 2);
go
create procedure pj as update j set d = 2
go
update j set d = 2 where 1 = 0
go

-- ## corners 19 a schema collection in use, xml styles, spatial arguments
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create table t (id int primary key, x xml, tx xml(sc), g geometry, c date, h hierarchyid); insert t (id, x) values (1, '<a>1</a>'), (2, null)
go
create view v as select convert(xml(sc), x) y from t
go
create xml schema collection sf as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create function f (@x xml(sf)) returns int as begin return 1 end
go
create xml schema collection sp as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create procedure p as declare @x xml(sp); select 1
go
create xml schema collection sq as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create procedure q @x xml(sq) as select 1
go
create xml schema collection sv as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create view w as select convert(xml(sv), x) y from t
go
create xml schema collection st as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create type tt as table (x xml(st))
go
create xml schema collection sc1 as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
create table k (a int check (cast('<r>1</r>' as xml(sc1)) is not null))
go
drop xml schema collection sc
go
drop xml schema collection sf
go
drop xml schema collection sp
go
drop xml schema collection sq
go
drop xml schema collection sv
go
drop xml schema collection st
go
drop xml schema collection sc1
go
select convert(varchar(10), x, 99) from t
go
select convert(varchar(10), x, 0) from t
go
select convert(varchar(10), x, 1) from t
go
select convert(varchar(10), x, 2) from t
go
select convert(varchar(10), x, 3) from t
go
select convert(varchar(10), x, 4) from t
go
select convert(varchar(10), x, 126) from t
go
select convert(nvarchar(10), x, -1) from t
go
declare @s int = 99; select convert(varchar(10), x, @s) from t
go
select convert(varchar(10), x, 99) from t where 1 = 0
go
select convert(varbinary(50), x, 99) from t
go
select convert(varbinary(50), x, 1) from t
go
select try_convert(varchar(10), x, 99) from t
go
select convert(varchar(10), x, null) from t
go
select g.STArea(1) from t
go
select g.STDistance() from t
go
select g.STDistance(g, g) from t
go
select g.STAsText(1) from t
go
select g.BufferWithTolerance(1) from t
go
select geometry::Point(1, 2)
go
select geometry::Point(1, 2, 3, 4)
go
select geometry::STGeomFromText('POINT(1 1)')
go
select g.STX() from t
go
select g.STX.zz from t
go
select g.ToString(1) from t
go
select h.GetAncestor() from t
go
select h.GetAncestor(1, 2) from t
go
select h.GetLevel(1) from t
go
select h.GetDescendant(null) from t
go
select h.IsDescendantOf() from t
go
select hierarchyid::GetRoot(1)
go
select hierarchyid::Parse()
go
select h.ToString(1) from t
go
update t set x.modify('delete 1') where id = 1
go
update t set x.modify('insert /a') where id = 1
go
update t set x.modify('delete "a"') where id = 1
go
update t set x.modify('delete (/a, 1)') where id = 1
go
begin try set language nosuch; select 'after' a end try begin catch select error_number() n end catch
go
set language nosuch; select 'after' a
go
set language nosuch
go
select @@error
go
set xact_abort on; begin tran; set language nosuch; select 'after' a, @@trancount t
go
if @@trancount > 0 rollback; set xact_abort off
go
begin try dbcc show_statistics (t, zz); select 'after' a end try begin catch select error_number() n end catch
go
dbcc show_statistics (t, zz)
go
begin try select * from sys.dm_fts_parser('"', 1033, 0, 0); select 'after' a end try begin catch select error_number() n end catch
go
select * from sys.dm_fts_parser('"', 1033, 0, 0); select 'after' a
go

-- ## corners 20 a database prefix
create view dbo.v as select 1 a
go
create procedure dbo.p as select 1
go
begin try exec ('create sequence d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter sequence d.dbo.x restart') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create synonym a.b.c.x for dbo.t') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create rule d.dbo.x as @a > 1') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create rule a.b.c.x as @a > 1') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create default d.dbo.x as 1') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create queue a.b.c.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create xml schema collection d.dbo.x as ''<a/>''') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create type d.dbo.x from int') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop sequence d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop sequence a.b.c.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop synonym d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop rule d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop default d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop xml schema collection d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter xml schema collection d.dbo.x add ''<a/>''') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop type d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop view d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop view a.b.c.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop procedure d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop proc d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop function d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop trigger d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop trigger d.dbo.x on database') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop view if exists d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop view dbo.a, d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create table d.dbo.x (a int)') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter table a.b.c.x add z int') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('truncate table a.b.c.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop index i on a.b.c.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop procedure tempdb.dbo.#p') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop table tempdb.dbo.#p') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create procedure d.dbo.x as select 1') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter view d.dbo.x as select 1 a') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create function d.dbo.x () returns int as begin return 1 end') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create trigger d.dbo.x on t after insert as select 1') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create view d..x as select 1 a') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop view d..x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create sequence d..x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop aggregate d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter queue a.b.c.x with status = on') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('if 1 = 0 drop view d.dbo.x') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop message type a.b') end try begin catch select error_number(), error_state(), error_message() end catch
go
declare @s nvarchar(300) = 'drop view ' + quotename(db_name()) + '.dbo.v'; exec (@s)
go
select count(*) from sys.views
go
declare @s nvarchar(300) = 'drop procedure ' + quotename(db_name()) + '.dbo.p'; exec (@s)
go
select count(*) from sys.procedures
go

-- ## corners 21 names of three and four parts
create table dbo.t (a int)
go
create sequence tempdbx.dbo.x
go
create sequence a.b.c.x
go
create sequence a.b.c.d.x
go
create synonym tempdbx.dbo.x for dbo.t
go
create synonym a.b.c.x for dbo.t
go
create synonym a.b.c.d.x for dbo.t
go
create rule tempdbx.dbo.x as @a > 1
go
create rule a.b.c.x as @a > 1
go
create rule a.b.c.d.x as @a > 1
go
create default tempdbx.dbo.x as 1
go
create default a.b.c.x as 1
go
create default a.b.c.d.x as 1
go
create queue tempdbx.dbo.x
go
create queue a.b.c.x
go
create queue a.b.c.d.x
go
create xml schema collection tempdbx.dbo.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
create xml schema collection a.b.c.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
create xml schema collection a.b.c.d.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
create type tempdbx.dbo.x from int
go
create type a.b.c.x from int
go
create type a.b.c.d.x from int
go
create type tempdbx.dbo.x as table (a int)
go
create type a.b.c.x as table (a int)
go
create type a.b.c.d.x as table (a int)
go
create table tempdbx.dbo.x (a int)
go
create table a.b.c.x (a int)
go
create table a.b.c.d.x (a int)
go
alter sequence tempdbx.dbo.x restart
go
alter sequence a.b.c.x restart
go
alter sequence a.b.c.d.x restart
go
create trigger tempdbx.dbo.x on dbo.t after insert as select 1
go
create trigger a.b.c.x on dbo.t after insert as select 1
go
create trigger a.b.c.d.x on dbo.t after insert as select 1
go
drop sequence tempdbx.dbo.x
go
drop sequence a.b.c.x
go
drop synonym tempdbx.dbo.x
go
drop synonym a.b.c.x
go
drop rule tempdbx.dbo.x
go
drop rule a.b.c.x
go
drop default tempdbx.dbo.x
go
drop default a.b.c.x
go
drop queue tempdbx.dbo.x
go
drop queue a.b.c.x
go
drop xml schema collection tempdbx.dbo.x
go
drop xml schema collection a.b.c.x
go
drop type tempdbx.dbo.x
go
drop type a.b.c.x
go
drop table tempdbx.dbo.x
go
drop table a.b.c.x
go
drop view tempdbx.dbo.x
go
drop view a.b.c.x
go
drop procedure tempdbx.dbo.x
go
drop procedure a.b.c.x
go
drop function tempdbx.dbo.x
go
drop function a.b.c.x
go
drop trigger tempdbx.dbo.x
go
drop trigger a.b.c.x
go
drop message type tempdbx.dbo.x
go
drop message type a.b.c.x
go
drop assembly tempdbx.dbo.x
go
drop assembly a.b.c.x
go

-- ## corners 22 what the describing and document procedures raise
begin try exec sp_columns_ex nosuch; select 'after' end try begin catch select error_number() end catch
go
begin try exec ('exec sp_columns_ex nosuch') ; select 'after' end try begin catch select error_number() end catch
go
begin try exec sp_tables_ex nosuch; select 'after' end try begin catch select error_number() end catch
go
begin try exec sp_helpserver nosuch; select 'after' end try begin catch select error_number() end catch
go
begin try exec sp_indexes nosuch; select 'after' end try begin catch select error_number() end catch
go
begin try exec sp_helpindex nosuch; select 'after' end try begin catch select error_number() end catch
go
begin try exec sp_xml_preparedocument; select 'after' end try begin catch select error_number(), error_message() end catch
go
begin try exec sp_xml_removedocument; select 'after' end try begin catch select error_number(), error_message() end catch
go
declare @h int; exec sp_xml_preparedocument @h output; select @h
go
declare @h int; exec sp_xml_preparedocument @h output, null; select @h
go
declare @h int; exec sp_xml_preparedocument @h; select @h
go
declare @h int; exec sp_xml_preparedocument @hdoc = @h output; select @h
go
declare @h int; exec sp_xml_preparedocument @xmltext = '<a/>'
go
exec sp_xml_preparedocument 1, '<a/>'
go
exec sp_xml_removedocument null
go
create table t (a int)
go
begin try exec sp_describe_first_result_set N'select zz from t' end try begin catch select error_number() end catch
go
begin try exec sp_describe_first_result_set N'select * from t' end try begin catch select error_number() end catch
go
begin try exec sp_describe_undeclared_parameters N'select zz from t where a = @a' end try begin catch select error_number() end catch
go
begin try exec sp_describe_first_result_set N'selec 1' end try begin catch select error_number() end catch
go
begin try exec ('create procedure p @a nosuch as select 1') end try begin catch select error_number() end catch
go
begin try exec sp_executesql N'select @a', N'@a nosuch', 1 end try begin catch select error_number() end catch
go
begin try exec sp_describe_first_result_set N'select a from nosuch' end try begin catch select error_number() end catch
go
begin try exec sp_describe_undeclared_parameters N'select a from nosuch where a = @a' end try begin catch select error_number() end catch
go

-- ## corners 23 full-text stoplists
create fulltext stoplist s2;
go
create fulltext stoplist S2;
go
create fulltext stoplist s3 from system stoplist;
go
create fulltext stoplist s4 from s2;
go
create fulltext stoplist s5 from nosuch;
go
create fulltext stoplist s6 from tempdb.s2;
go
create fulltext stoplist s7 from nodb.s2;
go
create fulltext stoplist s8 authorization dbo;
go
create fulltext stoplist s9 authorization nosuch;
go
create fulltext stoplist s10 from s2 authorization guest;
go
create fulltext stoplist dbo.s11;
go
create fulltext stoplist [a b];
go
create fulltext stoplist s12; create fulltext stoplist s13;
go
alter fulltext stoplist s2 add 'Foo' language 'English';
go
alter fulltext stoplist s2 add N'bar' language 1033;
go
alter fulltext stoplist s2 add 'bar' language 0x0409;
go
alter fulltext stoplist s2 add 'FOO' language 1033;
go
alter fulltext stoplist s2 add 'bär' language 1033;
go
alter fulltext stoplist s2 add 'baz' language 'German';
go
alter fulltext stoplist s2 add 'baz' language 99;
go
alter fulltext stoplist s2 add 'baz' language 'Nosuch';
go
alter fulltext stoplist s2 add 'two words' language 1033;
go
alter fulltext stoplist s2 add '' language 1033;
go
alter fulltext stoplist s2 add ' ' language 1033;
go
alter fulltext stoplist s2 add 'a-b' language 1033;
go
alter fulltext stoplist s2 add '12' language 1033;
go
alter fulltext stoplist s2 add 'neutral' language 0;
go
alter fulltext stoplist s2 add 'neutral' language 'Neutral';
go
alter fulltext stoplist s2 add 'x';
go
alter fulltext stoplist s2 add x language 1033;
go
alter fulltext stoplist s2 add 'aaaaaaaaaabbbbbbbbbbccccccccccddddddddddeeeeeeeeeeffffffffffgggggg' language 1033;
go
alter fulltext stoplist s2 add N'aaaaaaaaaabbbbbbbbbbccccccccccddddddddddeeeeeeeeeeffffffffffgggg' language 1033;
go
select name, stopword, language, language_id from sys.fulltext_stopwords w join sys.fulltext_stoplists l on l.stoplist_id = w.stoplist_id where name = 's2' order by language_id, stopword
go
alter fulltext stoplist s2 drop 'nosuch' language 1033;
go
alter fulltext stoplist s2 drop 'FOO' language 1033;
go
alter fulltext stoplist s2 drop 'baz' language 1033;
go
alter fulltext stoplist s2 drop all language 'German';
go
alter fulltext stoplist s2 drop all language 'German';
go
alter fulltext stoplist s2 drop all language 99;
go
select name, stopword, language, language_id from sys.fulltext_stopwords w join sys.fulltext_stoplists l on l.stoplist_id = w.stoplist_id where name = 's2' order by language_id, stopword
go
alter fulltext stoplist s2 drop all;
go
select count(*) from sys.fulltext_stopwords where stoplist_id = 5
go
alter fulltext stoplist nosuch drop all;
go
alter fulltext stoplist nosuch add 'a' language 1033;
go
select count(*), count(distinct language_id), min(stopword collate latin1_general_bin2), max(language_id) from sys.fulltext_stopwords w join sys.fulltext_stoplists l on l.stoplist_id = w.stoplist_id where name = 's3'
go
select count(*) from sys.fulltext_system_stopwords
go
drop fulltext stoplist s4;
go
drop fulltext stoplist s4
go
drop fulltext stoplist s8
go
drop fulltext stoplist if exists s8;
go
drop fulltext stoplist s12, s13;
go
select stoplist_id, name from sys.fulltext_stoplists
go
create fulltext stoplist s20; 
go
select stoplist_id, name from sys.fulltext_stoplists where name = 's20'
go
select name, type_name(user_type_id), max_length, is_nullable, collation_name from sys.all_columns where object_id in (object_id('sys.fulltext_stoplists'), object_id('sys.fulltext_stopwords')) order by object_id, column_id
go
begin tran; alter fulltext stoplist s2 add 'q' language 1033; rollback
go
begin tran; drop fulltext stoplist s2; rollback
go
begin try exec ('create fulltext stoplist s2;') end try begin catch select error_number(), error_state(), error_message(), xact_state() end catch
go
begin try exec ('alter fulltext stoplist nosuch add ''a'' language 1033;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter fulltext stoplist s2 add ''two words'' language 1033;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter fulltext stoplist s2 add ''b'' language 99;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('alter fulltext stoplist s2 drop ''b'' language 1033;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('drop fulltext stoplist nosuch;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create fulltext stoplist z1 from nosuch;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create fulltext stoplist z1 from nodb.nosuch;') end try begin catch select error_number(), error_state(), error_message() end catch
go
begin try exec ('create fulltext stoplist z1 authorization nosuch;') end try begin catch select error_number(), error_state(), error_message() end catch
go
exec ('create fulltext stoplist s1')
go
begin try exec ('create fulltext stoplist s1') end try begin catch select error_number(), error_state(), error_message() end catch
go

-- ## corners 24 a stoplist statement's grammar
create fulltext stoplist s1 select 1
go
create fulltext stoplist s1 foo;
go
create fulltext stoplist s1
;
select 2
go
create fulltext stoplist s2 from system;
go
create fulltext stoplist s2 from system stoplist foo;
go
create fulltext stoplist 's3';
go
create fulltext stoplist s3 authorization dbo from s1;
go
alter fulltext stoplist s1 add 'a' language 'English', add 'b' language 'English';
go
alter fulltext stoplist s1 add 'a' language;
go
alter fulltext stoplist s1 add 'a' 'b' language 1033;
go
alter fulltext stoplist s1 drop;
go
alter fulltext stoplist s1;
go
alter fulltext stoplist s1 drop 'a';
go
alter fulltext stoplist s1 add 'a' language 1033 foo;
go
alter fulltext stoplist s1 remove 'a' language 1033;
go
declare @w nvarchar(10) = 'q'; alter fulltext stoplist s1 add @w language 1033;
go
declare @l int = 1033; alter fulltext stoplist s1 add 'z' language @l;
go
alter fulltext stoplist s1 add 'z' language English;
go
alter fulltext stoplist s1 add 'z' language '1033';
go
alter fulltext stoplist s1 add 'zz' language -1;
go
alter fulltext stoplist s1 add 0x41 language 1033;
go
alter fulltext stoplist s1 add 5 language 1033;
go
select stopword, language from sys.fulltext_stopwords order by 1
go
drop fulltext stoplist dbo.s1;
go
drop fulltext stoplist 's1';
go
if 1 = 0 create fulltext stoplist s1;
go
select 1; create fulltext stoplist s1; select @@error
go
select 1; create fulltext stoplist s9
go
set xact_abort on; begin try create fulltext stoplist s1; end try begin catch select error_number(), xact_state() end catch
go
create procedure p as create fulltext stoplist s11;
go
exec p
go
select name, stoplist_id from sys.fulltext_stoplists order by 2
go
select @@trancount; begin tran; create fulltext stoplist s20;
go
select @@trancount; if @@trancount > 0 rollback
go
create fulltext stoplist s21; select @@rowcount
go
create fulltext stoplist s22 from [system] ;
go

-- ## corners 25 which full-text errors end the batch
create fulltext catalog c; create fulltext catalog c; select 1
go
create fulltext catalog c2 authorization nosuch; select 1
go
drop fulltext catalog nosuch; select 1
go
alter fulltext catalog nosuch rebuild; select 1
go
alter fulltext catalog nosuch as default; select 1
go
create table t (id int not null constraint pk primary key, s nvarchar(200), n int)
go
create fulltext index on t (s) key index pk; select 1
go
create fulltext index on t (s) key index nosuch on c; select 1
go
create fulltext index on t (n) key index pk on c; select 1
go
create fulltext index on t (nosuch) key index pk on c; select 1
go
create fulltext index on t (s language 99) key index pk on c; select 1
go
create fulltext index on t (s language 'nosuch') key index pk on c; select 1
go
create fulltext index on t (s, s) key index pk on c; select 1
go
create fulltext index on nosuch (s) key index pk on c; select 1
go
create fulltext index on t (s) key index pk on nosuch; select 1
go
create fulltext index on t (s) key index pk on c with search property list = nosuch; select 1
go
alter fulltext index on t enable; select 1
go
drop fulltext index on t; select 1
go
create fulltext index on t (s) key index pk on c; select 1
go
create fulltext index on t (s) key index pk on c; select 1
go
alter fulltext index on t add (s); select 1
go
alter fulltext index on t add (nosuch); select 1
go
alter fulltext index on t drop (nosuch); select 1
go
alter fulltext index on t drop (n); select 1
go
alter fulltext index on t set search property list = nosuch; select 1
go
alter fulltext index on nosuch enable; select 1
go
drop fulltext index on nosuch; select 1
go
drop fulltext catalog c; select 1
go
drop index pk on t; select 1
go
begin tran; create fulltext catalog q; select 1
go
if @@trancount > 0 rollback
go
select * from t where contains(s, 'x', language 99); select 1
go
select * from t where contains(s, 'x', language 'nosuch'); select 1
go
select * from sys.dm_fts_parser('"x"', 99, 0, 0); select 1
go
select * from sys.dm_fts_parser('"x"', 1033, 99, 0); select 1
go

-- ## corners 26 a stoplist through the parser
create fulltext stoplist s1; alter fulltext stoplist s1 add 'a' language 1033;
go
create fulltext stoplist s1; select 1
go
alter fulltext stoplist s1 add 'a' language 1033; select 1
go
alter fulltext stoplist s1 add '' language 1033; select 1
go
alter fulltext stoplist s1 add 'b' language 99; select 1
go
alter fulltext stoplist s1 add 'b' language 'nosuch'; select 1
go
alter fulltext stoplist s1 drop 'b' language 1033; select 1
go
alter fulltext stoplist nosuch drop all; select 1
go
drop fulltext stoplist nosuch; select 1
go
create fulltext stoplist s2 from nosuch; select 1
go
create fulltext stoplist s2 from nodb.nosuch; select 1
go
create fulltext stoplist s2 authorization nosuch; select 1
go
create table t (id int not null constraint pk primary key, s nvarchar(200)); create fulltext catalog c as default
go
create fulltext index on t (s) key index pk with stoplist = nosuch; select 1
go
create fulltext index on t (s) key index pk with stoplist = s1; select 1
go
drop fulltext stoplist s1; select 1
go
alter fulltext index on t set stoplist = nosuch; select 1
go
begin tran; select @@trancount; alter fulltext stoplist s1 drop all; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter fulltext stoplist s1 drop all; end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount; if @@trancount > 0 rollback
go
create fulltext stoplist s4 from s1 authorization dbo;
go
alter fulltext index on t set stoplist = s1 with no population
go
alter fulltext index on t set stoplist off with no population
go
alter fulltext index on t set stoplist = s1 with no population
go
select objectproperty(object_id('t'), 'TableFulltextItemCount'), databasepropertyex(db_name(), 'IsFulltextEnabled')
go
alter fulltext stoplist s1 add 'running' language 1033; alter fulltext stoplist s1 add 'u.s.' language 1033; alter fulltext stoplist s1 add 'e-mail' language 1033; alter fulltext stoplist s1 add '25' language 1033; alter fulltext stoplist s1 add 'c++' language 1033; alter fulltext stoplist s1 add N'café' language 1033;
go
select special_term, display_term from sys.dm_fts_parser('"running run ran u.s. us e-mail email e mail 25 nn25 2 c++ c cafe café CAFÉ"', 1033, (select stoplist_id from sys.fulltext_stoplists where name = 's1'), 0)
go
select special_term, display_term from sys.dm_fts_parser('"cafe café CAFÉ"', 1033, (select stoplist_id from sys.fulltext_stoplists where name = 's1'), 1)
go
select special_term, display_term from sys.dm_fts_parser('"running u.s. café"', 0, (select stoplist_id from sys.fulltext_stoplists where name = 's1'), 1)
go
select special_term, display_term from sys.dm_fts_parser('"running u.s. café"', 2057, (select stoplist_id from sys.fulltext_stoplists where name = 's1'), 1)
go
select special_term, display_term from sys.dm_fts_parser('formsof(inflectional, run)', 1033, (select stoplist_id from sys.fulltext_stoplists where name = 's1'), 1)
go
select special_term, display_term from sys.dm_fts_parser('formsof(inflectional, running)', 1033, (select stoplist_id from sys.fulltext_stoplists where name = 's1'), 1)
go

-- ## corners 27 searches over columns of several languages
create table t (id int not null constraint pk primary key, s nvarchar(200), g nvarchar(200), e nvarchar(200), n nvarchar(200)); create fulltext catalog c as default
go
create fulltext index on t (s language 1033, g language 1031, e language 1033, n language 0) key index pk
go
select id from t where contains(*, 'bar')
go
select id from t where contains((s, g), 'bar')
go
select id from t where contains((s, e), 'bar')
go
select id from t where contains((s, n), 'bar')
go
select id from t where contains(*, 'bar', language 1033)
go
select id from t where freetext(*, 'bar')
go
select id from t where freetext((s, g), 'bar')
go
select id from t where freetext(*, 'bar', language 'English')
go
select * from containstable(t, *, 'bar')
go
select * from freetexttable(t, (s, g), 'bar')
go
select * from freetexttable(t, (s, g), 'bar', language 1033)
go
select * from freetexttable(t, (s, g), 'bar', 5)
go
begin tran; select id from t where contains(*, 'bar'); select 1
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select id from t where contains(*, 'bar') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
if 1 = 0 select id from t where contains(*, 'bar')
go
declare @c nvarchar(20) = 'bar'; select id from t where contains(*, @c)
go
declare @c nvarchar(20); select id from t where contains(*, @c)
go
create procedure p as select id from t where contains(*, 'bar')
go
exec p
go
select id from t where contains(*, 'bar and')
go

-- ## corners 28 the entities and the DTD of a document
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "v">]><r k="p&e;q">a&e;b<c>&e;</c><d>x&e;</d></r>'; select * from openxml(@h, '/r', 0) with (x nvarchar(max) '@mp:xmltext', y nvarchar(20) '.', k nvarchar(20) '@k', c nvarchar(20) 'c', d nvarchar(20) 'd', t nvarchar(20) 'text()')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "<i>v</i>">]><r>a&e;b</r>'; select * from openxml(@h, '/r', 2) with (x nvarchar(max) '@mp:xmltext', y nvarchar(20) '.', i nvarchar(20) 'i')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "v"><!ENTITY f "1&e;2">]><r>&f;</r>'; select * from openxml(@h, '/r', 2) with (x nvarchar(max) '@mp:xmltext', y nvarchar(20) '.')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "v">]><r><c>&e;</c><c>w</c></r>'; select * from openxml(@h, '/r/c[.="v"]', 2) with (y nvarchar(20) '.')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "v">]><r><c>&e;</c><c>w</c></r>'; select * from openxml(@h, '/r/c', 2) with (y nvarchar(20) '.', z nvarchar(20) '../c')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "v">]><r>&nosuch;</r>'; select 1
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ATTLIST r k CDATA "dflt">]><r/>'; select * from openxml(@h, '/r', 1) with (x nvarchar(max) '@mp:xmltext', k nvarchar(20))
go

-- ## corners 29 a document's own row
declare @h int; exec sp_xml_preparedocument @h output, N'<?xml version="1.0" standalone="no"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<?xml version="1.0" standalone="yes"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, N'<?xml version="1.0" encoding="UTF-16"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, N'<?xml version="1.0" encoding="utf-16" standalone="yes"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<?xml version="1.0" encoding="utf-8" standalone="yes"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<?xml version="1.0" encoding="iso-8859-1"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<?xml version="1.0" encoding="windows-1252"?><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r><r/>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ELEMENT r ANY><!ENTITY e "v">]><r>&e;</r>'; select * from openxml(@h, '/', 0) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, '<!DOCTYPE r [<!ENTITY e "v">]><r>a&e;b</r>'; select * from openxml(@h, '/r', 0) with (x nvarchar(max) '@mp:xmltext', y nvarchar(20) '.')
go
declare @h int; exec sp_xml_preparedocument @h output, '<?xml version="1.0"?><!DOCTYPE r [<!ENTITY e "v">]><!--c--><r/><?pi d?>'; select * from openxml(@h, '/', 8) with (x nvarchar(max) '@mp:xmltext')
go
declare @h int; exec sp_xml_preparedocument @h output, N'<?xml version="1.0" standalone="no"?><r/>'; select * from openxml(@h, '/', 8) with (x nvarchar(max) '@mp:xmltext')
go

-- ## corners 30 shrinking in a transaction, temporary tables, same names
create table q (a int identity constraint pk primary key, b int); create index ix on q (b); insert q (b) values (1), (2), (3)
go
begin tran; dbcc shrinkfile (1, 1) with no_infomsgs; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; dbcc shrinkdatabase (0) with no_infomsgs; select @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try dbcc shrinkdatabase (0) with no_infomsgs end try begin catch select error_number(), error_state(), error_message(), xact_state() end catch
go
if @@trancount > 0 rollback
go
begin tran; begin try dbcc shrinkfile (1, 1) with no_infomsgs end try begin catch select error_number(), error_state(), error_message(), xact_state() end catch
go
if @@trancount > 0 rollback
go
create table #t (a int identity primary key, b int); create index ix on #t (b); dbcc show_statistics (#t, ix) with stat_header, no_infomsgs
go
dbcc show_statistics ('tempdb..#t', ix) with stat_header, no_infomsgs
go
dbcc show_statistics ('#t', ix) with stat_header, no_infomsgs
go
dbcc checktable (#t) with no_infomsgs
go
dbcc checkident (#t) with no_infomsgs
go
dbcc show_statistics (q, nosuch)
go
dbcc show_statistics (q, nosuch) with stat_header
go
exec sp_rename 'pk', 'PK'
go
exec sp_rename 'pk', 'PK', 'object'
go
exec sp_rename 'ix', 'ix'
go
exec sp_rename 'q', 'q'
go
exec sp_rename 'q.b', 'b', 'column'
go
exec sp_rename 'q.ix', 'ix', 'index'
go
exec sp_rename 'q.b', 'B', 'column'
go
