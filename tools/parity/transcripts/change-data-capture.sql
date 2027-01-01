-- ## change-data-capture 1 enabling, disabling and what they refuse
create table t (id int not null constraint pk primary key, a int, b varchar(20)); create table p (id int primary key); create table n (a int)
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null
go
exec sys.sp_cdc_disable_table 'dbo', 't', 'all'
go
exec sys.sp_cdc_disable_db
go
exec sys.sp_cdc_help_change_data_capture
go
exec sys.sp_cdc_scan
go
exec sys.sp_cdc_cleanup_change_table 'dbo_t', null
go
exec sys.sp_cdc_get_captured_columns 'dbo_t'
go
select sys.fn_cdc_get_max_lsn()
go
select sys.fn_cdc_get_min_lsn('dbo_t')
go
select sys.fn_cdc_get_column_ordinal('dbo_t', 'id')
go
declare @r int; exec @r = sys.sp_cdc_enable_db; select @r, is_cdc_enabled from sys.databases where name = db_name()
go
declare @r int; exec @r = sys.sp_cdc_enable_db; select @r
go
create schema cdc
go
select schema_name(schema_id), name, type, is_ms_shipped from sys.objects where schema_id = schema_id('cdc') and type = 'U' order by name
go
select object_name(c.object_id) t, c.name, type_name(c.user_type_id) ty, c.max_length, c.is_nullable from sys.columns c join sys.objects o on o.object_id = c.object_id where o.schema_id = schema_id('cdc') and o.type = 'U' order by 1, c.column_id
go
select object_name(i.object_id) t, i.name, i.type_desc, i.is_unique, i.is_primary_key from sys.indexes i join sys.objects o on o.object_id = i.object_id where o.schema_id = schema_id('cdc') and o.type = 'U' order by 1, 2
go
exec sys.sp_cdc_enable_table null, 't', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', null, @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 't'
go
exec sys.sp_cdc_enable_table 'dbo', 'nosuch', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @captured_column_list = 'a, zz'
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @captured_column_list = 'a'
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @index_name = 'nosuch'
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @filegroup_name = 'nosuch'
go
exec sys.sp_cdc_enable_table 'dbo', 'n', @role_name = null, @supports_net_changes = 1
go
exec sys.sp_cdc_enable_table 'cdc', 'change_tables', @role_name = null
go
create view v as select 1 a
go
exec sys.sp_cdc_enable_table 'dbo', 'v', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 'n', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @captured_column_list = '[id],[a]', @capture_instance = 'x1'
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @captured_column_list = 'b,id', @capture_instance = 'x1'
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @captured_column_list = 'b,id', @capture_instance = 'x2'
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @capture_instance = 'x3'
go
select capture_instance, supports_net_changes, role_name, index_name, filegroup_name, partition_switch, version, has_drop_pending, end_lsn from cdc.change_tables order by 1
go
select t.capture_instance, c.column_name, c.column_id, c.column_type, c.column_ordinal, c.is_computed, c.masking_function from cdc.captured_columns c join cdc.change_tables t on t.object_id = c.object_id order by 1, 5
go
select t.capture_instance, c.column_name, c.index_ordinal, c.column_id from cdc.index_columns c join cdc.change_tables t on t.object_id = c.object_id order by 1, 3
go
select name, type, is_ms_shipped from sys.objects where name like '%x1%' and type in ('U', 'IF') order by 1
go
select name, is_tracked_by_cdc, is_replicated from sys.tables where schema_id = 1 and name in ('t', 'p', 'n') order by 1
go
select object_name(object_id), name, type_name(user_type_id), max_length, is_nullable from sys.columns where object_id in (object_id('cdc.x1_CT'), object_id('cdc.fn_cdc_get_all_changes_x1'), object_id('cdc.fn_cdc_get_net_changes_x1')) order by 1, column_id
go
exec sys.sp_cdc_get_captured_columns 'x2'
go
exec sys.sp_cdc_get_captured_columns 'nosuch'
go
exec sys.sp_cdc_help_change_data_capture 'dbo', 'nosuch'
go
exec sys.sp_cdc_help_change_data_capture 'dbo', 'p'
go
exec sys.sp_cdc_disable_table 'dbo', 't', 'nosuch'
go
exec sys.sp_cdc_disable_table 'dbo', 't', null
go
exec sys.sp_cdc_disable_table 'dbo', 'p', 'all'
go
exec sys.sp_cdc_disable_table 'dbo', 'nosuch', 'all'
go
drop table cdc.x1_CT
go
drop schema cdc
go
exec sys.sp_cdc_disable_table 'dbo', 't', 'x1'
go
select capture_instance from cdc.change_tables order by 1; select count(*) from cdc.captured_columns; select name from sys.objects where name like '%x1%'; select is_tracked_by_cdc from sys.tables where name = 't'
go
exec sys.sp_cdc_disable_table 'dbo', 't', 'all'; select is_tracked_by_cdc from sys.tables where name = 't'
go
begin tran; exec sys.sp_cdc_enable_table 'dbo', 'p', @role_name = null; select @@trancount; rollback; select count(*) from cdc.change_tables; select is_tracked_by_cdc from sys.tables where name = 'p'
go
exec sys.sp_cdc_disable_db
go
select name from sys.schemas where name = 'cdc'; select name from sys.database_principals where name = 'cdc'; select is_cdc_enabled from sys.databases where name = db_name(); select count(*) from sys.tables where schema_id <> 1
go
create schema cdc
go
exec sys.sp_cdc_enable_db
go
drop schema cdc
go
-- ## change-data-capture 2 what each write leaves, and the functions over it
create table t (id int not null constraint pk primary key, a int null, b varchar(20) null, c as a + 1, d decimal(9,2) not null default 1); create table g (a int primary key, b varchar(max), c ntext, r rowversion, m money, v varbinary(max)); create table n (a int, b varchar(10)); create table k (id int primary key, p int references t (id) on update cascade on delete cascade)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @capture_instance = 't2', @captured_column_list = 'id, b', @supports_net_changes = 0; exec sys.sp_cdc_enable_table 'dbo', 'g', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'n', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'k', @role_name = null
go
insert t (id, a, b) values (1, 10, 'x'), (2, 20, 'y')
go
update t set a = 11 where id = 1
go
update t set a = 11 where id = 1
go
update t set b = 'X' where id = 1
go
begin tran; insert t (id, a, b) values (3, 30, 'z'); update t set b = 'zz' where id = 3; delete t where id = 2; commit
go
update t set id = 4 where id = 3
go
begin tran; insert t (id) values (9); rollback
go
begin tran; insert t (id) values (9); save tran s; insert t (id) values (10); rollback tran s; commit
go
update t set a = a + 1, b = 'w'
go
merge t using (values (1, 5)) v (id, a) on t.id = v.id when matched then update set a = v.a when not matched by source and t.id = 77 then delete;
go
merge t using (values (7, 70)) v (id, a) on t.id = v.id when not matched then insert (id, a) values (v.id, v.a);
go
merge t using (values (1), (4), (7)) v (id) on t.id = v.id when not matched by source then delete;
go
insert k values (1, 1), (2, 4)
go
update t set id = id + 100
go
delete t where id = 104
go
insert g (a, b, c, m, v) values (1, 'x', N'y', 1.5, 0x01), (2, null, null, null, null)
go
update g set a = a + 1
go
update g set m = 9
go
update g set b = 'changed' where a = 2
go
delete g
go
insert n values (1, 'a'), (1, 'a'); update n set b = 'b'; delete top (1) from n
go
truncate table n
go
insert n select 2, 'sel'; insert n output inserted.a, 'out' into n values (3, 'o')
go
exec sys.sp_cdc_scan
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, __$update_mask m, id, a, b, c, d from cdc.dbo_t_CT order by __$start_lsn, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, __$update_mask m, id, b from cdc.t2_CT order by __$start_lsn, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, __$update_mask m, a, b, cast(c as nvarchar(10)) c, m, v from cdc.dbo_g_CT order by __$start_lsn, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, __$update_mask m, a, b from cdc.dbo_n_CT order by __$start_lsn, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, __$update_mask m, id, p from cdc.dbo_k_CT order by __$start_lsn, __$seqval, __$operation
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, __$update_mask, id, a, b, c, d from cdc.fn_cdc_get_all_changes_dbo_t(@f, @t, N'all') order by __$start_lsn, __$seqval, __$operation
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, __$update_mask, id, a, b, c, d from cdc.fn_cdc_get_all_changes_dbo_t(@f, @t, N'all update old') order by __$start_lsn, __$seqval, __$operation
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, __$update_mask, id, a, b, c, d from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, N'all') order by id
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, __$update_mask, id, a, b, c, d from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, N'ALL WITH MASK ') order by id
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, __$update_mask, id, a, b, c, d from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, N'all with merge') order by id
go
declare @f binary(10) = (select min(x) from (select distinct __$start_lsn x, dense_rank() over (order by __$start_lsn) n from cdc.dbo_t_CT) z where n = 3), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, __$update_mask, id, a, b, c, d from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, N'all with mask') order by id; select __$operation, id from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, N'all') order by id
go
declare @t binary(10) = sys.fn_cdc_get_max_lsn(); select * from cdc.fn_cdc_get_all_changes_dbo_t(null, @t, N'all')
go
declare @t binary(10) = sys.fn_cdc_get_max_lsn(); select * from cdc.fn_cdc_get_all_changes_dbo_t(0x00, @t, N'all')
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select * from cdc.fn_cdc_get_all_changes_dbo_t(@t, @f, N'all')
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'); select * from cdc.fn_cdc_get_all_changes_dbo_t(@f, 0xffffffffffffffffffff, N'all')
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select * from cdc.fn_cdc_get_all_changes_dbo_t(@f, @t, N'nonsense')
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_t'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select * from cdc.fn_cdc_get_net_changes_dbo_t(@f, @t, N'all update old')
go
select * from cdc.fn_cdc_get_net_changes_t2(0x01, 0x02, N'all')
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 3 changes of the source, cleanup and the functions
create table t (id int not null constraint pk primary key, a int null, b varchar(20) null); create table e (id int primary key)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null, @capture_instance = 'y1'; exec sys.sp_cdc_enable_table 'dbo', 'e', @role_name = null
go
insert t values (1, 1, 'a')
go
insert t values (2, 2, 'b')
go
insert t values (3, 3, 'c')
go
exec sys.sp_cdc_scan
go
declare @m binary(10) = (select __$start_lsn from cdc.y1_CT where id = 2), @r int; exec @r = sys.sp_cdc_cleanup_change_table @capture_instance = 'y1', @low_water_mark = @m; select @r; select id from cdc.y1_CT; select case when start_lsn = @m then 1 else 0 end from cdc.change_tables where capture_instance = 'y1'
go
exec sys.sp_cdc_cleanup_change_table 'y1', 0x01
go
exec sys.sp_cdc_cleanup_change_table 'nosuch', null
go
exec sys.sp_cdc_cleanup_change_table 'y1', null, 0
go
select id from cdc.y1_CT
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_e'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select * from cdc.fn_cdc_get_all_changes_dbo_e(@f, @t, N'all'); select * from cdc.fn_cdc_get_net_changes_dbo_e(@f, @t, N'all')
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_e'); select * from cdc.fn_cdc_get_all_changes_dbo_e(@f, null, N'all')
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('dbo_e'); select * from cdc.fn_cdc_get_net_changes_dbo_e(@f, null, N'all')
go
truncate table t
go
exec sys.sp_cdc_scan
go
alter table t add constraint ck check (a > 0)
go
exec sys.sp_cdc_scan
go
alter table t drop constraint ck
go
exec sys.sp_cdc_scan
go
alter table t alter column a bigint
go
exec sys.sp_cdc_scan
go
alter table t alter column b varchar(40)
go
exec sys.sp_cdc_scan
go
alter table t add n int not null default 5
go
exec sys.sp_cdc_scan
go
insert t (id, a, b, n) values (50, 5000000000, 'longer than twenty characters', 50)
go
alter table t drop column b
go
exec sys.sp_cdc_scan
go
update t set a = 7 where id = 50
go
insert t (id, a, n) values (51, 51, 50)
go
exec sys.sp_cdc_scan
go
select h.ddl_command, h.required_column_update from cdc.ddl_history h order by ddl_lsn
go
exec sys.sp_cdc_get_captured_columns 'y1'
go
select name, type_name(system_type_id), max_length from sys.columns where object_id = object_id('cdc.y1_CT') order by column_id; select column_name, column_type from cdc.captured_columns order by object_id, column_ordinal
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, __$update_mask m, id, a, b, __$command_id cmd from cdc.y1_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
exec sp_rename 't.a', 'aa', 'column'
go
insert t (id, a, n) values (52, 52, 50)
go
exec sys.sp_cdc_scan
go
select id, a from cdc.y1_CT where id = 52
go
select sys.fn_cdc_increment_lsn(0x0000079100000458ffff), sys.fn_cdc_decrement_lsn(0x00000791000004580000), sys.fn_cdc_increment_lsn(null), sys.fn_cdc_increment_lsn(0xffffffffffffffffffff), sys.fn_cdc_decrement_lsn(0x00000000000000000000)
go
select sys.fn_cdc_get_column_ordinal('y1', 'b'), sys.fn_cdc_get_column_ordinal('y1', 'B'), sys.fn_cdc_get_column_ordinal('y1', 'nosuch'), sys.fn_cdc_get_column_ordinal('nosuch', 'b'), sys.fn_cdc_get_min_lsn('nosuch')
go
select sys.fn_cdc_is_bit_set(1, 0x01), sys.fn_cdc_is_bit_set(2, 0x01), sys.fn_cdc_is_bit_set(9, 0x0100), sys.fn_cdc_is_bit_set(1, 0x0100), sys.fn_cdc_is_bit_set(1, null), sys.fn_cdc_is_bit_set(0, 0x01), sys.fn_cdc_is_bit_set(99, 0x01)
go
select sys.fn_cdc_has_column_changed('y1', 'b', 0x04), sys.fn_cdc_has_column_changed('y1', 'b', 0x01), sys.fn_cdc_has_column_changed('y1', 'nosuch', 0x01)
go
select case when sys.fn_cdc_map_lsn_to_time(max(start_lsn)) = max(tran_end_time) then 1 end, sys.fn_cdc_map_lsn_to_time(0x01), sys.fn_cdc_map_lsn_to_time(null) from cdc.lsn_time_mapping
go
select case when sys.fn_cdc_map_time_to_lsn('largest less than or equal', getdate()) = sys.fn_cdc_get_max_lsn() then 1 end, case when sys.fn_cdc_map_time_to_lsn('smallest greater than', '20200101') = (select min(start_lsn) from cdc.lsn_time_mapping) then 1 end, sys.fn_cdc_map_time_to_lsn('largest less than', '20200101'), sys.fn_cdc_map_time_to_lsn('smallest greater than or equal', dateadd(hour, 1, getdate())), sys.fn_cdc_map_time_to_lsn('nonsense', getdate())
go
drop table t
go
select capture_instance from cdc.change_tables order by 1; select name from sys.objects where name like '%y1%' and type in ('U', 'IF') order by 1
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 4 types changed in turn, and every kind of key
create table t (id int primary key, a int, b varchar(20), c nvarchar(10), d decimal(5,2)); create table u (id int primary key nonclustered, a int, b varchar(20)); create table w (id int primary key, a int unique, b varchar(20)); create table h (a int, b varchar(20)); create unique clustered index cx on h (a)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'u', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'w', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'h', @role_name = null
go
alter table t alter column b varchar(40)
go
exec sys.sp_cdc_scan
go
alter table t alter column c nvarchar(20)
go
exec sys.sp_cdc_scan
go
alter table t alter column a bigint
go
exec sys.sp_cdc_scan
go
alter table t alter column d decimal(9,2)
go
exec sys.sp_cdc_scan
go
alter table t alter column b varchar(60)
go
exec sys.sp_cdc_scan
go
exec sys.sp_cdc_scan
go
select ddl_command, required_column_update from cdc.ddl_history order by ddl_lsn
go
select name, type_name(system_type_id), max_length, precision from sys.columns where object_id = object_id('cdc.dbo_t_CT') and column_id > 5 order by column_id
go
insert u values (1, 1, 'x'), (2, 2, 'y'); insert w values (1, 1, 'x'), (2, 2, 'y'); insert h values (1, 'x'), (2, 'y')
go
update u set id = 10 where id = 1
go
update u set id = id + 1
go
update w set a = 10 where a = 1
go
update w set a = a + 1
go
update h set a = 10 where a = 1
go
update h set a = a + 1
go
exec sys.sp_cdc_scan
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, id, a, b, __$command_id from cdc.dbo_u_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, id, a, b, __$command_id from cdc.dbo_w_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, dense_rank() over (partition by __$start_lsn order by __$seqval) s, __$operation o, a, b, __$command_id from cdc.dbo_h_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 5 the jobs
create table zj (id int primary key, a int)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 'zj', @role_name = null
go
select replace(j.name, db_name(), 'DB'), j.enabled, description, start_step_id, c.name cat, c.category_id, suser_sname(owner_sid) own, notify_level_eventlog, notify_level_email, delete_level, version_number from msdb.dbo.sysjobs j join msdb.dbo.syscategories c on c.category_id = j.category_id where j.name like N'cdc.' + db_name() + N'%' order by j.name
go
select replace(j.name, db_name(), 'DB'), s.step_id, s.step_name, s.subsystem, s.command, s.flags, case when s.server = @@servername then 1 end, case when s.database_name = db_name() then 1 end, s.database_user_name, s.on_success_action, s.on_fail_action, s.on_fail_step_id, s.retry_attempts, s.retry_interval from msdb.dbo.sysjobs j join msdb.dbo.sysjobsteps s on s.job_id = j.job_id where j.name like N'cdc.' + db_name() + N'%' order by j.name, 2
go
select replace(j.name, db_name(), 'DB'), s.name, s.enabled, s.freq_type, s.freq_interval, s.freq_subday_type, s.freq_subday_interval, s.freq_relative_interval, s.freq_recurrence_factor, s.active_end_date, s.active_start_time, s.active_end_time from msdb.dbo.sysjobs j join msdb.dbo.sysjobschedules x on x.job_id = j.job_id join msdb.dbo.sysschedules s on s.schedule_id = x.schedule_id where j.name like N'cdc.' + db_name() + N'%' order by j.name
go
select case when database_id = db_id() then 1 end, job_type, maxtrans, maxscans, continuous, pollinginterval, retention, threshold from msdb.dbo.cdc_jobs order by job_type
go
select name, type_name(system_type_id), max_length, is_nullable from msdb.sys.columns where object_id = object_id('msdb.dbo.cdc_jobs') order by column_id
go
create table #h (job_id uniqueidentifier, t nvarchar(20), n sysname, a int, b int, c bit, d bigint, e bigint, f bigint); insert #h exec sys.sp_cdc_help_jobs; select case when job_id is not null then 1 end, t, replace(n, db_name(), 'DB'), a, b, c, d, e, f from #h; drop table #h
go
declare @r int; exec @r = sys.sp_cdc_change_job @job_type = 'cleanup', @retention = 200, @threshold = 10; select @r
go
declare @r int; exec @r = sys.sp_cdc_change_job @job_type = N'capture', @maxtrans = 50, @maxscans = 3, @continuous = 0, @pollinginterval = 0; select @r
go
exec sys.sp_cdc_change_job @job_type = N'capture', @retention = 50
go
exec sys.sp_cdc_change_job @job_type = N'cleanup', @maxtrans = 50
go
exec sys.sp_cdc_change_job @job_type = N'capture', @maxtrans = 0
go
exec sys.sp_cdc_change_job @job_type = N'capture', @maxscans = 0
go
exec sys.sp_cdc_change_job @job_type = N'capture', @continuous = 1, @pollinginterval = 86400
go
exec sys.sp_cdc_change_job @job_type = N'cleanup', @retention = 0
go
exec sys.sp_cdc_change_job @job_type = N'cleanup', @retention = 52594801
go
exec sys.sp_cdc_change_job @job_type = N'cleanup', @threshold = 0
go
exec sys.sp_cdc_change_job
go
exec sys.sp_cdc_change_job null
go
exec sys.sp_cdc_change_job 'x'
go
exec sys.sp_cdc_add_job 'x'
go
exec sys.sp_cdc_add_job 'capture'
go
exec sys.sp_cdc_add_job 'cleanup', @retention = 0
go
exec sys.sp_cdc_start_job
go
exec sys.sp_cdc_start_job 'cleanup'
go
exec sys.sp_cdc_start_job 'x'
go
exec sys.sp_cdc_stop_job
go
exec sys.sp_cdc_stop_job 'cleanup'
go
exec sys.sp_cdc_drop_job 'x'
go
declare @r int; exec @r = sys.sp_cdc_drop_job 'cleanup'; select @r
go
exec sys.sp_cdc_drop_job 'cleanup'
go
exec sys.sp_cdc_change_job 'cleanup', @retention = 5
go
exec sys.sp_cdc_start_job 'cleanup'
go
create table #h (job_id uniqueidentifier, t nvarchar(20), n sysname, a int, b int, c bit, d bigint, e bigint, f bigint); insert #h exec sys.sp_cdc_help_jobs; select case when job_id is not null then 1 end, t, replace(n, db_name(), 'DB'), a, b, c, d, e, f from #h; drop table #h
go
declare @r int; exec @r = sys.sp_cdc_add_job @job_type = 'cleanup', @start_job = 0, @retention = 77; select @r
go
create table #h (job_id uniqueidentifier, t nvarchar(20), n sysname, a int, b int, c bit, d bigint, e bigint, f bigint); insert #h exec sys.sp_cdc_help_jobs; select case when job_id is not null then 1 end, t, replace(n, db_name(), 'DB'), a, b, c, d, e, f from #h; drop table #h
go
select case when database_id = db_id() then 1 end, job_type, maxtrans, maxscans, continuous, pollinginterval, retention, threshold from msdb.dbo.cdc_jobs order by job_type
go
exec sys.sp_cdc_disable_table 'dbo', 'zj', 'all'
go
select replace(name, db_name(), 'DB') from msdb.dbo.sysjobs where name like N'cdc.' + db_name() + N'%'
go
exec sys.sp_cdc_disable_db
go
select replace(name, db_name(), 'DB') from msdb.dbo.sysjobs where name like N'cdc.' + db_name() + N'%'
go
create table #h (job_id uniqueidentifier, t nvarchar(20), n sysname, a int, b int, c bit, d bigint, e bigint, f bigint); insert #h exec sys.sp_cdc_help_jobs; select case when job_id is not null then 1 end, t, replace(n, db_name(), 'DB'), a, b, c, d, e, f from #h; drop table #h
go
exec sys.sp_cdc_add_job 'cleanup'
go
exec sys.sp_cdc_drop_job 'cleanup'
go
exec sys.sp_cdc_start_job
go
drop table zj
go
-- ## change-data-capture 6 triggers, views, cursors, savepoints and types
create table t (id int identity primary key, a int null, b varchar(20) null); create table log_t (id int identity primary key, what varchar(20)); create table big (id int primary key, b varchar(max), v varbinary(max), x xml, n nvarchar(4000), g uniqueidentifier, dt datetime2(3), f float, sv sql_variant, h hierarchyid, bt bit, tm time(2))
go
create table sp (id int primary key, a int sparse null, b varchar(10) collate Latin1_General_BIN2 null, c char(5) null, d date null, bt bit)
go
create type al from varchar(15) not null
go
create table alt (id int primary key, a al, s sysname null)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'log_t', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'sp', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'alt', @role_name = null
go
select object_name(object_id) o, name, type_name(user_type_id) u, type_name(system_type_id) s, max_length, collation_name, is_sparse, is_nullable from sys.columns where object_id in (object_id('cdc.dbo_sp_CT'), object_id('cdc.dbo_alt_CT')) and name not like '[_][_]%' order by 1, column_id
go
create trigger tr on t after insert, update, delete as insert log_t select concat('ins', id) from inserted; if @@rowcount > 0 update t set b = 'by trigger' where id in (select id from inserted) and b is null
go
insert t (a) values (1), (2)
go
update t set a = 5 where id = 1
go
set identity_insert t on; insert t (id, a, b) values (100, 1, 'q'); set identity_insert t off
go
begin tran; insert t (a, b) values (9, 'z'); save tran s; update t set b = 'never'; rollback tran s; update t set b = 'kept' where id = 2; commit
go
begin try begin tran; insert t (a, b) values (1, 'x'); insert t (a, b) values (1, replicate('x', 30)); commit; end try begin catch rollback; end catch
go
insert t (a, b) values (1, 'x'); insert t (a, b) values (1, replicate('x', 30))
go
insert sp values (1, 1, 'aB', 'x', '20270101', 1), (2, null, null, null, null, null); update sp set b = 'AB'; update sp set c = 'x    ' where id = 1; insert alt values (1, 'al', 's')
go
create view v as select id, a from t where a > 0
go
insert v (a) values (77); update v set a = 78 where a = 77; delete v where a = 78
go
with c as (select top (1) * from t where a = 9) update c set a = 10
go
create proc p as insert t (a, b) values (55, 'proc')
go
exec p; exec sp_executesql N'delete t where a = @a', N'@a int', 55
go
declare c cursor for select a from t for update; open c; fetch next from c; update t set b = 'cursor' where current of c; close c; deallocate c
go
insert log_t (what) select b from (update t set b = 'composed' output inserted.b where id = 2) q (b)
go
set xact_abort on; begin tran; insert t (a, b) values (66, 'doomed'); select 1/0; commit
go
if @@trancount > 0 rollback; set xact_abort off
go
exec sys.sp_cdc_scan
go
select dense_rank() over (order by __$start_lsn) l, __$operation o, __$update_mask m, id, a, b, __$command_id from cdc.dbo_t_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, __$operation o, __$update_mask m, id, what, __$command_id from cdc.dbo_log_t_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
select dense_rank() over (order by __$start_lsn) l, __$operation o, __$update_mask m, id, a, b, c, d, bt, __$command_id from cdc.dbo_sp_CT order by __$start_lsn, __$command_id, __$seqval, __$operation
go
select __$operation o, id, a, s from cdc.dbo_alt_CT
go
exec sys.sp_cdc_get_captured_columns 'dbo_sp'
go
exec sys.sp_cdc_get_captured_columns 'dbo_alt'
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 7 large values and odd names
create table big (id int primary key, b varchar(max), v varbinary(max), x xml, n nvarchar(4000), g uniqueidentifier, dt datetime2(3), f float, sv sql_variant, h hierarchyid, bt bit, tm time(2), geo geography, im image, tx text); create table other (id int primary key); create table aa (id int primary key, a int)
go
create schema sales
go
create table sales.[odd name] (id int primary key, [a b] int, [select] varchar(5), [x]]y] int)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 'big', @role_name = null
go
exec sys.sp_cdc_enable_table @source_schema = N'sales', @source_name = N'odd name', @role_name = null
go
exec sys.sp_cdc_enable_table @source_schema = N'SALES', @source_name = N'ODD NAME', @role_name = null, @capture_instance = N'odd]inst', @captured_column_list = N'[id], [x]]y], "a b"'
go
insert big values (1, replicate(cast('a' as varchar(max)), 20000), 0x0102, '<a b="1"/>', N'é', '11111111-1111-1111-1111-111111111111', '2027-01-01', 1.5, cast(5 as smallint), '/1/', 1, '10:00', 'POINT(1 2)', 0x01, 'text')
go
update big set n = N'z'; update big set x = '<c/>'; update big set b = b + 'b'; update big set x.modify('insert <q/> into (/c)[1]'); update big set b.write('zz', 0, 2); update big set tx = 'other'
go
insert sales.[odd name] values (1, 2, 'sel', 3); update sales.[odd name] set [x]]y] = 4
go
exec sys.sp_cdc_scan
go
select __$operation, __$update_mask, id, len(b) b, left(b, 3) l, v, cast(x as varchar(50)) x, n, g, dt, f, sv, sql_variant_property(sv, 'BaseType') st, h.ToString() h, bt, tm, geo.STAsText() geo, cast(im as varbinary(10)) im, cast(tx as varchar(10)) tx from cdc.dbo_big_CT order by __$start_lsn, __$command_id, __$operation
go
select __$operation, __$update_mask, id, [a b], [select], [x]]y] from cdc.[sales_odd name_CT] order by __$start_lsn, __$command_id, __$operation; select __$operation, __$update_mask, id, [a b], [x]]y] from cdc.[odd]]inst_CT] order by __$start_lsn, __$command_id, __$operation
go
declare @f binary(10) = sys.fn_cdc_get_min_lsn('sales_odd name'), @t binary(10) = sys.fn_cdc_get_max_lsn(); select __$operation, id, [a b], [select], [x]]y] from cdc.[fn_cdc_get_all_changes_sales_odd name](@f, @t, 'all'); select __$operation, id, [a b], [select], [x]]y] from cdc.[fn_cdc_get_net_changes_sales_odd name](@f, @t, 'all with mask')
go
exec sys.sp_cdc_get_captured_columns 'dbo_big'
go
select * from cdc.nosuch
go
alter table sales.[odd name] add z int; alter table sales.[odd name] drop column [select]
go
alter table big alter column n nvarchar(max)
go
exec sys.sp_cdc_scan
go
exec sys.sp_cdc_get_ddl_history 'nosuch'
go
select ddl_command, required_column_update from cdc.ddl_history order by ddl_lsn, object_id
go
delete big; insert sales.[odd name] values (5, 6, 7, 8)
go
exec sys.sp_cdc_scan
go
select __$operation, id, n, cast(x as varchar(50)) x, len(b) b from cdc.dbo_big_CT where __$operation = 1; select __$operation, __$update_mask, id, [a b], [select], [x]]y] from cdc.[sales_odd name_CT] where id = 5
go
alter schema dbo transfer sales.[odd name]
go
insert dbo.[odd name] values (6, 6, 7, 8)
go
exec sys.sp_cdc_scan
go
select count(*) from cdc.[sales_odd name_CT] where id = 6
go
create table cdc.mine (a int); drop table cdc.mine
go
insert cdc.change_tables (object_id, capture_instance) values (1, 'x'); delete cdc.change_tables where object_id = 1
go
alter table cdc.dbo_big_CT add mine int
go
update cdc.dbo_big_CT set f = 2; delete cdc.dbo_big_CT; truncate table cdc.dbo_big_CT
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 8 tables it refuses, and what its history keeps
create table msk (id int primary key, a int, b varchar(20)); create table cs (id int, a int, index c clustered columnstore); create table gr (a int) as node; create table t (id int primary key, a int); create table ed as edge
go
create table tv (id int primary key, a int, f datetime2 generated always as row start, u datetime2 generated always as row end, period for system_time (f, u)) with (system_versioning = on (history_table = dbo.tvh))
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 'msk', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'tv', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 'cs', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 'tvh', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 'gr', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 'ed', @role_name = null
go
select c.column_name, c.masking_function from cdc.captured_columns c order by object_id, column_ordinal
go
insert msk values (1, 2, 'abcd'); insert tv (id, a) values (1, 1), (2, 2); update tv set a = 2 where id = 1; delete tv where id = 2
go
exec sys.sp_cdc_scan
go
select __$operation, id, a, case when f > '20200101' then 1 end, case when u > '90000101' then 1 end from cdc.dbo_tv_CT order by __$start_lsn, __$command_id, __$operation
go
select __$operation, a, b from cdc.dbo_msk_CT
go
exec sp_rename 'cdc.dbo_t_CT', 'zz'
go
exec sp_rename 'cdc.dbo_t_CT.a', 'zz', 'column'
go
create index ix on cdc.dbo_t_CT (a)
go
create trigger cdc.tr on cdc.dbo_t_CT after insert as select 1
go
insert t values (1, 1)
go
exec sys.sp_cdc_scan
go
select count(*) from cdc.dbo_t_CT
go
drop trigger cdc.tr
go
alter table t add constraint uq unique (a); alter table t drop constraint uq; create index i on t (a); drop index i on t; create trigger dbo.tt on t after insert as return; drop trigger tt; alter table t add c int null constraint dfc default 4; alter table t add constraint ck check (a > 0); alter table t nocheck constraint ck; alter table t with check check constraint ck; alter table t drop constraint ck, dfc; alter table t rebuild; disable trigger all on t; alter table t set (lock_escalation = disable)
go
exec sys.sp_cdc_scan
go
select ddl_command, required_column_update from cdc.ddl_history order by ddl_lsn
go
alter table t add d int, e int constraint dfe default 5; alter table t drop column d, e
go
exec ('alter table t add  g int   -- comment
')
go
exec sys.sp_cdc_scan
go
select ddl_command, required_column_update from cdc.ddl_history order by ddl_lsn
go
exec sys.sp_cdc_get_ddl_history 'nosuch'
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 9 a large value over the limit
create table t (id int primary key, a int, m varchar(max), n nvarchar(max), x xml, v varbinary(max), tx text); create table p (id int primary key, m varchar(max)); create table un (id int primary key, a int, m varchar(max))
go
insert t (id, m) values (100, replicate(cast('a' as varchar(max)), 70000))
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 't', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'un', @role_name = null, @captured_column_list = 'id, a'
go
select value_in_use from sys.configurations where name = 'max text repl size (B)'
go
insert t (id, m) values (1, replicate(cast('a' as varchar(max)), 65536))
go
insert t (id, m) values (2, replicate(cast('a' as varchar(max)), 65537))
go
insert t (id, n) values (3, replicate(cast(N'a' as nvarchar(max)), 32768))
go
insert t (id, n) values (4, replicate(cast(N'a' as nvarchar(max)), 32769))
go
insert t (id, v) values (5, cast(replicate(cast('a' as varchar(max)), 65537) as varbinary(max)))
go
insert t (id, x) values (6, cast('<a>' + replicate(cast('a' as varchar(max)), 65537) + '</a>' as xml))
go
insert t (id, tx) values (7, replicate(cast('a' as varchar(max)), 65537))
go
insert un (id, m) values (8, replicate(cast('a' as varchar(max)), 65537))
go
insert p (id, m) values (9, replicate(cast('a' as varchar(max)), 65537))
go
update t set a = 1 where id = 100
go
update t set m = m + 'b' where id = 100
go
update t set m = m + 'b' where id = 1
go
update t set m.write('b', null, 0) where id = 1
go
delete t where id = 100
go
begin tran; insert t (id, a) values (20, 1); select @@trancount
go
insert t (id, m) values (21, replicate(cast('a' as varchar(max)), 65537)); select @@trancount, @@error
go
select @@trancount; if @@trancount > 0 rollback
go
begin try insert t (id, m) values (22, replicate(cast('a' as varchar(max)), 65537)) end try begin catch select error_number(), error_state(), xact_state() end catch
go
select id from t order by id
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 10 text pointers and a history table to be
create table j (id int primary key, a int, j json); create table ve (id int primary key, a int, v vector(3)); create table tx (id int primary key, a int, t text, n ntext); insert tx values (1, 1, 'abc', N'abc'); create table tv (id int primary key, a int, f datetime2 generated always as row start, u datetime2 generated always as row end, period for system_time (f, u)); create table h (id int not null, a int, f datetime2 not null, u datetime2 not null)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 'j', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 'j', @role_name = null, @captured_column_list = 'id, a'
go
exec sys.sp_cdc_enable_table 'dbo', 've', @role_name = null
go
exec sys.sp_cdc_enable_table 'dbo', 've', @role_name = null, @captured_column_list = 'id, a'
go
select capture_instance from cdc.change_tables
go
exec sys.sp_cdc_enable_table 'dbo', 'tx', @role_name = null, @captured_column_list = 'id, a, t'
go
exec sys.sp_cdc_enable_table 'dbo', 'h', @role_name = null
go
alter table tv set (system_versioning = on (history_table = dbo.h))
go
declare @p varbinary(16) = (select textptr(t) from tx where id = 1); writetext tx.t @p 'new'
go
declare @p varbinary(16) = (select textptr(t) from tx where id = 1); writetext tx.t @p with log 'new'
go
declare @p varbinary(16) = (select textptr(n) from tx where id = 1); writetext tx.n @p with log N'new'
go
declare @p varbinary(16) = (select textptr(t) from tx where id = 1); updatetext tx.t @p 0 1 'zz'
go
declare @p varbinary(16) = (select textptr(t) from tx where id = 1); updatetext tx.t @p 0 1 with log 'yy'
go
select id, cast(t as varchar(10)), cast(n as nvarchar(10)) from tx
go
exec sys.sp_cdc_scan
go
select __$operation, id, a, cast(t as varchar(10)) from cdc.dbo_tx_CT order by __$start_lsn, __$command_id, __$operation
go
alter table tx add j json
go
alter table tx add v vector(3)
go
exec sys.sp_cdc_disable_db
go
-- ## change-data-capture 11 json and vector columns
create table j (id int primary key, a int, j json); create table ve (id int primary key, a int, v vector(3)); create table jx (id int primary key, a int, j json)
go
exec sys.sp_cdc_enable_db
go
exec sys.sp_cdc_enable_table 'dbo', 'j', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 've', @role_name = null; exec sys.sp_cdc_enable_table 'dbo', 'jx', @role_name = null, @captured_column_list = 'id, a'
go
insert j values (1, 1, null)
go
insert j values (2, 1, '{"a":1}')
go
update j set a = 2 where id = 2
go
update j set j = '[1]' where id = 1
go
delete j where id = 2
go
insert ve values (1, 1, '[1,2,3]')
go
update ve set v = '[3,2,1]'
go
insert jx values (1, 1, '{"a":1}')
go
update jx set j = '{"a":2}'
go
exec sys.sp_cdc_scan
go
select id, a, cast(j as varchar(20)) from j
go
select __$operation, __$update_mask, id, a, cast(j as varchar(20)) from cdc.dbo_j_CT order by __$start_lsn, __$command_id, __$operation
go
select __$operation, __$update_mask, id, a, cast(v as varchar(60)) from cdc.dbo_ve_CT order by __$start_lsn, __$command_id, __$operation
go
select __$operation, __$update_mask, id, a from cdc.dbo_jx_CT order by __$start_lsn, __$command_id, __$operation
go
select column_name, column_type from cdc.captured_columns where column_type in ('json', 'vector', 'varbinary', 'nvarchar')
go
exec sys.sp_cdc_disable_db
go
