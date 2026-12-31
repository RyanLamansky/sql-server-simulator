-- ## transaction-shapes 1 pk_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 2 pk_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); insert t values (1, 99); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 3 pk_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 4 pk_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 5 pk_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 6 pk_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 7 pk_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); insert t values (1, 99); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 8 pk_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 9 pk_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 10 pk_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); insert t values (1, 99); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 11 check_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 12 check_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); update t set v = -1 where id = 1; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 13 check_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 14 check_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 15 check_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 16 check_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 17 check_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); update t set v = -1 where id = 1; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 18 check_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 19 check_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 20 check_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); update t set v = -1 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 21 fk_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 22 fk_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); insert u values (9); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 23 fk_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 24 fk_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 25 fk_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 26 fk_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 27 fk_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); insert u values (9); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 28 fk_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 29 fk_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 30 fk_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); insert u values (9); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 31 div_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 32 div_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); select 1 / 0; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 33 div_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 34 div_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 35 div_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 36 div_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 37 div_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); select 1 / 0; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 38 div_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 39 div_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 40 div_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); select 1 / 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 41 conv_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 42 conv_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); select cast('x' as int); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 43 conv_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 44 conv_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 45 conv_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 46 conv_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 47 conv_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); select cast('x' as int); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 48 conv_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 49 conv_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 50 conv_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); select cast('x' as int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 51 trunc_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 52 trunc_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 53 trunc_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 54 trunc_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 55 trunc_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 56 trunc_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 57 trunc_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 58 trunc_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 59 trunc_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 60 trunc_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); declare @s varchar(2) = 'abc'; insert t select 3, len(@s); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 61 raise16_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 62 raise16_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); raiserror('r', 16, 1); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 63 raise16_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 64 raise16_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 65 raise16_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 66 raise16_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 67 raise16_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); raiserror('r', 16, 1); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 68 raise16_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 69 raise16_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 70 raise16_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); raiserror('r', 16, 1); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 71 throw_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 72 throw_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); throw 50001, 'thrown', 1; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 73 throw_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 74 throw_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 75 throw_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 76 throw_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 77 throw_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); throw 50001, 'thrown', 1; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 78 throw_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 79 throw_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 80 throw_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); throw 50001, 'thrown', 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 81 missing_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 82 missing_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); exec('select * from nosuch'); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 83 missing_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 84 missing_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 85 missing_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 86 missing_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 87 missing_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); exec('select * from nosuch'); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 88 missing_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 89 missing_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 90 missing_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); exec('select * from nosuch'); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 91 deadlockprio_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 92 deadlockprio_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); select 1 where 1 = 0; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 93 deadlockprio_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 94 deadlockprio_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 95 deadlockprio_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 96 deadlockprio_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 97 deadlockprio_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); select 1 where 1 = 0; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 98 deadlockprio_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 99 deadlockprio_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 100 deadlockprio_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); select 1 where 1 = 0; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 101 arith_ovf_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 102 arith_ovf_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); select cast(2147483647 as int) + 1; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 103 arith_ovf_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 104 arith_ovf_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 105 arith_ovf_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 106 arith_ovf_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 107 arith_ovf_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); select cast(2147483647 as int) + 1; commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 108 arith_ovf_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 109 arith_ovf_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 110 arith_ovf_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); select cast(2147483647 as int) + 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 111 dup_in_tran_table_plain_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 112 dup_in_tran_table_plain_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try begin tran; insert t values (5, 50); create table t (x int); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 113 dup_in_tran_table_plain_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran; insert t values (5, 50); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 114 dup_in_tran_table_plain_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 115 dup_in_tran_table_plain_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
insert t values (5, 50); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 116 dup_in_tran_table_xact_bare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 117 dup_in_tran_table_xact_try
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try begin tran; insert t values (5, 50); create table t (x int); commit; end try begin catch select error_number() en, error_severity() es, error_state() est; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() <> 0 rollback; end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 118 dup_in_tran_table_xact_nested
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin tran; insert t values (5, 50); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 119 dup_in_tran_table_xact_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; insert t values (5, 50); save tran sp; insert t values (6, 60); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if xact_state() = 1 rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 120 dup_in_tran_table_xact_notran
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; insert t values (5, 50); create table t (x int); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set xact_abort off;
go

-- ## transaction-shapes 121 commit_without_begin
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try commit end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 122 rollback_without_begin
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try rollback end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 123 rollback_unknown_save
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin try rollback tran nosuch end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; rollback;
go

-- ## transaction-shapes 124 save_outside
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin try save tran sp end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 125 nested_commit_counts
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin tran a; select @@trancount; commit; select @@trancount; commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 126 rollback_named_outer
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran outer1; begin tran inner1; insert t values (5, 50); rollback tran outer1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 127 rollback_named_inner
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran outer1; begin tran inner1; insert t values (5, 50); begin try rollback tran inner1 end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; rollback;
go

-- ## transaction-shapes 128 save_twice_same
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; save tran sp; insert t values (5, 50); save tran sp; insert t values (6, 60); rollback tran sp; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 129 implicit_on
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set implicit_transactions on; insert t values (5, 50); select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; select 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set implicit_transactions off; if @@trancount > 0 commit;
go

-- ## transaction-shapes 130 implicit_select
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set implicit_transactions on; select * from t; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; commit; set implicit_transactions off;
go

-- ## transaction-shapes 131 implicit_declare
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set implicit_transactions on; declare @x int = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; set implicit_transactions off; if @@trancount > 0 commit;
go

-- ## transaction-shapes 132 implicit_begin_nests
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set implicit_transactions on; insert t values (5, 50); begin tran; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; commit; set implicit_transactions off;
go

-- ## transaction-shapes 133 ddl_rolls_back
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; create table x (a int); insert x values (1); rollback; select object_id('x') o;
go

-- ## transaction-shapes 134 truncate_rolls_back
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; truncate table u; delete t where id = 2; rollback; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 135 identity_survives
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
create table i (id int identity, a int); begin tran; insert i values (1); rollback; insert i values (2); select id from i;
go

-- ## transaction-shapes 136 tablevar_survives
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
declare @t table (a int); begin tran; insert @t values (1); rollback; select count(*) from @t;
go

-- ## transaction-shapes 137 temp_rolls_back
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
create table #t (a int); begin tran; insert #t values (1); rollback; select count(*) from #t;
go

-- ## transaction-shapes 138 proc_trancount_mismatch
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
exec('create procedure p as begin tran'); begin try exec p end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; while @@trancount > 0 rollback;
go

-- ## transaction-shapes 139 proc_rollback_inside
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
exec('create procedure p as rollback'); begin tran; begin try exec p end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 140 trigger_rollback
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
exec('create trigger tr on t after insert as rollback'); begin try insert t values (7, 70) end try begin catch select error_number(), error_message() end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 141 xact_abort_select_error_continue
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin try select 1/0 end try begin catch select xact_state() xs end catch; set xact_abort off;
go

-- ## transaction-shapes 142 doomed_insert
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; begin try insert t values (1, 1) end try begin catch begin try insert t values (8, 80) end try begin catch select error_number(), error_message() end catch end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; rollback; set xact_abort off;
go

-- ## transaction-shapes 143 doomed_commit
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin try select cast('x' as int) end try begin catch select xact_state() xs; begin try commit end try begin catch select error_number(), error_message() end catch end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go

-- ## transaction-shapes 144 savepoint_in_try_doomed
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
set xact_abort on; begin tran; save tran sp; begin try insert t values (1, 1) end try begin catch begin try rollback tran sp end try begin catch select error_number(), error_message() end catch end catch; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; if @@trancount > 0 rollback; set xact_abort off;
go

-- ## transaction-shapes 145 trancount_in_catch_raise
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
begin tran; begin try raiserror('x', 16, 1) end try begin catch select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; end catch; rollback;
go

-- ## transaction-shapes 146 error_in_commit_trigger
create table t (id int primary key, v int not null check (v >= 0)); create table u (id int primary key references t(id)); insert t values (1, 10), (2, 20);
go
exec('create trigger tr2 on t after update as if exists (select * from inserted where v > 100) raiserror(''big'', 16, 1)'); begin tran; update t set v = 200 where id = 1; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s; commit; select @@trancount tc, xact_state() xs, (select count(*) from t) n, (select sum(v) from t) s;
go
