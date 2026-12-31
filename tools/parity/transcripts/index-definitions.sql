-- ## index-definitions 1 plain
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 2 unique_nulls
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create unique index ix on t (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 3 unique_dup
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try insert t (id, a) values (4, 1); create unique index ix on t (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 4 unique_two_nulls
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try insert t (id, a) values (4, null); create unique index ix on t (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 5 include
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) include (b, d); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 6 include_max
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) include (c); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 7 key_max
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (c); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 8 key_desc
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a desc, b asc); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 9 filtered
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) where a is not null; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 10 filtered_unique
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try insert t (id, a) values (4, null); create unique index ix on t (a) where a is not null; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 11 filtered_bad
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) where a + 1 > 2; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 12 filtered_or
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) where a = 1 or a = 2; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 13 filtered_in
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) where a in (1, 2); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 14 computed
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (x); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 15 persisted
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (y); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 16 dup_name
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a); create index ix on t (b); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 17 dup_columns
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a, a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 18 include_key_col
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) include (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 19 clustered
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create clustered index cx on t (id); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 20 clustered_two
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create clustered index cx on t (id); create clustered index cx2 on t (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 21 clustered_unique_dup
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try insert t (id) values (1); create unique clustered index cx on t (id); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 22 pk_then_clustered
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try alter table t add constraint pk primary key (id); create clustered index cx on t (a); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 23 ignore_dup
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create unique index ix on t (a) with (ignore_dup_key = on); insert t (id, a) values (5, 1), (6, 7); select @@rowcount; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 24 drop_missing
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try drop index nope on t; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 25 drop_old_syntax
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a); drop index t.ix; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 26 drop_if_exists
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try drop index if exists nope on t; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 27 rename
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a); exec sp_rename 't.ix', 'ix2', 'INDEX'; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 28 disable_rebuild
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a); alter index ix on t disable; alter index ix on t rebuild; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 29 disable_clustered
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create clustered index cx on t (id); alter index cx on t disable; select count(*) from t; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 30 too_many_keys
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (id, a, b, d, x, y, id); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 31 key_too_wide
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create table w (s varchar(1000), u varchar(1000)); create index ix on w (s, u); insert w values (replicate('a', 1000), replicate('b', 1000)); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 32 statistics
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create statistics st on t (a, b); select name, auto_created, user_created from sys.stats where object_id = object_id('t'); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 33 online
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) with (online = on); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 34 fillfactor
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) with (fillfactor = 50, pad_index = on); select fill_factor, is_padded from sys.indexes where name = 'ix'; end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 35 fillfactor_bad
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a) with (fillfactor = 101); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 36 drop_existing
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (a); create index ix on t (b) with (drop_existing = on); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go

-- ## index-definitions 37 drop_existing_missing
create table t (id int not null, a int null, b varchar(20) null, c varchar(max) null, d decimal(5,2) null, x as a * 2, y as b + 'z' persisted); insert t (id, a, b, c, d) values (1, 1, 'p', 'long', 1.5), (2, null, 'q', null, null), (3, 3, null, 'c', 3)
go
begin try create index ix on t (b) with (drop_existing = on); end try begin catch select error_number() en, error_message() em; end catch; select i.name, i.type_desc, i.is_unique, i.is_primary_key, i.has_filter, i.filter_definition, i.ignore_dup_key from sys.indexes i where i.object_id = object_id('t') and i.index_id > 0 order by i.index_id; select i.name, c.name col, ic.key_ordinal, ic.is_included_column, ic.is_descending_key from sys.index_columns ic join sys.indexes i on i.object_id = ic.object_id and i.index_id = ic.index_id join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('t') order by i.index_id, ic.index_column_id;
go
