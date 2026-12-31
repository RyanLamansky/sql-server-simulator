-- ## writes 1
if 1 = 1 raiserror('x', 16, 1)
select @@error e
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
if 1 = 1 insert #t values (1)
if @@error <> 0 select 'seen' else select 'missed'
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
if 1 = 0 select 1 else insert #t values (1)
select @@error e, @@rowcount r
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
declare @i int = 0; while @i < 1 begin set @i += 1; if @i = 1 insert #t values (1); select @@error e end
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
create proc #p as begin if 1 = 1 insert #t values (1); return @@error end
go
declare @r int; exec @r = #p; select @r r
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
declare @i int = 0; while @i < 1 begin set @i += 1; insert #t values (1) end; select @@error e
go
-- reconnect
create table #t (id int primary key); insert #t values (1)
go
if 1 = 1 if 2 = 2 insert #t values (1); select @@error e
go
-- reconnect
create table #t (id int primary key, n int); insert #t values (1, 1)
go
if 1 = 1 update #t set n = 3; select @@rowcount r, @@error e
if 1 = 0 update #t set n = 3; select @@rowcount r, @@error e
if 1 = 1 exec ('select 1 / 0'); select @@rowcount r, @@error e
if 1 / 0 = 1 select 1
select @@error e
go
-- reconnect
if 1 = 1 print 'x'; select @@error e
go

-- ## writes 2
create table zz_c (id int primary key, q as id * 2 persisted, v int); insert zz_c (id, v) values (1, 1)
go
set ansi_warnings off
begin try delete zz_c where id = 1; print 'on' end try begin catch print concat('c ', error_number()) end catch
print 'on2'
go
set ansi_warnings off
begin try update zz_c set v = 2; print 'on' end try begin catch print concat('c ', error_number()) end catch
print 'on2'
go
set ansi_warnings off
begin try insert zz_c (id, v) values (2, 2); print 'on' end try begin catch print concat('c ', error_number()) end catch
print 'on2'
go
set ansi_warnings off
print 'first'
insert zz_c (id, v) values (2, 2); print 'on'
go
set ansi_warnings off
print 'first'
if 1 = 0 insert zz_c (id, v) values (2, 2); print 'on'
go
insert zz_c (id, v) values (2, 2); print 'on'
go
set ansi_warnings on
go
create proc #p as begin try insert zz_c (id, v) values (3, 2); print 'on' end try begin catch print concat('c ', error_number()) end catch
go
set ansi_warnings off
go
exec #p; print 'after'
go
begin try exec #p; print 'after' end try begin catch print concat('outer ', error_number()) end catch
go
begin tran; begin try exec #p; print 'after' end try begin catch print concat('outer ', error_number(), ' ', xact_state()) end catch; rollback
go
set xact_abort on
begin tran; insert zz_c (id, v) values (3, 2); print 'on'
go
print @@trancount
go
drop table zz_c
go
-- reconnect
create table zz_a (id int primary key, n int); create table zz_b (id int primary key, aid int)
go
create view zz_v as select a.id, a.n, b.id bid, b.aid from zz_a a join zz_b b on b.aid = a.id
go
update zz_v set n = 1, aid = 1
insert zz_v (id, bid) values (1, 1)
go
update zz_v set n = 1, aid = 1
select nosuch from zz_a
go
select nosuch from zz_a
update zz_v set n = 1, aid = 1
select nosuch2 from zz_a
go
if 1 = 0 update zz_v set n = 1, aid = 1 else delete zz_v
go
delete zz_v
select nosuch from zz_a
go
delete zz_v; delete zz_v
go
insert zz_v (id, bid) values (1)
go
insert zz_v (id, bid) values (1)
insert zz_v (id) values (1, 2)
go
insert zz_a (id) values (1, 2)
insert zz_v (id, bid) values (1, 2)
go
insert zz_a (id) values (1, 2)
select nosuch from zz_a
go
select nosuch from zz_a
insert zz_a (id) values (1, 2)
select nosuch from zz_a
go
drop view zz_v; drop table zz_a, zz_b
go
-- reconnect
create table zz_a (id int primary key, n int)
go
insert zz_a (id, n) values (1)
select nosuch from zz_a
go
select nosuch from zz_a
insert zz_a (id, n) values (1)
go
insert zz_a (id, n) values (1)
insert zz_a (id) values (1, 2)
go
insert zz_a (id, n) select 1
select nosuch from zz_a
go
select nosuch from zz_a
insert zz_a (id, n) select 1
go
insert zz_a (id) select 1, 2
insert zz_a (id) select 1, 2
go
drop table zz_a
go

-- ## writes 3
create table zz_c (id int primary key, q as id * 2 persisted, v int); insert zz_c (id, v) values (1, 1)
go
set ansi_warnings off
go
print 'first'
set ansi_warnings on
insert zz_c (id, v) values (2, 2)
print 'on'
go
set ansi_warnings on
go
set ansi_warnings off
go
print 'first'
begin try exec ('insert zz_c (id, v) values (3, 2)') end try begin catch print concat('c ', error_number()) end catch
print 'on'
go
print 'first'
select id, q, v from zz_c
print 'on'
go
create proc #p @a int as print 'in'; if @a = 1 insert zz_c (id, v) values (4, 2); print 'in2'
go
exec #p 0; print 'on'
go
set ansi_warnings on
go
exec #p 0; print 'on'
go
set ansi_warnings off
go
exec #p 0; print 'on'
go
exec #p 1; print 'on'
go
print 'first'
create index ix on zz_c (q)
print 'on'
go
print 'first'
create table #x (a int, b as a + 1 persisted)
insert #x (a) values (1)
print 'on'
go
print 'first'
declare @t table (a int, b as a + 1 persisted)
insert @t (a) values (1)
print 'on'
go
set ansi_warnings on
drop table zz_c
go
-- reconnect
create table zz_c (id int primary key, q as id * 2 persisted, v int); insert zz_c (id, v) values (1, 1)
go
set ansi_warnings off
go
insert zz_c (id, v) values (2, 2)
select nosuch from zz_c
go
select nosuch from zz_c
insert zz_c (id, v) values (2, 2)
go
insert zz_c (id, v) values (2, 2)
delete zz_c
go
begin tran
insert zz_c (id, v) values (2, 2)
go
print @@trancount
go
set ansi_warnings on
go
begin tran
set ansi_warnings off
insert zz_c (id, v) values (2, 2)
print 'on'
go
print @@trancount; if @@trancount > 0 rollback
go
set ansi_warnings on
go
set ansi_warnings off
if 1 = 0 insert zz_c (id, v) values (2, 2)
print 'on'
go
set ansi_warnings on
drop table zz_c
go

-- ## writes 4
create table zz_p (id int primary key, n int); create sequence zz_s as int start with 1
go
create view zz_i as select id, n from zz_p
go
create trigger zz_ti on zz_i instead of insert as insert zz_p select id, n from inserted
go
insert zz_i (id, n) values (1, next value for zz_s)
go
insert zz_i (id, n) values (2, next value for zz_s), (3, next value for zz_s)
go
insert zz_i (id, n) select id + 10, next value for zz_s from zz_p
go
insert zz_i select 50, next value for zz_s
go
select id, n from zz_p order by id; select cast(current_value as int) from sys.sequences where name = 'zz_s'
go
create trigger zz_t2 on zz_p instead of insert as print 'none'
go
insert zz_p (id, n) values (60, next value for zz_s)
go
insert zz_p (id, n) values (61, next value for zz_s), (62, 5)
go
select cast(current_value as int) from sys.sequences where name = 'zz_s'
go
drop view zz_i; drop table zz_p; drop sequence zz_s
go
-- reconnect
create table zz_p (id int primary key, n int)
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade, q as pid * 2 persisted)
create table zz_n (id int primary key, pid int references zz_p, q as pid * 2 persisted)
insert zz_p values (1, 1), (2, 2)
go
set ansi_warnings off
go
print 'a'; delete zz_p where id = 9
go
print 'a'; update zz_p set n = 1
go
print 'a'; update zz_p set id = 5 where id = 9
go
print 'a'; insert zz_p values (3, 3)
go
print 'a'; delete zz_p where id = 9 and exists (select 1 from zz_c)
go
print 'a'; merge zz_p t using (select 9 k) s on t.id = s.k when matched then delete;
go
alter table zz_c drop constraint if exists nosuch
drop table zz_c
go
print 'a'; delete zz_p where id = 9
go
set ansi_warnings on
drop table zz_n; drop table zz_p
go
-- reconnect
create table zz_p (id int primary key, n int)
create table zz_d (id int primary key, pid int constraint zz_dd default 1 constraint zz_fkd references zz_p on delete set default)
create table zz_e (pid int constraint zz_fke references zz_p)
insert zz_p values (1, 1), (2, 2), (4, 4); insert zz_d values (1, 1), (2, 2); insert zz_e values (4)
go
begin try delete zz_p end try begin catch print error_message() end catch
go
begin try merge zz_p t using (values (1), (2), (4)) s (k) on t.id = s.k when matched then delete; end try begin catch print error_message() end catch
go
begin try delete zz_p where id = 1 end try begin catch print error_message() end catch
go
begin try merge zz_p t using (values (1)) s (k) on t.id = s.k when matched then delete; end try begin catch print error_message() end catch
go
begin try merge zz_p t using (values (1), (4)) s (k) on t.id = s.k when matched then delete when not matched then insert values (9, 9); end try begin catch print error_message() end catch
go
drop table zz_d, zz_e; drop table zz_p
go
-- reconnect
create table zz_c (id int primary key, q as id * 2 persisted)
go
set ansi_warnings off
go
print 'a'; declare @t table (a int); insert zz_c (id) select a from @t
go
print 'a'; declare @t table (a int); insert zz_c (id) output inserted.id into @t values (1)
go
print 'a'; create table #n (a int); insert zz_c (id) select a from #n
go
print 'a'; delete zz_c where id = 5
go
set ansi_warnings on
drop table zz_c
go
-- reconnect
create table zz_p (id int primary key, n int)
go
create view zz_i as select id, n from zz_p
go
create trigger zz_ti on zz_i instead of insert as insert zz_p select id, n from inserted
go
if 1 = 0 insert zz_i (id, n) values (1, 1 / 0); print 'on'
go
print 'a'; insert zz_i (id, n) values (1, 1 / 0); print 'on'
go
print 'a'; insert zz_i (id, n) values (1, cast('2020-01-01' as datetime))
go
print 'a'; insert zz_i (id, n) values (1, nosuch)
go
print 'a'; insert zz_i (id, n) values (1, cast('<a/>' as xml))
go
print 'a'; insert zz_i (id, n) values (1, 'x')
go
drop view zz_i; drop table zz_p
go

-- ## writes 5
create table acc (id int primary key, bal money not null, ver int not null default 0); insert acc (id, bal) values (1, 100), (2, 50), (3, 0)
go
create table led (id int identity primary key, acc int, amt money, at datetime2 default sysutcdatetime())
go
create view va as select id, bal from acc where bal > 0 with check option
go
create trigger ta on acc after update as begin if @@rowcount = 0 return; set nocount on; insert led (acc, amt) select i.id, i.bal - d.bal from inserted i join deleted d on d.id = i.id where i.bal <> d.bal end
go
create procedure xfer @f int, @t int, @a money as begin set xact_abort on; begin tran; update acc set bal -= @a, ver += 1 where id = @f and bal >= @a; if @@rowcount <> 1 begin rollback; throw 51000, 'insufficient', 1 end; update acc set bal += @a, ver += 1 where id = @t; commit end
go
exec xfer 1, 2, 30; select id, bal, ver from acc order by id; select acc, amt from led order by id
go
begin try exec xfer 2, 1, 1000 end try begin catch select error_number(), error_message(), xact_state(), @@trancount end catch; select id, bal from acc order by id
go
update va set bal = 0 where id = 1
go
begin try update va set bal = 0 where id = 1 end try begin catch select error_number() end catch; select @@trancount
go
insert va values (9, 0)
go
insert va values (4, 5); select * from va order by id; delete va where id = 4
go
declare @d table (id int, o money, n money); update acc set bal = bal * 2 output inserted.id, deleted.bal, inserted.bal into @d where id < 3; select * from @d order by id
go
set xact_abort off; begin tran; update acc set bal = 7 where id = 3; save tran s; update acc set bal = 8 where id = 3; rollback tran s; commit; select bal from acc where id = 3
go
begin tran; begin tran; select @@trancount; commit; select @@trancount; rollback; select @@trancount
go
begin tran; insert acc (id, bal) values (5, 1); begin try insert acc (id, bal) values (5, 2) end try begin catch select error_number(), xact_state() end catch; select count(*) from acc; rollback
go
set identity_insert led on; insert led (id, acc, amt) values (100, 1, 1); set identity_insert led off; insert led (acc, amt) values (1, 2); select max(id), scope_identity(), @@identity, ident_current('led') from led
go
delete led; dbcc checkident('led', reseed, 10) with no_infomsgs; insert led (acc, amt) values (1, 1); select id from led
go
select id, bal, sum(bal) over (order by id) run, lag(bal) over (order by id) prev from acc order by id
go
merge acc a using (values (1, 5), (6, 60)) s(id, bal) on a.id = s.id when matched then update set bal = s.bal when not matched then insert (id, bal) values (s.id, s.bal) when not matched by source and a.id = 3 then delete output $action, coalesce(inserted.id, deleted.id), deleted.bal, inserted.bal; select count(*) from acc
go
declare @r int; exec @r = sp_executesql N'update acc set bal = @b where id = @i; select @c = @@rowcount', N'@b money, @i int, @c int output', @b = 9, @i = 2, @c = @r output; select @r
go
select * from acc where id = 1 for json auto
go
print 'a'; raiserror('b %s %d', 10, 1, 'x', 5) with nowait; select 1
go
declare @x xml = (select id, bal from acc order by id for xml raw('a'), root('r')); select @x.value('count(/r/a)', 'int'), @x.value('(/r/a/@bal)[1]', 'money')
go
alter table acc add note varchar(20) null; select count(*) from acc where note is null; alter table acc drop column note
go
create table #x (a int); insert #x values (1), (2); select sum(a) from #x; drop table #x; select object_id('tempdb..#x')
go
truncate table led; select ident_current('led'); insert led (acc) values (1); select id from led
go
if object_id('dbo.nosuch') is null select 'none' else select 'some'
go
select case when exists (select 1 from sys.columns where object_id = object_id('acc') and name = 'ver') then 1 else 0 end
go

-- ## writes 6
create table t (id int primary key, a int, b int, c as a + 1 persisted, d as b * 2 persisted); insert t (id, a, b) values (1, 0, 5), (2, 7, 9)
go
alter table t with nocheck add constraint ca check (a > 0)
go
update t set b = 6 where id = 1
go
update t set a = 0 where id = 1
go
update t set a = a, b = 7 where id = 1
go
update t set id = 3 where id = 1
go
alter table t with nocheck add constraint cc check (c > 100)
go
update t set b = 8 where id = 2
go
update t set a = 5 where id = 2
go
create table r (id int primary key); insert r values (1), (2)
go
create table f (id int primary key, rid int, n int); insert f values (1, 99, 1), (2, 1, 1)
go
alter table f with nocheck add constraint fr foreign key (rid) references r (id)
go
update f set n = 2 where id = 1
go
update f set rid = 99 where id = 1
go
update f set rid = rid where id = 1
go
update f set id = 5 where id = 1
go
merge t using (select 1 k) s on t.id = 3 when matched then update set b = 1;
go
merge t using (select 1 k) s on t.id = 3 when matched then update set a = 0;
go
create view vt as select id, a, b from t where b < 100 with check option
go
update vt set b = 3 where id = 3
go
create trigger tg on t after update as set nocount on
go
update t set b = 4 where id = 3
go
create table u (id int, a int, b int); insert u values (1, 0, 0); alter table u with nocheck add check (a > 0), check (b > 0), check (a + b > 0)
go
update u set b = 1
go
update u set b = 0
go
update u set a = 1
go
update u set id = 2
go
create table w (id int primary key clustered, a int, b varchar(max)); insert w values (1, 0, 'x'); alter table w with nocheck add check (a > 0)
go
update w set b = replicate('y', 9000)
go
update w set b.write('z', 0, 1)
go
update w set id = 9
go
update top (1) t set b = 5 from t join r on r.id = t.id
go
select id, a, b from t order by id
go

-- ## writes 7
create table r (id int primary key); insert r values (1), (2)
go
create table f1 (id int primary key nonclustered, k int, rid int); create clustered index ck on f1 (k); insert f1 values (1, 1, 99); alter table f1 with nocheck add constraint fr1 foreign key (rid) references r (id)
go
update f1 set id = 5
go
update f1 set k = 5
go
create table f2 (id int, k int unique, rid int); insert f2 values (1, 1, 99); alter table f2 with nocheck add constraint fr2 foreign key (rid) references r (id)
go
update f2 set id = 5
go
update f2 set k = 5
go
create table f3 (id int primary key, k int, rid int); create index ir on f3 (rid); insert f3 values (1, 1, 99), (2, 2, 98); alter table f3 with nocheck add constraint fr3 foreign key (rid) references r (id)
go
update f3 set id = 5 where id = 1
go
update f3 set id = id + 10
go
update f3 set k = 6
go
create table f4 (id int primary key, a int, k int, rid int); insert f4 values (1, -1, 1, 99); alter table f4 with nocheck add constraint c4 check (a > 0), constraint c4b check (a > 0 or k > 100); alter table f4 with nocheck add constraint fr4 foreign key (rid) references r (id)
go
update f4 set id = 7
go
update f4 set k = 3
go
update f4 set k = 200
go
create function fn1() returns int as begin return (select count(*) from r) end
go
create function fn2(@x int) returns int as begin return @x end
go
create table g1 (a int, b int); insert g1 values (1, 1); alter table g1 with nocheck add constraint cf1 check (dbo.fn1() > 100)
go
update g1 set b = 2
go
insert g1 values (2, 2)
go
create table g2 (a int, b int); insert g2 values (1, 1); alter table g2 with nocheck add constraint cf2 check (dbo.fn2(a) > 100)
go
update g2 set b = 2
go
update g2 set a = 2
go
create table g3 (a int, b int); insert g3 values (1, 1); alter table g3 with nocheck add constraint cf3 check (1 = 0)
go
update g3 set b = 2
go
create table g4 (a int, b int, c as a + b); insert g4 values (1, 1); create view v4 as select 1 x
go
create table g5 (id int primary key, a int, r rowversion, b int); insert g5 (id, a, b) values (1, -1, 1); alter table g5 with nocheck add constraint c5 check (a > 0), constraint c5r check (r = 0x01)
go
update g5 set b = 2
go
create table g6 (id int identity, a int); insert g6 values (-1); alter table g6 with nocheck add check (a > 0); alter table g6 with nocheck add check (id > 5)
go
update g6 set a = 3
go
create table g7 (pid int primary key, a int); insert g7 values (1, -1); create table g7c (id int, pid int references g7 (pid) on update cascade, a int); insert g7c values (1, 1, -1); alter table g7c with nocheck add constraint c7 check (a > 0)
go
update g7 set pid = 2
go
select pid from g7c
go
create table g8 (a int, b int); insert g8 values (-1, 1); alter table g8 with nocheck add constraint c8 check (a > 0); declare c cursor for select a, b from g8 for update; open c; fetch c; update g8 set b = 9 where current of c; close c; deallocate c; select * from g8
go
create table g9 (a int, b text); insert g9 values (-1, 'abc'); alter table g9 with nocheck add constraint c9 check (a > 0); declare @p varbinary(16); select @p = textptr(b) from g9; writetext g9.b @p 'xyz'; select b from g9
go

-- ## writes 8
create table t (id int primary key, a int, b int, n int); insert t values (1, -1, 1, 0), (2, -2, 2, 0), (3, 5, 5, 0); alter table t with nocheck add constraint ca check (a > 0)
go
merge t using (values (1), (2)) s (k) on t.id = s.k when matched and t.id = 1 then update set b = 10 when matched then update set n = 7;
go
merge t using (values (1), (3)) s (k) on t.id = s.k when matched and t.id = 1 then update set b = 11 when matched then update set a = 7;
go
merge t using (values (1), (9)) s (k) on t.id = s.k when matched then update set b = 12 when not matched then insert (id, a, b, n) values (9, 1, 1, 1);
go
merge t using (values (1), (8)) s (k) on t.id = s.k when matched then update set b = 13 when not matched then insert (id, a, b, n) values (8, -8, 1, 1);
go
select id, a, b, n from t order by id
go
create table r (id int primary key); insert r values (1); create table f (id int primary key, rid int, b int); insert f values (1, 99, 1), (2, 1, 1); alter table f with nocheck add constraint fr foreign key (rid) references r (id)
go
merge f using (values (1), (2)) s (k) on f.id = s.k when matched and f.id = 1 then update set b = 11 when matched then update set rid = 1;
go
create view v as select t.id, t.a, t.b, r.id rid from t join r on r.id = t.id
go
update v set b = 50 where id = 1
go
update v set a = -5 where id = 1
go
merge v using (select 1 k) s on v.id = s.k when matched then update set b = 51;
go
update t set b = b + 1 output inserted.b where id = 1
go
create table c (id int primary key, a int, x as a * 2, y as a * 3 persisted, b int); insert c (id, a, b) values (1, -1, 1); alter table c with nocheck add constraint cy check (y > 0)
go
update c set b = 2
go
update c set a = -4
go
create table i (id int, a int, b int); insert i values (1, -1, 1); alter table i with nocheck add constraint ci check (a > 0)
go
create trigger ti on i instead of update as update i set b = inserted.b from inserted where inserted.id = i.id
go
update i set b = 5
go
select b from i
go
create table m1 (id int not null check (id < 10), a int, b int, primary key (id)); create table m2 (id int not null check (id >= 10), a int, b int, primary key (id)); insert m1 values (1, -1, 1); insert m2 values (11, -1, 1); alter table m1 with nocheck add constraint cm check (a > 0)
go
create view pv as select * from m1 union all select * from m2
go
update pv set b = 9
go
update pv set id = 2 where id = 1
go
select * from pv
go

-- ## writes 9
create table a (k int not null unique with (ignore_dup_key = on), v int not null, w int check (w > 0)); insert a values (1, 1, 1)
go
insert a (k) values (1)
go
insert a (k, v) values (1, null), (2, 5)
go
insert a (k, v, w) values (1, 2, -5)
go
insert a (k, v, w) values (3, null, 1)
go
insert a (k, v, w) select 1, null, 1
go
insert a (k, v, w) values (null, 1, 1)
go
select k, v, w from a order by k
go
create table b (k int primary key with (ignore_dup_key = on), v int not null); insert b values (1, 1)
go
insert b (k) values (1)
go
insert b (k, v) values (1, null), (4, 4)
go
insert b (k, v) values (null, 1)
go
merge b using (select 1 k) s on 1 = 0 when not matched then insert (k) values (s.k);
go
select k, v from b
go
create table c (k int unique with (ignore_dup_key = on), v int not null, u int unique); insert c values (1, 1, 1)
go
insert c (k, u) values (1, 9)
go
insert c (k, v, u) values (1, 1, 1)
go
insert c (k, v, u) values (2, 1, 1)
go
create table p (id int primary key); insert p values (1); create table d (k int unique with (ignore_dup_key = on), pid int references p (id)); insert d values (1, 1)
go
insert d values (1, 99)
go
create table e1 (a int sparse, b int); create clustered index i on e1 (a)
go
create index i2 on e1 (a)
go
create unique index i3 on e1 (a)
go
create table e2 (a int sparse, index i clustered (a))
go
create table e3 (a int sparse, index i unique (a))
go
create table e4 (a int sparse, b int, index i (b) include (a))
go
create table g (i int, s varchar(9), d date); insert g values (null, null, null)
go
select 1 from g where i = 'x'
go
select 1 from g where d = 'x'
go
select 1 from g where i > 'x' and s = 'a'
go
select case when i = 'x' then 1 else 0 end from g
go
select 1 from g where s = 5
go
select 1 from g where i in (1, 'x')
go
declare @i int; select 1 where @i = 'x'
go
declare @i int; if @i = 'x' select 1 else select 2
go
declare @i int; select case when @i = 'x' then 1 else 0 end
go
delete g; select 1 from g where i = 'x'
go
create table h (i int check (i = 'x'), s varchar(5)); insert h (s) values ('a')
go
create table j (i int, constraint cj check (i in (1, 'x'))); insert j values (null)
go
insert j values (1)
go
create table l (n nvarchar(30) not null unique, v varchar(200)); alter table l alter column n sysname not null
go
alter table l alter column n sysname null
go
create table m (n nvarchar(200) not null unique); alter table m alter column n sysname not null
go
select datepart(year, cast(0x0000901A00000000 as rowversion)), datepart(year, 0x0000901A00000000), dateadd(day, 1, cast(0x0000901A00000000 as rowversion)), datediff(day, 0, cast(0x0000901A00000000 as rowversion)), year(0x0000901A00000000), datename(month, 0x0000901A00000000)
go
create table o (a int); insert o values (1); alter table o add c as isnull(a, 0) persisted
go
alter table o add d as concat(a, 'x') persisted, e as concat(a, 'y')
go
select * from o
go

-- ## writes 10
create table c1 (a int); insert c1 values (1); truncate table c1
go
alter table c1 add x int not null default 'y'
go
create table c2 (a int primary key); insert c2 values (1); delete c2
go
alter table c2 add x int not null default 'y'
go
begin tran; create table c3 (a int); insert c3 values (1); rollback
go
create table c4 (a int); begin tran; insert c4 values (1); rollback
go
alter table c4 add x int not null default 'y'
go
create table d1 (a int); insert d1 values (null), (1)
go
alter table d1 add q as a + 1 persisted not null
go
select count(*) from sys.columns where object_id = object_id('d1')
go
create table d2 (a int); insert d2 values (1), (2)
go
alter table d2 add q as a + 1 persisted not null
go
insert d2 (a) values (null)
go
create table d3 (a int not null, b int not null, c int not null, d int, unique nonclustered (a) with (ignore_dup_key = on), unique nonclustered (b) with (ignore_dup_key = on))
go
insert d3 values (1, 1, 1, 1)
go
insert d3 values (1, 5, null, 1)
go
insert d3 values (5, 1, null, 1)
go
insert d3 values (1, null, 1, 1)
go
insert d3 values (null, 1, 1, 1)
go
insert d3 values (1, 1, null, 1)
go
create table d4 (a int not null, b int not null, c int not null, unique nonclustered (a) with (ignore_dup_key = on), unique nonclustered (b))
go
insert d4 values (1, 1, 1)
go
insert d4 values (1, null, 1)
go
insert d4 values (1, 5, null)
go
insert d4 values (null, 1, 1)
go
create table d5 (a int not null, b int not null, unique nonclustered (a) with (ignore_dup_key = on), unique nonclustered (a, b) with (ignore_dup_key = on))
go
insert d5 values (1, 1)
go
insert d5 values (1, null)
go
create table d6 (a int not null, b int not null, unique nonclustered (a) with (ignore_dup_key = on), index i nonclustered (b))
go
insert d6 values (1, 1)
go
insert d6 values (1, null)
go

-- ## writes 11
create table t50013 (c0x bit not null, constraint ck50013_2 check (c3x <> 5 and c0x >= 1), c1y nvarchar(30) collate Latin1_General_CS_AS constraint df50013_0 default null constraint uq50013_1 unique clustered, c2y as (concat(C0X, '-', c0x)) persisted, c3x sql_variant)
go
insert t50013 (c0x, c1y, c3x, c4, c5) values (null, null, null, 'Y', 'x')
go
select * from t50013
go
insert t50013 (c0x, c1y, c3x, c4, c5) values (1, 'a', 'b', '7', '7'), (0, null, '7', 'b', 'x'), (0, '7', '7', '3', 'b')
go
select * from t50013
go
insert t50013 (c0x, c1y, c3x) values (1, '3', '3'), (0, 'a', 'x')
go
select * from t50013
go
drop index ix0 on t50013
go
insert t50013 (c0x, c1y, c4, c5) values (0, 'Y', 'Y', 'b')
go
select * from t50013
go
alter table t50013 add c4 sysname default null not null
go

-- ## writes 12
create table zz_gn (id int primary key, v int) as node; insert zz_gn values (1, 1), (2, 2); create table zz_ge (w int) as edge; insert zz_ge select a.$node_id, b.$node_id, 5 from zz_gn a, zz_gn b where a.id = 1 and b.id = 2
go
create view zz_gv as select $node_id as nn, id, v from zz_gn
go
create view zz_gw as select $node_id, id, v from zz_gn
go
create view zz_gx as select $edge_id as ee, $from_id as ff, $to_id as tt, w from zz_ge
go
select iif($node_id is null, 0, 1), id from zz_gv
go
select iif($node_id is null, 0, 1), id from zz_gw
go
select iif($edge_id is null, 0, 1), iif($from_id is null, 0, 1), iif($to_id is null, 0, 1), w from zz_gx
go
declare @t table (n nvarchar(1000), i int); update zz_gv set v = 5 output inserted.$node_id, inserted.id into @t where id = 1; select iif(n is null, 0, 1), i from @t
go
declare @t table (n nvarchar(1000), i int); update zz_gw set v = 5 output inserted.$node_id, inserted.id into @t where id = 1; select iif(n is null, 0, 1), i from @t
go
declare @t table (n nvarchar(1000)); update zz_gx set w = 6 output deleted.$from_id into @t; select iif(n like '%"id":0%', 1, 0) from @t
go
update zz_gn set v = (select count(*) from zz_ge e where e.$from_id = zz_gn.$node_id); select id, v from zz_gn
go
update g set v = (select count(*) from zz_ge e where e.$to_id = g.$node_id) + 10 from zz_gn g; select id, v from zz_gn
go
update zz_gv set v = (select count(*) from zz_ge e where e.$to_id = zz_gv.$node_id) + 20; select id, v from zz_gn
go
select x.id from zz_gv x join zz_gx y on x.$node_id = y.$from_id
go
select id from zz_gn where $node_id = (select max($to_id) from zz_gx)
go
merge zz_gv t using (select 2 a) s on t.id = s.a when matched then update set v = 9 output inserted.id, iif(deleted.$node_id is null, 0, 1);
go
delete zz_gv output iif(deleted.$node_id is null, 0, 1), deleted.id where id = 2
go
drop view zz_gv, zz_gw, zz_gx; drop table zz_ge, zz_gn
go

-- ## writes 13
create table #u (k int)
go
declare @i int = 1
insert #u values (1, 2)
select 1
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
select 1 a
insert #u values (1, 2)
select 1
go
-- reconnect
create table #u (k int)
go
-- reconnect
create table #u (k int)
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
insert #u select @i, 2
select 1
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
insert #u (k) values (@i, 2)
select 1
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
insert #u (k) select @i, 2
select 1
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
insert #u values (@i, 2);
select 1
go
-- reconnect
create table #u (k int)
go
declare @i int = 1
begin
insert #u values (@i, 2)
end
select 1
go

-- ## writes 14
create table m (id int identity primary key, a int, r rowversion, c as a + 1); create table s (x int primary key, y int)
go
create view v as select id, a, a + 5 as e from m
go
create procedure dq @q nvarchar(max) as select 1 m, column_ordinal o, name, is_hidden h, source_schema s, source_table t, source_column c, is_part_of_unique_key k from sys.dm_exec_describe_first_result_set(@q, null, 1) union all select 2, column_ordinal, name, is_hidden, source_schema, source_table, source_column, is_part_of_unique_key from sys.dm_exec_describe_first_result_set(@q, null, 2) order by 1, 2
go
exec dq N'merge m using s on m.id = s.x when matched then update set a = s.y output $action, inserted.id, deleted.a as was, s.x, s.y + 1 as w;'
go
exec dq N'update m set a = 1 output inserted.id as other, s.x from m join s on s.x = m.id'
go
exec dq N'delete v output deleted.id, deleted.a, deleted.e'
go
exec dq N'update t0 set a = 1 output inserted.id from m t0'
go
exec dq N'insert dbo.m (a) output inserted.id, inserted.a values (1)'
go
exec dq N'declare @t table (i int); insert m (a) output inserted.id into @t output inserted.a values (1)'
go

-- ## writes 15
drop table if exists #t; create table #t (id int identity primary key, g uniqueidentifier rowguidcol default '00000000-0000-0000-0000-000000000001', v varchar(40)); insert #t (v) values ('a'), ('b'); update t set v = (select convert(varchar(40), t.rowguidcol)) from #t t; select * from #t
go
drop table if exists #t; create table #t (id int identity primary key, g uniqueidentifier rowguidcol default '00000000-0000-0000-0000-000000000001', v varchar(40)); insert #t (v) values ('a'), ('b'); update #t set v = (select convert(varchar(40), #t.identitycol)); select * from #t
go
drop table if exists #t; create table #t (id int identity primary key, v int); insert #t (v) values (1), (2); update t set v = (select max(x.identitycol) from #t x where x.identitycol <= t.identitycol) + 10 from #t t; select * from #t
go
drop table if exists #t; create table #t (id int identity primary key, v int); insert #t (v) values (1), (2); update t set v = (select t.$identity + 5) from #t t; select * from #t
go
create table zz_idc (id int identity primary key, g uniqueidentifier rowguidcol default '00000000-0000-0000-0000-000000000001', v int)
go
insert zz_idc (v) values (1), (2), (3)
go
create view zz_idcv as select id, g, v from zz_idc
go
create view zz_idcr as select id as k, g as h, v as w from zz_idc
go
merge zz_idcv t using (values (1, 10)) s(a, b) on t.id = s.a when matched then update set v = s.b output deleted.identitycol, inserted.identitycol, inserted.v;
go
merge zz_idcv t using (values (1, 10)) s(a, b) on t.identitycol = s.a when matched then update set v = s.b output deleted.$identity, inserted.rowguidcol, inserted.v;
go
merge zz_idcr t using (values (1, 11)) s(a, b) on t.identitycol = s.a when matched then update set w = s.b output deleted.$identity, inserted.$rowguid, inserted.w;
go
delete zz_idcr output deleted.$identity where w = 3
go
delete zz_idcr output deleted.identitycol, deleted.k where w = 2
go
update zz_idcr set w = 7 output inserted.$identity, deleted.rowguidcol where $identity = 1
go
insert zz_idcr (w) output inserted.$identity, inserted.w values (9)
go
insert zz_idcr (w) output inserted.identitycol values (9)
go
update zz_idcv set v = 8 output deleted.identitycol where identitycol = 1
go
update v set v = (select v.identitycol) from zz_idcv v; select id, v from zz_idc
go
update v set w = (select v.identitycol + 1) from zz_idcr v; select id, v from zz_idc
go
drop view zz_idcv, zz_idcr; drop table zz_idc
go
create table zz_idg (id int primary key, g uniqueidentifier rowguidcol default '00000000-0000-0000-0000-000000000001', n int identity, v int); insert zz_idg (id, v) values (1, 1), (2, 2), (3, 3)
go
create view zz_idgv as select n as nn, g as gg, v from zz_idg
go
update zz_idgv set v = (select zz_idgv.identitycol * 10); select id, v from zz_idg
go
update zz_idg set v = (select max(x.v) from zz_idg x where x.identitycol = zz_idg.identitycol) + (select $identity); select id, v from zz_idg
go
update zz_idg set v = (select count(*) from zz_idg x where x.rowguidcol = zz_idg.$rowguid); select id, v from zz_idg
go
update zz_idg set v = $identity * 2 where exists (select 1 from zz_idg x where x.n = zz_idg.identitycol and x.n > 1); select id, v from zz_idg
go
delete zz_idgv output deleted.*, deleted.identitycol, deleted.$rowguid where identitycol = (select max(x.$identity) from zz_idgv x)
go
with c as (select n as m, v from zz_idg) update c set v = 5 output inserted.identitycol, deleted.$identity, inserted.v where identitycol = 1
go
with c as (select n as m, v from zz_idg) delete c output deleted.identitycol where $identity = 2
go
declare @t table (i int, j int); update zz_idgv set v += 1 output inserted.identitycol, inserted.v into @t; select * from @t
go
drop view zz_idgv; drop table zz_idg
go

-- ## writes 16
create table b (id int not null primary key, name varchar(4) not null, n tinyint null, d as n + 1, dt date null, dc decimal(4, 1) null, bn binary(2) null, c char(3) null)
go
create view v as select id, name, n, d, dt, dc, bn, c, upper(name) u, cast(name as varchar(2)) nm from b
go
create trigger tv on v instead of insert, update as select id, name, n, d, dt, dc, datalength(bn) lb, datalength(c) lc, u, nm from inserted
go
insert v (id, name) values (1, 'toolong')
go
insert v (id, name) values (null, null)
go
insert v (id, name, n) values (1, 'a', 300)
go
insert v (id, name, dc) values (1, 'a', 12.345)
go
insert v (id, name, dc) values (1, 'a', 12345.6)
go
insert v (id, name, bn, c) values (1, 'a', 0x01, 'x')
go
insert v (id, name, bn) values (1, 'a', 0x010203)
go
insert v (id, name, nm) values (1, 'a', 'abc')
go
insert v (id, name, d) values (1, 'a', 5)
go
insert v (id, name, u) values (1, 'a', 'abcde')
go
insert v (id, name) select 1, 'toolong' union all select 2, 'ok'
go
insert b values (5, 'five', 1, '2020-01-01', 1, 0x01, 'c')
go
update v set name = 'toolong'
go
update v set name = null
go
update v set n = 300
go
update v set nm = 'abc'
go
update v set name = 'toolong' where id = 99
go
set ansi_warnings off
go
insert v (id, name, c) values (1, 'toolong', 'toolong')
go
update v set name = 'toolong'
go
set ansi_warnings on
go
merge v using (select 9 id) s on v.id = s.id when not matched then insert (id, name) values (s.id, 'toolong');
go
create table bt (id int not null, name varchar(4) not null, check (id > 0))
go
create trigger tb on bt instead of insert as select id, name from inserted
go
insert bt values (1, 'toolong')
go
insert bt values (null, null)
go
insert bt values (-1, 'a')
go

-- ## writes 17
create table zc (a int, b int, c as b * 2, index i unique (a) where c > 10); insert zc values (1, 1), (1, 2), (1, 6)
go
insert zc values (1, 7)
go
update zc set b = 9 where b = 2
go
update zc set b = 3 where b = 6; update zc set b = 9 where b = 2
go
select a, b, c from zc where c > 10 order by b; select a, b, c from zc where a = 1 and c > 10 order by b
go
delete zc where b = 9; insert zc values (1, 8); select a, b, c from zc order by b
go
declare @t table (a int, b int, c as b * 2, index i unique (a) where c > 10); insert @t values (1, 1), (1, 6); insert @t values (1, 7); select a, b from @t order by b
go
create table #c (a int, b int, c as b * 2 persisted, index i unique (a) where c > 10); insert #c values (1, 1), (1, 6); insert #c values (1, 7); select a, b from #c order by b
go
create index i2 on zc (b) where c > 1
go

-- ## writes 18
create table t (a tinyint null, b tinyint not null default 1, c int); insert t values (1, 1, 0)
go
set ansi_warnings off
go
update t set b = 1000
go
insert t (b) values (1000)
go
insert t (a, b) values (1000, 5 / 0)
go
update t set a = 1000, c = convert(int, 'x')
go
select * from t
go
begin try update t set b = 1000 end try begin catch print error_number() end catch
go
begin tran; set xact_abort on; update t set b = 1000; print 'on'
go
print @@trancount
go

-- ## writes 19
create sequence sq as int start with 5
go
create table t (id int primary key, a int default 7, b varchar(9) not null default 'dv', c int, d int default next value for sq, e as c * 2)
go
create view v as select id, a, b, c, d, e from t
go
create trigger tr on v instead of insert as select id, a, b, c, d from inserted
go
insert v (id, a) values (1, default)
go
insert v (id, a, b, c) values (1, default, default, default), (2, 3, 'x', 4)
go
insert v (id, d) values (1, default)
go
insert v default values
go
insert v values (1, default, default, default, default)
go
insert v (id, a) values (default, 1)
go
insert v (id, nosuch) values (1, default)
go
insert v (id, a) values (1, 1 + default)
go
if 1 = 0 insert v (id, a) values (1, default); print 'on'
go
declare @o table (a int); insert v (id, a) output inserted.a into @o values (1, default); select a o from @o
go
create view w as select t.id, t.a, x.n from t join (select 1 n) x on 1 = 1
go
create trigger tw on w instead of insert as select id, a, n from inserted
go
insert w (id, a, n) values (1, default, default)
go
-- reconnect
create sequence sq as int start with 5
go
create table t (id int primary key, a int, d int default next value for sq); insert t (id, a) values (1, 1), (2, 2)
go
create proc pr @i int as begin print 'in'; if @i > 0 insert t (id, a, d) values (@i, 1, next value for sq); print 'out' end
go
create trigger tt on t after update as begin print 'tr'; declare @x int; if (select max(a) from inserted) > 90 select @x = next value for sq end
go
exec pr 0
go
update t set a = 1
go
set rowcount 5
go
print 'x'; update t set d = default
go
print 'x'; merge t using (select 9 k) s on t.id = s.k when not matched then insert (id, a) values (s.k, 1);
go
print 'x'; merge t using (select 1 k) s on t.id = s.k when matched then update set d = default;
go
print 'x'; merge t using (select 9 k) s on t.id = s.k when not matched then insert values (s.k, 1, 3);
go
print 'x'; exec pr 0; print 'on'
go
print 'x'; update t set a = 5; print 'on'
go
print 'x'; update t set a = 5 from t; print 'on'
go
set rowcount 0
go
exec pr 0
go
-- reconnect
create table p (id int primary key, n int); create table c (id int primary key, pid int references p on delete cascade on update cascade, q as pid * 2 persisted)
go
set ansi_warnings off
go
print 'x'; merge p t using (select 9 k) s on t.id = s.k when matched then delete;
go
print 'x'; merge p t using (select 9 k) s on t.id = s.k when matched then update set n = 1;
go
print 'x'; merge p t using (select 9 k) s on t.id = s.k when matched then update set id = 5;
go
print 'x'; merge p t using (select 9 k) s on t.id = s.k when not matched then insert values (s.k, 1);
go
print 'x'; update p set id = 5 where id = 9
go
print 'x'; update p set n = 5 where id = 9
go
print 'x'; update p set id = 5, n = 1 from p where id = 9
go

-- ## writes 20
create table zz_or (id int primary key, k varchar(1600), f varchar(7000), g varchar(7000)); create index ix on zz_or (k)
go
insert zz_or select v, replicate(char(96+v), 1500), replicate('f', 6900), replicate('g', 900) from (values (1),(2),(3),(4),(5)) t(v); select id, left(k,1) from zz_or order by k desc
go
select id from zz_or where k = replicate('c', 1500)
go
update zz_or set k = replicate('z', 1500) where id = 3; select id from zz_or where k = replicate('c', 1500); select id from zz_or where k = replicate('z', 1500); select id, left(k,1) from zz_or order by k
go
begin tran; update zz_or set k = replicate('a', 1400) where id = 5; select id, left(k,1), len(k) from zz_or order by k; rollback; select id, left(k,1), len(k) from zz_or order by k; select id from zz_or where k = replicate('a', 1400)
go
declare c cursor dynamic for select id from zz_or with (index(ix)) order by k; declare @i int; open c; fetch c into @i; select @i; update zz_or set k = replicate('y', 1500) where id = 2; fetch c into @i; select @i; fetch c into @i; select @i; fetch c into @i; select @i; fetch c into @i; select @i, @@fetch_status; close c; deallocate c
go
select id, left(k,1) from zz_or order by k; delete zz_or where k like 'z%'; select id from zz_or where k > 'd' order by k; drop table zz_or
go

-- ## writes 21
create table t (a int); create index ix on t (a)
go
update statistics t (nosuch); print 'on'
go
update statistics t (nosuch)
print 'on'
go
update statistics t (nosuch)
set nocount on
print 'on'
go
update statistics nosuch
set nocount on
print 'on'
go
begin tran; update statistics t (nosuch); print @@trancount; if @@trancount > 0 rollback
go
drop statistics t.nosuch; print 'on'
go

-- ## writes 22
create table t(id int primary key, [straße] int, [ｗ] int, [x ] int, [æ] int, lg int)
insert t values(1,5,6,7,8,0)
go
with q as (select top 1 * from t order by id) update q set lg = strasse
go
select 'sharp s', lg from t
go
with q as (select top 1 * from t order by id) update q set lg = w
go
select 'fullwidth', lg from t
go
with q as (select top 1 * from t order by id) update q set lg = [x]
go
select 'trailing space', lg from t
go
with q as (select top 1 * from t order by id) update q set lg = ae
go
select 'ae', lg from t
go
with q as (select top 1 * from t order by id) update q set lg = id + 1 where [STRASSE] = 5
select @@rowcount
go

-- ## writes 23
if db_id('zz_rev21_ai86') is not null drop database zz_rev21_ai86
create database zz_rev21_ai86 collate Latin1_General_CI_AI
go
use zz_rev21_ai86
go
create table t(id int primary key, [é] int, [straße] int, total int, lg int)
insert t values(1,7,5,9,0)
go
with q as (select top 1 * from t order by id) update q set lg = e + strasse
go
select lg from t
go
create view vt as select top 1 id, [é] * 10 as [Montànt], lg from t order by id
go
update vt set lg = montant
go
select lg from t
go
use zz_rev21_ts86
go
drop database zz_rev21_ai86
go

-- ## writes 24
create table p(id int primary key)
create table c(id int primary key, pid int references p on delete cascade)
create table lg(m varchar(20))
insert p values(1)
insert c values(10,1)
go
create trigger tc on c after delete as insert lg values('c')
go
insert lg select concat('x', id) from (delete p output deleted.id) d
select m from lg order by m
go

-- ## writes 25
declare @i int; create table #k0 (a int, b int); insert #k0 values (1, 2); if @i = 1 begin select x.m from #k0 t cross apply (select max(t.a) m from sys.objects o) x end else select 'ok'; drop table #k0
go
declare @i int; create table #k1 (a int, b int); insert #k1 values (1, 2); if @i = 1 begin select top (-1) a from #k1 end else select 'ok'; drop table #k1
go
declare @i int; create table #k2 (a int, b int); insert #k2 values (1, 2); if @i = 1 begin select top (null) a from #k2 end else select 'ok'; drop table #k2
go
declare @i int; create table #k3 (a int, b int); insert #k3 values (1, 2); if @i = 1 begin select a from #k3 order by a offset -1 rows end else select 'ok'; drop table #k3
go
declare @i int; create table #k4 (a int, b int); insert #k4 values (1, 2); if @i = 1 begin select a from #k4 order by a offset 1 rows fetch next 0 rows only end else select 'ok'; drop table #k4
go
declare @i int; create table #k5 (a int, b int); insert #k5 values (1, 2); if @i = 1 begin select top (1.5) a from #k5 end else select 'ok'; drop table #k5
go
declare @i int; create table #k6 (a int, b int); insert #k6 values (1, 2); if @i = 1 begin select top (a) a from #k6 end else select 'ok'; drop table #k6
go
declare @i int; create table #k7 (a int, b int); insert #k7 values (1, 2); if @i = 1 begin select top 1 with ties a from #k7 end else select 'ok'; drop table #k7
go
declare @i int; create table #k8 (a int, b int); insert #k8 values (1, 2); if @i = 1 begin select a from #k8 order by 3 end else select 'ok'; drop table #k8
go
declare @i int; create table #k9 (a int, b int); insert #k9 values (1, 2); if @i = 1 begin select a from #k9 order by @i end else select 'ok'; drop table #k9
go
declare @i int; create table #k10 (a int, b int); insert #k10 values (1, 2); if @i = 1 begin select a from #k10 order by 'x' end else select 'ok'; drop table #k10
go
declare @i int; create table #k11 (a int, b int); insert #k11 values (1, 2); if @i = 1 begin select distinct a from #k11 order by b end else select 'ok'; drop table #k11
go
declare @i int; create table #k12 (a int, b int); insert #k12 values (1, 2); if @i = 1 begin select sum(max(a)) from #k12 end else select 'ok'; drop table #k12
go
declare @i int; create table #k13 (a int, b int); insert #k13 values (1, 2); if @i = 1 begin select sum((select 1)) from #k13 end else select 'ok'; drop table #k13
go
declare @i int; create table #k14 (a int, b int); insert #k14 values (1, 2); if @i = 1 begin select a from #k14 group by 1 end else select 'ok'; drop table #k14
go
declare @i int; create table #k15 (a int, b int); insert #k15 values (1, 2); if @i = 1 begin select a from #k15 group by (select 1) end else select 'ok'; drop table #k15
go
declare @i int; create table #k16 (a int, b int); insert #k16 values (1, 2); if @i = 1 begin select a from #k16 group by max(a) end else select 'ok'; drop table #k16
go
declare @i int; create table #k17 (a int, b int); insert #k17 values (1, 2); if @i = 1 begin select ntile(0) over (order by a) from #k17 end else select 'ok'; drop table #k17
go
declare @i int; create table #k18 (a int, b int); insert #k18 values (1, 2); if @i = 1 begin select rank() from #k18 end else select 'ok'; drop table #k18
go
declare @i int; create table #k19 (a int, b int); insert #k19 values (1, 2); if @i = 1 begin select max(a) over (rows 1 preceding) from #k19 end else select 'ok'; drop table #k19
go
declare @i int; create table #k20 (a int, b int); insert #k20 values (1, 2); if @i = 1 begin select a from #k20 where rank() over (order by a) = 1 end else select 'ok'; drop table #k20
go
declare @i int; create table #k21 (a int, b int); insert #k21 values (1, 2); if @i = 1 begin select lag(a, -1) over (order by a) from #k21 end else select 'ok'; drop table #k21
go
declare @i int; create table #k22 (a int, b int); insert #k22 values (1, 2); if @i = 1 begin select string_agg(a) from #k22 end else select 'ok'; drop table #k22
go
declare @i int; create table #k23 (a int, b int); insert #k23 values (1, 2); if @i = 1 begin select string_agg(a, b) from #k23 end else select 'ok'; drop table #k23
go
declare @i int; create table #k24 (a int, b int); insert #k24 values (1, 2); if @i = 1 begin select count(distinct *) from #k24 end else select 'ok'; drop table #k24
go
declare @i int; create table #k25 (a int, b int); insert #k25 values (1, 2); if @i = 1 begin select convert(int, a, 'x') from #k25 end else select 'ok'; drop table #k25
go
declare @i int; create table #k26 (a int, b int); insert #k26 values (1, 2); if @i = 1 begin select dateadd(nosuch, 1, a) from #k26 end else select 'ok'; drop table #k26
go
declare @i int; create table #k27 (a int, b int); insert #k27 values (1, 2); if @i = 1 begin select dateadd(day, a) from #k27 end else select 'ok'; drop table #k27
go
declare @i int; create table #k28 (a int, b int); insert #k28 values (1, 2); if @i = 1 begin select isnull(a) from #k28 end else select 'ok'; drop table #k28
go
declare @i int; create table #k29 (a int, b int); insert #k29 values (1, 2); if @i = 1 begin select nosuchfn(a) from #k29 end else select 'ok'; drop table #k29
go
declare @i int; create table #k30 (a int, b int); insert #k30 values (1, 2); if @i = 1 begin select a from #k30 for xml path('a b') end else select 'ok'; drop table #k30
go
declare @i int; create table #k31 (a int, b int); insert #k31 values (1, 2); if @i = 1 begin select a from #k31 for json auto, root('') end else select 'ok'; drop table #k31
go
declare @i int; create table #k32 (a int, b int); insert #k32 values (1, 2); if @i = 1 begin select a from #k32 option (maxdop -1) end else select 'ok'; drop table #k32
go
declare @i int; create table #k33 (a int, b int); insert #k33 values (1, 2); if @i = 1 begin select a from #k33 with (nosuchhint) end else select 'ok'; drop table #k33
go
declare @i int; create table #k34 (a int, b int); insert #k34 values (1, 2); if @i = 1 begin select a from #k34 tablesample (200 percent) end else select 'ok'; drop table #k34
go
declare @i int; create table #k35 (a int, b int); insert #k35 values (1, 2); if @i = 1 begin select * from #k35 pivot (max(a) for b in ([1], [1])) p end else select 'ok'; drop table #k35
go
declare @i int; create table #k36 (a int, b int); insert #k36 values (1, 2); if @i = 1 begin select * from #k36 unpivot (v for k in (a, a)) u end else select 'ok'; drop table #k36
go
declare @i int; create table #k37 (a int, b int); insert #k37 values (1, 2); if @i = 1 begin select a from #k37 where a in (select a, b from #k37) end else select 'ok'; drop table #k37
go
declare @i int; create table #k38 (a int, b int); insert #k38 values (1, 2); if @i = 1 begin select grouping(a) from #k38 end else select 'ok'; drop table #k38
go
declare @i int; create table #k39 (a int, b int); insert #k39 values (1, 2); if @i = 1 begin select grouping(b) from #k39 group by a end else select 'ok'; drop table #k39
go
declare @i int; create table #k40 (a int, b int); insert #k40 values (1, 2); if @i = 1 begin select a, count(*) from #k40 group by rollup(a) having grouping(b) = 1 end else select 'ok'; drop table #k40
go
declare @i int; create table #k41 (a int, b int); insert #k41 values (1, 2); if @i = 1 begin select percentile_cont(2) within group (order by a) over () from #k41 end else select 'ok'; drop table #k41
go
declare @i int; create table #k42 (a int, b int); insert #k42 values (1, 2); if @i = 1 begin select first_value(a) over () from #k42 end else select 'ok'; drop table #k42
go
declare @i int; create table #k43 (a int, b int); insert #k43 values (1, 2); if @i = 1 begin select a from #k43 where contains(a, 'x') end else select 'ok'; drop table #k43
go
declare @i int; create table #k44 (a int, b int); insert #k44 values (1, 2); if @i = 1 begin update #k44 set a = 1, a = 2 end else select 'ok'; drop table #k44
go
declare @i int; create table #k45 (a int, b int); insert #k45 values (1, 2); if @i = 1 begin update #k45 set a = max(b) end else select 'ok'; drop table #k45
go
declare @i int; create table #k46 (a int, b int); insert #k46 values (1, 2); if @i = 1 begin update #k46 set a = 1 where max(b) = 1 end else select 'ok'; drop table #k46
go
declare @i int; create table #k47 (a int, b int); insert #k47 values (1, 2); if @i = 1 begin insert #k47 (a, a) values (1, 2) end else select 'ok'; drop table #k47
go
declare @i int; create table #k48 (a int, b int); insert #k48 values (1, 2); if @i = 1 begin insert #k48 (a) values (1, 2) end else select 'ok'; drop table #k48
go
declare @i int; create table #k49 (a int, b int); insert #k49 values (1, 2); if @i = 1 begin insert #k49 (a, b) values (1, 2), (3) end else select 'ok'; drop table #k49
go
declare @i int; create table #k50 (a int, b int); insert #k50 values (1, 2); if @i = 1 begin insert #k50 values (max(1), 2) end else select 'ok'; drop table #k50
go
declare @i int; create table #k51 (a int, b int); insert #k51 values (1, 2); if @i = 1 begin delete top (-1) #k51 end else select 'ok'; drop table #k51
go
declare @i int; create table #k52 (a int, b int); insert #k52 values (1, 2); if @i = 1 begin merge #k52 t using #k52 s on 1 = 1 when matched then delete when matched then delete; end else select 'ok'; drop table #k52
go
declare @i int; create table #k53 (a int, b int); insert #k53 values (1, 2); if @i = 1 begin merge #k53 t using #k53 s on 1 = 1 when not matched then update set a = 1; end else select 'ok'; drop table #k53
go
declare @i int; create table #k54 (a int, b int); insert #k54 values (1, 2); if @i = 1 begin select a from #k54 where (select 1, 2) = 1 end else select 'ok'; drop table #k54
go
declare @i int; create table #k55 (a int, b int); insert #k55 values (1, 2); if @i = 1 begin select case when a = 1 then null else null end from #k55 end else select 'ok'; drop table #k55
go
declare @i int; create table #k56 (a int, b int); insert #k56 values (1, 2); if @i = 1 begin select coalesce(null, null) from #k56 end else select 'ok'; drop table #k56
go
declare @i int; create table #k57 (a int, b int); insert #k57 values (1, 2); if @i = 1 begin select a = 1, @i = 2 from #k57 end else select 'ok'; drop table #k57
go
declare @i int; create table #k58 (a int, b int); insert #k58 values (1, 2); if @i = 1 begin select @i = a, b from #k58 end else select 'ok'; drop table #k58
go
declare @i int; create table #k59 (a int, b int); insert #k59 values (1, 2); if @i = 1 begin select nullif(null, a) from #k59 end else select 'ok'; drop table #k59
go
declare @i int; create table #k60 (a int, b int); insert #k60 values (1, 2); if @i = 1 begin select iif(a, 1, 2) from #k60 end else select 'ok'; drop table #k60
go
declare @i int; create table #k61 (a int, b int); insert #k61 values (1, 2); if @i = 1 begin select a from #k61 where a end else select 'ok'; drop table #k61
go
declare @i int; create table #k62 (a int, b int); insert #k62 values (1, 2); if @i = 1 begin select #k62.* a from #k62 end else select 'ok'; drop table #k62
go
declare @i int; create table #k63 (a int, b int); insert #k63 values (1, 2); if @i = 1 begin select x.* from #k63 end else select 'ok'; drop table #k63
go
declare @i int; create table #k64 (a int, b int); insert #k64 values (1, 2); if @i = 1 begin with c as (select a, 1 from #k64) select * from c end else select 'ok'; drop table #k64
go
declare @i int; create table #k65 (a int, b int); insert #k65 values (1, 2); if @i = 1 begin with c (x, y) as (select a from #k65) select * from c end else select 'ok'; drop table #k65
go
declare @i int; create table #k66 (a int, b int); insert #k66 values (1, 2); if @i = 1 begin with c as (select a from #k66 union all select a from c) select * from c end else select 'ok'; drop table #k66
go
declare @i int; create table #k67 (a int, b int); insert #k67 values (1, 2); if @i = 1 begin select * from (select a, a from #k67) x end else select 'ok'; drop table #k67
go
declare @i int; create table #k68 (a int, b int); insert #k68 values (1, 2); if @i = 1 begin select * from (select a, 1 from #k68) x end else select 'ok'; drop table #k68
go
declare @i int; create table #k69 (a int, b int); insert #k69 values (1, 2); if @i = 1 begin select * from (select a from #k69 order by a) x end else select 'ok'; drop table #k69
go
declare @i int; create table #k70 (a int, b int); insert #k70 values (1, 2); if @i = 1 begin declare cur cursor for select a, max(b) from #k70 end else select 'ok'; drop table #k70
go

-- ## writes 26
create table a (id int primary key, k int); insert a values (1, 1), (2, 2), (3, 200)
go
create view v as select d.id, d.k from a x join a d on d.id = x.id where d.k < 100 with check option
go
create view v2 as select d.id, d.k from a x join a d on d.k = x.id where d.k < 100 with check option
go
create view v3 as select d.id, d.k from a x join a d on d.id = x.k where d.k < 100 with check option
go
insert v values (50, 3); select id, k from a order by id
go
insert v values (51, 300)
go
insert v2 values (60, 1); select id, k from a order by id
go
insert v2 values (61, 61); select id, k from a order by id
go
insert v2 values (62, 77)
go
insert v3 values (70, 70); select id, k from a order by id
go
insert v3 values (71, 72)
go
insert v3 values (80, 81), (81, 80); select id, k from a order by id
go
update v set k = 5 where id = 1; select id, k from a order by id
go
update v set k = 500 where id = 1
go
update v2 set k = 2 where id = 1; select id, k from a order by id
go
update v2 set k = 90 where id = 2
go
update v3 set k = 1 where id = 1; select id, k from a order by id
go
update v3 set k = 95 where id = 70
go
update v set id = id + 1000 where id = 50; select id, k from a order by id
go
merge v using (select 200 id, 4 k) s on s.id = v.id when not matched then insert (id, k) values (s.id, s.k); select id, k from a order by id
go
merge v3 using (select 300 id, 300 k) s on s.id = v3.id when not matched then insert (id, k) values (s.id, 30);
go

-- ## writes 27
create table zz_ft (id int primary key, n int)
go
create trigger zz_tr on zz_ft after insert, update, delete as begin raiserror('z', 16, 1) end
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
update zz_ft set n = 2; select @@error e, @@rowcount r
go
merge zz_ft t using (select 1 k) s on t.id = s.k when matched then update set n = 1; select @@error e, @@rowcount r
go
delete zz_ft; select @@error e, @@rowcount r
go
insert zz_ft select 1, 1 where 1 = 0; select @@error e, @@rowcount r
go
drop trigger zz_tr
go
create trigger zz_tr on zz_ft after insert, update, delete as begin raiserror('z', 16, 1); print 'more' end
go
insert zz_ft values (1, 1); select @@error e, @@rowcount r
go
update zz_ft set n = 2; select @@error e, @@rowcount r
go
insert zz_ft values (2, 1)
go
select @@error e, @@rowcount r
go
drop trigger zz_tr
go
create trigger zz_tr on zz_ft instead of insert as begin raiserror('z', 16, 1) end
go
insert zz_ft values (5, 1); select @@error e, @@rowcount r
go
drop table zz_ft
go
-- reconnect
goto L1
begin transaction
L1: print 'L1'
go
-- reconnect
goto L1
rollback
L1: print 'L1'
go
-- reconnect
goto L1
rollback transaction
L1: print 'L1'
go
-- reconnect
goto L1
commit tran
L1: print 'L1'
go
-- reconnect
goto L1
begin distributed tran
L1: print 'L1'
go
-- reconnect
goto L1
declare c cursor local for select 1 a
open c
fetch next from c
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
insert #t values (1)
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
delete #t
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
update #t set i = 1
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
truncate table #t
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
insert #t default values
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
insert #t (i) select i from #t
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
delete from #t where i = 1
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
drop table #t
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
select * from #t t
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
select count(*) from #t group by i
L1: print 'L1'
go
-- reconnect
create table #t (i int)
go
goto L1
select i from #t order by i
L1: print 'L1'
go
-- reconnect
goto L1
if 1 = 0 select 1 else select 2
L1: print 'L1'
go
-- reconnect
goto L1
exec sp_executesql N'select 1'
L1: print 'L1'
go
-- reconnect
goto L1
return
L1: print 'L1'
go
-- reconnect
goto L1
raiserror('x', 16, 1)
L1: print 'L1'
go
-- reconnect
goto L1
throw 50001, 'x', 1
L1: print 'L1'
go
-- reconnect
goto L1
set nocount on
L1: print 'L1'
go
-- reconnect
goto L1
declare @x int
L1: print 'L1'
go
-- reconnect
goto L1
declare @x int = 1
L1: print 'L1'
go
-- reconnect
goto L1
print 'x'
L1: print 'L1'
go
-- reconnect
while 1 = 1 begin
break
L1: print 'L1'
end
goto L2
begin try select 1 end try begin catch throw
L3: print 'L3' end catch
L2: print 'L2'
go

