-- ## object-properties 1 op_t
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('t'), 'IsTable') [IsTable], objectproperty(object_id('t'), 'IsView') [IsView], objectproperty(object_id('t'), 'IsProcedure') [IsProcedure], objectproperty(object_id('t'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('t'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('t'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('t'), 'IsTrigger') [IsTrigger], objectproperty(object_id('t'), 'IsUserTable') [IsUserTable], objectproperty(object_id('t'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('t'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('t'), 'IsIndexed') [IsIndexed], objectproperty(object_id('t'), 'IsIndexable') [IsIndexable], objectproperty(object_id('t'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('t'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('t'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('t'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('t'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('t'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('t'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('t'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('t'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('t'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('t'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('t'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('t'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('t'), 'OwnerId') [OwnerId], objectproperty(object_id('t'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('t'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('t'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('t'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('t'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('t'), 'TableIsFake') [TableIsFake], objectproperty(object_id('t'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('t'), 'IsQueue') [IsQueue]
go

-- ## object-properties 2 ope_t
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('t'), 'BaseType') bt, objectpropertyex(object_id('t'), 'IsTable') it, objectpropertyex(object_id('t'), 'Cardinality') ca, objectpropertyex(object_id('t'), 'SystemDataAccess') sda, objectpropertyex(object_id('t'), 'UserDataAccess') uda, objectpropertyex(object_id('t'), 'IsPrecise') ip
go

-- ## object-properties 3 op_vw
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('vw'), 'IsTable') [IsTable], objectproperty(object_id('vw'), 'IsView') [IsView], objectproperty(object_id('vw'), 'IsProcedure') [IsProcedure], objectproperty(object_id('vw'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('vw'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('vw'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('vw'), 'IsTrigger') [IsTrigger], objectproperty(object_id('vw'), 'IsUserTable') [IsUserTable], objectproperty(object_id('vw'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('vw'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('vw'), 'IsIndexed') [IsIndexed], objectproperty(object_id('vw'), 'IsIndexable') [IsIndexable], objectproperty(object_id('vw'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('vw'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('vw'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('vw'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('vw'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('vw'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('vw'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('vw'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('vw'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('vw'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('vw'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('vw'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('vw'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('vw'), 'OwnerId') [OwnerId], objectproperty(object_id('vw'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('vw'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('vw'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('vw'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('vw'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('vw'), 'TableIsFake') [TableIsFake], objectproperty(object_id('vw'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('vw'), 'IsQueue') [IsQueue]
go

-- ## object-properties 4 ope_vw
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('vw'), 'BaseType') bt, objectpropertyex(object_id('vw'), 'IsTable') it, objectpropertyex(object_id('vw'), 'Cardinality') ca, objectpropertyex(object_id('vw'), 'SystemDataAccess') sda, objectpropertyex(object_id('vw'), 'UserDataAccess') uda, objectpropertyex(object_id('vw'), 'IsPrecise') ip
go

-- ## object-properties 5 op_p
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('p'), 'IsTable') [IsTable], objectproperty(object_id('p'), 'IsView') [IsView], objectproperty(object_id('p'), 'IsProcedure') [IsProcedure], objectproperty(object_id('p'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('p'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('p'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('p'), 'IsTrigger') [IsTrigger], objectproperty(object_id('p'), 'IsUserTable') [IsUserTable], objectproperty(object_id('p'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('p'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('p'), 'IsIndexed') [IsIndexed], objectproperty(object_id('p'), 'IsIndexable') [IsIndexable], objectproperty(object_id('p'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('p'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('p'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('p'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('p'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('p'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('p'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('p'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('p'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('p'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('p'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('p'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('p'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('p'), 'OwnerId') [OwnerId], objectproperty(object_id('p'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('p'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('p'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('p'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('p'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('p'), 'TableIsFake') [TableIsFake], objectproperty(object_id('p'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('p'), 'IsQueue') [IsQueue]
go

-- ## object-properties 6 ope_p
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('p'), 'BaseType') bt, objectpropertyex(object_id('p'), 'IsTable') it, objectpropertyex(object_id('p'), 'Cardinality') ca, objectpropertyex(object_id('p'), 'SystemDataAccess') sda, objectpropertyex(object_id('p'), 'UserDataAccess') uda, objectpropertyex(object_id('p'), 'IsPrecise') ip
go

-- ## object-properties 7 op_f
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('f'), 'IsTable') [IsTable], objectproperty(object_id('f'), 'IsView') [IsView], objectproperty(object_id('f'), 'IsProcedure') [IsProcedure], objectproperty(object_id('f'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('f'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('f'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('f'), 'IsTrigger') [IsTrigger], objectproperty(object_id('f'), 'IsUserTable') [IsUserTable], objectproperty(object_id('f'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('f'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('f'), 'IsIndexed') [IsIndexed], objectproperty(object_id('f'), 'IsIndexable') [IsIndexable], objectproperty(object_id('f'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('f'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('f'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('f'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('f'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('f'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('f'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('f'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('f'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('f'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('f'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('f'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('f'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('f'), 'OwnerId') [OwnerId], objectproperty(object_id('f'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('f'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('f'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('f'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('f'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('f'), 'TableIsFake') [TableIsFake], objectproperty(object_id('f'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('f'), 'IsQueue') [IsQueue]
go

-- ## object-properties 8 ope_f
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('f'), 'BaseType') bt, objectpropertyex(object_id('f'), 'IsTable') it, objectpropertyex(object_id('f'), 'Cardinality') ca, objectpropertyex(object_id('f'), 'SystemDataAccess') sda, objectpropertyex(object_id('f'), 'UserDataAccess') uda, objectpropertyex(object_id('f'), 'IsPrecise') ip
go

-- ## object-properties 9 op_itvf
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('itvf'), 'IsTable') [IsTable], objectproperty(object_id('itvf'), 'IsView') [IsView], objectproperty(object_id('itvf'), 'IsProcedure') [IsProcedure], objectproperty(object_id('itvf'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('itvf'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('itvf'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('itvf'), 'IsTrigger') [IsTrigger], objectproperty(object_id('itvf'), 'IsUserTable') [IsUserTable], objectproperty(object_id('itvf'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('itvf'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('itvf'), 'IsIndexed') [IsIndexed], objectproperty(object_id('itvf'), 'IsIndexable') [IsIndexable], objectproperty(object_id('itvf'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('itvf'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('itvf'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('itvf'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('itvf'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('itvf'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('itvf'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('itvf'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('itvf'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('itvf'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('itvf'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('itvf'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('itvf'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('itvf'), 'OwnerId') [OwnerId], objectproperty(object_id('itvf'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('itvf'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('itvf'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('itvf'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('itvf'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('itvf'), 'TableIsFake') [TableIsFake], objectproperty(object_id('itvf'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('itvf'), 'IsQueue') [IsQueue]
go

-- ## object-properties 10 ope_itvf
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('itvf'), 'BaseType') bt, objectpropertyex(object_id('itvf'), 'IsTable') it, objectpropertyex(object_id('itvf'), 'Cardinality') ca, objectpropertyex(object_id('itvf'), 'SystemDataAccess') sda, objectpropertyex(object_id('itvf'), 'UserDataAccess') uda, objectpropertyex(object_id('itvf'), 'IsPrecise') ip
go

-- ## object-properties 11 op_mtvf
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('mtvf'), 'IsTable') [IsTable], objectproperty(object_id('mtvf'), 'IsView') [IsView], objectproperty(object_id('mtvf'), 'IsProcedure') [IsProcedure], objectproperty(object_id('mtvf'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('mtvf'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('mtvf'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('mtvf'), 'IsTrigger') [IsTrigger], objectproperty(object_id('mtvf'), 'IsUserTable') [IsUserTable], objectproperty(object_id('mtvf'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('mtvf'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('mtvf'), 'IsIndexed') [IsIndexed], objectproperty(object_id('mtvf'), 'IsIndexable') [IsIndexable], objectproperty(object_id('mtvf'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('mtvf'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('mtvf'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('mtvf'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('mtvf'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('mtvf'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('mtvf'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('mtvf'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('mtvf'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('mtvf'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('mtvf'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('mtvf'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('mtvf'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('mtvf'), 'OwnerId') [OwnerId], objectproperty(object_id('mtvf'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('mtvf'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('mtvf'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('mtvf'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('mtvf'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('mtvf'), 'TableIsFake') [TableIsFake], objectproperty(object_id('mtvf'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('mtvf'), 'IsQueue') [IsQueue]
go

-- ## object-properties 12 ope_mtvf
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('mtvf'), 'BaseType') bt, objectpropertyex(object_id('mtvf'), 'IsTable') it, objectpropertyex(object_id('mtvf'), 'Cardinality') ca, objectpropertyex(object_id('mtvf'), 'SystemDataAccess') sda, objectpropertyex(object_id('mtvf'), 'UserDataAccess') uda, objectpropertyex(object_id('mtvf'), 'IsPrecise') ip
go

-- ## object-properties 13 op_tr
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('tr'), 'IsTable') [IsTable], objectproperty(object_id('tr'), 'IsView') [IsView], objectproperty(object_id('tr'), 'IsProcedure') [IsProcedure], objectproperty(object_id('tr'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('tr'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('tr'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('tr'), 'IsTrigger') [IsTrigger], objectproperty(object_id('tr'), 'IsUserTable') [IsUserTable], objectproperty(object_id('tr'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('tr'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('tr'), 'IsIndexed') [IsIndexed], objectproperty(object_id('tr'), 'IsIndexable') [IsIndexable], objectproperty(object_id('tr'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('tr'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('tr'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('tr'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('tr'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('tr'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('tr'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('tr'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('tr'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('tr'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('tr'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('tr'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('tr'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('tr'), 'OwnerId') [OwnerId], objectproperty(object_id('tr'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('tr'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('tr'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('tr'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('tr'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('tr'), 'TableIsFake') [TableIsFake], objectproperty(object_id('tr'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('tr'), 'IsQueue') [IsQueue]
go

-- ## object-properties 14 ope_tr
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('tr'), 'BaseType') bt, objectpropertyex(object_id('tr'), 'IsTable') it, objectpropertyex(object_id('tr'), 'Cardinality') ca, objectpropertyex(object_id('tr'), 'SystemDataAccess') sda, objectpropertyex(object_id('tr'), 'UserDataAccess') uda, objectpropertyex(object_id('tr'), 'IsPrecise') ip
go

-- ## object-properties 15 op_syn
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('syn'), 'IsTable') [IsTable], objectproperty(object_id('syn'), 'IsView') [IsView], objectproperty(object_id('syn'), 'IsProcedure') [IsProcedure], objectproperty(object_id('syn'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('syn'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('syn'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('syn'), 'IsTrigger') [IsTrigger], objectproperty(object_id('syn'), 'IsUserTable') [IsUserTable], objectproperty(object_id('syn'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('syn'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('syn'), 'IsIndexed') [IsIndexed], objectproperty(object_id('syn'), 'IsIndexable') [IsIndexable], objectproperty(object_id('syn'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('syn'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('syn'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('syn'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('syn'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('syn'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('syn'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('syn'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('syn'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('syn'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('syn'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('syn'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('syn'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('syn'), 'OwnerId') [OwnerId], objectproperty(object_id('syn'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('syn'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('syn'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('syn'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('syn'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('syn'), 'TableIsFake') [TableIsFake], objectproperty(object_id('syn'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('syn'), 'IsQueue') [IsQueue]
go

-- ## object-properties 16 ope_syn
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('syn'), 'BaseType') bt, objectpropertyex(object_id('syn'), 'IsTable') it, objectpropertyex(object_id('syn'), 'Cardinality') ca, objectpropertyex(object_id('syn'), 'SystemDataAccess') sda, objectpropertyex(object_id('syn'), 'UserDataAccess') uda, objectpropertyex(object_id('syn'), 'IsPrecise') ip
go

-- ## object-properties 17 op_sq
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('sq'), 'IsTable') [IsTable], objectproperty(object_id('sq'), 'IsView') [IsView], objectproperty(object_id('sq'), 'IsProcedure') [IsProcedure], objectproperty(object_id('sq'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('sq'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('sq'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('sq'), 'IsTrigger') [IsTrigger], objectproperty(object_id('sq'), 'IsUserTable') [IsUserTable], objectproperty(object_id('sq'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('sq'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('sq'), 'IsIndexed') [IsIndexed], objectproperty(object_id('sq'), 'IsIndexable') [IsIndexable], objectproperty(object_id('sq'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('sq'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('sq'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('sq'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('sq'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('sq'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('sq'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('sq'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('sq'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('sq'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('sq'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('sq'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('sq'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('sq'), 'OwnerId') [OwnerId], objectproperty(object_id('sq'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('sq'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('sq'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('sq'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('sq'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('sq'), 'TableIsFake') [TableIsFake], objectproperty(object_id('sq'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('sq'), 'IsQueue') [IsQueue]
go

-- ## object-properties 18 ope_sq
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('sq'), 'BaseType') bt, objectpropertyex(object_id('sq'), 'IsTable') it, objectpropertyex(object_id('sq'), 'Cardinality') ca, objectpropertyex(object_id('sq'), 'SystemDataAccess') sda, objectpropertyex(object_id('sq'), 'UserDataAccess') uda, objectpropertyex(object_id('sq'), 'IsPrecise') ip
go

-- ## object-properties 19 op_nope
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectproperty(object_id('nope'), 'IsTable') [IsTable], objectproperty(object_id('nope'), 'IsView') [IsView], objectproperty(object_id('nope'), 'IsProcedure') [IsProcedure], objectproperty(object_id('nope'), 'IsScalarFunction') [IsScalarFunction], objectproperty(object_id('nope'), 'IsInlineFunction') [IsInlineFunction], objectproperty(object_id('nope'), 'IsTableFunction') [IsTableFunction], objectproperty(object_id('nope'), 'IsTrigger') [IsTrigger], objectproperty(object_id('nope'), 'IsUserTable') [IsUserTable], objectproperty(object_id('nope'), 'IsSchemaBound') [IsSchemaBound], objectproperty(object_id('nope'), 'IsDeterministic') [IsDeterministic], objectproperty(object_id('nope'), 'IsIndexed') [IsIndexed], objectproperty(object_id('nope'), 'IsIndexable') [IsIndexable], objectproperty(object_id('nope'), 'TableHasIdentity') [TableHasIdentity], objectproperty(object_id('nope'), 'TableHasPrimaryKey') [TableHasPrimaryKey], objectproperty(object_id('nope'), 'TableHasClustIndex') [TableHasClustIndex], objectproperty(object_id('nope'), 'TableHasNonclustIndex') [TableHasNonclustIndex], objectproperty(object_id('nope'), 'TableHasDefaultCnst') [TableHasDefaultCnst], objectproperty(object_id('nope'), 'TableHasCheckCnst') [TableHasCheckCnst], objectproperty(object_id('nope'), 'TableHasRowGuidCol') [TableHasRowGuidCol], objectproperty(object_id('nope'), 'TableHasTimestamp') [TableHasTimestamp], objectproperty(object_id('nope'), 'TableHasActiveFulltextIndex') [TableHasActiveFulltextIndex], objectproperty(object_id('nope'), 'HasAfterTrigger') [HasAfterTrigger], objectproperty(object_id('nope'), 'HasInsertTrigger') [HasInsertTrigger], objectproperty(object_id('nope'), 'ExecIsAfterTrigger') [ExecIsAfterTrigger], objectproperty(object_id('nope'), 'ExecIsInsertTrigger') [ExecIsInsertTrigger], objectproperty(object_id('nope'), 'OwnerId') [OwnerId], objectproperty(object_id('nope'), 'IsMSShipped') [IsMSShipped], objectproperty(object_id('nope'), 'IsAnsiNullsOn') [IsAnsiNullsOn], objectproperty(object_id('nope'), 'IsQuotedIdentOn') [IsQuotedIdentOn], objectproperty(object_id('nope'), 'IsSystemTable') [IsSystemTable], objectproperty(object_id('nope'), 'IsEncrypted') [IsEncrypted], objectproperty(object_id('nope'), 'TableIsFake') [TableIsFake], objectproperty(object_id('nope'), 'IsPrimaryKey') [IsPrimaryKey], objectproperty(object_id('nope'), 'IsQueue') [IsQueue]
go

-- ## object-properties 20 ope_nope
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select objectpropertyex(object_id('nope'), 'BaseType') bt, objectpropertyex(object_id('nope'), 'IsTable') it, objectpropertyex(object_id('nope'), 'Cardinality') ca, objectpropertyex(object_id('nope'), 'SystemDataAccess') sda, objectpropertyex(object_id('nope'), 'UserDataAccess') uda, objectpropertyex(object_id('nope'), 'IsPrecise') ip
go

-- ## object-properties 21 cp_id
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 'id', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 'id', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 'id', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 'id', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 'id', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 'id', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 'id', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 'id', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 'id', 'Precision') [Precision], columnproperty(object_id('t'), 'id', 'Scale') [Scale], columnproperty(object_id('t'), 'id', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 'id', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 'id', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 'id', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 'id', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 'id', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 22 cp_v
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 'v', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 'v', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 'v', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 'v', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 'v', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 'v', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 'v', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 'v', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 'v', 'Precision') [Precision], columnproperty(object_id('t'), 'v', 'Scale') [Scale], columnproperty(object_id('t'), 'v', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 'v', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 'v', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 'v', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 'v', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 'v', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 23 cp_c
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 'c', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 'c', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 'c', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 'c', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 'c', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 'c', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 'c', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 'c', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 'c', 'Precision') [Precision], columnproperty(object_id('t'), 'c', 'Scale') [Scale], columnproperty(object_id('t'), 'c', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 'c', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 'c', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 'c', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 'c', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 'c', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 24 cp_s
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 's', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 's', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 's', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 's', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 's', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 's', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 's', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 's', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 's', 'Precision') [Precision], columnproperty(object_id('t'), 's', 'Scale') [Scale], columnproperty(object_id('t'), 's', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 's', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 's', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 's', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 's', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 's', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 25 cp_rg
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 'rg', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 'rg', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 'rg', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 'rg', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 'rg', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 'rg', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 'rg', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 'rg', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 'rg', 'Precision') [Precision], columnproperty(object_id('t'), 'rg', 'Scale') [Scale], columnproperty(object_id('t'), 'rg', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 'rg', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 'rg', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 'rg', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 'rg', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 'rg', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 26 cp_rv
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 'rv', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 'rv', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 'rv', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 'rv', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 'rv', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 'rv', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 'rv', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 'rv', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 'rv', 'Precision') [Precision], columnproperty(object_id('t'), 'rv', 'Scale') [Scale], columnproperty(object_id('t'), 'rv', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 'rv', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 'rv', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 'rv', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 'rv', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 'rv', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 27 cp_nope
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select columnproperty(object_id('t'), 'nope', 'AllowsNull') [AllowsNull], columnproperty(object_id('t'), 'nope', 'ColumnId') [ColumnId], columnproperty(object_id('t'), 'nope', 'IsComputed') [IsComputed], columnproperty(object_id('t'), 'nope', 'IsDeterministic') [IsDeterministic], columnproperty(object_id('t'), 'nope', 'IsIdentity') [IsIdentity], columnproperty(object_id('t'), 'nope', 'IsIdRowGuidCol') [IsIdRowGuidCol], columnproperty(object_id('t'), 'nope', 'IsPrecise') [IsPrecise], columnproperty(object_id('t'), 'nope', 'IsRowGuidCol') [IsRowGuidCol], columnproperty(object_id('t'), 'nope', 'Precision') [Precision], columnproperty(object_id('t'), 'nope', 'Scale') [Scale], columnproperty(object_id('t'), 'nope', 'UsesAnsiTrim') [UsesAnsiTrim], columnproperty(object_id('t'), 'nope', 'IsSystemVerified') [IsSystemVerified], columnproperty(object_id('t'), 'nope', 'IsIndexable') [IsIndexable], columnproperty(object_id('t'), 'nope', 'IsFulltextIndexed') [IsFulltextIndexed], columnproperty(object_id('t'), 'nope', 'IsXmlIndexable') [IsXmlIndexable], columnproperty(object_id('t'), 'nope', 'SystemDataAccess') [SystemDataAccess]
go

-- ## object-properties 28 ip_ix
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select indexproperty(object_id('t'), 'ix', 'IsClustered') a, indexproperty(object_id('t'), 'ix', 'IsUnique') b, indexproperty(object_id('t'), 'ix', 'IndexDepth') c, indexproperty(object_id('t'), 'ix', 'IndexFillFactor') d, indexproperty(object_id('t'), 'ix', 'IsPadIndex') e, indexproperty(object_id('t'), 'ix', 'IsStatistics') f, indexproperty(object_id('t'), 'ix', 'IsAutoStatistics') g, indexproperty(object_id('t'), 'ix', 'IsDisabled') h, indexproperty(object_id('t'), 'ix', 'IsHypothetical') i, indexproperty(object_id('t'), 'ix', 'IsRowLockDisallowed') j
go

-- ## object-properties 29 ip_cx
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select indexproperty(object_id('vw'), 'cx', 'IsClustered') a, indexproperty(object_id('vw'), 'cx', 'IsUnique') b, indexproperty(object_id('vw'), 'cx', 'IndexDepth') c, indexproperty(object_id('vw'), 'cx', 'IndexFillFactor') d, indexproperty(object_id('vw'), 'cx', 'IsPadIndex') e, indexproperty(object_id('vw'), 'cx', 'IsStatistics') f, indexproperty(object_id('vw'), 'cx', 'IsAutoStatistics') g, indexproperty(object_id('vw'), 'cx', 'IsDisabled') h, indexproperty(object_id('vw'), 'cx', 'IsHypothetical') i, indexproperty(object_id('vw'), 'cx', 'IsRowLockDisallowed') j
go

-- ## object-properties 30 ip_nope
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select indexproperty(object_id('t'), 'nope', 'IsClustered') a, indexproperty(object_id('t'), 'nope', 'IsUnique') b, indexproperty(object_id('t'), 'nope', 'IndexDepth') c, indexproperty(object_id('t'), 'nope', 'IndexFillFactor') d, indexproperty(object_id('t'), 'nope', 'IsPadIndex') e, indexproperty(object_id('t'), 'nope', 'IsStatistics') f, indexproperty(object_id('t'), 'nope', 'IsAutoStatistics') g, indexproperty(object_id('t'), 'nope', 'IsDisabled') h, indexproperty(object_id('t'), 'nope', 'IsHypothetical') i, indexproperty(object_id('t'), 'nope', 'IsRowLockDisallowed') j
go

-- ## object-properties 31 tp_int
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select typeproperty('int', 'Precision') a, typeproperty('int', 'Scale') b, typeproperty('int', 'AllowsNull') c, typeproperty('int', 'UsesAnsiTrim') d, typeproperty('int', 'OwnerId') e, typeproperty('int', 'IsTableType') f
go

-- ## object-properties 32 tp_tt
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select typeproperty('tt', 'Precision') a, typeproperty('tt', 'Scale') b, typeproperty('tt', 'AllowsNull') c, typeproperty('tt', 'UsesAnsiTrim') d, typeproperty('tt', 'OwnerId') e, typeproperty('tt', 'IsTableType') f
go

-- ## object-properties 33 tp_varchar
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select typeproperty('varchar', 'Precision') a, typeproperty('varchar', 'Scale') b, typeproperty('varchar', 'AllowsNull') c, typeproperty('varchar', 'UsesAnsiTrim') d, typeproperty('varchar', 'OwnerId') e, typeproperty('varchar', 'IsTableType') f
go

-- ## object-properties 34 tp_nope
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select typeproperty('nope', 'Precision') a, typeproperty('nope', 'Scale') b, typeproperty('nope', 'AllowsNull') c, typeproperty('nope', 'UsesAnsiTrim') d, typeproperty('nope', 'OwnerId') e, typeproperty('nope', 'IsTableType') f
go

-- ## object-properties 35 tp_sysname
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select typeproperty('sysname', 'Precision') a, typeproperty('sysname', 'Scale') b, typeproperty('sysname', 'AllowsNull') c, typeproperty('sysname', 'UsesAnsiTrim') d, typeproperty('sysname', 'OwnerId') e, typeproperty('sysname', 'IsTableType') f
go

-- ## object-properties 36 tp_decimal
create table t (id int identity primary key, v int not null default 3 check (v > 0), c as v * 2 persisted, s varchar(10) null, rg uniqueidentifier rowguidcol default newid(), rv rowversion)
go
create index ix on t (s) include (v)
go
create view vw with schemabinding as select id, v from dbo.t
go
create unique clustered index cx on vw (id)
go
create proc p as select 1
go
create function f() returns int with schemabinding as begin return 1 end
go
create function itvf() returns table as return select 1 a
go
create function mtvf() returns @r table (a int) as begin insert @r values (1); return; end
go
create trigger tr on t after insert as select 1
go
create type tt as table (a int)
go
create synonym syn for t
go
create sequence sq
go
select typeproperty('decimal', 'Precision') a, typeproperty('decimal', 'Scale') b, typeproperty('decimal', 'AllowsNull') c, typeproperty('decimal', 'UsesAnsiTrim') d, typeproperty('decimal', 'OwnerId') e, typeproperty('decimal', 'IsTableType') f
go
