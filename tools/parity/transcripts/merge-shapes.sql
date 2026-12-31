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
