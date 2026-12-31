-- ## views 1 simple_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 2 simple_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 3 simple_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 4 simple_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 5 simple_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 6 simple_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 7 simple_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 8 simple_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 9 simple_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 10 filtered_check_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 11 filtered_check_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 12 filtered_check_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 13 filtered_check_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 14 filtered_check_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 15 filtered_check_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 16 filtered_check_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 17 filtered_check_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 18 filtered_check_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v, s from t where v > 15 with check option
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 19 computed_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 20 computed_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 21 computed_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 22 computed_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 23 computed_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 24 computed_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 25 computed_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 26 computed_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 27 computed_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v * 2 v2, s from t
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 28 joined_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 29 joined_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 30 joined_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 31 joined_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 32 joined_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 33 joined_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 34 joined_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 35 joined_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 36 joined_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select t.id, t.v, u.w from t join u on u.id = t.id
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 37 aggregate_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 38 aggregate_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 39 aggregate_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 40 aggregate_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 41 aggregate_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 42 aggregate_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 43 aggregate_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 44 aggregate_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 45 aggregate_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select s, count(*) n from t group by s
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 46 distinct_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 47 distinct_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 48 distinct_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 49 distinct_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 50 distinct_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 51 distinct_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 52 distinct_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 53 distinct_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 54 distinct_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select distinct v from t
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 55 union_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 56 union_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 57 union_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 58 union_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 59 union_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 60 union_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 61 union_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 62 union_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 63 union_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select id, v from t union all select id, w from u
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 64 top_order_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 65 top_order_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 66 top_order_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 67 top_order_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 68 top_order_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 69 top_order_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 70 top_order_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 71 top_order_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 72 top_order_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw as select top 2 id, v from t order by v desc
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 73 schemabound_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 74 schemabound_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 75 schemabound_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 76 schemabound_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 77 schemabound_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 78 schemabound_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 79 schemabound_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 80 schemabound_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 81 schemabound_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw with schemabinding as select id, v from dbo.t
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 82 nested_select
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 83 nested_insert
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try insert vw (id, v) values (9, 9); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 84 nested_insert_check_ok
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try insert vw (id, v) values (8, 80); select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 85 nested_update
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try update vw set v = 5 where id = 2; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 86 nested_update_computed
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try update vw set v2 = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 87 nested_delete
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try delete vw where id = 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 88 nested_alter_base_drop
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try alter table t drop column s; select * from vw order by 1; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 89 nested_drop_base
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try drop table u; select * from vw; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go

-- ## views 90 nested_meta
create table t (id int primary key, v int not null, s varchar(5) null); create table u (id int primary key, w int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, null); insert u values (1, 100), (2, 200)
go
create view vw0 as select id, v from t where v > 5
go
create view vw as select id, v from vw0 where v < 25
go
begin try select name from sys.columns where object_id = object_id('vw') order by column_id; select objectproperty(object_id('vw'), 'IsSchemaBound') sb, objectpropertyex(object_id('vw'), 'IsIndexable') ix; select @@rowcount rc; end try begin catch select error_number() en, error_message() em; end catch; select id, v from t order by id;
go
