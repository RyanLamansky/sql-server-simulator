-- ## updates 1 upd_inner
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = isnull(u.w, -1) from t join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 2 upd_inner_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = isnull(u.w, -1) output deleted.id, deleted.v, inserted.v from t join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 3 del_inner
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t from t join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 4 del_inner_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t output deleted.id, deleted.s from t join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 5 upd_left
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = isnull(u.w, -1) from t left join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 6 upd_left_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = isnull(u.w, -1) output deleted.id, deleted.v, inserted.v from t left join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 7 del_left
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t from t left join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 8 del_left_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t output deleted.id, deleted.s from t left join u on u.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 9 upd_alias
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update x set v = isnull(u.w, -1) from t as x join u on u.id = x.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 10 upd_alias_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update x set v = isnull(u.w, -1) output deleted.id, deleted.v, inserted.v from t as x join u on u.id = x.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 11 del_alias
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete x from t as x join u on u.id = x.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 12 del_alias_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete x output deleted.id, deleted.s from t as x join u on u.id = x.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 13 upd_exists
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 from t where exists (select 1 from u where u.id = t.id); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 14 upd_exists_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 output deleted.id, deleted.v, inserted.v from t where exists (select 1 from u where u.id = t.id); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 15 del_exists
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t from t where exists (select 1 from u where u.id = t.id); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 16 del_exists_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t output deleted.id, deleted.s from t where exists (select 1 from u where u.id = t.id); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 17 upd_apply
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = a.w from t cross apply (select top 1 w from u where u.id = t.id order by w desc) a; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 18 upd_apply_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = a.w output deleted.id, deleted.v, inserted.v from t cross apply (select top 1 w from u where u.id = t.id order by w desc) a; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 19 del_apply
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t from t cross apply (select top 1 w from u where u.id = t.id order by w desc) a; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 20 del_apply_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t output deleted.id, deleted.s from t cross apply (select top 1 w from u where u.id = t.id order by w desc) a; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 21 upd_derived
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = a.w from t join (select id, sum(w) w from u group by id) a on a.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 22 upd_derived_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = a.w output deleted.id, deleted.v, inserted.v from t join (select id, sum(w) w from u group by id) a on a.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 23 del_derived
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t from t join (select id, sum(w) w from u group by id) a on a.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 24 del_derived_out
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete t output deleted.id, deleted.s from t join (select id, sum(w) w from u group by id) a on a.id = t.id; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 25 top_update
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update top (2) t set v = -1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 26 top_delete
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete top (2) from t; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 27 top_percent
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try delete top (50) percent from t; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 28 top_order_cte
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
with c as (select top 2 * from t order by v desc) update c set v = 0; select id, v, s, d from t order by id;
go

-- ## updates 29 delete_cte
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
with c as (select * from t where id > 2) delete from c; select id, v, s, d from t order by id;
go

-- ## updates 30 update_view_check
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
exec('create view tv as select id, v from t where v > 15 with check option'); begin try update tv set v = 1 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 31 update_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set id = id + 10 where id < 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 32 update_pk_dup
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 33 update_rowversion
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set rv = 0x01; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 34 update_identity
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
create table i (id int identity, v int); insert i values (1); begin try update i set id = 5; end try begin catch select error_number(), error_message() end catch;
go

-- ## updates 35 set_twice
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 1, v = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 36 set_unknown
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set nope = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 37 from_ambiguous
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 1 from t, t; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 38 from_other_target
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update u set w = 0 from t join u on u.id = t.id where t.id = 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 39 output_into_var
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @o table (id int, old int, new int); update t set v = v + 1 output deleted.id, deleted.v, inserted.v into @o; select * from @o order by id;
go

-- ## updates 40 output_action
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 1 output $action; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 41 delete_where_current
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare c cursor for select id from t order by id for update; open c; fetch next from c; delete t where current of c; close c; deallocate c; select id, v, s, d from t order by id;
go

-- ## updates 42 rowcount_set
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
set rowcount 2; update t set v = 0; set rowcount 0; select id, v, s, d from t order by id;
go

-- ## updates 43 truncate_after
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
delete t where id = 1; select @@rowcount; truncate table t; select count(*) from t;
go

-- ## updates 44 write_mutator
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
create table b (id int, s varchar(max)); insert b values (1, 'hello'); update b set s.write('J', 0, 1); update b set s.write(' world', null, 0); select s from b;
go

-- ## updates 45 update_check
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
alter table t add constraint ck check (v < 100); begin try update t set v = v * 5; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 46 update_fk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
create table p (id int primary key); create table c (pid int references p(id)); insert p values (1), (2); insert c values (1); begin try update p set id = 3 where id = 1; end try begin catch select error_number(), error_message() end catch; begin try delete p where id = 1; end try begin catch select error_number(), error_message() end catch; select id from p order by id;
go

-- ## updates 47 update_nondeterministic
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = u.w from t join u on u.id = t.id where t.id = 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 48 const_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 49 const_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 50 const_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 51 const_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 52 const_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 53 const_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = 0 where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 54 expr_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = v * 2 + 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 55 expr_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = v * 2 + 1 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 56 expr_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = v * 2 + 1 where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 57 expr_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = v * 2 + 1 where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 58 expr_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = v * 2 + 1 where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 59 expr_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = v * 2 + 1 where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 60 swap_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = id, s = cast(v as varchar(10)); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 61 swap_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = id, s = cast(v as varchar(10)) where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 62 swap_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = id, s = cast(v as varchar(10)) where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 63 swap_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = id, s = cast(v as varchar(10)) where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 64 swap_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = id, s = cast(v as varchar(10)) where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 65 swap_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = id, s = cast(v as varchar(10)) where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 66 var_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @x int; begin try update t set @x = v, v = @x + 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 67 var_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @x int; begin try update t set @x = v, v = @x + 1 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 68 var_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @x int; begin try update t set @x = v, v = @x + 1 where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 69 var_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @x int; begin try update t set @x = v, v = @x + 1 where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 70 var_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @x int; begin try update t set @x = v, v = @x + 1 where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 71 var_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
declare @x int; begin try update t set @x = v, v = @x + 1 where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 72 compound_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v += 5, s += 'z'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 73 compound_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v += 5, s += 'z' where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 74 compound_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v += 5, s += 'z' where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 75 compound_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v += 5, s += 'z' where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 76 compound_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v += 5, s += 'z' where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 77 compound_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v += 5, s += 'z' where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 78 dec_over_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set d = d * 1000; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 79 dec_over_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set d = d * 1000 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 80 dec_over_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set d = d * 1000 where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 81 dec_over_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set d = d * 1000 where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 82 dec_over_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set d = d * 1000 where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 83 dec_over_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set d = d * 1000 where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 84 str_trunc_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = s + 'abcdefghijk'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 85 str_trunc_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = s + 'abcdefghijk' where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 86 str_trunc_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = s + 'abcdefghijk' where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 87 str_trunc_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = s + 'abcdefghijk' where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 88 str_trunc_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = s + 'abcdefghijk' where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 89 str_trunc_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = s + 'abcdefghijk' where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 90 null_notnull_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 91 null_notnull_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = null where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 92 null_notnull_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = null where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 93 null_notnull_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = null where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 94 null_notnull_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = null where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 95 null_notnull_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = null where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 96 default_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = default; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 97 default_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = default where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 98 default_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = default where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 99 default_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = default where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 100 default_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = default where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 101 default_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set s = default where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 102 subq_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select max(w) from u where u.id = t.id); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 103 subq_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select max(w) from u where u.id = t.id) where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 104 subq_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select max(w) from u where u.id = t.id) where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 105 subq_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select max(w) from u where u.id = t.id) where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 106 subq_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select max(w) from u where u.id = t.id) where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 107 subq_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select max(w) from u where u.id = t.id) where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 108 subq_multi_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select w from u where u.id = t.id); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 109 subq_multi_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select w from u where u.id = t.id) where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 110 subq_multi_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select w from u where u.id = t.id) where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 111 subq_multi_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select w from u where u.id = t.id) where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 112 subq_multi_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select w from u where u.id = t.id) where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 113 subq_multi_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = (select w from u where u.id = t.id) where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 114 case_none
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = case when id % 2 = 0 then -v else v end; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 115 case_pk
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = case when id % 2 = 0 then -v else v end where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 116 case_range
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = case when id % 2 = 0 then -v else v end where id between 2 and 3; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 117 case_null
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = case when id % 2 = 0 then -v else v end where s is null; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 118 case_in
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = case when id % 2 = 0 then -v else v end where id in (select id from u); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go

-- ## updates 119 case_empty
create table t (id int primary key, v int not null, s varchar(10) null, d decimal(5, 2) null, rv rowversion);
create table u (id int, w int, s varchar(10));
insert t (id, v, s, d) values (1, 10, 'a', 1.5), (2, 20, 'b', null), (3, 30, null, 3.25), (4, 40, 'd', 4);
insert u values (2, 200, 'B'), (3, 300, 'C'), (3, 301, 'C2'), (5, 500, 'E');
go
begin try update t set v = case when id % 2 = 0 then -v else v end where 1 = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s, d from t order by id;
go
