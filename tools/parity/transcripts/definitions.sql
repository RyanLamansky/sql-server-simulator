-- ## definitions 1 add_null
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 2 add_notnull
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int not null; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 3 add_notnull_default
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int not null default 5; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 4 add_default_values
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int null default 5 with values; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 5 add_identity
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int identity; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 6 add_computed
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w as v * 2; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 7 add_computed_persisted
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w as v * 2 persisted; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 8 add_two
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int, x varchar(3) default 'q'; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 9 add_dup
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add v int; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 10 add_rowversion
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w rowversion; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 11 add_check
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint ck check (v > 0); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 12 add_check_nocheck
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t with nocheck add constraint ck check (v > 15); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 13 add_check_fail
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint ck check (v > 15); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 14 add_unique
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint uq unique (s); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 15 add_unique_fail
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try insert t values (4, 1, 'a', 0); alter table t add constraint uq unique (s); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 16 add_default_constraint
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint df default 9 for v; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 17 add_default_twice
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint df default 9 for v; alter table t add constraint df2 default 8 for v; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 18 add_pk_again
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint pk2 primary key (v); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 19 alter_widen
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column s varchar(20); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 20 alter_narrow_fail
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column s varchar(1); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 21 alter_narrow_ok
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column s varchar(2); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 22 alter_type_int_to_str
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column v varchar(5); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 23 alter_type_str_to_int_fail
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column s int; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 24 alter_decimal_narrow
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column d decimal(3, 1); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 25 alter_notnull_fail
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column v int not null; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 26 alter_notnull_ok
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column id bigint not null; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 27 alter_pk_column
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column id bigint; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 28 alter_to_null_default
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column s varchar(10); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 29 alter_collate
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t alter column s varchar(10) collate Latin1_General_BIN; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 30 drop_column
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t drop column d; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 31 drop_column_pk
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t drop column id; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 32 drop_column_missing
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t drop column nope; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 33 drop_if_exists
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t drop column if exists nope, d; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 34 drop_column_with_default
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint df default 1 for v; alter table t drop column v; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 35 drop_column_with_check
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint ck check (v > 0 or v is null); alter table t drop column v; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 36 drop_constraint_missing
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t drop constraint nope; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 37 drop_constraint_if_exists
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t drop constraint if exists nope; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 38 nocheck_all
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add constraint ck check (v > 0 or v is null); alter table t nocheck constraint all; insert t values (9, -1, 'z', 0); alter table t with check check constraint all; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 39 rename_sp
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try exec sp_rename 't.s', 's2', 'COLUMN'; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 40 add_sparse
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t add w int sparse null; end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 41 switch_compression
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try alter table t rebuild with (data_compression = page); end try begin catch select error_number() en, error_message() em; end catch; select c.name, type_name(c.user_type_id) ty, c.max_length, c.precision, c.scale, c.is_nullable, c.is_identity, c.is_computed from sys.columns c where c.object_id = object_id('t') order by c.column_id; select name, type_desc from sys.objects where parent_object_id = object_id('t') and type <> 'TT' order by type_desc;
go

-- ## definitions 42 two_pk
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int primary key, b int primary key); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 43 pk_nullable
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int null primary key); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 44 identity_two
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int identity, b int identity); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 45 identity_varchar
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a varchar(5) identity); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 46 identity_decimal_scale
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a decimal(5, 2) identity); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 47 computed_ref_computed
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int, b as a + 1, c as b + 1); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 48 computed_persisted_nondet
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int, b as getdate() persisted); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 49 default_column_ref
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int, b int default a); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 50 check_other_table
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int check (a in (select id from t))); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 51 fk_missing
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int references nope(id)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 52 fk_no_key
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int references t(v)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 53 fk_type_mismatch
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a bigint references t(id)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 54 varchar_too_big
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a varchar(9000)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 55 row_too_big
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a char(5000), b char(5000)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 56 row_too_big_var
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a varchar(5000), b varchar(5000)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 57 dup_column
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int, A int); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 58 zero_length
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a varchar(0)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 59 decimal_bad
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a decimal(5, 6)); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 60 many_columns
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (c0 int, c1 int, c2 int, c3 int, c4 int, c5 int, c6 int, c7 int, c8 int, c9 int, c10 int, c11 int, c12 int, c13 int, c14 int, c15 int, c16 int, c17 int, c18 int, c19 int, c20 int, c21 int, c22 int, c23 int, c24 int, c25 int, c26 int, c27 int, c28 int, c29 int, c30 int, c31 int, c32 int, c33 int, c34 int, c35 int, c36 int, c37 int, c38 int, c39 int, c40 int, c41 int, c42 int, c43 int, c44 int, c45 int, c46 int, c47 int, c48 int, c49 int, c50 int, c51 int, c52 int, c53 int, c54 int, c55 int, c56 int, c57 int, c58 int, c59 int, c60 int, c61 int, c62 int, c63 int, c64 int, c65 int, c66 int, c67 int, c68 int, c69 int, c70 int, c71 int, c72 int, c73 int, c74 int, c75 int, c76 int, c77 int, c78 int, c79 int, c80 int, c81 int, c82 int, c83 int, c84 int, c85 int, c86 int, c87 int, c88 int, c89 int, c90 int, c91 int, c92 int, c93 int, c94 int, c95 int, c96 int, c97 int, c98 int, c99 int, c100 int, c101 int, c102 int, c103 int, c104 int, c105 int, c106 int, c107 int, c108 int, c109 int, c110 int, c111 int, c112 int, c113 int, c114 int, c115 int, c116 int, c117 int, c118 int, c119 int, c120 int, c121 int, c122 int, c123 int, c124 int, c125 int, c126 int, c127 int, c128 int, c129 int, c130 int, c131 int, c132 int, c133 int, c134 int, c135 int, c136 int, c137 int, c138 int, c139 int, c140 int, c141 int, c142 int, c143 int, c144 int, c145 int, c146 int, c147 int, c148 int, c149 int, c150 int, c151 int, c152 int, c153 int, c154 int, c155 int, c156 int, c157 int, c158 int, c159 int, c160 int, c161 int, c162 int, c163 int, c164 int, c165 int, c166 int, c167 int, c168 int, c169 int, c170 int, c171 int, c172 int, c173 int, c174 int, c175 int, c176 int, c177 int, c178 int, c179 int, c180 int, c181 int, c182 int, c183 int, c184 int, c185 int, c186 int, c187 int, c188 int, c189 int, c190 int, c191 int, c192 int, c193 int, c194 int, c195 int, c196 int, c197 int, c198 int, c199 int, c200 int, c201 int, c202 int, c203 int, c204 int, c205 int, c206 int, c207 int, c208 int, c209 int, c210 int, c211 int, c212 int, c213 int, c214 int, c215 int, c216 int, c217 int, c218 int, c219 int, c220 int, c221 int, c222 int, c223 int, c224 int, c225 int, c226 int, c227 int, c228 int, c229 int, c230 int, c231 int, c232 int, c233 int, c234 int, c235 int, c236 int, c237 int, c238 int, c239 int, c240 int, c241 int, c242 int, c243 int, c244 int, c245 int, c246 int, c247 int, c248 int, c249 int, c250 int, c251 int, c252 int, c253 int, c254 int, c255 int, c256 int, c257 int, c258 int, c259 int, c260 int, c261 int, c262 int, c263 int, c264 int, c265 int, c266 int, c267 int, c268 int, c269 int, c270 int, c271 int, c272 int, c273 int, c274 int, c275 int, c276 int, c277 int, c278 int, c279 int, c280 int, c281 int, c282 int, c283 int, c284 int, c285 int, c286 int, c287 int, c288 int, c289 int, c290 int, c291 int, c292 int, c293 int, c294 int, c295 int, c296 int, c297 int, c298 int, c299 int, c300 int, c301 int, c302 int, c303 int, c304 int, c305 int, c306 int, c307 int, c308 int, c309 int, c310 int, c311 int, c312 int, c313 int, c314 int, c315 int, c316 int, c317 int, c318 int, c319 int, c320 int, c321 int, c322 int, c323 int, c324 int, c325 int, c326 int, c327 int, c328 int, c329 int, c330 int, c331 int, c332 int, c333 int, c334 int, c335 int, c336 int, c337 int, c338 int, c339 int, c340 int, c341 int, c342 int, c343 int, c344 int, c345 int, c346 int, c347 int, c348 int, c349 int, c350 int, c351 int, c352 int, c353 int, c354 int, c355 int, c356 int, c357 int, c358 int, c359 int, c360 int, c361 int, c362 int, c363 int, c364 int, c365 int, c366 int, c367 int, c368 int, c369 int, c370 int, c371 int, c372 int, c373 int, c374 int, c375 int, c376 int, c377 int, c378 int, c379 int, c380 int, c381 int, c382 int, c383 int, c384 int, c385 int, c386 int, c387 int, c388 int, c389 int, c390 int, c391 int, c392 int, c393 int, c394 int, c395 int, c396 int, c397 int, c398 int, c399 int, c400 int, c401 int, c402 int, c403 int, c404 int, c405 int, c406 int, c407 int, c408 int, c409 int, c410 int, c411 int, c412 int, c413 int, c414 int, c415 int, c416 int, c417 int, c418 int, c419 int, c420 int, c421 int, c422 int, c423 int, c424 int, c425 int, c426 int, c427 int, c428 int, c429 int, c430 int, c431 int, c432 int, c433 int, c434 int, c435 int, c436 int, c437 int, c438 int, c439 int, c440 int, c441 int, c442 int, c443 int, c444 int, c445 int, c446 int, c447 int, c448 int, c449 int, c450 int, c451 int, c452 int, c453 int, c454 int, c455 int, c456 int, c457 int, c458 int, c459 int, c460 int, c461 int, c462 int, c463 int, c464 int, c465 int, c466 int, c467 int, c468 int, c469 int, c470 int, c471 int, c472 int, c473 int, c474 int, c475 int, c476 int, c477 int, c478 int, c479 int, c480 int, c481 int, c482 int, c483 int, c484 int, c485 int, c486 int, c487 int, c488 int, c489 int, c490 int, c491 int, c492 int, c493 int, c494 int, c495 int, c496 int, c497 int, c498 int, c499 int, c500 int, c501 int, c502 int, c503 int, c504 int, c505 int, c506 int, c507 int, c508 int, c509 int, c510 int, c511 int, c512 int, c513 int, c514 int, c515 int, c516 int, c517 int, c518 int, c519 int, c520 int, c521 int, c522 int, c523 int, c524 int, c525 int, c526 int, c527 int, c528 int, c529 int, c530 int, c531 int, c532 int, c533 int, c534 int, c535 int, c536 int, c537 int, c538 int, c539 int, c540 int, c541 int, c542 int, c543 int, c544 int, c545 int, c546 int, c547 int, c548 int, c549 int, c550 int, c551 int, c552 int, c553 int, c554 int, c555 int, c556 int, c557 int, c558 int, c559 int, c560 int, c561 int, c562 int, c563 int, c564 int, c565 int, c566 int, c567 int, c568 int, c569 int, c570 int, c571 int, c572 int, c573 int, c574 int, c575 int, c576 int, c577 int, c578 int, c579 int, c580 int, c581 int, c582 int, c583 int, c584 int, c585 int, c586 int, c587 int, c588 int, c589 int, c590 int, c591 int, c592 int, c593 int, c594 int, c595 int, c596 int, c597 int, c598 int, c599 int, c600 int, c601 int, c602 int, c603 int, c604 int, c605 int, c606 int, c607 int, c608 int, c609 int, c610 int, c611 int, c612 int, c613 int, c614 int, c615 int, c616 int, c617 int, c618 int, c619 int, c620 int, c621 int, c622 int, c623 int, c624 int, c625 int, c626 int, c627 int, c628 int, c629 int, c630 int, c631 int, c632 int, c633 int, c634 int, c635 int, c636 int, c637 int, c638 int, c639 int, c640 int, c641 int, c642 int, c643 int, c644 int, c645 int, c646 int, c647 int, c648 int, c649 int, c650 int, c651 int, c652 int, c653 int, c654 int, c655 int, c656 int, c657 int, c658 int, c659 int, c660 int, c661 int, c662 int, c663 int, c664 int, c665 int, c666 int, c667 int, c668 int, c669 int, c670 int, c671 int, c672 int, c673 int, c674 int, c675 int, c676 int, c677 int, c678 int, c679 int, c680 int, c681 int, c682 int, c683 int, c684 int, c685 int, c686 int, c687 int, c688 int, c689 int, c690 int, c691 int, c692 int, c693 int, c694 int, c695 int, c696 int, c697 int, c698 int, c699 int, c700 int, c701 int, c702 int, c703 int, c704 int, c705 int, c706 int, c707 int, c708 int, c709 int, c710 int, c711 int, c712 int, c713 int, c714 int, c715 int, c716 int, c717 int, c718 int, c719 int, c720 int, c721 int, c722 int, c723 int, c724 int, c725 int, c726 int, c727 int, c728 int, c729 int, c730 int, c731 int, c732 int, c733 int, c734 int, c735 int, c736 int, c737 int, c738 int, c739 int, c740 int, c741 int, c742 int, c743 int, c744 int, c745 int, c746 int, c747 int, c748 int, c749 int, c750 int, c751 int, c752 int, c753 int, c754 int, c755 int, c756 int, c757 int, c758 int, c759 int, c760 int, c761 int, c762 int, c763 int, c764 int, c765 int, c766 int, c767 int, c768 int, c769 int, c770 int, c771 int, c772 int, c773 int, c774 int, c775 int, c776 int, c777 int, c778 int, c779 int, c780 int, c781 int, c782 int, c783 int, c784 int, c785 int, c786 int, c787 int, c788 int, c789 int, c790 int, c791 int, c792 int, c793 int, c794 int, c795 int, c796 int, c797 int, c798 int, c799 int, c800 int, c801 int, c802 int, c803 int, c804 int, c805 int, c806 int, c807 int, c808 int, c809 int, c810 int, c811 int, c812 int, c813 int, c814 int, c815 int, c816 int, c817 int, c818 int, c819 int, c820 int, c821 int, c822 int, c823 int, c824 int, c825 int, c826 int, c827 int, c828 int, c829 int, c830 int, c831 int, c832 int, c833 int, c834 int, c835 int, c836 int, c837 int, c838 int, c839 int, c840 int, c841 int, c842 int, c843 int, c844 int, c845 int, c846 int, c847 int, c848 int, c849 int, c850 int, c851 int, c852 int, c853 int, c854 int, c855 int, c856 int, c857 int, c858 int, c859 int, c860 int, c861 int, c862 int, c863 int, c864 int, c865 int, c866 int, c867 int, c868 int, c869 int, c870 int, c871 int, c872 int, c873 int, c874 int, c875 int, c876 int, c877 int, c878 int, c879 int, c880 int, c881 int, c882 int, c883 int, c884 int, c885 int, c886 int, c887 int, c888 int, c889 int, c890 int, c891 int, c892 int, c893 int, c894 int, c895 int, c896 int, c897 int, c898 int, c899 int, c900 int, c901 int, c902 int, c903 int, c904 int, c905 int, c906 int, c907 int, c908 int, c909 int, c910 int, c911 int, c912 int, c913 int, c914 int, c915 int, c916 int, c917 int, c918 int, c919 int, c920 int, c921 int, c922 int, c923 int, c924 int, c925 int, c926 int, c927 int, c928 int, c929 int, c930 int, c931 int, c932 int, c933 int, c934 int, c935 int, c936 int, c937 int, c938 int, c939 int, c940 int, c941 int, c942 int, c943 int, c944 int, c945 int, c946 int, c947 int, c948 int, c949 int, c950 int, c951 int, c952 int, c953 int, c954 int, c955 int, c956 int, c957 int, c958 int, c959 int, c960 int, c961 int, c962 int, c963 int, c964 int, c965 int, c966 int, c967 int, c968 int, c969 int, c970 int, c971 int, c972 int, c973 int, c974 int, c975 int, c976 int, c977 int, c978 int, c979 int, c980 int, c981 int, c982 int, c983 int, c984 int, c985 int, c986 int, c987 int, c988 int, c989 int, c990 int, c991 int, c992 int, c993 int, c994 int, c995 int, c996 int, c997 int, c998 int, c999 int, c1000 int, c1001 int, c1002 int, c1003 int, c1004 int, c1005 int, c1006 int, c1007 int, c1008 int, c1009 int, c1010 int, c1011 int, c1012 int, c1013 int, c1014 int, c1015 int, c1016 int, c1017 int, c1018 int, c1019 int, c1020 int, c1021 int, c1022 int, c1023 int, c1024 int); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 61 constraint_name_dup
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int constraint pk primary key); create table y (b int constraint pk primary key); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 62 unique_nulls
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int unique); insert x values (null); insert x values (null); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## definitions 63 temporal_missing
create table t (id int not null primary key, v int null, s varchar(10) null, d decimal(5, 2) null);
insert t values (1, 10, 'a', 1.5), (2, null, 'bb', null), (3, 30, null, 3.25);
go
begin try create table x (a int primary key, f datetime2 generated always as row start, g datetime2 generated always as row end); select 'ok'; end try begin catch select error_number() en, error_message() em; end catch;
go
