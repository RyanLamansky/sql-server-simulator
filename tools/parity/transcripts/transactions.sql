-- ## transactions 1
select 1 union select 2; begin try select @@rowcount r end try begin catch end catch
go
-- reconnect
select 1 union select 2; begin try declare @a int = @@rowcount; select @a end try begin catch end catch
go
-- reconnect
select 1 union select 2; begin select @@rowcount r end
go
-- reconnect
select 1 union select 2; begin try select 1/0 end try begin catch select @@rowcount r, @@error e end catch
go
-- reconnect
create proc #p as begin select 1 union select 2; begin tran end
go
exec #p; select @@rowcount r, @@error e
go
-- reconnect
create proc #p as begin select 1 union select 2; begin tran; select 1 union select 2 end
go
exec #p; select @@rowcount r, @@error e
go
-- reconnect
exec('begin tran; select 1 union select 2'); select @@rowcount r, @@error e
go
-- reconnect
begin tran; exec('select 1 union select 2; rollback'); select @@rowcount r, @@error e
go
-- reconnect
begin tran; exec('rollback; select 1 union select 2'); select @@rowcount r, @@error e
go
-- reconnect
begin tran; rollback tran sv; select @@error e, @@trancount t
go
-- reconnect
begin tran; if 1 = 1 rollback tran sv; select @@error e, @@trancount t
go
-- reconnect
begin tran; if 1 = 1 rollback tran sv
select @@error e, @@trancount t
go
-- reconnect
begin tran
if 1 = 1 begin rollback tran sv end
select @@error e, @@trancount t
go
-- reconnect
if 1 = 1 commit
select @@error e
go
-- reconnect
if 1 = 1 raiserror('x', 16, 1)
select @@error e
go
-- reconnect
if 1 = 1 select 1/0
select @@error e
go
-- reconnect
begin tran
while 1 = 1 begin rollback tran sv; break end
select @@error e
go
-- reconnect
begin try save tran sv end try begin catch begin tran; throw; end catch
go
select @@trancount t
go
-- reconnect
begin try select convert(int, 'x') end try begin catch begin tran; throw; end catch
go
select @@trancount t
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch select xact_state() x; throw; end catch
go
select @@trancount t
go
-- reconnect
begin tran; begin try select 1/0 end try begin catch select xact_state() x; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin try select 1/0 end try begin catch begin tran; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch select xact_state() x end catch
go
select @@trancount t
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch ;throw 50001, 'mine', 1; end catch
go
select @@trancount t
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch raiserror('mine', 16, 1); end catch
go
select @@trancount t
go
-- reconnect
set xact_abort on; begin tran; begin try select 1/0 end try begin catch select xact_state() x; throw; end catch
go
select @@trancount t
go
-- reconnect
set xact_abort on; begin tran; begin try select 1/0 end try begin catch ;throw 50001, 'mine', 1; end catch
go
select @@trancount t
go
-- reconnect
begin tran; throw 50001, 'mine', 1
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin try commit end try begin catch begin tran; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin try rollback tran nosuch end try begin catch begin tran; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin try exec nosuch end try begin catch begin tran; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
begin try exec('selec 1') end try begin catch begin tran; throw; end catch
go
select @@trancount t; if @@trancount > 0 rollback
go
-- reconnect
save tran sv
select @@error e
go
-- reconnect
begin tran; save tran sv; select @@error e; rollback
go
-- reconnect
set xact_abort on; raiserror(50001, 16, 1); select 'on' x
go
-- reconnect
set xact_abort on; begin tran; raiserror(50001, 16, 1); select 'on' x, xact_state() s; rollback
go
-- reconnect
set xact_abort on; begin tran; begin try raiserror(50001, 16, 1) end try begin catch select xact_state() s end catch; rollback
go
-- reconnect
set xact_abort on; raiserror('x', 16, 1); select 'on' x
go
-- reconnect
set xact_abort on; raiserror('%d', 16, 1, 'a'); select 'on' x
go
-- reconnect
set xact_abort on; raiserror('%z', 16, 1); select 'on' x
go
-- reconnect
set xact_abort on; raiserror('x', 19, 1); select 'on' x
go
-- reconnect
set xact_abort on; raiserror(5, 16, 1); select 'on' x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
insert #u values (1)
select 1 x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
insert #u values (1);
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null

insert #u
values (1)


select 1 x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
insert #u select 1
select 1 x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
insert #u (k, f) values (1, 2)
select 1 x
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
update #u set f = 1
select f from #u
select 1 x
go
-- reconnect
create table #t (id int primary key, n int); insert #t values (1, 1), (2, null)
go
insert #t values ((select max(n) from #t), 5)
select 1 x
go
-- reconnect
create table #t (id int primary key, n int); insert #t values (1, 1), (2, null)
go
begin try insert #t values ((select max(n) from #t), 5) end try begin catch select error_number() e end catch
go
-- reconnect
create table #t (id int primary key, n int); insert #t values (1, 1), (2, null)
go
select max(n) / 0 from #t
select max(n) from #t having max(n) / 0 = 1
select 1 x
go
-- reconnect
create table #t (id int primary key, n int); insert #t values (1, 1), (2, null)
go
insert #t values ((select max(n) from #t) + 5, 5)
update #t set n = (select sum(n) from #t) where id = 1
delete #t where n = (select count(n) from #t)
go

-- ## transactions 2
create table #u (k int)
go
create proc #p @a int as if @a = 1 insert #u values (5); select 'ran' r
go
exec #p 0
go
alter table #u add e int
go
exec #p 0
go
exec #p 1
go
exec #p 0; print 'on'
go
-- reconnect
create table #u (k int)
go
create proc #p @a int as if @a = 1 insert #u values (5); select 'ran' r
go
exec #p 0
alter table #u add e int
exec #p 0
go
-- reconnect
create table zz_u (k int)
go
create proc #p @a int as if @a = 1 insert zz_u values (5); if @a = 2 select e from zz_u; if @a = 3 update zz_u set k = 1 where e = 1; select 'ran' r
go
exec #p 0
go
alter table zz_u add e int
go
exec #p 0
go
exec #p 2
go
alter table zz_u drop column e
go
exec #p 0
go
drop table zz_u
go
-- reconnect
create table zz_u (k int, e int)
go
create proc #p @a int as if @a = 2 select e from zz_u; if @a = 3 update zz_u set k = 1 where e = 1; select 'ran' r
go
exec #p 0
go
alter table zz_u drop column e
go
exec #p 0
go
exec #p 2
go
drop table zz_u
go
-- reconnect
create proc #p @a int as if @a = 7 begin tran; return 1
go
exec #p 3
go
begin try
exec #p 7
end try begin catch print concat(error_number(), ' ', error_line()) end catch
rollback
go
begin try
exec #p 7
end try begin catch print concat(error_number(), ' ', error_line()) end catch
rollback
go
-- reconnect
create proc #p @a int as

if @a = 7 begin tran

return 1
go
begin try
exec #p 7
end try begin catch print concat(error_number(), ' ', error_line()) end catch
rollback
go
exec #p 7
rollback
go
exec #p 7
rollback
go
-- reconnect
create proc #p @a int as

if @a = 7 begin tran

select 1 a
go
begin try
exec #p 7
end try begin catch print concat(error_number(), ' ', error_line()) end catch
rollback
go
begin try
exec #p 7
end try begin catch print concat(error_number(), ' ', error_line()) end catch
rollback
go

-- ## transactions 3
set xact_abort on; declare @f float = 1; raiserror('x', 16, 1, @f); select 'on' x
go
-- reconnect
set xact_abort on; raiserror('x', 16, 1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21); select 'on' x
go
-- reconnect
set xact_abort on; select formatmessage('%z', 1) f; select 'on' x
go
-- reconnect
create table #t (id int primary key, n int, s varchar(5)); insert #t values (1, 1, 'x'), (2, null, 'y')
go
select max(n) + convert(int, max(s)) from #t
select 1 x
go
-- reconnect
create table #t (id int primary key, n int, s varchar(5)); insert #t values (1, 1, 'x'), (2, null, 'y')
go
set xact_abort on
insert #t select max(n), 1, 'a' from #t
select 1 x
go
-- reconnect
create table #t (id int primary key, n int, s varchar(5)); insert #t values (1, 1, 'x'), (2, null, 'y')
go
create proc #p as begin insert #t select max(n), 1, 'a' from #t; select 2 y end
go
exec #p
select 1 x
go
-- reconnect
create table #t (id int primary key, n int, s varchar(5)); insert #t values (1, 1, 'x'), (2, null, 'y')
go
set ansi_warnings off
insert #t select max(n), 1, 'a' from #t
select 1 x
go
-- reconnect
create table #t (id int primary key, n int, s varchar(5)); insert #t values (1, 1, 'x'), (2, null, 'y')
go
update #t set id = (select max(n) from #t) where id = 2
delete #t where id = 1 / ((select max(n) from #t) - 1)
throw 50001, 'x', 1
go
-- reconnect
create table #t (id int primary key, n int, s varchar(5)); insert #t values (1, 1, 'x'), (2, null, 'y')
go
declare @a int = (select max(n) / 0 from #t)
set @a = (select max(n) / 0 from #t)
if (select max(n) / 0 from #t) = 1 select 1
print 'x'
go
-- reconnect
begin try begin try select convert(int, 'x') end try begin catch begin tran; throw; end catch end try begin catch select xact_state() x, @@trancount t; if @@trancount > 0 rollback end catch
go
-- reconnect
begin try begin try select convert(int, 'x') end try begin catch ;throw; end catch end try begin catch begin tran; select xact_state() x, @@trancount t; commit end catch
go
-- reconnect
create proc #p as begin try select convert(int, 'x') end try begin catch ;throw; end catch
go
begin tran; begin try exec #p end try begin catch select xact_state() x, @@trancount t end catch; rollback
go
-- reconnect
create proc #p as begin try select convert(int, 'x') end try begin catch ;throw; end catch
go
begin tran; exec #p; select 'after' x
go
select @@trancount t
go
-- reconnect
create proc #p as begin try select 1/0 end try begin catch ;throw; end catch
go
begin tran; exec #p; select 'after' x
go
select @@trancount t; rollback
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
update #u set f = 1
print 'on'
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
update #u set k = f
print 'on'
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
delete #u where f = 1
print 'on'
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
insert #u (f) values (1)
print 'on'
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
update #u set k = 1, k = 2
print 'on'
go
-- reconnect
create table #u (k int)
go
alter table #u add e int null
merge #u t using (select 1 a) s on t.f = s.a when matched then delete;
print 'on'
go
-- reconnect
create table #u (k int)
go
alter table #u drop column k
alter table #u add f int null
print 'on'
go
-- reconnect
update #none set f = 1
print 'on'
go
-- reconnect
create table #u (k int)
update #u set f = 1
print 'on'
go
-- reconnect
create table #u (k int)
select 1 a
update #u set f = 1 where g = 2
print 'on'
go

-- ## transactions 4
create table p (id int constraint pk_p primary key, n int, s varchar(5), u int constraint uq_p unique, d int constraint df_p default 3, c as n * 2)
go
insert p (id, n, s, u) values (1, 1, 'abc', 1), (2, null, 'x', 2)
go
create table c (id int, pid int constraint fk_c references p (id))
go
insert c values (1, 1)
go
create index ix_p on p (n)
go
create view vb with schemabinding as select id, n from dbo.p
go
create sequence sq
go
create type ty from int
go
create table tt (a ty)
go
create table e (id int)
go
create schema s1 create table t1 (a int)
go
create table #x (a int)
go
create partition function pf (int) as range left for values (1)
go
create partition scheme ps as partition pf all to ([primary])
go
create table h (id int not null primary key, a int, f datetime2 generated always as row start not null, t datetime2 generated always as row end not null, period for system_time (f, t)) with (system_versioning = on)
go
begin tran; begin try truncate table p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try truncate table nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try truncate table h; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try truncate table vb; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add x int not null; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add n int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add x nosuchtype; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint ck check (n > 5); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint ck check (nosuch > 5); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table c add constraint fk2 foreign key (id) references p (n); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table c add constraint fk2 foreign key (id) references nosuch (n); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table c with check add constraint fk2 foreign key (pid) references e (id); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint uq2 unique (s, nosuch); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint pk2 primary key (n); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p drop column n; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p drop column nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p drop column u; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p drop constraint pk_p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p drop constraint nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p alter column s varchar(1); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p alter column n int not null; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p alter column s int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p alter column nosuch int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p alter column c int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p alter column u bigint; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table nosuch add x int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p enable trigger nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p nocheck constraint nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p switch to nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table e switch to c; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop table p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop table nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop view nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop index ix_p on nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop index nosuch on p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop index pk_p on p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop type ty; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop schema s1; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop sequence nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop procedure nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table p (a int); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int, a int); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a nosuch); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int references nosuch (id)); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int, primary key (nosuch)); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create index ix_p on p (s); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create index iz on p (nosuch); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create unique index iz on c (nosuch); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create unique index iz on p (d); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create clustered index iz on p (s); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create type ty from int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create schema s1; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create sequence sq; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create synonym p for e; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter index nosuch on p rebuild; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter index all on nosuch rebuild; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter sequence nosuch restart; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter schema s1 transfer nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try exec sp_rename 'nosuch', 'zz'; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try exec sp_rename 'p.n', 's', 'COLUMN'; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table h drop column a; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table h drop period for system_time; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try drop table h; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try update statistics nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create statistics st on p (nosuch); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try select * into p from e; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try select 1 a, 2 a into z1; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table #x (a int); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table #x add a int; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try enable trigger nosuch on p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint df2 default 5 for d; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint df2 default 5 for nosuch; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p rebuild partition = 5; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try alter table p set (lock_escalation = nosuch); end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create table z2 (a int) on nosuchfg; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; begin try create fulltext index on p (s) key index pk_p; end try begin catch select error_number() n, xact_state() x end catch; if @@trancount > 0 rollback
go
begin tran; truncate table p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; truncate table nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; truncate table h; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; truncate table vb; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add x int not null; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add n int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add x nosuchtype; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add constraint ck check (n > 5); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add constraint ck check (nosuch > 5); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table c add constraint fk2 foreign key (id) references p (n); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table c add constraint fk2 foreign key (id) references nosuch (n); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table c with check add constraint fk2 foreign key (pid) references e (id); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add constraint uq2 unique (s, nosuch); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add constraint pk2 primary key (n); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p drop column n; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p drop column nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p drop column u; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p drop constraint pk_p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p drop constraint nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p alter column s varchar(1); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p alter column n int not null; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p alter column s int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p alter column nosuch int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p alter column c int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p alter column u bigint; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table nosuch add x int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p enable trigger nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p nocheck constraint nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p switch to nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table e switch to c; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop table p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop table nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop view nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop index ix_p on nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop index nosuch on p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop index pk_p on p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop type ty; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop schema s1; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop sequence nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop procedure nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table p (a int); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table z1 (a int, a int); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table z1 (a nosuch); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table z1 (a int references nosuch (id)); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table z1 (a int, primary key (nosuch)); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create index ix_p on p (s); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create index iz on p (nosuch); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create unique index iz on c (nosuch); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create unique index iz on p (d); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create clustered index iz on p (s); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create type ty from int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create schema s1; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create sequence sq; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create synonym p for e; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter index nosuch on p rebuild; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter index all on nosuch rebuild; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter sequence nosuch restart; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter schema s1 transfer nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; exec sp_rename 'nosuch', 'zz'; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; exec sp_rename 'p.n', 's', 'COLUMN'; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table h drop column a; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table h drop period for system_time; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; drop table h; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; update statistics nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create statistics st on p (nosuch); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; select * into p from e; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; select 1 a, 2 a into z1; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table #x (a int); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table #x add a int; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; enable trigger nosuch on p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add constraint df2 default 5 for d; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p add constraint df2 default 5 for nosuch; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p rebuild partition = 5; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; alter table p set (lock_escalation = nosuch); select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create table z2 (a int) on nosuchfg; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go
begin tran; create fulltext index on p (s) key index pk_p; select 'after' a, @@trancount t
go
select @@trancount t; if @@trancount > 0 rollback
go

-- ## transactions 5
create table p (id int constraint pk_p primary key, n int); insert p values (1, 1); create table c (pid int references p (id))
go
begin tran; begin try truncate table p end try begin catch select xact_state() x; throw end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
begin tran; begin try alter table p add x int not null end try begin catch select xact_state() x; throw end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
begin tran; begin try drop table p end try begin catch select xact_state() x; throw end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
begin tran; begin try select convert(int, 'x') end try begin catch select xact_state() x; throw end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
begin tran; begin try create table p (a int) end try begin catch select xact_state() x end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
begin tran; begin try truncate table p end try begin catch select xact_state() x; raiserror('again', 16, 1) end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
begin tran; begin try truncate table p end try begin catch select xact_state() x; throw 50001, 'mine', 1 end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
set xact_abort on; begin tran; begin try select 1 / 0 end try begin catch select xact_state() x; throw end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
set xact_abort on; begin tran; begin try select 1 / 0 end try begin catch select xact_state() x; throw 50001, 'mine', 1 end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
set xact_abort off; begin tran; begin try begin try truncate table p end try begin catch throw end catch end try begin catch select xact_state() x, error_number() n; throw end catch
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go
create proc pt as begin try truncate table p end try begin catch throw end catch
go
begin tran; exec pt; select 'after'
go
select @@trancount t, xact_state() x; if @@trancount > 0 rollback
go

-- ## transactions 6
create table al (id int not null primary key nonclustered, b int, s int sparse, x xml, m varchar(max), c as b + 1, a int not null); create table nk (b int, s int sparse, x xml, m varchar(max), c as b + 1, a int not null); create table rf (id int primary key)
go
set xact_abort off; begin tran
go
create table z1 (a int null primary key)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int null primary key) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('create table z1 (a int null primary key)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
create table z1 (a int null, primary key (a))
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int null, primary key (a)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('create table z1 (a int null, primary key (a))') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
create table z1 (a int, c as a + 1 primary key)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int, c as a + 1 primary key) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('create table z1 (a int, c as a + 1 primary key)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
create table z1 (a xml unique)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a xml unique) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('create table z1 (a xml unique)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
create table z1 (a int, index i (a, a))
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try create table z1 (a int, index i (a, a)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('create table z1 (a int, index i (a, a))') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key (b)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key (b) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key (b)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key (c)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key (c) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key (c)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key (s)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key (s) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key (s)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key (x)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key (x) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key (x)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u unique (x)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u unique (x) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u unique (x)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u unique (m)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u unique (m) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u unique (m)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u unique (s)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u unique (s) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u unique (s)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g xml unique
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g xml unique end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g xml unique') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int null primary key
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int null primary key end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int null primary key') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int, primary key (b)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int, primary key (b) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int, primary key (b)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g as b + 1 primary key
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g as b + 1 primary key end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g as b + 1 primary key') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g varchar(max) unique
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g varchar(max) unique end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g varchar(max) unique') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int sparse unique
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int sparse unique end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int sparse unique') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u unique (a, a)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u unique (a, a) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u unique (a, a)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int unique (nosuch)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int unique (nosuch) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int unique (nosuch)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int constraint d1 unique, h int constraint d1 check (h > 0)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int constraint d1 unique, h int constraint d1 check (h > 0) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int constraint d1 unique, h int constraint d1 check (h > 0)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u foreign key (a) references nosuch (id)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u foreign key (a) references nosuch (id) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u foreign key (a) references nosuch (id)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u foreign key (a) references rf (nosuch)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u foreign key (a) references rf (nosuch) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u foreign key (a) references rf (nosuch)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u check (nosuch > 1)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u check (nosuch > 1) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u check (nosuch > 1)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default getdate() for x
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default getdate() for x end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default getdate() for x') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default 1 for s
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default 1 for s end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default 1 for s') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default 1 for c
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default 1 for c end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default 1 for c') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g rowversion default 1
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g rowversion default 1 end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g rowversion default 1') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g sysname sparse
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g sysname sparse end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g sysname sparse') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key clustered (a) with (data_compression = page)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key clustered (a) with (data_compression = page) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key clustered (a) with (data_compression = page)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int constraint k primary key clustered, h int unique clustered
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int constraint k primary key clustered, h int unique clustered end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int constraint k primary key clustered, h int unique clustered') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
create procedure pr0 as begin alter table al add constraint u unique (a, a) end
go
exec pr0
go
create procedure pr1 as begin alter table al add constraint u foreign key (b, b) references rf (id) end
go
exec pr1
go
create procedure pr2 as begin alter table al add constraint u foreign key (b) references rf (id, id) end
go
exec pr2
go
create procedure pr3 as begin alter table al drop constraint zz, zz end
go
exec pr3
go
create procedure pr4 as begin alter table al add constraint c2 check (a > 1), constraint c2 check (a > 2) end
go
exec pr4
go
create procedure pr5 as begin alter table al add constraint u unique (nosuch) end
go
exec pr5
go
create procedure pr6 as begin create table zz (a int, unique (a, a)) end
go
exec pr6
go
create procedure pr7 as begin create table zz (a int, unique (nosuch)) end
go
exec pr7
go
create procedure pr8 as begin create table zz (a int, foreign key (a, a) references rf (id)) end
go
exec pr8
go
create procedure pr9 as begin create table zz (a int null primary key) end
go
exec pr9
go
create procedure pr10 as begin create index ix on al (a, a) end
go
exec pr10
go
create procedure pr11 as begin create table #zz (a int, index i (nosuch)) end
go
exec pr11
go
create procedure pr12 as begin declare @t table (a int, unique (a, a)) end
go
exec pr12
go
create procedure pr13 as begin create table zz (a int constraint q check (a > 1), b int constraint q check (b > 1)) end
go
exec pr13
go
create procedure pr14 as begin create table zz (a varchar(max) primary key) end
go
exec pr14
go
create procedure pr15 as begin alter table al add g int constraint d1 unique, h int constraint d1 check (h > 0) end
go
exec pr15
go
create procedure pr16 as begin create table zz (a int, index i clustered (a), index j clustered (a)) end
go
exec pr16
go
create procedure pr17 as begin alter table al add g int null primary key end
go
exec pr17
go

-- ## transactions 7
create table al (id int not null primary key nonclustered, b int, s int sparse, x xml, m varchar(max), c as b + 1, a int not null, r rowversion, k int identity, vc varchar(9), cs varchar(9) collate Latin1_General_CS_AS); create table nk (b int, s int sparse, x xml, m varchar(max), c as b + 1, a int not null, r rowversion, k int identity, vc varchar(9), cs varchar(9) collate Latin1_General_CS_AS); insert nk (a) values (1); create table rf (id int primary key); create table cl (a int not null); create clustered index ci on cl (a)
go
set xact_abort off; begin tran
go
alter table nk add g int check (b > 0)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int check (b > 0) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int check (b > 0)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int check (nosuch > 0)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int check (nosuch > 0) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int check (nosuch > 0)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int, h int check (c > 0)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int, h int check (c > 0) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int, h int check (c > 0)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add b int
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add b int end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add b int') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int, g int
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int, g int end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int, g int') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int not null
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int not null end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int not null') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g as nosuch + 1
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g as nosuch + 1 end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g as nosuch + 1') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g as c + 1
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g as c + 1 end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g as c + 1') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g as concat(vc, cs)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g as concat(vc, cs) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g as concat(vc, cs)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
select @@trancount; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g rowversion
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g rowversion end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g rowversion') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int identity
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int identity end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int identity') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g nosuchtype
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g nosuchtype end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g nosuchtype') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int references nosuch (id)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int references nosuch (id) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int references nosuch (id)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int references rf (nosuch)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int references rf (nosuch) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int references rf (nosuch)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int primary key, h int primary key
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int primary key, h int primary key end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int primary key, h int primary key') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table al add g int primary key
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table al add g int primary key end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table al add g int primary key') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int default getdate()
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int default getdate() end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int default getdate()') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g date default 5
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g date default 5 end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g date default 5') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g xml primary key
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g xml primary key end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g xml primary key') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
select @@trancount; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table cl add g int unique clustered
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table cl add g int unique clustered end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table cl add g int unique clustered') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table cl add constraint u unique clustered (a)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table cl add constraint u unique clustered (a) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table cl add constraint u unique clustered (a)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int constraint pk_z unique, constraint pk_z check (g > 0)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int constraint pk_z unique, constraint pk_z check (g > 0) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int constraint pk_z unique, constraint pk_z check (g > 0)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u unique (c)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u unique (c) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u unique (c)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default 1 for k
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default 1 for k end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default 1 for k') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default 1 for r
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default 1 for r end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default 1 for r') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default getdate() for a
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default getdate() for a end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default getdate() for a') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u default 'abc' for a
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u default 'abc' for a end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u default ''abc'' for a') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u check (c > 1)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u check (c > 1) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u check (c > 1)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u check (x > 1)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u check (x > 1) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u check (x > 1)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u check (vc > cs)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u check (vc > cs) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u check (vc > cs)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u foreign key (nosuch) references rf (id)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u foreign key (nosuch) references rf (id) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u foreign key (nosuch) references rf (id)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u foreign key (vc) references rf (id)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u foreign key (vc) references rf (id) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u foreign key (vc) references rf (id)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key (nosuch)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key (nosuch) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key (nosuch)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add constraint u primary key (b, nosuch)
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add constraint u primary key (b, nosuch) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add constraint u primary key (b, nosuch)') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int sparse default 1
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int sparse default 1 end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int sparse default 1') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int sparse not null
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int sparse not null end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int sparse not null') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g varchar(5) collate nosuch
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g varchar(5) collate nosuch end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g varchar(5) collate nosuch') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk add g int collate Latin1_General_CI_AS
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk add g int collate Latin1_General_CI_AS end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk add g int collate Latin1_General_CI_AS') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk alter column nosuch int
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk alter column nosuch int end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk alter column nosuch int') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk alter column a xml
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk alter column a xml end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk alter column a xml') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk alter column c int
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk alter column c int end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk alter column c int') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk drop column nosuch
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk drop column nosuch end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk drop column nosuch') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk drop column a, a
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk drop column a, a end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk drop column a, a') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk drop constraint nosuch
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk drop constraint nosuch end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk drop constraint nosuch') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk alter column b add sparse
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk alter column b add sparse end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk alter column b add sparse') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
alter table nk alter column b int not null
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try alter table nk alter column b int not null end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try exec ('alter table nk alter column b int not null') end try begin catch select error_number(), xact_state() end catch
go
select @@trancount; if @@trancount > 0 rollback
go

-- ## transactions 8
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #t values (2)
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
update #t set id = 3
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
delete #t
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
truncate table #t
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
create table #z (a int)
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
drop table #t
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
alter table #t add x int
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
create index ix on #t (id)
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
select * into #z from #t
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
merge #t t using (select 5 a) s on t.id = s.a when not matched then insert values (5);
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
save tran sv
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
commit
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
begin tran
select 'on' x, @@trancount t
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
declare @t table (a int); insert @t values (1); select * from @t
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
begin try insert #t values (2) end try begin catch select error_number() n, xact_state() x end catch
begin try truncate table #t end try begin catch select error_number() n, xact_state() x end catch
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
create proc #p as begin truncate table #t; select 'in' y end
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
exec #p
select 'on' x
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
create proc #p as begin insert #t values (2); select 'in' y end
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
exec #p
select 'on' x
go
-- reconnect
set ansi_warnings off; declare @x decimal(5, 2) = 1; set @x = 1000; select @x x
go
-- reconnect
set ansi_warnings off; declare @x tinyint = 1; set @x = 1000; select @x x; select @x = 300; select @x x; set @x = 5 / 0; select @x x
go
-- reconnect
set ansi_warnings off; set arithabort on; declare @x tinyint = 1; set @x = 1000; select @x x
go
-- reconnect
set ansi_warnings off; declare @x tinyint = 1000; select @x x
go
-- reconnect
set ansi_warnings off; declare @x varchar(3) = 'abcdef', @y int = 'x'; select @x x
go
-- reconnect
create proc #p @a tinyint as select @a a
go
set ansi_warnings off; exec #p 1000
go
-- reconnect
create table #t (a tinyint null, b tinyint not null default 1)
go
set ansi_warnings off; insert #t (a) values (1000); select * from #t; insert #t (b) values (1000); update #t set a = 500; select * from #t
go

-- ## transactions 9
create table #t (id int primary key, n int); create index ix on #t (n)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
drop index ix on #t
select 'on' x
go
-- reconnect
create proc #q as select 1 a
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
drop proc #q
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
drop view zz_nosuch
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
drop table #nosuch
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
drop table if exists #nosuch
select 'on' x
go
-- reconnect
create table #t (id int primary key, n int); create index ix on #t (n)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
alter index ix on #t rebuild
select 'on' x
go
-- reconnect
create table #t (id int primary key, n int)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
create statistics st on #t (n)
select 'on' x
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
exec ('create view zz_nv as select 1 a')
select 'on' x
go
-- reconnect
create table #t (id int primary key, n int)
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
begin try drop table #t end try begin catch select error_number() n, xact_state() x end catch
select 'on' x
go
-- reconnect
create table #t (id int primary key, n int)
go
create proc #p as begin drop table #t; select 'in' y end
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
exec #p
select 'on' x
go

-- ## transactions 10
begin tran
go
declare @d datetime; set @d = 0x010203040506; select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
declare @d smalldatetime; set @d = 0x0102ffff; select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(0x010203040506 as datetime); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as int); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('99999999999' as int); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as decimal(5,2)); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as float); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as date); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as uniqueidentifier); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as money); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as bit); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(cast(replicate(cast('1' as varchar(max)), 8001) as varchar(max)) as int); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(99999 as smallint); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(1e300 as int); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(123456 as decimal(3,0)); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(99999999999 as int); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select 1/0; select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('<a>' as xml); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(1e300 as money); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('12345678901234567890' as money); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select convert(date, '2024-13-45', 126); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(-1 as tinyint); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(cast('9999-12-31' as date) as smalldatetime); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(cast('0001-01-01' as datetime2) as datetime); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(12345678 as varchar(3)); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(123.45 as char(2)); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(0x01 as date); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast(0xffffffffffffffffffff as decimal(5,2)); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select parse('x' as int); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select datefromparts(2024, 13, 1); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select dateadd(year, 99999, getdate()); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select convert(varbinary(4), '0xZZ', 1); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as time); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('2024-01-01 25:00' as datetime); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select cast('x' as hierarchyid); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select sqrt(-1); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select log(0); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select substring('abc', 1, -1); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select replicate('x', -1); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go
begin tran
go
select convert(varchar(20), getdate(), 9999); select 'next', @@error
go
select @@trancount tc; if @@trancount > 0 rollback
go

-- ## transactions 11
create table t (a int primary key, b int); insert t values (1, 1), (2, 2); create table e (a int)
go
set transaction isolation level snapshot; begin tran
go
select a from t; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select a from t where 1 = 0; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select a from t where a = 99; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select a from e; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
update t set b = b; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
update t set b = b where 1 = 0; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
delete t where a = 99; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
insert t values (9, 9); select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select count(*) from t; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
declare @i int = (select max(a) from t); select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
if exists (select 1 from t) select 1; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select a into #x from t; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select 1; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select name from sys.tables where name = 't'; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
merge t using (select 1 x) s on t.a = s.x when matched then update set b = 1; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
begin try select a from t end try begin catch select error_number(), @@trancount, xact_state() end catch; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
begin try update t set b = b end try begin catch select error_number(), @@trancount, xact_state() end catch; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select top 0 a from t; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
create table #y (a int); insert #y values (1); select a from #y; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select x.a from t x join e on e.a = x.a; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
truncate table e; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
create table n1 (a int); select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
select a from t with (readcommitted); select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot; begin tran
go
update t set b = b; select 'on'; select 'next', @@error, @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
set transaction isolation level snapshot
go
select a from t
go
select a from t where 1 = 0
go
select count(*) from t; select 'on'
go
set transaction isolation level read committed
go
set xact_abort on; begin tran
go
rollback tran nosuch
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran
go
save tran a
go
rollback tran b; select 'on'
go
select @@trancount; if @@trancount > 0 rollback
go
set xact_abort off; begin tran
go
rollback tran nosuch; select 'on', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go

-- ## transactions 12
create table t (a int primary key, b int); insert t values (1, 1), (2, 2), (3, 3), (4, 4)
go
create function fi (@x int) returns int as begin return (select sum(b) from dbo.t) end
go
create function fn (@x int) returns int with inline = off as begin return (select sum(b) from dbo.t) end
go
create function fd (@x int) returns int with inline = off as begin declare @r int; select @r = count(*) from dbo.t where a <> @x; return @r end
go
create function tf (@x int) returns table as return select sum(b) s, count(*) n from dbo.t
go
create function tm (@x int) returns @r table (s int, n int) as begin insert @r select sum(b), count(*) from dbo.t; return end
go
create view v as select a, b from t
go
begin tran; update t set b = dbo.fi(a); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = dbo.fn(a); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = (select sum(b) from t); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update v set b = dbo.fn(a); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = dbo.fn(a) output inserted.b, dbo.fn(1); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = x.s from t cross apply dbo.tf(t.a) x; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = x.s from t cross apply dbo.tm(t.a) x; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = 10 where dbo.fn(a) < 12; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = 10 where dbo.fi(a) < 12; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = 10 where (select sum(b) from t u where u.a <> t.a) < 12; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fi(t.a);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fn(t.a);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select sum(b) from t);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and dbo.fn(t.a) < 12 then update set b = 10;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and (select sum(b) from t) < 12 then update set b = 10;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select s from dbo.tm(1));; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select s from dbo.tf(1));; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (5), (6), (1)) s(a) on s.a = t.a when not matched then insert values (s.a, dbo.fn(1)) when matched then update set b = dbo.fn(1);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (5), (6)) s(a) on s.a = t.a when not matched then insert values (s.a, (select count(*) from t));; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (5), (6)) s(a) on s.a = t.a when not matched and dbo.fd(0) < 5 then insert values (s.a, 0);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (1)) s(a) on s.a = t.a when not matched by source and dbo.fd(0) > 2 then delete;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (1)) s(a) on s.a = t.a when not matched by source and (select count(*) from t) > 2 then delete;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fn(t.a) output inserted.b, dbo.fn(1);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and t.a = 1 then update set b = 100 when matched then update set b = dbo.fn(1) when not matched by source then delete;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; delete t where dbo.fd(0) > 2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; delete t where (select count(*) from t) > 2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; delete t from t cross apply dbo.tm(1) x where x.n > 2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; delete t output dbo.fd(0) where a < 3; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t select a + 10, dbo.fn(a) from t; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t select a + 10, dbo.fd(0) from t; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t select a + 10, (select count(*) from t) from t; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t select v.a, dbo.fd(0) from (values (11), (12)) v(a); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t values (11, dbo.fd(0)), (12, dbo.fd(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t values (11, (select count(*) from t)), (12, (select count(*) from t)); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t output inserted.a, dbo.fd(0) select a + 10, 0 from t; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t select a + 10, x.n from t cross apply dbo.tm(a) x; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; declare @n int; update t set @n = dbo.fn(1), b = @n; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; declare c cursor for select a from t for update of b; open c; fetch c; update t set b = dbo.fn(1) where current of c; fetch c; update t set b = dbo.fn(1) where current of c; close c; deallocate c; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go

-- ## transactions 13
create table t (a int primary key, b int); insert t values (1, 1), (2, 2), (3, 3), (4, 4)
go
create function fi (@x int) returns int as begin return (select sum(b) from dbo.t) end
go
create function fn (@x int) returns int with inline = off as begin return (select sum(b) from dbo.t) end
go
create function fd (@x int) returns int with inline = off as begin declare @r int; select @r = count(*) from dbo.t where a <> @x; return @r end
go
create function tf (@x int) returns table as return select sum(b) s, count(*) n from dbo.t
go
create function tm (@x int) returns @r table (s int, n int) as begin insert @r select sum(b), count(*) from dbo.t; return end
go
create view v as select a, b from t
go
begin tran; update t set b = dbo.fn(a) output inserted.a, inserted.b; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = 10 output inserted.a where dbo.fn(a) < 12; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; delete t output deleted.a where dbo.fd(0) > 2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t output inserted.a, inserted.b select a + 10, dbo.fd(0) from t; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t output inserted.a, inserted.b select v.a, dbo.fd(0) from (values (11), (12)) v(a); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select sum(b) from t u where u.a <> t.a);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched and (select sum(b) from t u where u.a <> t.a) < 9 then update set b = 10;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (5), (6)) s(a) on s.a = t.a when not matched then insert values (s.a, (select count(*) from t u where u.a <> s.a));; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (5), (6)) s(a) on s.a = t.a when not matched and not exists (select 1 from t u where u.a = s.a - 1 and u.a > 4) then insert values (s.a, 0);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; declare @n int; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set @n = dbo.fn(1), b = @n;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = dbo.fn(t.a) output inserted.a, inserted.b;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select sum(b) from v u where u.a <> t.a);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge v using (select a from t where a in (1, 2, 4)) s on s.a = v.a when matched then update set b = dbo.fn(v.a);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (select a, b from t where a in (1, 2, 4)) s on s.a = t.a when matched then update set b = (select max(x.s) from dbo.tm(t.a) x);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update t set b = (select sum(b) from t u where u.a <> t.a) output inserted.a, inserted.b; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; update x set b = dbo.fn(x.a) output inserted.a, inserted.b from t x join v on v.a = x.a; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; delete x output deleted.a from t x join v on v.a = x.a where dbo.fd(0) > 2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; insert t output inserted.a, inserted.b select u.a + 10, (select count(*) from t w where w.a <> u.a) from t u; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
begin tran; merge t using (values (5), (6), (7)) s(a) on s.a = t.a when not matched then insert values (s.a, dbo.fd(s.a)) output inserted.a, inserted.b;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t; rollback
go
create table t2 (a int primary key, b int); insert t2 values (1, 1), (2, 2); insert t2 select 3, 3
go
create function fc () returns int with inline = off as begin return (select count(*) from dbo.t2) end
go
alter table t2 add constraint dc default dbo.fc() for b
go
begin tran; insert t2 (a) values (5), (6); select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go
begin tran; insert t2 (a) select a + 10 from t2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go
begin tran; insert t2 (a) output inserted.a, inserted.b select a + 10 from t2; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go
begin tran; merge t2 using (values (5), (6)) s(a) on s.a = t2.a when not matched then insert (a) values (s.a);; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go
begin tran; merge t2 using (values (5), (6)) s(a) on s.a = t2.a when not matched then insert values (s.a, default) output inserted.a, inserted.b;; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go
begin tran; update t2 set b = default; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go
begin tran; update t2 set b = default output inserted.b; select string_agg(concat(a, ':', b), ' ') within group (order by a) from t2; rollback
go

-- ## transactions 14
create table t2 (a int identity primary key, n int, s varchar(9)); insert t2 (n) values (1), (2)
go
create function nx () returns int with inline = off as begin return (select max(n) + 1 from dbo.t2) end
go
create function ni () returns int as begin return (select max(n) + 1 from dbo.t2) end
go
alter table t2 add constraint dn default dbo.nx() for n
go
begin tran; insert t2 (s) values ('a'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (s) values ('a'), ('b'), ('c'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (s) select 'x' from generate_series(1, 4); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (n, s) values (default, 'a'), (default, 'b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (n, s) values (default, 'a'), (100, 'b'), (default, 'c'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 default values; insert t2 default values; select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (n, s) values (dbo.nx(), 'a'), (dbo.nx(), 'b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (n, s) values (dbo.ni(), 'a'), (dbo.ni(), 'b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (n, s) select dbo.nx(), 'x' from generate_series(1, 3); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (n, s) values ((select max(n) + 1 from t2), 'a'), ((select max(n) + 1 from t2), 'b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; insert t2 (s) output inserted.n values ('a'), ('b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
begin tran; declare @t table (n int); insert t2 (s) output inserted.n into @t values ('a'), ('b'); select string_agg(n, ',') from @t; select string_agg(n, ',') within group (order by a) from t2; rollback
go
create trigger tr on t2 after insert as select count(*) c from inserted
go
begin tran; insert t2 (s) values ('a'), ('b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go
drop trigger tr
go
alter table t2 add constraint ck check (n < 1000 or dbo.nx() > 0)
go
begin tran; insert t2 (s) values ('a'), ('b'); select string_agg(n, ',') within group (order by a) from t2; rollback
go

-- ## transactions 15
create table acct (id int primary key, bal decimal(10, 2) not null check (bal >= 0)); insert acct values (1, 100), (2, 50)
go
create proc transfer @f int, @t int, @a decimal(10, 2) as
begin
  set nocount on; set xact_abort on;
  begin try
    begin tran;
    update acct set bal = bal - @a where id = @f;
    if @@rowcount = 0 throw 50001, 'no source', 1;
    update acct set bal = bal + @a where id = @t;
    if @@rowcount = 0 throw 50002, 'no target', 1;
    commit;
    return 0;
  end try
  begin catch
    if xact_state() <> 0 rollback;
    declare @m nvarchar(2048) = error_message(), @n int = error_number(), @s int = error_state();
    if @n < 50000 set @n = 50000 + @n;
    throw @n, @m, @s;
  end catch
end
go
declare @r int; exec @r = transfer 1, 2, 30; select @r r, @@trancount t; select * from acct
go
exec transfer 1, 3, 30
go
exec transfer 1, 2, 500
go
begin tran; begin try exec transfer 1, 2, 500 end try begin catch select error_number() n, @@trancount t, xact_state() x end catch; if @@trancount > 0 rollback
select * from acct
go
-- reconnect
create table q (id int identity primary key, st tinyint not null default 0, p varchar(20)); insert q (p) values ('a'), ('b'), ('c')
go
declare @x table (id int, p varchar(20)); with n as (select top (2) * from q with (updlock, readpast, rowlock) where st = 0 order by id) update n set st = 1 output inserted.id, inserted.p into @x; select * from @x order by id; select id, st from q
go
delete top (1) from q output deleted.id where st = 1
go
;with d as (select *, row_number() over (partition by st order by id) rn from q) delete d where rn > 1; select id, st from q
go
-- reconnect
create table hist (id int, v int, act char(1)); create table src (id int primary key, v int); create table tgt (id int primary key, v int); insert src values (1, 10), (2, 20), (4, 40); insert tgt values (1, 1), (2, 20), (3, 30)
go
insert hist (id, v, act) select id, v, act from (merge tgt t using src s on t.id = s.id when matched and t.v <> s.v then update set v = s.v when not matched then insert values (s.id, s.v) when not matched by source then delete output coalesce(inserted.id, deleted.id), deleted.v, left($action, 1)) c (id, v, act) where act <> 'I'; select @@rowcount r; select * from hist order by id; select * from tgt
go
-- reconnect
create table t (id int primary key, v int)
go
set implicit_transactions on; insert t values (1, 1); select @@trancount c; rollback; select count(*) c from t; select @@trancount c; commit; set implicit_transactions off
go
begin tran a; begin tran b; insert t values (1, 1); commit tran b; select @@trancount c; rollback tran a; select count(*) n from t
go
begin tran; insert t values (1, 1); save tran s1; insert t values (2, 2); save tran s1; insert t values (3, 3); rollback tran s1; rollback tran s1; select count(*) n from t; commit; select count(*) n from t
go
-- reconnect
create table t (id int primary key, v int); insert t values (1, 1), (2, 2), (3, 3)
go
declare @id int, @v int, @s varchar(50) = ''; declare c cursor local fast_forward for select id, v from t order by id desc; open c; fetch next from c into @id, @v; while @@fetch_status = 0 begin set @s += concat(@id, ':', @v, ' '); if @id = 2 begin fetch next from c into @id, @v; continue end; fetch next from c into @id, @v end; close c; deallocate c; print @s
go
declare @sql nvarchar(max) = N'select @c = count(*) from t where v > @p', @c int; exec sp_executesql @sql, N'@p int, @c int output', @p = 1, @c = @c output; select @c c, @@rowcount r
go
select isnull(try_convert(int, 'x'), -1) a, try_cast('5' as int) b, iif(1 = 1, 'y', 'n') c, choose(2, 'a', 'b') d, concat_ws(',', 'a', null, 'b') e, string_agg(cast(id as varchar(9)), '|') within group (order by id desc) f from t
go

-- ## transactions 16
create table p (id int constraint pk_p primary key, n int, s varchar(5), v vector(3)); insert p (id, n) values (1, 1)
go
begin try alter table p add constraint q unique (nosuch) end try begin catch select error_number() end catch; select 'after'
go
begin try alter table p add constraint q default 1 for nosuch end try begin catch select error_number() end catch; select 'after'
go
begin try alter table p add constraint q default 1 for v end try begin catch select error_number() end catch; select 'after'
go
begin try exec('alter table p add constraint q unique (nosuch)') end try begin catch select error_number(), xact_state() end catch; select 'after'
go
begin tran; begin try exec('alter table p add constraint q default 1 for nosuch') end try begin catch select error_number(), xact_state() end catch; select 'after', @@trancount; rollback
go
begin try create table z (a int, unique (nosuch)) end try begin catch select error_number() end catch; select 'after'
go
begin try create table z (a int, index i (nosuch)) end try begin catch select error_number() end catch; select 'after'
go
begin tran; create table z (a int, index i (nosuch)); select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin try alter table p add x int, constraint q unique (nosuch) end try begin catch select error_number() end catch; select 'after'
go
begin tran; alter table p add x int unique, constraint pk9 primary key (n); select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; exec('alter table p add constraint pk9 primary key (n)'); select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; exec('alter table p add constraint pk9 unique (nosuch)'); select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go
declare @t table (a int, primary key (nosuch)); select 'after'
go
begin tran; alter table p add constraint fk foreign key (nosuch) references p (id); select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go

-- ## transactions 17
create table p (id int constraint pk_p primary key, n int, d int default 1); insert p values (1, 1, 1)
go
begin tran; begin try create table z (a int, primary key (nosuch)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try create table z (a int, unique (nosuch)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; create table z (a int, unique (nosuch)); select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try create table z (a int, index i (nosuch)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try create table z (a int null, primary key (a)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try create table z (a int, foreign key (nosuch) references p (id)) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try create table z (a int primary key, b int primary key) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try exec('create table z (a int, unique (nosuch))') end try begin catch select error_number(), xact_state() end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; begin try alter table p add constraint q unique (nosuch) end try begin catch select 'caught' end catch; select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
set xact_abort on; begin tran; alter table p add constraint q unique (nosuch); select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
set xact_abort on; begin tran; create table z (a int, unique (nosuch)); select 'after'
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go

-- ## transactions 18
create table p (id int constraint pk_p primary key, n int)
go
begin tran; select 'before' x; create table z (a int, index i (nosuch)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, b int, index i (a) include (nosuch)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int null, primary key (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int null primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, foreign key (nosuch) references p (id)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, foreign key (a) references nosuch (id)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, foreign key (a) references p (nosuch)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, foreign key (a) references p (n)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a varchar(5), foreign key (a) references p (id)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, a int); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, unique (a, a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int primary key clustered, b int unique clustered); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a varchar(max) primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a varchar(max), index i (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, index i (a), index i (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int constraint pk_p primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int constraint q check (a > 1), b int constraint q check (b > 1)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int check (nosuch > 1)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int default nosuch); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int default (1) default (2)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int identity identity); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a varchar(5) identity); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int identity default 1); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, b as nosuch + 1); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, b as a + 1 primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a nosuchtype); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a varchar(9000)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a decimal(50, 2)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, index i clustered (a), index j clustered (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int primary key, b int primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, b int, check (b > c)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a rowversion, b rowversion); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int identity, b int identity); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int sparse not null); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int unique (nosuch)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, b int, foreign key (a, b) references p (id)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int, index i (a, a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
begin tran; select 'before' x; create table z (a int check (a > (select 1))); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go

-- ## transactions 19
create table p (id int constraint pk_p primary key, n int, m int not null)
go
create table w (a int)
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, index i (nosuch)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, index i (nosuch)); select 'after' x
go
select 'before' x; create table #z (a int, index i (nosuch)); select 'after' x
go
select 'before' x; declare @t table (a int, index i (nosuch)); select 'after' x
go
select 'before' x; create type tz as table (a int, index i (nosuch)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int null, primary key (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int null, primary key (a)); select 'after' x
go
select 'before' x; create table #z (a int null, primary key (a)); select 'after' x
go
select 'before' x; declare @t table (a int null, primary key (a)); select 'after' x
go
select 'before' x; create type tz as table (a int null, primary key (a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, unique (a, a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, unique (a, a)); select 'after' x
go
select 'before' x; create table #z (a int, unique (a, a)); select 'after' x
go
select 'before' x; declare @t table (a int, unique (a, a)); select 'after' x
go
select 'before' x; create type tz as table (a int, unique (a, a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, primary key (a, a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, primary key (a, a)); select 'after' x
go
select 'before' x; create table #z (a int, primary key (a, a)); select 'after' x
go
select 'before' x; declare @t table (a int, primary key (a, a)); select 'after' x
go
select 'before' x; create type tz as table (a int, primary key (a, a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int primary key clustered, b int unique clustered); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int primary key clustered, b int unique clustered); select 'after' x
go
select 'before' x; create table #z (a int primary key clustered, b int unique clustered); select 'after' x
go
select 'before' x; declare @t table (a int primary key clustered, b int unique clustered); select 'after' x
go
select 'before' x; create type tz as table (a int primary key clustered, b int unique clustered); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a varchar(max) primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a varchar(max) primary key); select 'after' x
go
select 'before' x; create table #z (a varchar(max) primary key); select 'after' x
go
select 'before' x; declare @t table (a varchar(max) primary key); select 'after' x
go
select 'before' x; create type tz as table (a varchar(max) primary key); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a varchar(max), index i (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a varchar(max), index i (a)); select 'after' x
go
select 'before' x; create table #z (a varchar(max), index i (a)); select 'after' x
go
select 'before' x; declare @t table (a varchar(max), index i (a)); select 'after' x
go
select 'before' x; create type tz as table (a varchar(max), index i (a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, index i (a), index i (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, index i (a), index i (a)); select 'after' x
go
select 'before' x; create table #z (a int, index i (a), index i (a)); select 'after' x
go
select 'before' x; declare @t table (a int, index i (a), index i (a)); select 'after' x
go
select 'before' x; create type tz as table (a int, index i (a), index i (a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, b as a + 1 primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, b as a + 1 primary key); select 'after' x
go
select 'before' x; create table #z (a int, b as a + 1 primary key); select 'after' x
go
select 'before' x; declare @t table (a int, b as a + 1 primary key); select 'after' x
go
select 'before' x; create type tz as table (a int, b as a + 1 primary key); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, index i clustered (a), index j clustered (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, index i clustered (a), index j clustered (a)); select 'after' x
go
select 'before' x; create table #z (a int, index i clustered (a), index j clustered (a)); select 'after' x
go
select 'before' x; declare @t table (a int, index i clustered (a), index j clustered (a)); select 'after' x
go
select 'before' x; create type tz as table (a int, index i clustered (a), index j clustered (a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, index i (a, a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, index i (a, a)); select 'after' x
go
select 'before' x; create table #z (a int, index i (a, a)); select 'after' x
go
select 'before' x; declare @t table (a int, index i (a, a)); select 'after' x
go
select 'before' x; create type tz as table (a int, index i (a, a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, index i (a) include (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, index i (a) include (a)); select 'after' x
go
select 'before' x; create table #z (a int, index i (a) include (a)); select 'after' x
go
select 'before' x; declare @t table (a int, index i (a) include (a)); select 'after' x
go
select 'before' x; create type tz as table (a int, index i (a) include (a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int primary key clustered, index j clustered (a)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int primary key clustered, index j clustered (a)); select 'after' x
go
select 'before' x; create table #z (a int primary key clustered, index j clustered (a)); select 'after' x
go
select 'before' x; declare @t table (a int primary key clustered, index j clustered (a)); select 'after' x
go
select 'before' x; create type tz as table (a int primary key clustered, index j clustered (a)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a xml primary key); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a xml primary key); select 'after' x
go
select 'before' x; create table #z (a xml primary key); select 'after' x
go
select 'before' x; declare @t table (a xml primary key); select 'after' x
go
select 'before' x; create type tz as table (a xml primary key); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a varchar(max) unique); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a varchar(max) unique); select 'after' x
go
select 'before' x; create table #z (a varchar(max) unique); select 'after' x
go
select 'before' x; declare @t table (a varchar(max) unique); select 'after' x
go
select 'before' x; create type tz as table (a varchar(max) unique); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, b xml, index i (a) include (b)); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, b xml, index i (a) include (b)); select 'after' x
go
select 'before' x; create table #z (a int, b xml, index i (a) include (b)); select 'after' x
go
select 'before' x; declare @t table (a int, b xml, index i (a) include (b)); select 'after' x
go
select 'before' x; create type tz as table (a int, b xml, index i (a) include (b)); select 'after' x
go
begin tran; select 'before' x; if 1 = 0 create table z (a int, index i (a) where nosuch > 1); select 'after' x
go
select @@trancount, xact_state(); if @@trancount > 0 rollback
go
select 'before' x; create table w (a int, index i (a) where nosuch > 1); select 'after' x
go
select 'before' x; create table #z (a int, index i (a) where nosuch > 1); select 'after' x
go
select 'before' x; declare @t table (a int, index i (a) where nosuch > 1); select 'after' x
go
select 'before' x; create type tz as table (a int, index i (a) where nosuch > 1); select 'after' x
go
create table z (a int, foreign key (a, a) references p (id)); select 'after'
go
select 'before'; if 1 = 0 create table z (a int, b int, foreign key (a, b) references p (id)); select 'after'
go
create table z (a int, b int, foreign key (a, b) references p); select 'after'
go
create table z (a int foreign key references p (id, n)); select 'after'
go
alter table p add constraint q unique (n, n); select 'after'
go
alter table p add constraint q primary key (m, m); select 'after'
go
alter table w add constraint q unique (a, a); select 'after'
go
alter table p add constraint q foreign key (n, n) references p (id, id); select 'after'
go
alter table p add constraint q foreign key (n) references p (id, n); select 'after'
go
create index ix on p (n, n); select 'after'
go
alter table p add x int, constraint q unique (x, x); select 'after'
go
alter table p add x int constraint q unique (x, x); select 'after'
go

-- ## transactions 20
create table t (a int primary key, b int); insert t values (1, 1), (2, 2)
go
create table u (a int)
go
create function f1 (@x int) returns int as begin return @x + 1 end
go
create function f2 (@x int) returns int with schemabinding as begin return @x + 1 end
go
create function f3 (@x int) returns int with schemabinding as begin return (select count(*) from dbo.t) end
go
create function f4 (@x int) returns int as begin return (select count(*) from dbo.t) end
go
create function f5 (@x int) returns int with schemabinding as begin return dbo.f2(@x) end
go
create function f6 (@x int) returns int with schemabinding as begin return dbo.f3(@x) end
go
create function f7 (@x int) returns int with schemabinding as begin declare @t table (a int); insert @t values (1); return (select count(*) from @t) end
go
create function f8 (@x int) returns int as begin return datediff(day, getdate(), getdate()) end
go
create view v as select a, b from t
go
begin tran; update t set b = 2 output dbo.f1(1); rollback
go
begin tran; update t set b = 2 output dbo.f2(1); rollback
go
begin tran; update t set b = 2 output dbo.f3(1); rollback
go
begin tran; update t set b = 2 output dbo.f4(1); rollback
go
begin tran; update t set b = 2 output dbo.f5(1); rollback
go
begin tran; update t set b = 2 output dbo.f6(1); rollback
go
begin tran; update t set b = 2 output dbo.f7(1); rollback
go
begin tran; update t set b = 2 output dbo.f8(1); rollback
go
begin tran; delete t output dbo.f4(1); rollback
go
begin tran; delete t output deleted.a, dbo.f1(deleted.a); rollback
go
begin tran; insert t output dbo.f1(1) values (9, 9); rollback
go
begin tran; insert t output dbo.f2(inserted.a) values (9, 9); rollback
go
begin tran; merge t using (select 1 a) s on s.a = t.a when matched then delete output dbo.f1(1);; rollback
go
begin tran; merge t using (select 1 a) s on s.a = t.a when matched then delete output dbo.f2(1);; rollback
go
begin tran; update t set b = 2 output dbo.f1(1) into u; rollback
go
begin tran; update t set b = 2 output dbo.f2(1) into u; rollback
go
begin tran; update t set b = 2 output (select 1); rollback
go
begin tran; update v set b = 2 output dbo.f1(1); rollback
go
begin tran; update t set b = 2 output upper(dbo.f1(1)); rollback
go
begin tran; insert u select a from (update t set b = 2 output dbo.f1(inserted.a) a) x; rollback
go
begin tran; update t set b = 2 output inserted.a where 1 = 0 and dbo.f1(1) = 2; rollback
go
begin tran; declare @i int; if @i = 1 update t set b = 2 output dbo.f1(1); rollback
go
begin tran; delete t output dbo.nosuch(1); rollback
go
begin tran; delete t output dbo.f1(deleted.nosuch); rollback
go
begin tran; update t set nosuch = 2 output dbo.f1(1); rollback
go
create procedure p1 as update t set b = 2 output dbo.f1(1)
go
create procedure p2 as update nosuch set b = 2 output dbo.f1(1)
go
create procedure p3 as declare @t table (a int); update @t set a = 2 output dbo.f1(1)
go
select objectpropertyex(object_id('f1'), 'UserDataAccess') u, objectpropertyex(object_id('f1'), 'SystemDataAccess') s, objectpropertyex(object_id('f1'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f2'), 'UserDataAccess') u, objectpropertyex(object_id('f2'), 'SystemDataAccess') s, objectpropertyex(object_id('f2'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f3'), 'UserDataAccess') u, objectpropertyex(object_id('f3'), 'SystemDataAccess') s, objectpropertyex(object_id('f3'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f4'), 'UserDataAccess') u, objectpropertyex(object_id('f4'), 'SystemDataAccess') s, objectpropertyex(object_id('f4'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f5'), 'UserDataAccess') u, objectpropertyex(object_id('f5'), 'SystemDataAccess') s, objectpropertyex(object_id('f5'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f6'), 'UserDataAccess') u, objectpropertyex(object_id('f6'), 'SystemDataAccess') s, objectpropertyex(object_id('f6'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f7'), 'UserDataAccess') u, objectpropertyex(object_id('f7'), 'SystemDataAccess') s, objectpropertyex(object_id('f7'), 'IsDeterministic') d
go
select objectpropertyex(object_id('f8'), 'UserDataAccess') u, objectpropertyex(object_id('f8'), 'SystemDataAccess') s, objectpropertyex(object_id('f8'), 'IsDeterministic') d
go

-- ## transactions 21
create table t (a int); create index ix on t (a); create statistics st on t (a)
go
begin tran; update statistics t (nosuch); print @@trancount; if @@trancount > 0 rollback
go
begin tran; update statistics t with nosuch; print @@trancount; if @@trancount > 0 rollback
go
if @@trancount > 0 rollback
begin tran; update statistics nosuch; print @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try update statistics t (nosuch) end try begin catch print concat(error_number(), xact_state()) end catch; if @@trancount > 0 rollback
go
begin tran; create statistics st on t (a); print @@trancount; if @@trancount > 0 rollback
go
if @@trancount > 0 rollback
begin tran; drop statistics t.nosuch; print @@trancount; if @@trancount > 0 rollback
go
if @@trancount > 0 rollback
begin tran; create statistics s2 on t (nosuch); print @@trancount; if @@trancount > 0 rollback
go
if @@trancount > 0 rollback
begin tran; update statistics t (ix, nosuch); print @@trancount; if @@trancount > 0 rollback
go

-- ## transactions 22
set nocount on
go
begin tran; select cast($1234.5 as varchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast($1234.5 as varchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast($1234.5 as nvarchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast($1234.5 as nvarchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(char(2), $1234.5, 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((convert(char(2), $1234.5, 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast(1234.5 as smallmoney) as varchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast(1234.5 as smallmoney) as varchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as money) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as money)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as smallmoney) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as smallmoney)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('99999999999999999999' as money) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('99999999999999999999' as money)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('9999999999' as smallmoney) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('9999999999' as smallmoney)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('99999999999' as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('99999999999' as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as bigint) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as bigint)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('999' as tinyint) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('999' as tinyint)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('99999' as smallint) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('99999' as smallint)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('2' as bit) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('2' as bit)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as bit) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as bit)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as decimal(9,2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as decimal(9,2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('99999999999' as decimal(9,2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('99999999999' as decimal(9,2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as float) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as float)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('1e999' as float) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('1e999' as float)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as real) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as real)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('1e99' as real) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('1e99' as real)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as datetime) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as datetime)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('2020-13-45' as datetime) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('2020-13-45' as datetime)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('1600-01-01' as datetime) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('1600-01-01' as datetime)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as smalldatetime) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as smalldatetime)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('1800-01-01' as smalldatetime) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('1800-01-01' as smalldatetime)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as date) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as date)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('2020-02-30' as date) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('2020-02-30' as date)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as time) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as time)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as datetime2) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as datetime2)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as datetimeoffset) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as datetimeoffset)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as uniqueidentifier) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as uniqueidentifier)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as xml) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as xml)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('<a>' as xml) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('<a>' as xml)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as hierarchyid) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as hierarchyid)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(0x12 as hierarchyid) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(0x12 as hierarchyid)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(12345 as varchar(2)) + 1 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(12345 as varchar(2)) + 1) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast(12345 as bigint) as varchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast(12345 as bigint) as varchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(12345.6 as varchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(12345.6 as varchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(1234.5e0 as varchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(1234.5e0 as varchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(12345 as nvarchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(12345 as nvarchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; select cast(getdate() as nvarchar(2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(getdate() as nvarchar(2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast('2020-01-01' as date) as datetime) + 9999999 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast('2020-01-01' as date) as datetime) + 9999999) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(300 as tinyint) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(300 as tinyint)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(1e30 as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(1e30 as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(1e30 as decimal(9,2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(1e30 as decimal(9,2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(1e300 as real) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(1e300 as real)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(123456 as decimal(4,2)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(123456 as decimal(4,2))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast(1e18 as float) as money) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast(1e18 as float) as money)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast(1e9 as money) as smallmoney) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast(1e9 as money) as smallmoney)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select 2147483647 + 1 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((2147483647 + 1) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(9223372036854775807 as bigint) + 1 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(9223372036854775807 as bigint) + 1) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(255 as tinyint) + cast(1 as tinyint) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(255 as tinyint) + cast(1 as tinyint)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select 1 / 0 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((1 / 0) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select 1 % 0 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((1 % 0) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select 1.0 / 0 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((1.0 / 0) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select 1e0 / 0 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((1e0 / 0) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select $1 / 0 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast(($1 / 0) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select sqrt(-1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((sqrt(-1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select log(0) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((log(0)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select acos(2) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((acos(2)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select power(10, 100) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((power(10, 100)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select power(10e0, 400) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((power(10e0, 400)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select exp(1000) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((exp(1000)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select dateadd(year, 99999, getdate()) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((dateadd(year, 99999, getdate())) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select dateadd(day, 99999999, cast('2020-01-01' as date)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((dateadd(day, 99999999, cast('2020-01-01' as date))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datediff(millisecond, '1900-01-01', '2020-01-01') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((datediff(millisecond, '1900-01-01', '2020-01-01')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datediff(second, '1900-01-01', '2020-01-01') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((datediff(second, '1900-01-01', '2020-01-01')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datefromparts(2020, 13, 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((datefromparts(2020, 13, 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select timefromparts(25, 0, 0, 0, 0) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((timefromparts(25, 0, 0, 0, 0)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select eomonth('x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((eomonth('x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select substring('abc', 1, -1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((substring('abc', 1, -1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select left('abc', -1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((left('abc', -1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select right('abc', -1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((right('abc', -1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select replicate('a', -1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((replicate('a', -1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select stuff('abc', 1, -1, 'x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((stuff('abc', 1, -1, 'x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select space(-1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((space(-1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select char(300) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((char(300)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select nchar(99999) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((nchar(99999)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(varbinary(9), 'xyz', 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((convert(varbinary(9), 'xyz', 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(varbinary(9), '0xA', 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((convert(varbinary(9), '0xA', 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(datetime, 'x', 101) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((convert(datetime, 'x', 101)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(datetime, '31/12/2020', 101) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((convert(datetime, '31/12/2020', 101)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(varchar(9), getdate(), 999) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((convert(varchar(9), getdate(), 999)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select parse('x' as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((parse('x' as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select parse('x' as date using 'xx-xx') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((parse('x' as date using 'xx-xx')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select format(getdate(), 'd', 'xx-zz-qq') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((format(getdate(), 'd', 'xx-zz-qq')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_value('{', '$.a') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((json_value('{', '$.a')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_value('{"a":1}', 'strict $.b') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((json_value('{"a":1}', 'strict $.b')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_value('{"a":1}', 'a') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((json_value('{"a":1}', 'a')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_query('{', '$.a') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((json_query('{', '$.a')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_modify('{', '$.a', 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((json_modify('{', '$.a', 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select isjson('{', 'x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((isjson('{', 'x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('{' as json) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('{' as json)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select try_cast('x' as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((try_cast('x' as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('[1,2]' as vector(3)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('[1,2]' as vector(3))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('x' as vector(3)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast('x' as vector(3))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3))) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((vector_distance('cosine', cast('[1,2]' as vector(2)), cast('[1,2,3]' as vector(3)))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geography::Parse('x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((geography::Parse('x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geometry::STGeomFromText('x', 0) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((geometry::STGeomFromText('x', 0)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast('a' as sql_variant) as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast('a' as sql_variant) as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast(1 as sql_variant) as varchar(9)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(cast(1 as sql_variant) as varchar(9))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select 1 union all select 2) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast(((select 1 union all select 2)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select hashbytes('md99', 'a') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((hashbytes('md99', 'a')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select decompress(0x1234) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((decompress(0x1234)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select string_escape('a', 'xml') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((string_escape('a', 'xml')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select string_escape('a', 'json') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((string_escape('a', 'json')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select switchoffset(getdate(), '+99:00') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((switchoffset(getdate(), '+99:00')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select todatetimeoffset(getdate(), '+99:00') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((todatetimeoffset(getdate(), '+99:00')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select getdate() at time zone 'nope' x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((getdate() at time zone 'nope') as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select checksum(cast('<a/>' as xml)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((checksum(cast('<a/>' as xml))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select ident_current('nope') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((ident_current('nope')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select error_message() x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((error_message()) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select choose(9, 1, 2) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((choose(9, 1, 2)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select generate_series(1, 2) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((generate_series(1, 2)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select bit_count('a') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((bit_count('a')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select left_shift(1, 99) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((left_shift(1, 99)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select get_bit(1, 99) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((get_bit(1, 99)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_replace('a', '(', 'b') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((regexp_replace('a', '(', 'b')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_count('a', '[') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((regexp_count('a', '[')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select unistr('\zzzz') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((unistr('\zzzz')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select base64_decode('!!') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((base64_decode('!!')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select date_bucket(day, 0, getdate()) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((date_bucket(day, 0, getdate())) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select date_bucket(day, 1, cast('0001-01-01' as date), cast('9999-12-31' as date)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((date_bucket(day, 1, cast('0001-01-01' as date), cast('9999-12-31' as date))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select greatest(1, 'x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((greatest(1, 'x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select least('x', 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((least('x', 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select nullif('x', 1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((nullif('x', 1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select isnull(cast(null as int), 'x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((isnull(cast(null as int), 'x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select coalesce(cast(null as int), 'x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((coalesce(cast(null as int), 'x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select iif(1 = 'x', 1, 2) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((iif(1 = 'x', 1, 2)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select concat(cast(null as int), 1 / 0) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((concat(cast(null as int), 1 / 0)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select trim('' from 'abc') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((trim('' from 'abc')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select translate('abc', 'ab', 'x') x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((translate('abc', 'ab', 'x')) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select str(1, -1) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((str(1, -1)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select round(1.5, 99) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((round(1.5, 99)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(1.5 as decimal(38, 38)) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(1.5 as decimal(38, 38))) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(99999999999999999999999999999999999999 as decimal(38, 0)) * 10 x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(99999999999999999999999999999999999999 as decimal(38, 0)) * 10) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(N'😀' as varchar(9)) + cast('x' as int) x; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try declare @v sql_variant; select @v = cast((cast(N'😀' as varchar(9)) + cast('x' as int)) as varchar(40)); select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go

-- ## transactions 23
set nocount on
go
create table #t (m money, s varchar(20), l varchar(20), nl nvarchar(20), vj varchar(20), vk varchar(20), bad varchar(20), p varchar(20), ok varchar(20), ls varchar(20), us varchar(20), i0 int, i1 int, x varchar(20), xs varchar(40), d datetime); insert #t values (1234.5, 'x', '9999999999', N'9999999999', '[1,2]', '[1,2,3]', '[1,"a"]', '(', '{"a":1}', '', '\zzz', 0, 1, '<a>', '<a>q</a>', '2020-01-01')
go
begin tran; select cast(m as varchar(2)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(m as varchar(2)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as money) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as money) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(l as smallmoney) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(l as smallmoney) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(nl as smallmoney) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(nl as smallmoney) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(vj as vector(3)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(vj as vector(3)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as vector(3)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as vector(3)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(bad as vector(2)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(bad as vector(2)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select vector_distance('cosine', cast(vj as vector(2)), cast(vk as vector(3))) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select vector_distance('cosine', cast(vj as vector(2)), cast(vk as vector(3))) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select vector_distance('nope', cast(vj as vector(2)), cast(vj as vector(2))) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select vector_distance(s, cast(vj as vector(2)), cast(vj as vector(2))) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select vector_distance(s, cast(vj as vector(2)), cast(vj as vector(2))) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select vector_norm(cast(vj as vector(2)), s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select vector_norm(cast(vj as vector(2)), s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select vector_normalize(cast(vj as vector(2)), s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select vector_normalize(cast(vj as vector(2)), s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select string_escape(s, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select string_escape(s, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_replace(s, p, 'b') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_replace(s, p, 'b') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_replace(s, 'a', 'b', 0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_replace(s, 'a', 'b', 0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_replace(s, 'a', 'b', 1, -1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_replace(s, 'a', 'b', 1, -1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_replace(s, 'a', 'b', 1, 0, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_replace(s, 'a', 'b', 1, 0, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_count(s, p) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_count(s, p) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_count(s, 'a', 1, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_count(s, 'a', 1, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_count(s, 'a', 0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_count(s, 'a', 0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_instr(s, p) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_instr(s, p) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_instr(s, 'a', 1, 1, 9) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_instr(s, 'a', 1, 1, 9) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_instr(s, 'a', 0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_instr(s, 'a', 0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_substr(s, p) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_substr(s, p) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select regexp_substr(s, 'a', 1, 1, 'i', 9) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select regexp_substr(s, 'a', 1, 1, 'i', 9) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select iif(regexp_like(s, p), 1, 2) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select iif(regexp_like(s, p), 1, 2) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select iif(regexp_like(s, 'a', s), 1, 2) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select iif(regexp_like(s, 'a', s), 1, 2) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from regexp_matches(s, p)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from regexp_matches(s, p)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from regexp_split_to_table(s, p)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from regexp_split_to_table(s, p)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from openjson(s)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from openjson(s)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from openjson(ok, s)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from openjson(ok, s)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from openjson(ok, 'strict $.zz')) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from openjson(ok, 'strict $.zz')) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from string_split(s, ls)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from string_split(s, ls)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select count(*) from generate_series(1, 5, i0)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select count(*) from generate_series(1, 5, i0)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_value(s, '$.a') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_value(s, '$.a') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_value(ok, 'strict $.zz') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_value(ok, 'strict $.zz') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_value(ok, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_value(ok, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_query(ok, 'strict $.a') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_query(ok, 'strict $.a') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_modify(s, '$.a', 1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_modify(s, '$.a', 1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_modify(ok, 'strict $.zz', 1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_modify(ok, 'strict $.zz', 1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_modify(ok, s, 1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_modify(ok, s, 1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_path_exists(s, '$.a') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_path_exists(s, '$.a') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_path_exists(ok, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_path_exists(ok, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select isjson(s, 'value') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select isjson(s, 'value') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as json) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as json) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select unistr(us) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select unistr(us) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select unistr('a', ls) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select unistr('a', ls) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select base64_decode(s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select base64_decode(s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select base64_encode(cast(s as varbinary(9)), i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select base64_encode(cast(s as varbinary(9)), i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select decompress(cast(s as varbinary(9))) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select decompress(cast(s as varbinary(9))) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as hierarchyid) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as hierarchyid) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select hierarchyid::Parse(s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select hierarchyid::Parse(s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(cast(s as varbinary(9)) as hierarchyid) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(cast(s as varbinary(9)) as hierarchyid) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geography::Parse(s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select geography::Parse(s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geometry::Parse(s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select geometry::Parse(s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geography::Point(99, i0, 4326) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select geography::Point(99, i0, 4326) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geography::Point(1, 1, i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select geography::Point(1, 1, i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geometry::STGeomFromText(s, 0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select geometry::STGeomFromText(s, 0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select geometry::Parse('POINT(1 1)').STPointN(i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select geometry::Parse('POINT(1 1)').STPointN(i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(x as xml) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(x as xml) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(xs as xml).value('/a[1]', 'int') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(xs as xml).value('/a[1]', 'int') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(xs as xml).value('(/a/b)[1]', 'date') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(xs as xml).value('(/a/b)[1]', 'date') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(xs as xml).query('xs:int("q")') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(xs as xml).query('xs:int("q")') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select hashbytes(s, 'a') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select hashbytes(s, 'a') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select date_bucket(day, i0, getdate()) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select date_bucket(day, i0, getdate()) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select date_bucket(day, -1, getdate()) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select date_bucket(day, -1, getdate()) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select switchoffset(sysdatetimeoffset(), s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select switchoffset(sysdatetimeoffset(), s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select todatetimeoffset(getdate(), s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select todatetimeoffset(getdate(), s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select getdate() at time zone s x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select getdate() at time zone s x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select format(1.5, 'C', s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select format(1.5, 'C', s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select format(getdate(), 'd', s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select format(getdate(), 'd', s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select parse(s as int) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select parse(s as int) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select parse(s as int using 'en-US') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select parse(s as int using 'en-US') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select parse(ok as date) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select parse(ok as date) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(varbinary(9), s, 1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select convert(varbinary(9), s, 1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(varbinary(9), s, 2) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select convert(varbinary(9), s, 2) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select convert(varchar(9), getdate(), i0 + 999) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select convert(varchar(9), getdate(), i0 + 999) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datefromparts(2020, 13, i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select datefromparts(2020, 13, i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datetimefromparts(2020, 1, 1, 25, 0, i0, 0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select datetimefromparts(2020, 1, 1, 25, 0, i0, 0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select smalldatetimefromparts(1800, 1, 1, 0, i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select smalldatetimefromparts(1800, 1, 1, 0, i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datetime2fromparts(2020, 1, 1, 0, 0, i0, 5, 0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select datetime2fromparts(2020, 1, 1, 0, 0, i0, 5, 0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select dateadd(day, 2147483647, d) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select dateadd(day, 2147483647, d) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select datediff(nanosecond, '1900-01-01', d) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select datediff(nanosecond, '1900-01-01', d) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select eomonth(d, 999999) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select eomonth(d, 999999) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select char(i0 - 5) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select char(i0 - 5) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select substring(s, 1, i0 - 5) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select substring(s, 1, i0 - 5) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select left(s, i0 - 5) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select left(s, i0 - 5) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select stuff(s, 1, i0 - 5, 'x') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select stuff(s, 1, i0 - 5, 'x') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; select power(i0 + 10, 100) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select power(i0 + 10, 100) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select sqrt(i0 - 1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select sqrt(i0 - 1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select log(i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select log(i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select exp(i0 + 1000) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select exp(i0 + 1000) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select 1 / i0 x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select 1 / i0 x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select i1 + 2147483647 x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select i1 + 2147483647 x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(i1 + 300 as tinyint) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(i1 + 300 as tinyint) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(d as smalldatetime) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(d as smalldatetime) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as datetime2) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as datetime2) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as uniqueidentifier) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as uniqueidentifier) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast(s as decimal(9, 2)) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast(s as decimal(9, 2)) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select cast('1e' + s as float) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select cast('1e' + s as float) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select (select i1 union all select i0) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select (select i1 union all select i0) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select left_shift(i1, 99) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select left_shift(i1, 99) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select get_bit(i1, 99) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select get_bit(i1, 99) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select set_bit(i1, 99) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select set_bit(i1, 99) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select bit_count(i1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select bit_count(i1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select translate(s, 'ab', s + 'xx') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select translate(s, 'ab', s + 'xx') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select trim(both ls from s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select trim(both ls from s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select str(i1, -1) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select str(i1, -1) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select round(i1, 99) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select round(i1, 99) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select encryptbykey(key_guid(s), 'a') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select encryptbykey(key_guid(s), 'a') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select decryptbypassphrase(s, 0x12) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select decryptbypassphrase(s, 0x12) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select encryptbypassphrase(s, 'a') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select encryptbypassphrase(s, 'a') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select sys.fn_varbintohexstr(cast(s as varbinary(9))) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select sys.fn_varbintohexstr(cast(s as varbinary(9))) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select objectproperty(i0, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select objectproperty(i0, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select databasepropertyex(s, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select databasepropertyex(s, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select edit_distance(s, 'b') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select edit_distance(s, 'b') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select jaro_winkler_similarity(s, 'b') x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select jaro_winkler_similarity(s, 'b') x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select product(i1) over () x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select product(i1) over () x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_array(1, 2, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_array(1, 2, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_object('a':s, 'a':s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_object('a':s, 'a':s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select json_contains(cast(ok as json), 1, s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select json_contains(cast(ok as json), 1, s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go
begin tran; select checksum(s) x from #t; select 'after', @@trancount
go
select @@trancount; if @@trancount > 0 rollback
go
begin tran; begin try select checksum(s) x from #t; select 'fine' end try begin catch select error_number(), xact_state() end catch; if @@trancount > 0 rollback
go

-- ## transactions 24
create table t(a int identity)
go
set xact_abort on
begin tran
begin try select 1/0 end try
begin catch
 dbcc checkident('t', noreseed)
 select 'ran', xact_state()
end catch
go
if @@trancount > 0 rollback
go

-- ## transactions 25
create table tr0(id int primary key, a int, b as a + 1 persisted)
go
set ansi_nulls off
go
exec('insert tr0(id,a) values(24,2)')
select @@error
go
if @@trancount > 0 rollback
go
set ansi_nulls on
go
select id from tr0
go
-- reconnect
create table tr1(id int primary key, a int, b as a + 1 persisted)
go
create procedure pr1 as delete tr1 where id = 99
go
set ansi_nulls off
go
exec pr1
select @@error
go
exec('insert tr1(id,a) values(24,2)')
select @@error
go
if @@trancount > 0 rollback
go
set ansi_nulls on
go
select id from tr1
go
-- reconnect
create table tr2(id int primary key, a int, b as a + 1 persisted)
go
create procedure pr2 as delete tr2 where id = 99
go
set ansi_nulls off
go
exec pr2
go
exec pr2
go
exec('insert tr2(id,a) values(24,2)')
select @@error
go
exec('insert tr2(id,a) values(24,2)')
select @@error
go
if @@trancount > 0 rollback
go
set ansi_nulls on
go
select id from tr2
go
-- reconnect
create table tr3(id int primary key, a int, b as a + 1 persisted)
go
create procedure pr3 as delete tr3 where id = 99
go
set ansi_nulls off
go
exec pr3
go
insert tr3(id,a) values(24,2)
select @@error
go
if @@trancount > 0 rollback
go
set ansi_nulls on
go
select id from tr3
go
-- reconnect
create table tr4(id int primary key, a int, b as a + 1 persisted)
go
create procedure pr4 as delete tr4 where id = 99
go
set ansi_nulls off
exec pr4
insert tr4(id,a) values(24,2)
select @@error
go
if @@trancount > 0 rollback
go
set ansi_nulls on
go
select id from tr4
go
-- reconnect
create table tr5(id int primary key, a int, b as a + 1 persisted)
go
create procedure pr5 as delete tr5 where id = 99
go
set quoted_identifier off
go
exec pr5
go
insert tr5(id,a) values(24,2)
select @@error
go
if @@trancount > 0 rollback
go
set ansi_nulls on
go
select id from tr5
go

-- ## transactions 26
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
select 1 a into z
delete @tv
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
select 1 a into z
insert @tv values(1)
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
select a into z from t
delete @tv
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
select 1 a into z
select 'x'
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
insert t values(2)
delete @tv
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
update t set a = 2
delete @tv
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
delete t
insert @tv values(1)
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
create table z(a int)
insert @tv values(1)
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
insert t values(1)
go
set xact_abort on
begin tran
declare @tv table(a int)
begin try select 1/0 end try
begin catch
truncate table t
insert @tv values(1)
select object_id('z'), (select count(*) from t), (select max(a) from t)
end catch
select 'after'
go
if @@trancount > 0 rollback
go

-- ## transactions 27
create table t(a int)
go
create table d(a int)
go
begin tran
alter database current collate Latin1_General_CI_AS
drop table d
select object_id('d') - object_id('d'), @@trancount
go
if @@trancount > 0 rollback
go
-- reconnect
create table t(a int)
go
declare @v int = 0
begin tran
alter database current collate Latin1_General_CI_AS
set @v = 5
select @v
go
if @@trancount > 0 rollback
go

-- ## transactions 28
create table t (a int, b int)
go
create function cnt () returns int as begin return (select count(*) from dbo.t) end
go
create function cntw () returns int with inline = off as begin return (select count(*) from dbo.t) end
go
create function pl (@x int) returns int as begin return @x + 1 end
go
create function bp (@x int) returns int with schemabinding as begin return @x + 1 end
go
create synonym syn for dbo.cntw
go
begin tran; insert t values (1, dbo.cnt() + dbo.cntw()), (2, dbo.cnt() + dbo.cntw()), (3, dbo.cnt() + dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (2, dbo.cntw()), (3, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (2, dbo.cnt()), (3, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.cntw(), 1), (2, dbo.cnt()), (3, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, (select count(*) from t)), (2, dbo.cntw()), (3, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, (select 7)), (2, dbo.cntw()), (3, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.pl(1), dbo.cntw()), (2, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.bp(1), dbo.cntw()), (2, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (abs(-1), dbo.cntw()), (len('ab'), dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, 0), (2, 100 / dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, 0), (2, dbo.cntw() * 2), (3, isnull(dbo.cntw(), 0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t (a) values (dbo.cntw()), (dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t (a, b) values (1, default), (2, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t output inserted.a, inserted.b values (1, dbo.cntw()), (2, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; declare @o table (a int, b int); insert t output inserted.a, inserted.b into @o values (1, dbo.cntw()), (2, dbo.cntw()); select * from @o; select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert top (2) t values (1, dbo.cntw()), (2, dbo.cntw()), (3, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t select * from (values (1, dbo.cntw()), (2, dbo.cntw())) v(a, b); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (2, case when dbo.cntw() = 1 then 50 else 60 end); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; declare @v int = 3; insert t values (@v, dbo.cntw()), (@v + 1, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.bp(dbo.cntw())), (2, dbo.bp(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go

-- ## transactions 29
create table t (a int, b int)
go
create function innerf () returns int with inline = off as begin return 5 end
go
create function outerf () returns int with inline = off as begin return dbo.innerf() end
go
begin tran; insert t values (1, dbo.outerf()), (2, dbo.outerf()); select string_agg(b, ',') within group (order by a) from t; rollback
go
alter function innerf () returns int with inline = off as begin return (select count(*) from dbo.t) end
go
begin tran; insert t values (1, dbo.outerf()), (2, dbo.outerf()); select string_agg(b, ',') within group (order by a) from t; rollback
go
alter function outerf () returns int with inline = off as begin return 7 end
go
begin tran; insert t values (1, dbo.outerf()), (2, dbo.outerf()); select string_agg(b, ',') within group (order by a) from t; rollback
go

-- ## transactions 30
create table t (a int, b int)
go
create table p (a int primary key, b int)
go
create function cntw () returns int with inline = off as begin return (select count(*) from dbo.t) + (select count(*) from dbo.p) end
go
create function pl (@x int) returns int as begin return @x + 1 end
go
create function pb (@x int) returns int with schemabinding as begin return @x + 1 end
go
create function pv (@x int) returns int as begin declare @r int = @x; return @r end
go
create function pi (@x int) returns int as begin if @x > 1 return 1; return 0 end
go
begin tran; insert t values (1, dbo.cntw() + dbo.pl(0)), (2, dbo.cntw() + dbo.pl(0)), (3, dbo.cntw() + dbo.pl(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pl(dbo.cntw())), (2, dbo.pl(dbo.cntw())), (3, dbo.pl(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.pl(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pl(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pl(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw() + dbo.pb(0)), (2, dbo.cntw() + dbo.pb(0)), (3, dbo.cntw() + dbo.pb(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pb(dbo.cntw())), (2, dbo.pb(dbo.cntw())), (3, dbo.pb(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.pb(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pb(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pb(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw() + dbo.pv(0)), (2, dbo.cntw() + dbo.pv(0)), (3, dbo.cntw() + dbo.pv(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pv(dbo.cntw())), (2, dbo.pv(dbo.cntw())), (3, dbo.pv(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.pv(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pv(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pv(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw() + dbo.pi(0)), (2, dbo.cntw() + dbo.pi(0)), (3, dbo.cntw() + dbo.pi(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pi(dbo.cntw())), (2, dbo.pi(dbo.cntw())), (3, dbo.pi(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (dbo.pi(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pi(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert t values (1, dbo.pi(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from t; rollback
go
begin tran; insert p values (1, dbo.cntw() + dbo.pl(0)), (2, dbo.cntw() + dbo.pl(0)), (3, dbo.cntw() + dbo.pl(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pl(dbo.cntw())), (2, dbo.pl(dbo.cntw())), (3, dbo.pl(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (dbo.pl(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pl(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pl(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw() + dbo.pb(0)), (2, dbo.cntw() + dbo.pb(0)), (3, dbo.cntw() + dbo.pb(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pb(dbo.cntw())), (2, dbo.pb(dbo.cntw())), (3, dbo.pb(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (dbo.pb(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pb(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pb(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw() + dbo.pv(0)), (2, dbo.cntw() + dbo.pv(0)), (3, dbo.cntw() + dbo.pv(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pv(dbo.cntw())), (2, dbo.pv(dbo.cntw())), (3, dbo.pv(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (dbo.pv(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pv(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pv(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw() + dbo.pi(0)), (2, dbo.cntw() + dbo.pi(0)), (3, dbo.cntw() + dbo.pi(0)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pi(dbo.cntw())), (2, dbo.pi(dbo.cntw())), (3, dbo.pi(dbo.cntw())); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (dbo.pi(1), dbo.cntw()), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.cntw()), (5, dbo.cntw()), (6, dbo.pi(3)); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go
begin tran; insert p values (1, dbo.pi(3)), (5, dbo.cntw()), (6, dbo.cntw()); select string_agg(concat(a, ':', b), ' ') within group (order by a, b) from p; rollback
go

-- ## transactions 31
create procedure q @a int as select @a a
go
exec q 1 with recompile
go
begin tran; exec q 1, 2; select 'after'
go
select @@trancount; if @@trancount > 0 rollback
go

-- ## transactions 32
create table t (id int not null, acc int, amt int, tot int, rn int, constraint pk primary key clustered (acc, id)); insert t (id, acc, amt) select value, value % 3, value * 10 from generate_series(12, 1, -1); create table h (id int, amt int, tot int); insert h (id, amt) select value, value from generate_series(6, 1, -1); create table p (id int primary key, amt int, tot int); insert p (id, amt) values (3, 30), (1, 10), (2, 20)
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = @r + amt, tot = @r; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set tot = @r, @r = @r + amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0, @a int = -1; update t set @r = tot = case when acc = @a then @r + amt else amt end, @a = acc; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0, @a int; update t set @a = acc, @r = tot = case when acc = @a then @r + amt else amt end; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0, @n int = 0, @a int = -1; update t set @n = rn = case when @a = acc then @n + 1 else 1 end, @a = acc; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt from t with (index(1), tablockx) option (maxdop 1); select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt where acc = 1; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt where id > 4; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r += amt, tot = @r; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set tot = @r, rn = @r + 1, @r += amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = @r + amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int; update t set @r = id; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int; update t set @r = id, tot = id where acc = 9; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 5; update top (3) t set @r = tot = @r + amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update x set @r = tot = @r + amt from t x join p on p.id = x.id; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; with c as (select top 100 percent * from t order by id) update c set @r = tot = @r + amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; with c as (select *, row_number() over (order by id) k from t) update c set @r = tot = @r + k; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; with c as (select top (4) * from t order by id desc) update c set @r = tot = @r + amt; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt output inserted.tot, @r; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt output deleted.tot, inserted.tot where acc = 0; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r varchar(max) = ''; update t set @r = @r + cast(id as varchar(9)) + ','; select @r; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; delete t where id < 3; update t set @r = tot = isnull(@r, 0) + 1; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int; update t set @r = tot = isnull(@r, 0) + 1; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set tot = (select @r), @r = @r + 1; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0, @q int = 0; update t set @r = @q + 1, @q = @r + 1, tot = @q; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = amt, tot = @r * 2; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set id = id + 100, @r = tot = @r + id; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r decimal(9,2) = 0; update t set @r = tot = @r + amt / 3.0; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r tinyint = 0; update t set @r = tot = @r + amt * 10; select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt where acc in (0, 2); select @r; select string_agg(concat(acc, '-', id, ':', tot, '/', rn), ' ') within group (order by acc, id) from t; rollback
go
begin tran; declare @r int = 0; update h set @r = tot = @r + amt; select @r, @@rowcount; select id, tot from h order by id; rollback
go
begin tran; declare @r int = 0; update h set @r = tot = @r + amt where id <> 3; select @r, @@rowcount; select id, tot from h order by id; rollback
go
begin tran; declare @r int = 0; update p set @r = tot = @r + amt; select @r, @@rowcount; select id, tot from p order by id; rollback
go
begin tran; declare @r int = 0; update p set @r = tot = @r + amt where id in (3, 1); select @r, @@rowcount; select id, tot from p order by id; rollback
go
create trigger tr on p after update as select id, tot from inserted order by id
go
begin tran; declare @r int = 0; update p set @r = tot = @r + amt; select @r; rollback
go
drop trigger tr
go
declare @v table (id int primary key, a int, b int); insert @v (id, a) values (2, 5), (1, 7), (3, 1); declare @r int = 0; update @v set @r = b = @r + a; select * from @v order by id
go
create table #q (id int identity primary key, a int, b int); insert #q (a) values (1), (2), (3); declare @r int = 0; update #q set @r = b = @r + a; select * from #q order by id; drop table #q
go
create nonclustered index ix on t (amt)
go
begin tran; declare @r int = 0; update t set @r = tot = @r + amt where amt > 60; select @r; select id, tot from t where tot is not null order by tot; rollback
go

-- ## transactions 33
create table #i (a int, b varchar(9)); declare @tv table (a int, b varchar(9))
begin tran
begin try
select convert(int, 'x')
begin try print 'n' end try begin catch insert #i exec ('select 1, ''x''') end catch
end try begin catch print concat('c ', error_number()) end catch
if @@trancount > 0 rollback
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec ('select 1, ''x''; throw 50009, ''ie'', 1')
print 'on'
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec ('print ''in''; select 1, ''x''; print ''in2''')
print 'on'
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec ('print ''in''; select 1, ''x'' where 1 = 0; print ''in2''')
print 'on'
go
-- reconnect
begin tran; begin try select convert(int, 'x') end try begin catch end catch
declare @tv table (a int, b varchar(9)); insert @tv exec ('select 1, ''x'''); select * from @tv
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec ('print ''in''; select 1')
print 'on'
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec ('print ''in'' select 1 frm')
print 'on'
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec #nosuch
print 'on'
go
-- reconnect
create table #i (a int, b varchar(9))
go
create proc #p as begin print 'in'; insert #i values (1, 'a'); select 1, 'x'; print 'in2' end
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec #p
print 'on'
go
-- reconnect
create table #i (a int check (a < 5), b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
insert #i exec ('select 7, ''x''')
print 'on'
go

-- ## transactions 34
create table t (n int)
go
create function ft () returns int as begin return @@trancount end
go
create function ft2 () returns int with inline = off as begin return dbo.ft() end
go
create function mt () returns @r table (n int) as begin insert @r select @@trancount return end
go
insert t (n) select dbo.ft(); select max(n) from t; if @@trancount > 0 rollback; truncate table t
go
insert t (n) values (dbo.ft()); select max(n) from t; if @@trancount > 0 rollback; truncate table t
go
insert t (n) select n from dbo.mt(); select max(n) from t; if @@trancount > 0 rollback; truncate table t
go
begin tran; insert t (n) select dbo.ft(); select max(n) from t; if @@trancount > 0 rollback; truncate table t
go
insert t (n) values (0); update t set n = dbo.ft2(); select max(n) from t; if @@trancount > 0 rollback; truncate table t
go
declare @n int = dbo.ft(); insert t (n) values (@n); select max(n) from t; if @@trancount > 0 rollback; truncate table t
go
create table g (a int primary key with (ignore_dup_key = on))
go
insert g select a from (select 1 a, max(v) m from (values (1), (null)) x (v) union all select 1, sum(v) from (values (1), (null)) x (v)) y
go
insert g select max(v) from (values (1), (null)) x(v)
go

-- ## transactions 35
create table t (id int primary key, a int, b int); insert t (id, a) values (1, 70), (2, 70), (3, 19), (4, 5)
go
declare @r int = 0; begin tran; update top (2) t set @r += a; select @r, @@rowcount; rollback
go
declare @r int = 0; begin tran; update top (2) t set @r = b = @r + a from t; select @r; select id, b from t order by id; rollback
go
declare @r int = 0; begin tran; update top (2) t set @r += a where id > 1; select @r; rollback
go
declare @r int = 0; begin tran; update top (50) percent t set @r += a; select @r; rollback
go
declare @r int = 0, @k int = 3; begin tran; update top (@k) t set @r += a; select @r; rollback
go
set rowcount 2; declare @r int = 0; begin tran; update t set @r += a; select @r; rollback; set rowcount 0
go
declare @r int = 0; begin tran; update top (2) x set @r += x.a from t x join t y on y.id = x.id; select @r; rollback
go
declare @r int = 0; begin tran; update top (1) t set b = 100 / (a - 70) where id in (3, 1); select @@rowcount; rollback
go
begin tran; update top (2) t set b = 1 / (id - 3); select id, b from t order by id; rollback
go
begin tran; update top (2) t set b = 1 / (id - 2); select id, b from t order by id; rollback
go
begin tran; delete top (2) t where 1 / (id - 3) < 5; select id from t; rollback
go
begin tran; delete top (3) t where 1 / (id - 3) < 5; select id from t; rollback
go

-- ## transactions 36
create table t (n int)
go
create function it () returns table as return select @@trancount c
go
create function it2 () returns table as return select c from dbo.it()
go
create view vt as select @@trancount c
go
create function fi () returns int as begin return (select c from dbo.it()) end
go
insert t (n) select c from dbo.it(); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) select c from dbo.it2(); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) select c from vt; select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) values ((select c from dbo.it())); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) select (select c from dbo.it()); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) values (0); update t set n = c from dbo.it(); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) values (0); update t set n = (select c from vt); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
begin tran; insert t (n) select c from dbo.it(); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) select dbo.fi(); select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
insert t (n) values (0); merge t using dbo.it() s on 1 = 1 when matched then update set n = s.c;; select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
select c into #x from dbo.it(); insert t select c from #x; select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
declare @v table (n int); insert @v select c from dbo.it(); insert t select n from @v; select max(n) from t; if @@trancount > 0 rollback; truncate table t; drop table if exists #x
go
select c from dbo.it()
go
select c from vt
go

-- ## transactions 37
create table #i (a int, b varchar(9))
go
set xact_abort on; begin tran
begin try
select 1 / 0
insert #i exec ('select 1, ''x''')
end try begin catch print concat('c ', error_number()) end catch
if @@trancount > 0 rollback
go
-- reconnect
create table #i (a int, b varchar(9))
go
begin tran; begin try select convert(int, 'x') end try begin catch end catch
if 1 = 0 insert #i exec ('select 1, ''x''')
print 'on'
go

-- ## transactions 38
create table o (id int primary key, a int)
go
insert o select value, value % 9 from generate_series(1, 200)
go
create table i (id int primary key, a int, z int, s varchar(9))
go
insert i select value, value % 9, iif(value = 100, 0, 1), iif(value = 100, 'x', cast(value as varchar)) from generate_series(1, 200)
go
create table k (id int, a int, z int)
go
create clustered index kc on k (a)
go
insert k select id, a, z from i
go
begin tran delete o where a in (select i.a from i where i.id > o.id - 5 and 10 / i.z > 0) select 0, @@rowcount rollback
go
begin tran delete o where id = 3 and a in (select i.a from i where 10 / i.z > 0) select 0, @@rowcount rollback
go
begin tran delete o where id = 3 and a = any (select i.a from i where i.id > o.id and cast(i.s as int) > 0) select 0, @@rowcount rollback
go
begin tran delete o where id = 3 and a not in (select i.a from i where 10 / i.z > 0) select 0, @@rowcount rollback
go
begin tran delete o where a in (select i.a from i where 10 / i.z > 0) select 8134, @@rowcount rollback
go
begin tran delete o where a not in (select i.a from i where cast(i.s as int) > 0) select 245, @@rowcount rollback
go
begin tran delete o where a not in (select i.a from i where i.id < o.id and 10 / i.z > 0) select 8134, @@rowcount rollback
go
begin tran delete o where id = 0 or exists (select 1 from i where i.a = o.a and 10 / i.z > 0) select 0, @@rowcount rollback
go
begin tran delete o where exists (select 1 from k where k.a = o.a and k.z <> 0 and 10 / k.z > 0) select 0, @@rowcount rollback
go
begin tran delete o where a in (select k.a from k where k.a = o.a and k.z <> 0 and 10 / k.z > 0) select 0, @@rowcount rollback
go

