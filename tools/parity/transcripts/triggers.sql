-- ## triggers 1
create table zz_p (id int primary key, n int)
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade)
create table zz_g (id int primary key, cid int references zz_c on delete cascade)
create table zz_d (id int primary key, pid int references zz_p on delete set null on update set null)
insert zz_p values (1, 1), (2, 2), (3, 3); insert zz_c values (10, 1), (11, 1), (20, 2); insert zz_g values (100, 10), (101, 11), (200, 20); insert zz_d values (1, 1), (2, 2)
go
create trigger zz_tp on zz_p after delete, update as begin declare @a int, @b int, @c int, @d int, @e int; select @a = count(*) from deleted; select @b = count(*) from zz_p; select @c = count(*) from zz_c; select @d = count(*) from zz_g; select @e = count(pid) from zz_d; print concat('p ', @a, ' left ', @b, ' ', @c, ' ', @d, ' ', @e, ' nl ', @@nestlevel) end
go
create trigger zz_tc on zz_c after delete, update as begin declare @a int, @b int, @c int, @d int, @e int; select @a = count(*) from deleted; select @b = count(*) from zz_p; select @c = count(*) from zz_c; select @d = count(*) from zz_g; select @e = count(pid) from zz_d; print concat('c ', @a, ' left ', @b, ' ', @c, ' ', @d, ' ', @e, ' nl ', @@nestlevel) end
go
create trigger zz_tg on zz_g after delete, update as begin declare @a int, @b int, @c int, @d int, @e int; select @a = count(*) from deleted; select @b = count(*) from zz_p; select @c = count(*) from zz_c; select @d = count(*) from zz_g; select @e = count(pid) from zz_d; print concat('g ', @a, ' left ', @b, ' ', @c, ' ', @d, ' ', @e, ' nl ', @@nestlevel) end
go
create trigger zz_td on zz_d after delete, update as begin declare @a int, @b int, @c int, @d int, @e int; select @a = count(*) from deleted; select @b = count(*) from zz_p; select @c = count(*) from zz_c; select @d = count(*) from zz_g; select @e = count(pid) from zz_d; print concat('d ', @a, ' left ', @b, ' ', @c, ' ', @d, ' ', @e, ' nl ', @@nestlevel) end
go
delete zz_p where id = 1
select @@rowcount r
go
delete zz_p where id = 77
go
update zz_p set id = id + 10
go
update zz_p set n = 5
go
delete zz_p
go
insert zz_p values (1, 1); insert zz_c values (10, 1); insert zz_g values (100, 10); insert zz_d values (9, 1)
go
merge zz_p t using (select 1 id) s on t.id = s.id when matched then delete when not matched then insert values (5, 5);
go
drop table zz_g, zz_d, zz_c; drop table zz_p
go
-- reconnect
create table zz_p (id int primary key, n int)
create table zz_c (id int primary key, pid int references zz_p on delete cascade)
create table zz_e (id int primary key, pid int references zz_p)
create table zz_l (id int identity primary key, w varchar(20))
insert zz_p values (1, 1), (2, 2); insert zz_c values (10, 1), (20, 2); insert zz_e values (1, 1)
go
create trigger zz_tc on zz_c after delete as insert zz_l values ('c')
go
delete zz_p where id = 1; select @@identity i, scope_identity() s, @@rowcount r
go
delete zz_p; select @@identity i, scope_identity() s, @@rowcount r
go
insert zz_l values ('x'); select @@identity i
go
drop table zz_c, zz_e, zz_l; drop table zz_p
go
-- reconnect
create table zz_c (id int primary key, pid int, b varchar(5))
create table zz_p (id int primary key, n int)
alter table zz_c add foreign key (pid) references zz_p on delete cascade
create table zz_b (id int primary key, pid int references zz_p on delete cascade)
insert zz_p values (1, 1); insert zz_c values (10, 1, 'a'); insert zz_b values (5, 1)
go
create trigger zz_tp on zz_p after delete as print 'p'
go
create trigger zz_tb on zz_b after delete as print 'b'
go
create trigger zz_tc on zz_c after delete as print 'c'
go
delete zz_p
go
drop table zz_c, zz_b; drop table zz_p
go
-- reconnect
create table zz_p (id int primary key, n int)
create table zz_c (id int primary key, pid int references zz_p on delete cascade)
insert zz_p values (1, 1); insert zz_c values (10, 1)
go
create trigger zz_tp on zz_p instead of delete as begin print 'instead'; delete zz_p where id in (select id from deleted) end
go
create trigger zz_tc on zz_c after delete as print 'c'
go
delete zz_p where id = 1
go
drop table zz_c; drop table zz_p
go
-- reconnect
create table zz_p (id int primary key, n int)
create table zz_c (id int primary key, pid int references zz_p on delete cascade)
insert zz_p values (1, 1), (2, 2); insert zz_c values (10, 1), (20, 2)
go
create trigger zz_tc on zz_c after delete as begin print 'c'; raiserror('no', 16, 1) end
go
create trigger zz_tp on zz_p after delete as begin print 'p' end
go
delete zz_p where id = 1; select @@error e
go
alter trigger zz_tc on zz_c after delete as begin print 'c'; rollback end
go
delete zz_p where id = 2; print 'on'
go
select count(*) c from zz_p; select count(*) c from zz_c
go
drop table zz_c; drop table zz_p
go
-- reconnect
create table zz_p (id int primary key, n int)
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade)
create table zz_d (id int primary key, pid int references zz_p on delete set null on update cascade)
insert zz_p values (1, 1), (2, 2), (3, 3); insert zz_c values (10, 1), (20, 2); insert zz_d values (1, 1), (2, 2)
go
create trigger zz_tp1 on zz_p after delete as print concat('p del ', @@rowcount)
go
create trigger zz_tp2 on zz_p after update as print concat('p upd ', @@rowcount)
go
create trigger zz_tp3 on zz_p after insert as print concat('p ins ', @@rowcount)
go
create trigger zz_tc on zz_c after delete as print concat('c del ', @@rowcount)
go
create trigger zz_tc2 on zz_c after update as print concat('c upd ', @@rowcount)
go
create trigger zz_td on zz_d after delete, update as print concat('d ', @@rowcount)
go
merge zz_p t using (values (1, 0), (2, 5), (9, 9)) s (id, k) on t.id = s.id when matched and s.k = 0 then delete when matched then update set id = 50 when not matched then insert values (s.id, s.k);
go
delete zz_p output deleted.id into zz_o where id = 50
go
declare @o table (id int); delete zz_p output deleted.id into @o where id = 50; select id from @o
go
insert zz_p values (1, 1); insert zz_c values (30, 1), (31, 1)
go
begin tran; delete zz_p where id = 1; print concat('rc ', @@rowcount); rollback
go
drop trigger zz_tp1; drop trigger zz_tp2; drop trigger zz_tp3
go
delete zz_p where id = 1; print concat('rc ', @@rowcount)
go
drop table zz_c, zz_d; drop table zz_p
go

-- ## triggers 2
create table zz_p (id int primary key); create table zz_note (id int identity, n varchar(60))
go
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade)
create table zz_g (id int primary key, cid int references zz_c on delete cascade)
create table zz_d (id int primary key, pid int references zz_p on delete set null on update set null)
create table zz_k (pid int references zz_p)
insert zz_p values (1), (2), (3); insert zz_c values (10, 1), (11, 1), (20, 2); insert zz_g values (100, 10), (101, 11), (200, 20); insert zz_d values (1, 1), (2, 2); insert zz_k values (3)
go
create trigger zz_delp on zz_p after delete as declare @r int = @@rowcount; insert zz_note select concat('p del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updp on zz_p after update as declare @r int = @@rowcount; insert zz_note select concat('p upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delc on zz_c after delete as declare @r int = @@rowcount; insert zz_note select concat('c del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updc on zz_c after update as declare @r int = @@rowcount; insert zz_note select concat('c upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delg on zz_g after delete as declare @r int = @@rowcount; insert zz_note select concat('g del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updg on zz_g after update as declare @r int = @@rowcount; insert zz_note select concat('g upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_deld on zz_d after delete as declare @r int = @@rowcount; insert zz_note select concat('d del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updd on zz_d after update as declare @r int = @@rowcount; insert zz_note select concat('d upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
delete zz_p where id = 1
go
select string_agg(n, ',') within group (order by id) from zz_note; insert zz_note values ('x'); select cast(@@identity as int)
go
drop table zz_g, zz_d, zz_k, zz_c; drop table zz_p, zz_note
go
-- reconnect
create table zz_p (id int primary key); create table zz_note (id int identity, n varchar(60))
go
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade)
create table zz_g (id int primary key, cid int references zz_c on delete cascade)
create table zz_d (id int primary key, pid int references zz_p on delete set null on update set null)
create table zz_k (pid int references zz_p)
insert zz_p values (1), (2), (3); insert zz_c values (10, 1), (11, 1), (20, 2); insert zz_g values (100, 10), (101, 11), (200, 20); insert zz_d values (1, 1), (2, 2); insert zz_k values (3)
go
create trigger zz_delp on zz_p after delete as declare @r int = @@rowcount; insert zz_note select concat('p del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updp on zz_p after update as declare @r int = @@rowcount; insert zz_note select concat('p upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delc on zz_c after delete as declare @r int = @@rowcount; insert zz_note select concat('c del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updc on zz_c after update as declare @r int = @@rowcount; insert zz_note select concat('c upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delg on zz_g after delete as declare @r int = @@rowcount; insert zz_note select concat('g del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updg on zz_g after update as declare @r int = @@rowcount; insert zz_note select concat('g upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_deld on zz_d after delete as declare @r int = @@rowcount; insert zz_note select concat('d del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updd on zz_d after update as declare @r int = @@rowcount; insert zz_note select concat('d upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
update zz_p set id = id + 10 where id < 3
go
select string_agg(n, ',') within group (order by id) from zz_note; insert zz_note values ('x'); select cast(@@identity as int)
go
drop table zz_g, zz_d, zz_k, zz_c; drop table zz_p, zz_note
go
-- reconnect
create table zz_p (id int primary key); create table zz_note (id int identity, n varchar(60))
go
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade)
create table zz_g (id int primary key, cid int references zz_c on delete cascade)
create table zz_d (id int primary key, pid int references zz_p on delete set null on update set null)
create table zz_k (pid int references zz_p)
insert zz_p values (1), (2), (3); insert zz_c values (10, 1), (11, 1), (20, 2); insert zz_g values (100, 10), (101, 11), (200, 20); insert zz_d values (1, 1), (2, 2); insert zz_k values (3)
go
create trigger zz_delp on zz_p after delete as declare @r int = @@rowcount; insert zz_note select concat('p del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updp on zz_p after update as declare @r int = @@rowcount; insert zz_note select concat('p upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delc on zz_c after delete as declare @r int = @@rowcount; insert zz_note select concat('c del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updc on zz_c after update as declare @r int = @@rowcount; insert zz_note select concat('c upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delg on zz_g after delete as declare @r int = @@rowcount; insert zz_note select concat('g del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updg on zz_g after update as declare @r int = @@rowcount; insert zz_note select concat('g upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_deld on zz_d after delete as declare @r int = @@rowcount; insert zz_note select concat('d del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updd on zz_d after update as declare @r int = @@rowcount; insert zz_note select concat('d upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
merge zz_p t using (values (1, 0), (2, 5)) s (id, k) on t.id = s.id when matched and s.k = 0 then delete when matched then update set id = 50;
go
select string_agg(n, ',') within group (order by id) from zz_note; insert zz_note values ('x'); select cast(@@identity as int)
go
drop table zz_g, zz_d, zz_k, zz_c; drop table zz_p, zz_note
go
-- reconnect
create table zz_p (id int primary key); create table zz_note (id int identity, n varchar(60))
go
create table zz_c (id int primary key, pid int references zz_p on delete cascade on update cascade)
create table zz_g (id int primary key, cid int references zz_c on delete cascade)
create table zz_d (id int primary key, pid int references zz_p on delete set null on update set null)
create table zz_k (pid int references zz_p)
insert zz_p values (1), (2), (3); insert zz_c values (10, 1), (11, 1), (20, 2); insert zz_g values (100, 10), (101, 11), (200, 20); insert zz_d values (1, 1), (2, 2); insert zz_k values (3)
go
create trigger zz_delp on zz_p after delete as declare @r int = @@rowcount; insert zz_note select concat('p del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updp on zz_p after update as declare @r int = @@rowcount; insert zz_note select concat('p upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delc on zz_c after delete as declare @r int = @@rowcount; insert zz_note select concat('c del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updc on zz_c after update as declare @r int = @@rowcount; insert zz_note select concat('c upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_delg on zz_g after delete as declare @r int = @@rowcount; insert zz_note select concat('g del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updg on zz_g after update as declare @r int = @@rowcount; insert zz_note select concat('g upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_deld on zz_d after delete as declare @r int = @@rowcount; insert zz_note select concat('d del ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
create trigger zz_updd on zz_d after update as declare @r int = @@rowcount; insert zz_note select concat('d upd ', @r, ': ', (select count(*) from zz_p), ' ', (select count(*) from zz_c), ' ', (select count(*) from zz_g), ' ', (select count(pid) from zz_d))
go
delete zz_p
go
select string_agg(n, ',') within group (order by id) from zz_note; insert zz_note values ('x'); select cast(@@identity as int)
go
drop table zz_g, zz_d, zz_k, zz_c; drop table zz_p, zz_note
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
insert zz_n values (1); insert zz_t (a) values (1)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
insert zz_n values (1); if 1 = 0 delete zz_t
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
insert zz_n values (1); set ansi_warnings on; insert zz_t (a) values (1)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
insert zz_t (a) values (1); select nosuch from zz_t
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
select nosuch from zz_t; insert zz_t (a) values (1)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
exec zz_pr; insert zz_n values (2)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
begin try exec zz_pr end try begin catch insert zz_n values (error_number()) end catch
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings off
go
insert zz_n values (1); create table zz_m (a int, b as a + 1 persisted); insert zz_n values (2)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings on
go
insert zz_n values (1); set ansi_warnings off; begin try insert zz_t (a) values (1); end try begin catch insert zz_n values (2) end catch; insert zz_n values (3)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
set ansi_warnings on
go
insert zz_n values (1); set ansi_warnings off; if 1 = 0 insert zz_t (a) values (1); insert zz_n values (2)
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create table zz_t (a int primary key, b as a * 2 persisted); create table zz_n (i int)
go
create proc zz_pr @a int = 1 as insert zz_n values (0); if @a = 1 insert zz_t (a) values (1)
go
exec zz_pr 0; delete zz_n; set ansi_warnings off
go
exec zz_pr 0
go
select string_agg(i, ',') within group (order by i) from zz_n
go
set ansi_warnings on
drop table if exists zz_m
drop table zz_t, zz_n; drop proc zz_pr
go
-- reconnect
create proc #p as raiserror(50005, 10, 1)
go
declare @r int, @e int; begin try exec @r = #p; set @e = @@error; select concat(@r, '|', @e) end try begin catch select 'caught' end catch
go
-- reconnect
create proc #p as raiserror('bad %d', 0, 1, 'x')
go
declare @r int, @e int; begin try exec @r = #p; set @e = @@error; select concat(@r, '|', @e) end try begin catch select 'caught' end catch
go
-- reconnect
create proc #p as raiserror(50005, 10, 1); print 'x'
go
declare @r int, @e int; begin try exec @r = #p; set @e = @@error; select concat(@r, '|', @e) end try begin catch select 'caught' end catch
go
-- reconnect
create proc #p as raiserror(50005, 10, 1); return 3
go
declare @r int, @e int; begin try exec @r = #p; set @e = @@error; select concat(@r, '|', @e) end try begin catch select 'caught' end catch
go

-- ## triggers 3
create database zz_ddlt
go
use zz_ddlt
go
create trigger zz_dt on database for create_table as raiserror('ddl', 16, 1)
go
create table t1 (i int); select @@error e
go
create table t2 (i int)
go
select @@error e
go
raiserror('x', 16, 1); create table t3 (i int); select @@error e
go
disable trigger zz_dt on database
go
create trigger zz_dt2 on database for create_table as print concat('err ', @@error, ' rc ', @@rowcount)
go
raiserror('x', 16, 1); create table t4 (i int); select @@error e
go
create trigger zz_t on t4 after insert as print concat('err ', @@error, ' rc ', @@rowcount)
go
raiserror('x', 16, 1); insert t4 values (1); select @@error e
go
create trigger zz_u on t4 after update as return
go
raiserror('x', 16, 1); update t4 set i = 1; select @@error e
go
begin tran; insert t4 values (1); save tran s; rollback tran s; commit; select @@error e
go
use scratch
go
drop database zz_ddlt
go

