-- ## merge-shapes 1 table_upd_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 2 table_upd_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 3 table_upd_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 4 table_del_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 5 table_del_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 6 table_del_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 7 table_bysrc_del_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when not matched by source then delete; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 8 table_bysrc_del_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when not matched by source then delete output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 9 table_bysrc_del_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when not matched by source then delete output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 10 table_bysrc_upd_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 11 table_bysrc_upd_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 12 table_bysrc_upd_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 13 table_all3_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 14 table_all3_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 15 table_all3_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 16 table_ins_only_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 17 table_ins_only_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 18 table_ins_only_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 19 table_ins_default_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when not matched then insert default values; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 20 table_ins_default_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using src as s on t.id = s.id when not matched then insert default values output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 21 table_ins_default_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using src as s on t.id = s.id when not matched then insert default values output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 22 derived_upd_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 23 derived_upd_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 24 derived_upd_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 25 derived_del_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 26 derived_del_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 27 derived_del_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 28 derived_bysrc_del_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched by source then delete; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 29 derived_bysrc_del_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched by source then delete output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 30 derived_bysrc_del_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched by source then delete output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 31 derived_bysrc_upd_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 32 derived_bysrc_upd_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 33 derived_bysrc_upd_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 34 derived_all3_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 35 derived_all3_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 36 derived_all3_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 37 derived_ins_only_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 38 derived_ins_only_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 39 derived_ins_only_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 40 derived_ins_default_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched then insert default values; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 41 derived_ins_default_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched then insert default values output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 42 derived_ins_default_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where id > 2) as s on t.id = s.id when not matched then insert default values output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 43 values_upd_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 44 values_upd_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 45 values_upd_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 46 values_del_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 47 values_del_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 48 values_del_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 49 values_bysrc_del_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched by source then delete; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 50 values_bysrc_del_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched by source then delete output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 51 values_bysrc_del_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched by source then delete output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 52 values_bysrc_upd_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 53 values_bysrc_upd_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 54 values_bysrc_upd_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 55 values_all3_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 56 values_all3_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 57 values_all3_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 58 values_ins_only_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched then insert values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 59 values_ins_only_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 60 values_ins_only_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 61 values_ins_default_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched then insert default values; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 62 values_ins_default_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched then insert default values output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 63 values_ins_default_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (values (2, 222, 'x'), (5, 555, 'y')) as s0 (id, v, s) on t.id = s.id when not matched then insert default values output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 64 dup_upd_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 65 dup_upd_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 66 dup_upd_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 67 dup_del_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 68 dup_del_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 69 dup_del_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 70 dup_bysrc_del_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched by source then delete; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 71 dup_bysrc_del_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched by source then delete output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 72 dup_bysrc_del_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched by source then delete output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 73 dup_bysrc_upd_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 74 dup_bysrc_upd_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 75 dup_bysrc_upd_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 76 dup_all3_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 77 dup_all3_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 78 dup_all3_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 79 dup_ins_only_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 80 dup_ins_only_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 81 dup_ins_only_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 82 dup_ins_default_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched then insert default values; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 83 dup_ins_default_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched then insert default values output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 84 dup_ins_default_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src union all select 2, 9, 'z') as s on t.id = s.id when not matched then insert default values output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 85 empty_upd_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 86 empty_upd_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 87 empty_upd_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched then update set v = s.v, s = s.s when not matched then insert (id, v, s) values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 88 empty_del_ins_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 89 empty_del_ins_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 90 empty_del_ins_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched then delete when not matched by target then insert (id, v) values (s.id, s.v) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 91 empty_bysrc_del_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched by source then delete; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 92 empty_bysrc_del_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched by source then delete output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 93 empty_bysrc_del_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched by source then delete output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 94 empty_bysrc_upd_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 95 empty_bysrc_upd_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 96 empty_bysrc_upd_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched and s.v > 250 then update set v = -1 when not matched by source and t.v < 15 then update set v = 0 output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 97 empty_all3_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone'; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 98 empty_all3_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 99 empty_all3_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when matched and t.id = 2 then delete when matched then update set v = t.v + s.v when not matched then insert (id, v) values (s.id, s.v) when not matched by source then update set s = 'gone' output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 100 empty_ins_only_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 101 empty_ins_only_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 102 empty_ins_only_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched then insert values (s.id, s.v, s.s) output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 103 empty_ins_default_0
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched then insert default values; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 104 empty_ins_default_1
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched then insert default values output $action, inserted.id, deleted.id, inserted.v; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 105 empty_ins_default_2
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
declare @o table (a nvarchar(10)); begin try merge t using (select id, v, s from src where 1 = 0) as s on t.id = s.id when not matched then insert default values output $action into @o (a); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select a, count(*) from @o group by a order by a; select id, v, s from t order by id;
go

-- ## merge-shapes 106 top
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge top (1) t using src as s on t.id = s.id when matched then update set v = 0; select id, v, s from t order by id;
go

-- ## merge-shapes 107 hold
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t with (holdlock) using src as s on t.id = s.id when matched then update set v = 1; select id, v, s from t order by id;
go

-- ## merge-shapes 108 no_semicolon
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try exec('merge t using src as s on t.id = s.id when matched then delete') end try begin catch select error_number(), error_message() end catch;
go

-- ## merge-shapes 109 two_matched_update
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try exec('merge t using src as s on t.id = s.id when matched then update set v = 1 when matched then update set v = 2;') end try begin catch select error_number(), error_message() end catch;
go

-- ## merge-shapes 110 insert_identity
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
create table i (id int identity, v int); merge i using src as s on 1 = 0 when not matched then insert (v) values (s.v) output inserted.id, inserted.v;
go

-- ## merge-shapes 111 update_key
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t using src as s on t.id = s.id when matched then update set id = s.id + 100; select id, v, s from t order by id;
go

-- ## merge-shapes 112 rowversion_out
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t using src as s on t.id = s.id when matched then update set v = v output case when inserted.rv <> deleted.rv then 1 else 0 end changed;
go

-- ## merge-shapes 113 on_constant_false
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t using src as s on 1 = 0 when not matched then insert (id, v) values (s.id + 10, s.v); select id, v, s from t order by id;
go

-- ## merge-shapes 114 target_cte
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
with c as (select id, v from t where id > 1) merge c using src as s on c.id = s.id when matched then update set v = 7; select id, v, s from t order by id;
go

-- ## merge-shapes 115 target_view
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
exec('create view tv as select id, v from t'); merge tv using src as s on tv.id = s.id when matched then update set v = 8; select id, v, s from t order by id;
go

-- ## merge-shapes 116 check_violation
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
alter table t add constraint ck check (v < 1000); begin try merge t using (values (1, 5000)) x (id, v) on t.id = x.id when matched then update set v = x.v; end try begin catch select error_number(), error_message() end catch; select id, v, s from t order by id;
go

-- ## merge-shapes 117 trigger_counts
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
exec('create trigger tr on t after insert, update, delete as select (select count(*) from inserted) i, (select count(*) from deleted) d'); merge t using src as s on t.id = s.id when matched then update set v = 0 when not matched then insert (id, v) values (s.id, s.v) when not matched by source then delete;
go

-- ## merge-shapes 118 output_into_table
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
create table log (act nvarchar(10), id int); merge t using src as s on t.id = s.id when matched then update set v = 0 when not matched then insert (id, v) values (s.id, s.v) output $action, inserted.id into log; select * from log order by id;
go

-- ## merge-shapes 119 action_in_where
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
begin try exec('select * from (merge t using src as s on t.id = s.id when matched then update set v = 0 output $action a) x where a = ''UPDATE''') end try begin catch select error_number(), error_message() end catch;
go

-- ## merge-shapes 120 composable_insert
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
create table log2 (a nvarchar(10)); insert log2 select a from (merge t using src as s on t.id = s.id when matched then update set v = 0 output $action a) x where a = 'UPDATE'; select * from log2;
go

-- ## merge-shapes 121 null_on
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t using (select null id, 1 v) s on t.id = s.id when not matched then insert (id, v) values (99, s.v); select id, v, s from t order by id;
go

-- ## merge-shapes 122 collation_on
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t using (select 1 id, 'A' s) x on t.s = x.s when matched then update set v = 77; select id, v, s from t order by id;
go

-- ## merge-shapes 123 serializable_hint
create table t (id int primary key, v int not null, s varchar(10) null, rv rowversion);
create table src (id int, v int, s varchar(10));
insert t (id, v, s) values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null);
insert src values (2, 200, 'B'), (3, 300, 'C'), (4, 400, 'D');
go
merge t with (serializable) using src as s on t.id = s.id when not matched then insert (id, v) values (s.id, s.v); select id, v, s from t order by id;
go
-- ## merge-shapes 124 the order an upsert returns its rows in
create table pets (id bigint identity primary key, user_id bigint, name varchar(40)); create index ixu on pets(user_id); insert pets values (1, 'p1'), (1, 'p2'), (2, 'p3')
go
merge into pets using (values (1, 'p2', 2), (1, 'p1', 1), (1, 'new', null)) as e (user_id, name, id) on pets.id = e.id when matched then update set user_id = e.user_id when not matched then insert (user_id, name) values (e.user_id, e.name) output inserted.id, inserted.name, $action;
go
merge into pets using (values (1, 'new2', null), (1, 'p2', 2), (1, 'new3', null), (1, 'p1', 1)) as e (user_id, name, id) on pets.id = e.id when matched then update set user_id = e.user_id when not matched then insert (user_id, name) values (e.user_id, e.name) output inserted.id, inserted.name, $action;
go
merge into pets using (values (1, 'n4', null), (1, 'p3', 3), (1, 'n5', null), (1, 'p1', 1)) as e (user_id, name, id) on pets.id = e.id when matched then update set name = e.name when not matched then insert (user_id, name) values (e.user_id, e.name) output inserted.id, inserted.name, $action;
go
create table nk (id int identity, code varchar(10) primary key, v int); insert nk values ('m', 1), ('c', 2), ('x', 3)
go
merge nk using (values ('x', 9), ('b', 8), ('c', 7), ('a', 6)) s(code, v) on nk.code = s.code when matched then update set v = s.v when not matched then insert values (s.code, s.v) output $action, inserted.code, inserted.id;
go
merge nk using (values ('x', 9), ('b2', 8), ('c', 7), ('a2', 6)) s(code, v) on nk.code = s.code when matched then delete when not matched then insert values (s.code, s.v) output $action, inserted.code, deleted.code, inserted.id;
go
create table h (id int, v int); insert h values (3, 1), (1, 1), (2, 1)
go
merge h using (values (2, 9), (7, 8), (3, 7), (5, 6)) s(id, v) on h.id = s.id when matched then update set v = s.v when not matched then insert values (s.id, s.v) output $action, inserted.id;
go
create table src (id int primary key, v int); insert src values (1, 10), (2, 20), (8, 80), (9, 90)
go
merge h using src s on h.id = s.id when matched then update set v = s.v when not matched then insert values (s.id, s.v) output $action, inserted.id;
go
merge nk using (select * from (values ('q', 9), ('m', 8), ('g', 7)) q(code, v)) s on nk.code = s.code when matched then update set v = s.v when not matched then insert values (s.code, s.v) output $action, inserted.code;
go
merge into pets using (values (1, 'p2', 2), (1, 'p1', 1)) as e (user_id, name, id) on pets.id = e.id when matched then update set user_id = e.user_id when not matched then insert (user_id, name) values (e.user_id, e.name) output inserted.id, inserted.name, $action;
go
merge into pets using (values (1, 'z2', null), (1, 'z1', null)) as e (user_id, name, id) on pets.id = e.id when matched then update set user_id = e.user_id when not matched then insert (user_id, name) values (e.user_id, e.name) output inserted.id, inserted.name, $action;
go
merge into pets using (values (1, 'p2', 2), (1, 'p1', 1), (1, 'nn', null)) as e (user_id, name, id) on pets.id = e.id when matched then update set user_id = e.user_id, name = e.name when not matched then insert (user_id, name) values (e.user_id, e.name) when not matched by source and pets.id > 8 then delete output isnull(inserted.id, deleted.id), $action;
go
select * from pets order by id
go
-- ## merge-shapes 125 the same by key type and clause
create table m1 (k int not null primary key, v int)
go
insert m1 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m1 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m1.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m2 (k bigint not null primary key, v int)
go
insert m2 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m2 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m2.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m3 (k smallint not null primary key, v int)
go
insert m3 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m3 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m3.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m4 (k decimal(10,0) not null primary key, v int)
go
insert m4 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m4 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m4.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m5 (k varchar(10) not null primary key, v int)
go
insert m5 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m5 using (values ('3', 9), ('9', 9), ('1', 9), ('7', 9)) as e (k, v) on m5.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m6 (k nvarchar(10) not null primary key, v int)
go
insert m6 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m6 using (values (N'3', 9), (N'9', 9), (N'1', 9), (N'7', 9)) as e (k, v) on m6.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m7 (k datetime not null primary key, v int)
go
insert m7 (k, v) values ('20240101', 1), ('20240103', 1)
go
merge m7 using (values (cast('20240103' as datetime), 9), ('20240109', 9), ('20240101', 9), ('20240107', 9)) as e (k, v) on m7.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m8 (k uniqueidentifier not null primary key, v int)
go
insert m8 (k, v) values ('00000001-0000-0000-0000-000000000000', 1), ('00000003-0000-0000-0000-000000000000', 1)
go
merge m8 using (values (cast('00000003-0000-0000-0000-000000000000' as uniqueidentifier), 9), ('00000009-0000-0000-0000-000000000000', 9), ('00000001-0000-0000-0000-000000000000', 9)) as e (k, v) on m8.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m9 (k int identity primary key, v int)
go
insert m9 (v) values (1), (1), (1), (1)
go
merge m9 using (values (3, 9), (null, 9), (1, 9), (null, 8)) as e (k, v) on m9.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
create table m10 (k bigint identity primary key, v int)
go
insert m10 (v) values (1), (1), (1), (1)
go
merge m10 using (values (3, 9), (null, 9), (1, 9), (null, 8)) as e (k, v) on m10.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
create table m11 (k int identity primary key nonclustered, v int)
go
insert m11 (v) values (1), (1), (1), (1)
go
merge m11 using (values (3, 9), (null, 9), (1, 9), (null, 8)) as e (k, v) on m11.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
create table m12 (k int identity primary key nonclustered, v int, index c clustered (v))
go
insert m12 (v) values (1), (1), (1), (1)
go
merge m12 using (values (3, 9), (null, 9), (1, 9), (null, 8)) as e (k, v) on m12.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
create table m13 (k int identity unique, v int)
go
insert m13 (v) values (1), (1), (1), (1)
go
merge m13 using (values (3, 9), (null, 9), (1, 9), (null, 8)) as e (k, v) on m13.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
create table m14 (k int not null primary key, v int)
go
insert m14 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m14 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on e.k = m14.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m15 (k int not null primary key, v int)
go
insert m15 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m15 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m15.k = e.k and m15.v = 1 when matched then update set v = e.v when not matched then insert (k, v) values (e.k + 20, e.v) output inserted.k, $action;
go
create table m16 (k int not null, v int, w int, primary key (k, v))
go
insert m16 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m16 using (values (3, 1, 9), (9, 1, 9), (1, 1, 9), (7, 1, 9)) as e (k, v, w) on m16.k = e.k and m16.v = e.v when matched then update set w = e.w when not matched then insert (k, v, w) values (e.k, e.v, e.w) output inserted.k, $action;
go
create table m17 (k int not null primary key, v int)
go
insert m17 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m17 using (select * from (values (3, 9), (9, 9), (1, 9), (7, 9)) q(k, v)) e on m17.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m18 (k int not null primary key, v int)
go
insert m18 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m18 using (select 9 as k, 9 as v) e on m18.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m19 (k int not null primary key, v int)
go
insert m19 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m19 using (select 3 k, 9 v union all select 9, 9 union all select 1, 9) e on m19.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m20 (k int not null primary key, v int)
go
insert m20 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m20 using (values (3, 9), (1, 9)) as e (k, v) on m20.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m21 (k int not null primary key, v int)
go
insert m21 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m21 using (values (9, 9), (7, 9)) as e (k, v) on m21.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table m22 (k int not null primary key, v int)
go
insert m22 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m22 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m22.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, inserted.v, $action;
go
create table m23 (k int not null primary key, v int, index x (v))
go
insert m23 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m23 using (values (3, 9), (9, 9), (1, 9), (7, 9)) as e (k, v) on m23.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
create table sh (k int, v int); insert sh values (3, 9), (9, 9), (1, 9), (7, 9)
go
create table m24 (k int not null primary key, v int)
go
insert m24 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1)
go
merge m24 using sh e on m24.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.k, e.v) output inserted.k, $action;
go
declare @s table (k int, v int); insert @s values (3, 9), (9, 9), (1, 9), (7, 9); create table zt1 (k int not null primary key, v int); insert zt1 values (1, 1), (2, 1), (3, 1); merge zt1 using @s e on zt1.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;
go
create table zt2 (k int not null primary key, v int); insert zt2 values (1, 1), (2, 1), (3, 1); merge zt2 using (values (3, 9), (9, 9), (1, 9), (7, 9)) e(k, v) on zt2.k = e.k when not matched then insert values (e.k, e.v) output inserted.k, $action;
go
create table zt3 (k int not null primary key, v int); insert zt3 values (1, 1), (2, 1), (3, 1); merge zt3 using (values (3, 9), (9, 9), (1, 9), (7, 9)) e(k, v) on zt3.k = e.k when matched then update set v = e.v output inserted.k, $action;
go
create table zt4 (k int not null primary key, v int); insert zt4 values (1, 1), (2, 1), (3, 1); merge zt4 using (values (3, 9), (9, 9), (1, 9), (7, 9)) e(k, v) on zt4.k = e.k when matched then delete output deleted.k, $action;
go
-- ## merge-shapes 126 the same by what is known unique
/* dup */ create table q1 (k int not null primary key, v int); insert q1 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q1 using (values (3, 101), (9, 102), (1, 103), (9, 104), (7, 105)) as e (k, v) on q1.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* key last */ create table q2 (k int not null primary key, v int); insert q2 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q2 using (values (101, 3), (102, 9), (103, 1), (105, 7)) as e (v, k) on q2.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* key last, other dup */ create table q3 (k int not null primary key, v int); insert q3 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q3 using (values (100, 3), (100, 1)) as e (v, k) on q3.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* key first, other dup */ create table q4 (k int not null primary key, v int); insert q4 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q4 using (values (3, 100), (1, 100)) as e (k, v) on q4.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* id, no null */ create table q5 (k int identity primary key, v int); insert q5 (v) values (1), (1), (1), (1); merge q5 using (values (3, 101), (9, 102), (1, 103), (7, 105)) as e (k, v) on q5.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
/* id, one null */ create table q6 (k int identity primary key, v int); insert q6 (v) values (1), (1), (1), (1); merge q6 using (values (3, 101), (null, 102), (1, 103), (7, 105)) as e (k, v) on q6.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
/* id, null last */ create table q7 (k int identity primary key, v int); insert q7 (v) values (1), (1), (1), (1); merge q7 using (values (3, 101), (1, 103), (null, 105)) as e (k, v) on q7.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
/* id, nonull, key last */ create table q8 (k int identity primary key, v int); insert q8 (v) values (1), (1), (1), (1); merge q8 using (values (101, 3), (102, 9), (103, 1), (105, 7)) as e (v, k) on q8.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
/* id, nonull, key last, other dup */ create table q9 (k int identity primary key, v int); insert q9 (v) values (1), (1), (1), (1); merge q9 using (values (1, 3), (1, 9), (1, 1), (1, 7)) as e (v, k) on q9.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;
go
/* nonull, key last, other dup */ create table q10 (k int not null primary key, v int); insert q10 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q10 using (values (1, 3), (1, 2), (1, 1), (1, 4)) as e (v, k) on q10.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* three columns, key last */ create table q11 (k int not null primary key, v int, w varchar(9)); insert q11 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q11 using (values (1, 'b', 3), (1, 'a', 2), (1, 'c', 1)) as e (v, w, k) on q11.k = e.k when matched then update set v = e.v when not matched then insert (k, v, w) values (e.k, e.v, e.w) output inserted.k, $action;
go
/* three columns, key first */ create table q12 (k int not null primary key, v int, w varchar(9)); insert q12 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q12 using (values (3, 1, 'b'), (2, 1, 'a'), (1, 1, 'c')) as e (k, v, w) on q12.k = e.k when matched then update set v = e.v when not matched then insert (k, v, w) values (e.k, e.v, e.w) output inserted.k, $action;
go
/* expr */ create table q13 (k int not null primary key, v int); insert q13 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q13 using (values (3, 101), (9, 102), (1, 103), (7, 105)) as e (k, v) on q13.k = e.k + 0 when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* desc */ create table q14 (k int not null, v int, constraint c_q14 primary key (k desc)); insert q14 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q14 using (values (1, 101), (null, 102), (3, 103), (null, 105)) as e (k, v) on q14.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* idx */ create table q15 (k int not null primary key, v int, u int, index x unique (u)); insert q15 values (1, 1, 1), (2, 1, 2), (3, 1, 3); merge q15 using (values (3, 101), (null, 102), (1, 103), (null, 105)) as e (k, v) on q15.u = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* idx rev */ create table q16 (k int not null primary key, v int, u int, index x unique (u)); insert q16 values (1, 1, 3), (2, 1, 1), (3, 1, 2); merge q16 using (values (3, 101), (null, 102), (1, 103), (2, 105)) as e (k, v) on q16.u = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* noidx */ create table q17 (k int not null primary key, v int, u int); insert q17 values (1, 1, 3), (2, 1, 1), (3, 1, 2); merge q17 using (values (3, 101), (null, 102), (1, 103), (2, 105)) as e (k, v) on q17.u = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* noidx nonull */ create table q18 (k int not null primary key, v int, u int); insert q18 values (1, 1, 3), (2, 1, 1), (3, 1, 2); merge q18 using (values (3, 101), (9, 102), (1, 103), (2, 105)) as e (k, v) on q18.u = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* heap */ create table q19 (k int, v int); insert q19 values (3, 1), (1, 1), (2, 1); merge q19 using (values (3, 101), (null, 102), (1, 103), (2, 105)) as e (k, v) on q19.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* heap dup */ create table q20 (k int, v int); insert q20 values (3, 1), (1, 1), (2, 1); merge q20 using (values (3, 101), (9, 102), (1, 103), (9, 105)) as e (k, v) on q20.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* two-col */ create table q21 (k int not null, v int not null, w int, primary key (k, v)); insert q21 (k, v) values (1, 1), (2, 1), (3, 1); merge q21 using (values (3, 1, 101), (null, 1, 102), (1, 1, 103), (2, 7, 105)) as e (k, v, w) on q21.k = e.k and q21.v = e.v when matched then update set w = e.w when not matched then insert (k, v, w) values (e.w, e.v, e.w) output inserted.k, $action;
go
/* text null */ create table q22 (k varchar(9) not null primary key, v int); insert q22 values ('a', 1), ('c', 1); merge q22 using (values ('c', 101), (null, 102), ('a', 103), ('z', 105)) as e (k, v) on q22.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* subq unique */ create table q23 (k int not null primary key, v int); insert q23 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q23 using (select distinct k, max(v) v from (values (3, 101), (9, 102), (1, 103), (7, 105)) q(k, v) group by k) e on q23.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
/* param-like */ create table q24 (k int not null primary key, v int); insert q24 (k, v) values (1, 1), (2, 1), (3, 1), (4, 1); merge q24 using (select cast(k as int) k, v from (values (3, 101), (9, 102), (1, 103), (7, 105)) q(k, v)) e on q24.k = e.k when matched then update set v = e.v when not matched then insert (k, v) values (e.v, e.v) output inserted.k, $action;
go
-- ## merge-shapes 127 the same over parameters
create table t (k int identity primary key, v int); insert t values (1), (1), (1), (1); create table d (k int not null primary key, v int); insert d values (1, 1), (2, 1), (3, 1)
go
exec sp_executesql N'merge t using (values (@a, @b), (@c, @d)) e(k, v) on t.k = e.k when matched then update set v = e.v when not matched then insert (v) values (e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int', 3, 101, 1, 102
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 3, 101, 9, 102, 1, 103
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 30, 101, 19, 102, 25, 103
go
exec sp_executesql N'merge t using (values (@a, 0), (@c, 1), (@e, 2)) e(v, p) on 1 = 0 when not matched then insert (v) values (e.v) output inserted.k, e.p, $action;', N'@a int, @c int, @e int', 30, 19, 25
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 40, 101, 9, 102, 35, 103
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when matched then update set v = e.v output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 3, 101, 9, 102, 1, 103
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when matched then delete output deleted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 3, 101, 9, 102, 1, 103
go
create table h (k int, v int); insert h values (3, 1), (1, 1), (2, 1); create table h2 (k int, v int, index x clustered (k)); insert h2 values (3, 1), (1, 1), (2, 1); create table h3 (k int, v int, index x (k)); insert h3 values (3, 1), (1, 1), (2, 1)
go
exec sp_executesql N'merge h using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on h.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 1, 101, 9, 102, 3, 103
go
exec sp_executesql N'merge h2 using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on h2.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 3, 101, 9, 102, 1, 103
go
exec sp_executesql N'merge h3 using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on h3.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 1, 101, 9, 102, 3, 103
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when matched and e.v > 0 then update set v = e.v when matched then delete when not matched then insert values (e.k, e.v) output isnull(inserted.k, deleted.k), $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 40, 101, 11, 102, 35, 0
go
exec sp_executesql N'merge d using (select @a k, @b v) e on d.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) output inserted.k, $action;', N'@a int, @b int', 2, 101
go
exec sp_executesql N'merge d using (values (@a, @b), (@c, @d), (@e, @f)) e(k, v) on d.k = e.k when matched then update set v = e.v when not matched then insert values (e.k, e.v) when not matched by source then delete output isnull(inserted.k, deleted.k), $action;', N'@a int, @b int, @c int, @d int, @e int, @f int', 70, 101, 11, 102, 2, 103
go
-- ## merge-shapes 128 identity values of an upsert by key and type
create table s (k int, v int, c varchar(9), d datetime2, e bigint); insert s values (13, 1, '13', '2026-01-13', 13), (8, 1, '8', '2026-01-08', 8), (7, 1, '7', '2026-01-07', 7), (2, 1, '2', '2026-01-02', 2), (30, 1, '30', '2026-01-30', 30), (1, 1, '1', '2026-01-01', 1)
go
create table a (r int identity, k int primary key, v int); create table b (r int identity, k int primary key nonclustered, v int); create table c (r int identity, k int unique, v int); create table d (r int identity, k varchar(9) primary key, v int); create table e (r int identity, k datetime primary key, v int); create table f (r int identity, k bigint primary key, v int); create table g (r int identity, k int unique clustered, v int); create table h (r int identity, k nvarchar(9) primary key, v int); create table i (r int identity primary key, k int, v int, unique (k)); create table j (r int identity, k smallint primary key, v int)
go
merge a t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge d t using s on t.k = s.c when matched then update set v = s.v when not matched then insert (k, v) values (s.c, s.v) output inserted.r, inserted.k;
go
merge f t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge g t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge h t using s on t.k = s.c when matched then update set v = s.v when not matched then insert (k, v) values (s.c, s.v) output inserted.r, inserted.k;
go
merge j t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table a
go
merge a t using s on t.k = s.c when matched then update set v = s.v when not matched then insert (k, v) values (s.c, s.v) output inserted.r, inserted.k;
go
truncate table a
go
merge a t using s on t.k = s.e when matched then update set v = s.v when not matched then insert (k, v) values (s.e, s.v) output inserted.r, inserted.k;
go
truncate table a
go
truncate table a
go
truncate table a
go
merge a t using s on t.k = s.k and s.v = 1 when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table a; truncate table b
go
declare @p int = 9, @q int = 4, @x int = 6; merge a t using (values (@p, 1), (@q, 1), (@x, 1)) s (k, v) on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table a
go
declare @p bigint = 9, @q bigint = 4, @x bigint = 6; merge a t using (values (@p, 1), (@q, 1), (@x, 1)) s (k, v) on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table f
go
declare @p int = 9, @q int = 4, @x int = 6; merge f t using (values (@p, 1), (@q, 1), (@x, 1)) s (k, v) on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table h
go
declare @p varchar(9) = '9', @q varchar(9) = '4', @x varchar(9) = '6'; merge h t using (values (@p, 1), (@q, 1), (@x, 1)) s (k, v) on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table d
go
declare @p nvarchar(9) = '9', @q nvarchar(9) = '4', @x nvarchar(9) = '6'; merge d t using (values (@p, 1), (@q, 1), (@x, 1)) s (k, v) on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
-- ## merge-shapes 129 identity values into a heap, and beside another clustered index
create table s (k int, v int); insert s values (13, 1), (8, 1), (7, 1), (2, 1), (30, 1), (1, 1)
go
create table a (r int identity, k int unique, v int, z int default 0 index cz clustered); create table b (r int identity primary key, k int unique, v int); create table c (r int identity, k int, v int, index ux unique (k)); create table d (r int identity, k int, v int, z int default 0 index cz clustered, index ux unique (k)); create table e (r int identity primary key, k int, v int, index ux unique (k))
go
merge a t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge b t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge c t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge d t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge e t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table b
go
merge b t using s on t.k = s.k when matched then delete when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
-- ## merge-shapes 130 identity values by key and source type
create table s (k int, v int, m decimal(9,2), y money, r real, f float, dt datetime, d2 datetime2, d date, g bit); insert s select x, 1, x, x, x, x, dateadd(day, x, '2026-01-01'), dateadd(day, x, '2026-01-01'), dateadd(day, x, '2026-01-01'), 1 from (values (13), (8), (7), (2), (30), (1)) q(x)
go
create table a (r int identity, k int primary key, v int); create table b (r int identity, k decimal(9,2) primary key, v int); create table c (r int identity, k money primary key, v int); create table d (r int identity, k float primary key, v int); create table e (r int identity, k real primary key, v int); create table f (r int identity, k datetime2 primary key, v int); create table g (r int identity, k date primary key, v int); create table h (r int identity, k int primary key nonclustered, v int)
go
create table u1 (r int identity, k int primary key, v int, j int unique); create table u2 (r int identity, k int primary key, v int, j int, index ix (j)); create table u3 (r int identity, k int primary key, v int, j int, index ix unique (r)); create table u4 (r int identity primary key, k int unique, v int, j int unique); create table u5 (r int identity, k int primary key, v int, j int, index ix unique (v, r))
go
merge a t using s on t.k = s.m when matched then update set v = s.v when not matched then insert (k, v) values (s.m, s.v) output inserted.r, inserted.k;
go
truncate table a; merge a t using s on t.k = s.y when matched then update set v = s.v when not matched then insert (k, v) values (s.y, s.v) output inserted.r, inserted.k;
go
truncate table a; merge a t using s on t.k = s.f when matched then update set v = s.v when not matched then insert (k, v) values (s.f, s.v) output inserted.r, inserted.k;
go
merge b t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
truncate table b; merge b t using s on t.k = s.y when matched then update set v = s.v when not matched then insert (k, v) values (s.y, s.v) output inserted.r, inserted.k;
go
merge c t using s on t.k = s.m when matched then update set v = s.v when not matched then insert (k, v) values (s.m, s.v) output inserted.r, inserted.k;
go
merge d t using s on t.k = s.r when matched then update set v = s.v when not matched then insert (k, v) values (s.r, s.v) output inserted.r, inserted.k;
go
truncate table d; merge d t using s on t.k = s.f when matched then update set v = s.v when not matched then insert (k, v) values (s.f, s.v) output inserted.r, inserted.k;
go
truncate table d; merge d t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v) values (s.k, s.v) output inserted.r, inserted.k;
go
merge e t using s on t.k = s.f when matched then update set v = s.v when not matched then insert (k, v) values (s.f, s.v) output inserted.r, inserted.k;
go
truncate table f; merge f t using s on t.k = s.d2 when matched then update set v = s.v when not matched then insert (k, v) values (s.d2, s.v) output inserted.r, day(inserted.k);
go
truncate table f; merge f t using s on t.k = s.d when matched then update set v = s.v when not matched then insert (k, v) values (s.d, s.v) output inserted.r, day(inserted.k);
go
merge g t using s on t.k = s.d2 when matched then update set v = s.v when not matched then insert (k, v) values (s.d2, s.v) output inserted.r, day(inserted.k);
go
merge u1 t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v, j) values (s.k, s.v, s.k) output inserted.r, inserted.k;
go
merge u2 t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v, j) values (s.k, s.v, s.k) output inserted.r, inserted.k;
go
merge u3 t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v, j) values (s.k, s.v, s.k) output inserted.r, inserted.k;
go
merge u4 t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v, j) values (s.k, s.v, s.k) output inserted.r, inserted.k;
go
merge u5 t using s on t.k = s.k when matched then update set v = s.v when not matched then insert (k, v, j) values (s.k, s.v, s.k) output inserted.r, inserted.k;
go
truncate table u1; merge u1 t using s on t.k = s.k when matched then update set j = s.v when not matched then insert (k, v, j) values (s.k, s.v, s.k) output inserted.r, inserted.k;
go
-- ## merge-shapes 131 identity values beside a secondary index
create table s (k int, j int, val int); insert s values (14, 14, 140), (8, 8, 83), (30, 30, 1)
go
create table a (r int identity, k int not null primary key, j int not null unique, val int); insert a values (19, 19, 19)
go
merge a t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
create table b (r int identity, k int not null primary key, j int not null unique, val int)
go
merge b t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
create table c (r int identity, k int not null primary key, j int null unique, val int); insert c values (19, 19, 19)
go
merge c t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
create table d (r int identity, k int not null primary key, j int not null, val int, index ix (j)); insert d values (19, 19, 19)
go
merge d t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
create table e (r int identity, k int not null primary key, j int not null unique, val int); insert e values (19, 19, 19)
go
merge e t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val);
go
select r, k from e order by r
go
create table f (r int identity, k int not null primary key, j int not null unique); insert f values (19, 19)
go
merge f t using s on t.k = s.k when matched then update set j = s.j when not matched then insert (k, j) values (s.k, s.j) output $action, inserted.r, inserted.k;
go
create table g (r int identity, k int not null primary key, j int not null unique, val int); insert g values (1, 1, 1), (2, 2, 2), (19, 19, 19), (40, 40, 40)
go
merge g t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
create table h (r int identity, k int not null primary key, val int); insert h values (19, 19)
go
merge h t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, val) values (s.k, s.val) output $action, inserted.r, inserted.k;
go
create table i (r int identity, k int not null primary key, j int not null, val int, index ix unique (j)); insert i values (19, 19, 19)
go
merge i t using s on t.k = s.k when matched then update set val = s.val when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
create table m (r int identity, k int not null primary key, j int not null unique, val int); insert m values (19, 19, 19)
go
merge m t using s on t.k = s.k when matched then update set val = s.val, j = s.j when not matched then insert (k, j, val) values (s.k, s.j, s.val) output $action, inserted.r, inserted.k;
go
