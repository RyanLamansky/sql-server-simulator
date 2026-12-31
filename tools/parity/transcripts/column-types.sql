-- ## column-types 1 t00
create table t (c bit null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 2 t01
create table t (c tinyint null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 3 t02
create table t (c smallint null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 4 t03
create table t (c int null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 5 t04
create table t (c bigint null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 6 t05
create table t (c decimal(7,3) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 7 t06
create table t (c numeric(38,0) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 8 t07
create table t (c money null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 9 t08
create table t (c smallmoney null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 10 t09
create table t (c real null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 11 t10
create table t (c float(24) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 12 t11
create table t (c float(53) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 13 t12
create table t (c float null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 14 t13
create table t (c date null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 15 t14
create table t (c time(3) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 16 t15
create table t (c time null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 17 t16
create table t (c datetime null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 18 t17
create table t (c datetime2(1) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 19 t18
create table t (c datetimeoffset(5) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 20 t19
create table t (c smalldatetime null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 21 t20
create table t (c char(10) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 22 t21
create table t (c varchar(max) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 23 t22
create table t (c varchar(30) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 24 t23
create table t (c nchar(4) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 25 t24
create table t (c nvarchar(4000) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 26 t25
create table t (c nvarchar(max) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 27 t26
create table t (c binary(5) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 28 t27
create table t (c varbinary(max) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 29 t28
create table t (c text null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 30 t29
create table t (c ntext null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 31 t30
create table t (c image null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 32 t31
create table t (c uniqueidentifier null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 33 t32
create table t (c xml null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 34 t33
create table t (c sql_variant null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 35 t34
create table t (c rowversion null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 36 t35
create table t (c hierarchyid null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 37 t36
create table t (c geography null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 38 t37
create table t (c geometry null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 39 t38
create table t (c sysname null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 40 t39
create table t (c json null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go

-- ## column-types 41 t40
create table t (c vector(3) null, k int not null)
go
select c.name, type_name(c.system_type_id) st, type_name(c.user_type_id) ut, c.max_length, c.precision, c.scale, c.collation_name, c.is_nullable from sys.columns c where c.object_id = object_id('t') order by c.column_id; select column_name, data_type, character_maximum_length, character_octet_length, numeric_precision, numeric_precision_radix, numeric_scale, datetime_precision, character_set_name, collation_name, is_nullable from information_schema.columns where table_name = 't' order by ordinal_position; select columnproperty(object_id('t'), 'c', 'Precision') p, columnproperty(object_id('t'), 'c', 'Scale') s, col_length('t', 'c') l, typeproperty(type_name(system_type_id), 'Precision') tp from sys.columns where object_id = object_id('t') and name = 'c'; exec sp_columns t;
go
