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
-- ## index-definitions 60 which key a foreign key is bound to
create table p (id int not null, v int not null constraint uq_v unique, w int not null, constraint pk_p primary key (id))
go
create table c (pv int constraint fk_c references p(v), pid int constraint fk_i references p)
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id order by 1
go
alter table p drop constraint pk_p
go
alter table c drop constraint fk_i
go
alter table p drop constraint pk_p
go
alter table p add constraint pk_v primary key (v)
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id order by 1
go
alter table p drop constraint uq_v
go
alter table p drop constraint pk_v
go
alter table p add constraint pk_v primary key (v)
go
create table c2 (pv int constraint fk_c2 references p(v), pw int constraint fk_c3 references p)
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id order by 1
go
alter table p drop constraint pk_v
go
drop table c2
go
create unique index ux_v on p(v)
go
create unique index ux_v2 on p(v) include (w)
go
create table c3 (pv int constraint fk_c4 references p(v))
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id order by 1
go
drop index ux_v on p
go
drop index ux_v2 on p
go
drop table c
go
alter table p drop constraint uq_v
go
alter table p drop constraint pk_v
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id order by 1
go
create table q (a int not null, b int not null); create unique index u1 on q(a, b); create unique clustered index u2 on q(b, a); create unique index u3 on q(a); create unique index u4 on q(a) where a > 0
go
create table d (a int, b int, constraint fk_ab foreign key (a, b) references q(a, b), constraint fk_ba foreign key (b, a) references q(b, a), constraint fk_a foreign key (a) references q(a))
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id order by 1
go
drop index u2 on q
go
drop index u1 on q
go
drop index u3 on q
go
alter table d drop constraint fk_ab
go
drop index u1 on q
go
drop index u2 on q
go
alter table d drop constraint fk_ba
go
drop index u2 on q
go
drop index u1 on q
go
alter index u3 on q disable
go
select f.name, is_disabled, is_not_trusted from sys.foreign_keys f order by 1
go
alter index u1 on q disable
go
alter index u1 on q rebuild
go
alter table d with check add constraint fk_ab foreign key (a, b) references q(a, b)
go
alter index u1 on q disable
go
select f.name, is_disabled, is_not_trusted from sys.foreign_keys f order by 1
go
-- ## index-definitions 61 which of several indexes it takes
create table p0 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p0(a) include (w)
go
create unique index x2 on p0(a)
go
create table c0 (a int, b int, c int, constraint f0 foreign key (a) references p0(a))
go
select i.name, f.key_index_id, 0 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f0'
go
create table p1 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p1(a)
go
create unique index x2 on p1(a) include (w)
go
create table c1 (a int, b int, c int, constraint f1 foreign key (a) references p1(a))
go
select i.name, f.key_index_id, 1 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f1'
go
create table p2 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p2(a)
go
alter table p2 add constraint k1_p2 unique (a)
go
create table c2 (a int, b int, c int, constraint f2 foreign key (a) references p2(a))
go
select i.name, f.key_index_id, 2 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f2'
go
create table p3 (a int not null, b int not null, c int not null, w char(500))
go
create unique clustered index x1 on p3(a)
go
alter table p3 add constraint k1_p3 primary key nonclustered (a)
go
create table c3 (a int, b int, c int, constraint f3 foreign key (a) references p3(a))
go
select i.name, f.key_index_id, 3 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f3'
go
create table p4 (a int not null, b int not null, c int not null, w char(500))
go
create unique clustered index x1 on p4(a)
go
create unique index x2 on p4(a) include (w)
go
create table c4 (a int, b int, c int, constraint f4 foreign key (a) references p4(a))
go
select i.name, f.key_index_id, 4 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f4'
go
create table p5 (a int not null, b int not null, c int not null, w char(500))
go
alter table p5 add constraint k1_p5 primary key nonclustered (a)
go
create unique index x2 on p5(a)
go
create table c5 (a int, b int, c int, constraint f5 foreign key (a) references p5(a))
go
select i.name, f.key_index_id, 5 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f5'
go
create table p6 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p6(b,a)
go
create unique index x2 on p6(a,b)
go
create table c6 (a int, b int, c int, constraint f6 foreign key (a,b) references p6(a,b))
go
select i.name, f.key_index_id, 6 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f6'
go
create table p7 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p7(b,a)
go
create unique clustered index x2 on p7(a,b)
go
create table c7 (a int, b int, c int, constraint f7 foreign key (a,b) references p7(a,b))
go
select i.name, f.key_index_id, 7 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f7'
go
create table p8 (a int not null, b int not null, c int not null, w char(500))
go
create unique clustered index x1 on p8(b,a)
go
create unique index x2 on p8(a,b)
go
create table c8 (a int, b int, c int, constraint f8 foreign key (a,b) references p8(a,b))
go
select i.name, f.key_index_id, 8 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f8'
go
create table p9 (a int not null, b int not null, c int not null, w char(500))
go
create unique clustered index x1 on p9(b,a)
go
create unique index x2 on p9(b,a)
go
create table c9 (a int, b int, c int, constraint f9 foreign key (a,b) references p9(a,b))
go
select i.name, f.key_index_id, 9 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f9'
go
create table p10 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p10(c,b,a)
go
create unique index x2 on p10(b,a,c)
go
create table c10 (a int, b int, c int, constraint f10 foreign key (a,b,c) references p10(a,b,c))
go
select i.name, f.key_index_id, 10 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f10'
go
create table p11 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p11(c,b,a)
go
create unique clustered index x2 on p11(a,c,b)
go
create table c11 (a int, b int, c int, constraint f11 foreign key (a,b,c) references p11(a,b,c))
go
select i.name, f.key_index_id, 11 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f11'
go
create table p12 (a int not null, b int not null, c int not null, w char(500))
go
create unique clustered index x2 on p12(a,c,b)
go
create unique index x1 on p12(c,b,a)
go
create table c12 (a int, b int, c int, constraint f12 foreign key (a,b,c) references p12(a,b,c))
go
select i.name, f.key_index_id, 12 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f12'
go
create table p13 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p13(a,b) include (w)
go
create unique clustered index x2 on p13(a,b)
go
create table c13 (a int, b int, c int, constraint f13 foreign key (b,a) references p13(b,a))
go
select i.name, f.key_index_id, 13 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f13'
go
create table p14 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p14(a desc)
go
create unique index x2 on p14(a)
go
create table c14 (a int, b int, c int, constraint f14 foreign key (a) references p14(a))
go
select i.name, f.key_index_id, 14 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f14'
go
create table p15 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p15(a)
go
alter index x1 on p15 disable
go
create unique index x2 on p15(a)
go
create table c15 (a int, b int, c int, constraint f15 foreign key (a) references p15(a))
go
select i.name, f.key_index_id, 15 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f15'
go
create table p16 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p16(a) where a > 0
go
create unique clustered index x2 on p16(a)
go
create table c16 (a int, b int, c int, constraint f16 foreign key (a) references p16(a))
go
select i.name, f.key_index_id, 16 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f16'
go
create table p17 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p17(a)
go
create unique index x2 on p17(a)
go
drop index x1 on p17
go
create unique index x3 on p17(a)
go
create table c17 (a int, b int, c int, constraint f17 foreign key (a) references p17(a))
go
select i.name, f.key_index_id, 17 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f17'
go
create table p18 (a int not null, b int not null, c int not null, w char(500))
go
create unique index x1 on p18(a) with (ignore_dup_key = on)
go
create unique index x2 on p18(a)
go
create table c18 (a int, b int, c int, constraint f18 foreign key (a) references p18(a))
go
select i.name, f.key_index_id, 18 from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'f18'
go
-- ## index-definitions 62 one declared with the table, DROP_EXISTING and disabled keys
create table s1 (id int not null constraint s1pk primary key nonclustered, v int not null constraint s1v unique, w int not null, p int constraint s1f1 references s1, q int constraint s1f2 references s1(v), r int constraint s1f3 references s1(w), index s1w unique (w), index s1wc unique clustered (w), index s1v2 unique (v))
go
select name, index_id, type from sys.indexes where object_id = object_id('s1') order by index_id
go
select name, key_index_id from sys.foreign_keys where parent_object_id = object_id('s1') order by name
go
create table s2 (a int not null, b int constraint s2f references s2(a), index s2a unique (a), constraint s2k unique (a), constraint s2p primary key (a))
go
select name, index_id, type from sys.indexes where object_id = object_id('s2') order by index_id
go
select name, key_index_id from sys.foreign_keys where parent_object_id = object_id('s2') order by name
go
create table d1 (a int not null constraint d1k primary key nonclustered, b int not null constraint d1u unique); alter index d1k on d1 disable; alter index d1u on d1 disable
go
create table d2 (a int constraint d2f references d1)
go
create table d2 (a int constraint d2f references d1(a))
go
create table d2 (a int constraint d2f references d1(b))
go
create table e1 (a int not null, b int); create unique index e1a on e1(a); create table e2 (a int constraint e2f references e1(a))
go
create unique clustered index e1a on e1(a) with (drop_existing = on)
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'e2f'
go
create unique index e1b on e1(a)
go
drop index e1b on e1
go
drop index e1a on e1
go
create unique index e1a on e1(a) include (b) with (drop_existing = on)
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'e2f'
go
create unique index e1a on e1(a, b) with (drop_existing = on)
go
create index e1a on e1(a) with (drop_existing = on)
go
drop index e1a on e1
go
select constraint_name, unique_constraint_name from information_schema.referential_constraints where constraint_name in ('e2f', 's1f1', 's1f2', 's1f3', 's2f') order by 1
go
begin tran; create unique clustered index e1a on e1(a) with (drop_existing = on); rollback
go
select f.name, i.name, f.key_index_id from sys.foreign_keys f join sys.indexes i on i.object_id = f.referenced_object_id and i.index_id = f.key_index_id where f.name = 'e2f'
go
exec sp_fkeys 'e1'
go
create table g1 (a int not null constraint g1p primary key, b int); create unique index g1u on g1(a) include (b); insert g1 values (1, 1)
go
create table g2 (a int constraint g2f references g1(a)); insert g2 values (1)
go
select i.name, s.user_seeks, s.user_scans, s.user_lookups from sys.dm_db_index_usage_stats s join sys.indexes i on i.object_id = s.object_id and i.index_id = s.index_id where s.object_id = object_id('g1') and s.database_id = db_id() order by 1
go
-- ## index-definitions 63 a key recreated under a foreign key
create table k1 (a int not null constraint k1p primary key nonclustered, b int not null constraint k1u unique, c int)
go
create index k1p on k1(a) with (drop_existing = on)
go
create unique index k1p on k1(a) where a > 0 with (drop_existing = on)
go
create unique index k1p on k1(b) with (drop_existing = on)
go
create unique index k1p on k1(a) include (c) with (drop_existing = on)
go
create unique clustered index k1p on k1(a) with (drop_existing = on)
go
select name, index_id, type_desc, is_primary_key from sys.indexes where object_id = object_id('k1') order by index_id
go
create table k2 (a int constraint k2f references k1, b int constraint k2g references k1(b))
go
create unique clustered index k1p on k1(a) with (drop_existing = on)
go
create unique index k1p on k1(a) with (drop_existing = on)
go
create unique index k1u on k1(b) with (drop_existing = on, fillfactor = 70)
go
begin tran; alter table k2 drop constraint k2g; alter table k1 drop constraint k1u; rollback
go
alter table k1 drop constraint k1u
go
exec sp_helpconstraint 'k1', 'nomsg'
go
create table k3 (a int not null, b int not null, p int constraint k3f references k3(a), q int, constraint k3g foreign key (q) references k3(b), index k3a unique (a), index k3b unique clustered (b))
go
insert k3 values (1, 1, 1, 1), (2, 2, 1, 3)
go
insert k3 values (1, 1, 1, 1), (2, 2, 1, 1)
go
drop index k3a on k3
go
drop table k3
go
create table k4 (a int references nosuch(a), index k4i (nosuch))
go
create table k4 (a int constraint k4f references nosuch(a), index k4i (a), index k4i (a))
go
-- ## index-definitions 64 a key recreated on a partition scheme
create partition function pf (int) as range right for values (10, 20)
go
create partition scheme ps as partition pf all to ([primary])
go
create table k1 (a int not null constraint k1p primary key, b int not null constraint k1u unique nonclustered, c int); insert k1 values (1, 1, 1), (15, 2, 1), (25, 3, 1)
go
create unique clustered index k1p on k1(a) with (drop_existing = on) on ps(a)
go
create unique index k1u on k1(b) with (drop_existing = on) on ps(a)
go
create unique clustered index k1p on k1(a) with (drop_existing = on)
go
select i.name, p.partition_number, p.rows from sys.partitions p join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('k1') order by 1, 2
go
create unique clustered index k1p on k1(a) with (drop_existing = on) on [primary]
go
select i.name, p.partition_number, p.rows from sys.partitions p join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('k1') order by 1, 2
go
create table k2 (a int not null constraint k2p primary key nonclustered, b int, c int); insert k2 values (1, 1, 1), (15, 2, 1), (25, 3, 1); create index k2i on k2(b)
go
begin tran; create unique clustered index k2p on k2(a) with (drop_existing = on) on ps(a); select name, index_id, type_desc from sys.indexes where object_id = object_id('k2') order by index_id; rollback
go
select name, index_id, type_desc from sys.indexes where object_id = object_id('k2') order by index_id
go
create unique clustered index k2p on k2(a) with (drop_existing = on, fillfactor = 80) on ps(a)
go
select i.name, i.index_id, type_desc, is_primary_key, fill_factor, p.partition_number, p.rows from sys.partitions p join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('k2') order by 1, 2, 6
go
select name, type, unique_index_id from sys.key_constraints where parent_object_id = object_id('k2')
go
insert k2 values (15, 0, 0)
go
insert k2 values (16, 0, 0); select * from k2
go
alter table k2 drop constraint k2p
go
select name, index_id, type_desc from sys.indexes where object_id = object_id('k2') order by index_id
go
create table k3 (a int not null constraint k3p primary key nonclustered, b int); create clustered index k3c on k3(b)
go
create unique clustered index k3p on k3(a) with (drop_existing = on)
go
create table k4 (a int not null constraint k4p primary key nonclustered, b int not null constraint k4u unique clustered)
go
create unique clustered index k4p on k4(a) with (drop_existing = on)
go
create table k5 (a int not null constraint k5p primary key nonclustered, b int); insert k5 values (1, 1)
go
alter index k5p on k5 disable
go
create unique index k5p on k5(a) with (drop_existing = on)
go
select name, is_disabled from sys.indexes where object_id = object_id('k5') order by 1
go
create table k6 (a int not null constraint k6p primary key nonclustered, b int); insert k6 values (1, 1), (11, 1)
go
create unique clustered index k6p on k6(a) with (drop_existing = on, data_compression = page on partitions (2)) on ps(a)
go
select i.name, p.partition_number, p.data_compression_desc, p.rows from sys.partitions p join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('k6') order by 1, 2
go
create unique clustered index k6p on k6(a) with (drop_existing = on, data_compression = page on partitions (2)) on [primary]
go
create unique clustered index k6p on k6(a desc) with (drop_existing = on) on [primary]
go
select stats_id, name, rows from sys.stats s cross apply sys.dm_db_stats_properties(s.object_id, s.stats_id) where s.object_id = object_id('k6')
go
