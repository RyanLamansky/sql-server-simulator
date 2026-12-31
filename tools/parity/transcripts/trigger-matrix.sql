-- ## trigger-matrix 1 after_all_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 2 after_all_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 3 after_all_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 4 after_all_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 5 after_all_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 6 after_all_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 7 after_all_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 8 after_all_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert, update, delete as begin insert audit (act, id, old, new) select case when exists (select 1 from inserted) and exists (select 1 from deleted) then 'U' when exists (select 1 from inserted) then 'I' else 'D' end, coalesce(i.id, d.id), d.v, i.v from inserted i full join deleted d on d.id = i.id; end
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 9 rollback_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 10 rollback_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 11 rollback_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 12 rollback_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 13 rollback_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 14 rollback_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 15 rollback_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 16 rollback_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if exists (select 1 from inserted where v < 0) begin rollback; raiserror('neg', 16, 1); end end
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 17 rowcount_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 18 rowcount_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 19 rowcount_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 20 rowcount_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 21 rowcount_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 22 rowcount_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 23 rowcount_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 24 rowcount_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select @@rowcount rc, (select count(*) from inserted) i
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 25 update_fn_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 26 update_fn_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 27 update_fn_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 28 update_fn_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 29 update_fn_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 30 update_fn_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 31 update_fn_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 32 update_fn_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as select case when update(v) then 'v' else '-' end uv, case when update(s) then 's' else '-' end us, columns_updated() cu
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 33 instead_insert_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 34 instead_insert_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 35 instead_insert_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 36 instead_insert_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 37 instead_insert_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 38 instead_insert_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 39 instead_insert_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 40 instead_insert_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of insert as insert t select id, v * 100, s from inserted
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 41 instead_delete_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 42 instead_delete_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 43 instead_delete_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 44 instead_delete_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 45 instead_delete_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 46 instead_delete_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 47 instead_delete_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 48 instead_delete_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t instead of delete as update t set s = 'gone' where id in (select id from deleted)
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 49 nested_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 50 nested_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 51 nested_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 52 nested_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 53 nested_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 54 nested_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 55 nested_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 56 nested_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after update as begin if trigger_nestlevel() < 3 update t set v = v + 1 where id in (select id from inserted); select trigger_nestlevel() lvl; end
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 57 error_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 58 error_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 59 error_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 60 error_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 61 error_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 62 error_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 63 error_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 64 error_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as select 1/0
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 65 throw_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 66 throw_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 67 throw_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 68 throw_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 69 throw_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 70 throw_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 71 throw_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 72 throw_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after delete as throw 50001, 'no deletes', 1
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 73 set_nocount_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 74 set_nocount_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 75 set_nocount_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 76 set_nocount_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 77 set_nocount_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 78 set_nocount_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 79 set_nocount_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 80 set_nocount_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin set nocount on; insert audit (act) values ('x'); end
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 81 select_into_tr_ins
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try insert t values (4, 40, 'd'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 82 select_into_tr_ins_multi
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try insert t values (4, 40, 'd'), (5, 50, 'e'); select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 83 select_into_tr_upd
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try update t set v = v + 1 where id <= 2; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 84 select_into_tr_upd_neg
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try update t set v = -1 where id = 1; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 85 select_into_tr_upd_none
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try update t set v = 0 where id = 99; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 86 select_into_tr_upd_s
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try update t set s = 'z'; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 87 select_into_tr_del
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try delete t where id = 3; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go

-- ## trigger-matrix 88 select_into_tr_merge
create table t (id int primary key, v int, s varchar(5)); create table audit (n int identity, act varchar(10), id int, old int, new int); insert t values (1, 10, 'a'), (2, 20, 'b'), (3, 30, 'c')
go
create trigger tr on t after insert as begin select * into #snap from inserted; select count(*) c from #snap; end
go
begin try merge t using (values (1, 5), (9, 9)) x (id, v) on t.id = x.id when matched then update set v = x.v when not matched then insert values (x.id, x.v, 'm');; select @@rowcount rc, @@trancount tc; end try begin catch select error_number() en, error_message() em, error_procedure() ep, @@trancount tc; end catch; if @@trancount > 0 rollback; select id, v, s from t order by id; select act, id, old, new from audit order by n;
go
