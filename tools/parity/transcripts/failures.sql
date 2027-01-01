-- ## failures 1 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
create table nosuch.x (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create table dbo.t (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create table dbo.ty (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create table dbo.x.y.z (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create table sys.x (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create table #q.x (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view nosuch.x as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view dbo.t as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view dbo.ty as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view dbo.x.y.z as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view sys.x as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view #q.x as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure nosuch.x as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure dbo.t as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure dbo.ty as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure dbo.x.y.z as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure sys.x as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure #q.x as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function nosuch.x () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function dbo.t () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function dbo.ty () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function dbo.x.y.z () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function sys.x () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function #q.x () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function nosuch.x () returns table as return select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function dbo.t () returns table as return select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function dbo.ty () returns table as return select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function dbo.x.y.z () returns table as return select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function sys.x () returns table as return select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function #q.x () returns table as return select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create sequence nosuch.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create sequence dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create sequence dbo.ty
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create sequence dbo.x.y.z
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create sequence sys.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create sequence #q.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type nosuch.x from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type dbo.t from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type dbo.ty from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type dbo.x.y.z from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 2 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
create type sys.x from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type #q.x from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type nosuch.x as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type dbo.t as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type dbo.ty as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type dbo.x.y.z as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type sys.x as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type #q.x as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym nosuch.x for dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym dbo.t for dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym dbo.ty for dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym dbo.x.y.z for dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym sys.x for dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym #q.x for dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create rule nosuch.x as @a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create rule dbo.t as @a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create rule dbo.ty as @a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create rule dbo.x.y.z as @a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create rule sys.x as @a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create rule #q.x as @a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create default nosuch.x as 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create default dbo.t as 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create default dbo.ty as 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create default dbo.x.y.z as 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create default sys.x as 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create default #q.x as 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create queue nosuch.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create queue dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create queue dbo.ty
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create queue dbo.x.y.z
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create queue sys.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create queue #q.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml schema collection nosuch.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml schema collection dbo.t as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml schema collection dbo.ty as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml schema collection dbo.x.y.z as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml schema collection sys.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml schema collection #q.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop table nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop table dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 3 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
drop table t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop table dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop view nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop view dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop view t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop view dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop procedure nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop procedure dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop procedure t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop procedure dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop function nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop function dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop function t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop function dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop sequence nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop sequence dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop sequence t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop sequence dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop type nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop type dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop type t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop type dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop synonym nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop synonym dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop synonym t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop synonym dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop rule nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop rule dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop rule t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop rule dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop default nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop default dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop default t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop default dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop queue nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop queue dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop queue t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop queue dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop xml schema collection nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop xml schema collection dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 4 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
drop xml schema collection t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop xml schema collection dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop trigger nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop trigger dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop trigger t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop trigger dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop schema nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop schema dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop schema t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop schema dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop aggregate nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop aggregate dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop aggregate t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop aggregate dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop assembly nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop assembly dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop assembly t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop assembly dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition function nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition function dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition function t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition function dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition scheme nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition scheme dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition scheme t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop partition scheme dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop message type nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop message type dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop message type t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop message type dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop contract nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop contract dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop contract t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop contract dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop service nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop service dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop service t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop service dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext catalog nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext catalog dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 5 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext catalog t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext catalog dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext stoplist nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext stoplist dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext stoplist t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop fulltext stoplist dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop external table nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop external table dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop external table t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop external table dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop statistics nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop statistics dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop statistics t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop statistics dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index dbo.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table nosuch add a int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add a int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t drop column zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t drop constraint zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t alter column zz int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint pk primary key (a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint ck check (zz > 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint ck check (a > 100)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint fk foreign key (a) references nosuch (a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint fk foreign key (a) references t (b)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint df default 1 for zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint uq unique (zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add constraint uq unique (b)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add z int not null
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t alter column b nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t alter column s int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t alter column b int not null
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t nocheck constraint zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t enable trigger zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t rebuild with (data_compression = zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t set (lock_escalation = zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t switch to nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 6 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
alter table t add z as zz + 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table v1 add z int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t drop column a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add c xml(nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add c int identity, d int identity
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add b int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add c varchar(9000)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter table t add c int default zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on nosuch (a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index ix on t (b)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (a, a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (lob)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create unique index i on t (b)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create clustered index i on t (b) include (s)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (b) where zz = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (b) where a + 1 = 2
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (b) with (fillfactor = 200)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create index i on t (b) on nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter index zz on t rebuild
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter index ix on nosuch rebuild
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter index all on nosuch rebuild
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter index ix on t rebuild partition = 3
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index zz on t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index ix on nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop index t.zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create statistics st on t (zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create statistics st on nosuch (a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update statistics nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update statistics t zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop statistics t.zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create columnstore index i on t (lob)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create primary xml index xi on t (s)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create primary xml index xi on t (zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create primary xml index xi on t (x)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create xml index xi on t (x) using xml index zz for path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create fulltext index on t (s) key index zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter view nosuch as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter view dbo.t as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter procedure nosuch as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 7 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
alter procedure v1 as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter function nosuch () returns int as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter trigger nosuch on t after insert as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create trigger tr on nosuch after insert as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create trigger tr on v1 after insert as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create trigger t on t after insert as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 as select a from nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 as select zz from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 as select a from t order by a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 as select a into q from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 as select a + 1 from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 as select a, a from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v1 as select 1 a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure p as select zz from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create procedure p @a nosuch as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function f () returns nosuch as begin return 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function f () returns int as begin return zz end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function f () returns int as begin select 1 end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function f () returns int as begin declare @a int end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function f () returns table as return select zz from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create function f () returns int with schemabinding as begin return (select max(a) from t) end
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 with schemabinding as select a from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create view v2 with schemabinding as select * from dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter sequence nosuch restart
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter sequence sq increment by 0
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter sequence sq restart with 500
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select next value for nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select next value for t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter schema dbo transfer nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter schema nosuch transfer t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter schema s2 transfer dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create schema dbo
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create schema s2
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop schema dbo
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type ty from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type ty2 from nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create type ty2 as table (a nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
drop type ty
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create synonym sy for t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
truncate table nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 8 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
truncate table v1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
truncate table t with (partitions (1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
enable trigger zz on t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
disable trigger all on nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create partition function pf (int) as range left for values (1, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create partition function pf (int) as range left for values ('x')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create partition function pf (xml) as range left for values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create partition scheme psx as partition nosuch all to ([primary])
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create partition scheme psx as partition pf1 to ([primary])
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create partition scheme psx as partition pf1 all to (nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter partition function pf1 () split range (10)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter partition function pf1 () merge range (99)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter partition function nosuch () merge range (99)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
alter partition scheme ps1 next used nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_rename 'nosuch', 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_rename 't.zz', 'x', 'column'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_rename 't', 'v1'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_rename 't.a', 'b', 'column'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec dbo.v1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec nosuch.p
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec pr @zz = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec pr
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec pr 1, 2, 3
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec pr 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql N'select zz from t'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql N'select @p'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql N'selec 1'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec ('select 1/0')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_help nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_helptext nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_columns
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_recompile nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_refreshview nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_bindrule zz, 't.a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_spaceused nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_helpindex nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_helpconstraint nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 9 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
exec sp_depends nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_settriggerorder nosuch, first, 'insert'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_tableoption nosuch, 'text in row', 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_tableoption t, nosuch, 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_getapplock 'a', nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_releaseapplock 'a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_describe_first_result_set N'select zz from t'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_set_session_context 'a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_xml_preparedocument
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_xml_removedocument 99
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql N'select @a', N'@a nosuch', 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql N'select @a', N'@a int'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_executesql N'select @a', N'@a int', 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_prepare
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_execute 99
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_cursorclose 99
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec sp_unprepare 99
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a) values (1, 2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (zz) values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a, a) values (1, 2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert nosuch values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a) values (null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a) values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a, b) values (1.5, 'x')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a, s) values (77, replicate('x', 500))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a) select 1/0
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a, c) values (78, '2020-13-45')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert v1 values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert idt (id) values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set identity_insert t on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set identity_insert nosuch on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set identity_insert idt on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a) values (99999999999)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert t (a) values (-5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert fk values (99)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
delete t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
delete nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
delete t where zz = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
delete t where s = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 10 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
delete v3
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set zz = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set a = null
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set a = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set comp = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set b = 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set a = 1/0
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set a = -1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set s = replicate('x', 500)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update idt set id = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
update t set a = (select a from t)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
merge t using (select 1 a union all select 1) s on 1 = 1 when matched then update set b = 1;
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
merge t using nosuch s on 1 = 1 when matched then delete;
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
merge t using (select 1 a) s on t.a = s.a when not matched then insert (zz) values (1);
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
merge t using (select 1 a) s on t.a = s.a when matched then delete when matched then delete;
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select 1/0
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select convert(int, 'x')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast(300 as tinyint)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('2020-13-45' as datetime)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as date)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as uniqueidentifier)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as money)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as float)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as decimal(5))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast(1000 as decimal(2))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('<a' as xml)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select cast('x' as hierarchyid)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select sqrt(-1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select log(0)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select power(10, 20)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select 2147483647 + 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select (select a from t union all select 2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select zz from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select nosuch(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select dbo.nosuch(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from t group by b
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select sum(a), b from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from t having a > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 11 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
select max(sum(a)) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t where sum(a) > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from t order by 5
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select distinct a from t order by b
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from t union select 1, 2
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select s + a from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t where s > 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t where x = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select top (-1) * from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select top (null) * from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @n int = -1; select top (@n) * from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @n int; select top (@n) * from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @n int = -1; select * from t order by a offset @n rows
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select substring('a', 1, -1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select left('a', -1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select replicate('a', -1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select stuff('a', 1, -1, 'b')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select dateadd(year, 99999, getdate())
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select datefromparts(2020, 13, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select datediff(ms, '1900', '2100')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select datepart(zz, getdate())
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select dateadd(day, 1, 'x')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select parse('x' as int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select convert(varchar, getdate(), 999)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select json_value('{', '$.a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select json_value('{}', 'strict $.a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select json_value('{}', 'zz')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select json_query('{"a":1}', 'strict $.a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select json_modify('{}', 'zz', 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from openjson('{')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from openjson('{}', 'strict $.a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from string_split('a', 'bb')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from string_split('a', null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from generate_series(1, 2, 0)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select choose(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select iif(1, 2, 3)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select isnull(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select coalesce(null, null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select nullif(null, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select concat(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 12 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
select checksum()
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select format(1, 'zz', 'nosuch')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select string_agg(a, ',') within group (order by zz) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select row_number() from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select row_number() over () from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select ntile(0) over (order by a) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select lag(a, -1) over (order by a) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select sum(a) over (order by a rows between 1 following and 1 preceding) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select percentile_cont(2) within group (order by a) over () from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t pivot (sum(a) for b in ([1])) p, t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
with c as (select 1 a union all select 'x' from c) select * from c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
with c as (select 1) select * from c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
with c (a, b) as (select 1) select * from c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
with c as (select 1 a) select * from c option (maxrecursion 99999)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t with (index(zz))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t with (nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t with (nolock, xlock)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t with (noexpand)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t option (nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t option (use hint ('nosuch'))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t for xml auto, nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select 1 for xml auto
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select 1, 2 for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select 1 for json auto
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t a join t a on 1 = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t, t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select q.a from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from t a, t b
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from (select 1) q
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from (select 1 a, 2 a) q
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select x.value('zz', 'int') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select x.value('(/a)[1]', 'nosuch') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select x.query('/a[') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select x.nodes('/a') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select x.zz() from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a.zz() from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select s collate nosuch from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t where s = n collate Latin1_General_BIN and s collate Latin1_General_CI_AI = n collate Latin1_General_BIN
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @a int; set @a = 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @a nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 13 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
declare @a int, @a int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set @zz = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @a tinyint = 300
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @a table (b int primary key); insert @a values (1), (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @a table (b int not null); insert @a values (null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare @a cursor; fetch @a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
open nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
fetch nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
close nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
deallocate nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare c cursor for select zz from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare c cursor for select a from nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare c cursor local for select 1; fetch c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare c cursor local for select 1; open c; open c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare c cursor local for select 1 a; open c; declare @a int; fetch c into @a, @a
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
declare c cursor local static for select a from t; open c; fetch c; delete t where current of c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
raiserror('x', 16, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
raiserror('x', 11, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
raiserror(99999, 16, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
raiserror('%z', 16, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
raiserror('x', 19, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
throw 50000, 'x', 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
throw 1, 'x', 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
throw
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
rollback tran nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
save tran
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
waitfor delay 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
waitfor time '99:99'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set datefirst 9
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set dateformat zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set language nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set transaction isolation level zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set lock_timeout 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set rowcount -1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set textsize -5
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
set nosuch on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
print 1/0
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
if zz = 1 select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
while 1/0 = 1 select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
if (select a from t) = 1 select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 14 everyday failures
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran
go
insert idt (a) values (7)
go
goto nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
break
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
return 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
begin try select 1/0 end try begin catch throw end catch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
checkpoint 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
dbcc nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
dbcc checkident (nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
dbcc checkident (t)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
dbcc show_statistics (t, zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
dbcc checktable (nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
get conversation group zz from nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
receive * from nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
send on conversation zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
begin conversation timer ('x') timeout = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
end conversation 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create message type mt validation = nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create contract c1 (nosuch sent by any)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
create service sv on queue nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from fn_listextendedproperty(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from sys.fn_helpcollations(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from dbo.nosuch(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t cross apply nosuch(a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select objectproperty(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from sys.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from information_schema.nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from nosuchdb.dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
insert nosuchdb.dbo.t values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from srv.db.dbo.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
exec srv.db.dbo.p
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select @@nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t tablesample (200 percent)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from t tablesample (-1 rows)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select a from t for system_time as of '2020'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select * from changetable(changes t, 0) c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
readtext t.s 1 2 3
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
writetext t.s 1 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert idt (a) values (7)
go
select textptr(s) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 15 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'create table nosuch.x (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create table dbo.t (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create table dbo.ty (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create table dbo.x.y.z (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create table sys.x (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create table #q.x (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view nosuch.x as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view dbo.t as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view dbo.ty as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view dbo.x.y.z as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view sys.x as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view #q.x as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure nosuch.x as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure dbo.t as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure dbo.ty as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure dbo.x.y.z as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure sys.x as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure #q.x as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function nosuch.x () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function dbo.t () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function dbo.ty () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function dbo.x.y.z () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function sys.x () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function #q.x () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function nosuch.x () returns table as return select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function dbo.t () returns table as return select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function dbo.ty () returns table as return select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function dbo.x.y.z () returns table as return select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function sys.x () returns table as return select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function #q.x () returns table as return select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create sequence nosuch.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create sequence dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create sequence dbo.ty') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create sequence dbo.x.y.z') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create sequence sys.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create sequence #q.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type nosuch.x from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type dbo.t from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type dbo.ty from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type dbo.x.y.z from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 16 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'create type sys.x from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type #q.x from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type nosuch.x as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type dbo.t as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type dbo.ty as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type dbo.x.y.z as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type sys.x as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type #q.x as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym nosuch.x for dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym dbo.t for dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym dbo.ty for dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym dbo.x.y.z for dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym sys.x for dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym #q.x for dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create rule nosuch.x as @a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create rule dbo.t as @a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create rule dbo.ty as @a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create rule dbo.x.y.z as @a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create rule sys.x as @a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create rule #q.x as @a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create default nosuch.x as 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create default dbo.t as 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create default dbo.ty as 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create default dbo.x.y.z as 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create default sys.x as 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create default #q.x as 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue nosuch.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue dbo.ty') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue dbo.x.y.z') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue sys.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue #q.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection nosuch.x as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection dbo.t as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection dbo.ty as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection dbo.x.y.z as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection sys.x as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection #q.x as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop table nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop table dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 17 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'drop table t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop table dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop view nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop view dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop view t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop view dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop procedure nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop procedure dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop procedure t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop procedure dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop function nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop function dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop function t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop function dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop sequence nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop sequence dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop sequence t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop sequence dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop type nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop type dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop type t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop type dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop synonym nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop synonym dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop synonym t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop synonym dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop rule nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop rule dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop rule t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop rule dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop default nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop default dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop default t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop default dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop queue nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop queue dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop queue t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop queue dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop xml schema collection nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop xml schema collection dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 18 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'drop xml schema collection t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop xml schema collection dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop trigger nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop trigger dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop trigger t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop trigger dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop schema nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop schema dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop schema t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop schema dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop aggregate nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop aggregate dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop aggregate t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop aggregate dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop assembly nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop assembly dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop assembly t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop assembly dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition function nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition function dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition function t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition function dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition scheme nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition scheme dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition scheme t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop partition scheme dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop message type nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop message type dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop message type t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop message type dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop contract nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop contract dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop contract t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop contract dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop service nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop service dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop service t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop service dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext catalog nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext catalog dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 19 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'drop fulltext catalog t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext catalog dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext stoplist nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext stoplist dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext stoplist t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext stoplist dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop external table nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop external table dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop external table t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop external table dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop statistics nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop statistics dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop statistics t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop statistics dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index dbo.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table nosuch add a int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add a int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t drop column zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t drop constraint zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t alter column zz int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint pk primary key (a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint ck check (zz > 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint ck check (a > 100)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint fk foreign key (a) references nosuch (a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint fk foreign key (a) references t (b)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint df default 1 for zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint uq unique (zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add constraint uq unique (b)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add z int not null') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t alter column b nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t alter column s int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t alter column b int not null') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t nocheck constraint zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t enable trigger zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t rebuild with (data_compression = zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t set (lock_escalation = zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t switch to nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 20 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'alter table t add z as zz + 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table v1 add z int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t drop column a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add c xml(nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add c int identity, d int identity') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add b int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add c varchar(9000)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter table t add c int default zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on nosuch (a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index ix on t (b)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (a, a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (lob)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create unique index i on t (b)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create clustered index i on t (b) include (s)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (b) where zz = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (b) where a + 1 = 2') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (b) with (fillfactor = 200)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create index i on t (b) on nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter index zz on t rebuild') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter index ix on nosuch rebuild') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter index all on nosuch rebuild') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter index ix on t rebuild partition = 3') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index zz on t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index ix on nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index t.zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create statistics st on t (zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create statistics st on nosuch (a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update statistics nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update statistics t zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop statistics t.zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create columnstore index i on t (lob)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on t (s)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on t (zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on t (x)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml index xi on t (x) using xml index zz for path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create fulltext index on t (s) key index zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter view nosuch as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter view dbo.t as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter procedure nosuch as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 21 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'alter procedure v1 as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter function nosuch () returns int as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter trigger nosuch on t after insert as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create trigger tr on nosuch after insert as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create trigger tr on v1 after insert as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create trigger t on t after insert as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 as select a from nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 as select zz from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 as select a from t order by a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 as select a into q from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 as select a + 1 from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 as select a, a from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v1 as select 1 a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure p as select zz from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create procedure p @a nosuch as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function f () returns nosuch as begin return 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function f () returns int as begin return zz end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function f () returns int as begin select 1 end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function f () returns int as begin declare @a int end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function f () returns table as return select zz from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create function f () returns int with schemabinding as begin return (select max(a) from t) end') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 with schemabinding as select a from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create view v2 with schemabinding as select * from dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter sequence nosuch restart') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter sequence sq increment by 0') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter sequence sq restart with 500') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select next value for nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select next value for t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter schema dbo transfer nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter schema nosuch transfer t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter schema s2 transfer dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create schema dbo') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create schema s2') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop schema dbo') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type ty from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type ty2 from nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type ty2 as table (a nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop type ty') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym sy for t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'truncate table nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 22 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'truncate table v1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'truncate table t with (partitions (1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'enable trigger zz on t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'disable trigger all on nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create partition function pf (int) as range left for values (1, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create partition function pf (int) as range left for values (''x'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create partition function pf (xml) as range left for values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create partition scheme psx as partition nosuch all to ([primary])') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create partition scheme psx as partition pf1 to ([primary])') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create partition scheme psx as partition pf1 all to (nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter partition function pf1 () split range (10)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter partition function pf1 () merge range (99)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter partition function nosuch () merge range (99)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter partition scheme ps1 next used nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_rename ''nosuch'', ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_rename ''t.zz'', ''x'', ''column''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_rename ''t'', ''v1''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_rename ''t.a'', ''b'', ''column''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec dbo.v1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec nosuch.p') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec pr @zz = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec pr') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec pr 1, 2, 3') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec pr ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''select zz from t''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''select @p''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''selec 1''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec (''select 1/0'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_help nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_helptext nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_columns') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_recompile nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_refreshview nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_bindrule zz, ''t.a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_spaceused nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_helpindex nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_helpconstraint nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 23 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'exec sp_depends nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_settriggerorder nosuch, first, ''insert''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_tableoption nosuch, ''text in row'', 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_tableoption t, nosuch, 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_getapplock ''a'', nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_releaseapplock ''a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_describe_first_result_set N''select zz from t''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_set_session_context ''a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_xml_preparedocument') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_xml_removedocument 99') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''select @a'', N''@a nosuch'', 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''select @a'', N''@a int''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''select @a'', N''@a int'', ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_prepare') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_execute 99') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_cursorclose 99') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_unprepare 99') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a) values (1, 2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (zz) values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a, a) values (1, 2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert nosuch values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a) values (null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a) values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a, b) values (1.5, ''x'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a, s) values (77, replicate(''x'', 500))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a) select 1/0') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a, c) values (78, ''2020-13-45'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert idt (id) values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set identity_insert t on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set identity_insert nosuch on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set identity_insert idt on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a) values (99999999999)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert t (a) values (-5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert fk values (99)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'delete t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'delete nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'delete t where zz = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'delete t where s = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 24 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'delete v3') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set zz = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set a = null') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set a = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set comp = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set b = ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set a = 1/0') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set a = -1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set s = replicate(''x'', 500)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update idt set id = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set a = (select a from t)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'merge t using (select 1 a union all select 1) s on 1 = 1 when matched then update set b = 1;') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'merge t using nosuch s on 1 = 1 when matched then delete;') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'merge t using (select 1 a) s on t.a = s.a when not matched then insert (zz) values (1);') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'merge t using (select 1 a) s on t.a = s.a when matched then delete when matched then delete;') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1/0') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select convert(int, ''x'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(300 as tinyint)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''2020-13-45'' as datetime)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as date)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as uniqueidentifier)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as money)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as float)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as decimal(5))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(1000 as decimal(2))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''<a'' as xml)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(''x'' as hierarchyid)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select sqrt(-1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select log(0)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select power(10, 20)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 2147483647 + 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select (select a from t union all select 2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select zz from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select nosuch(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select dbo.nosuch(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t group by b') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select sum(a), b from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t having a > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 25 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'select max(sum(a)) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t where sum(a) > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t order by 5') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select distinct a from t order by b') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t union select 1, 2') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select s + a from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t where s > 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t where x = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select top (-1) * from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select top (null) * from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @n int = -1; select top (@n) * from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @n int; select top (@n) * from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @n int = -1; select * from t order by a offset @n rows') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select substring(''a'', 1, -1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select left(''a'', -1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select replicate(''a'', -1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select stuff(''a'', 1, -1, ''b'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select dateadd(year, 99999, getdate())') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select datefromparts(2020, 13, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select datediff(ms, ''1900'', ''2100'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select datepart(zz, getdate())') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select dateadd(day, 1, ''x'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select parse(''x'' as int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select convert(varchar, getdate(), 999)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select json_value(''{'', ''$.a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select json_value(''{}'', ''strict $.a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select json_value(''{}'', ''zz'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select json_query(''{"a":1}'', ''strict $.a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select json_modify(''{}'', ''zz'', 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from openjson(''{'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from openjson(''{}'', ''strict $.a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from string_split(''a'', ''bb'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from string_split(''a'', null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from generate_series(1, 2, 0)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select choose(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select iif(1, 2, 3)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select isnull(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select coalesce(null, null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select nullif(null, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select concat(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 26 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'select checksum()') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select format(1, ''zz'', ''nosuch'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select string_agg(a, '','') within group (order by zz) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select row_number() from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select row_number() over () from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select ntile(0) over (order by a) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select lag(a, -1) over (order by a) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select sum(a) over (order by a rows between 1 following and 1 preceding) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select percentile_cont(2) within group (order by a) over () from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t pivot (sum(a) for b in ([1])) p, t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'with c as (select 1 a union all select ''x'' from c) select * from c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'with c as (select 1) select * from c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'with c (a, b) as (select 1) select * from c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'with c as (select 1 a) select * from c option (maxrecursion 99999)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t with (index(zz))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t with (nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t with (nolock, xlock)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t with (noexpand)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t option (nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t option (use hint (''nosuch''))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t for xml auto, nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 for xml auto') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1, 2 for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 for json auto') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t a join t a on 1 = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t, t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select q.a from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t a, t b') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from (select 1) q') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from (select 1 a, 2 a) q') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select x.value(''zz'', ''int'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select x.value(''(/a)[1]'', ''nosuch'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select x.query(''/a['') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select x.nodes(''/a'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select x.zz() from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a.zz() from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select s collate nosuch from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t where s = n collate Latin1_General_BIN and s collate Latin1_General_CI_AI = n collate Latin1_General_BIN') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @a int; set @a = ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @a nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 27 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'declare @a int, @a int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set @zz = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @a tinyint = 300') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @a table (b int primary key); insert @a values (1), (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @a table (b int not null); insert @a values (null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @a cursor; fetch @a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'open nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'fetch nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'close nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'deallocate nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare c cursor for select zz from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare c cursor for select a from nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare c cursor local for select 1; fetch c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare c cursor local for select 1; open c; open c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare c cursor local for select 1 a; open c; declare @a int; fetch c into @a, @a') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare c cursor local static for select a from t; open c; fetch c; delete t where current of c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'raiserror(''x'', 16, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'raiserror(''x'', 11, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'raiserror(99999, 16, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'raiserror(''%z'', 16, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'raiserror(''x'', 19, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'throw 50000, ''x'', 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'throw 1, ''x'', 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'throw') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'rollback tran nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'save tran') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'waitfor delay ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'waitfor time ''99:99''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set datefirst 9') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set dateformat zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set language nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set transaction isolation level zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set lock_timeout ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set rowcount -1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set textsize -5') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'set nosuch on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'print 1/0') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'if zz = 1 select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'while 1/0 = 1 select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'if (select a from t) = 1 select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 28 everyday failures in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), n nvarchar(10), x xml, lob varchar(max), c date, comp as a + 1, index ix (b)); insert t (a, b, s) values (1, 1, 'x'), (2, 1, 'y'); create table idt (id int identity, a int); create table fk (a int references t); insert fk values (1)
go
create type ty from int
go
create table ut (a ty)
go
create schema s2
go
create sequence sq as int minvalue 1 maxvalue 100
go
create view v1 as select a, comp from t
go
create view v3 as select distinct b from t
go
create procedure pr @a int as select @a a
go
create partition function pf1 (int) as range left for values (10)
go
create partition scheme ps1 as partition pf1 all to ([primary])
go
begin tran; begin try exec (N'goto nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'break') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'return 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'begin try select 1/0 end try begin catch throw end catch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'checkpoint 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'dbcc nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'dbcc checkident (nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'dbcc checkident (t)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'dbcc show_statistics (t, zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'dbcc checktable (nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'get conversation group zz from nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'receive * from nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'send on conversation zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'begin conversation timer (''x'') timeout = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'end conversation ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create message type mt validation = nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create contract c1 (nosuch sent by any)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create service sv on queue nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from fn_listextendedproperty(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from sys.fn_helpcollations(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from dbo.nosuch(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t cross apply nosuch(a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select objectproperty(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from sys.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from information_schema.nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from nosuchdb.dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert nosuchdb.dbo.t values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from srv.db.dbo.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec srv.db.dbo.p') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select @@nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t tablesample (200 percent)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t tablesample (-1 rows)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t for system_time as of ''2020''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from changetable(changes t, 0) c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'readtext t.s 1 2 3') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'writetext t.s 1 ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select textptr(s) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 29 failures of less common statements
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
create message type mt1
go
create contract ct1 (mt1 sent by any)
go
create queue q1
go
create service sv1 on queue q1 (ct1)
go
create route r1 with address = 'local'
go
begin tran
go
insert ti (a) values (7)
go
create schema sys
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create schema information_schema
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create schema zs authorization nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create schema zs create table nosuch.t (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 a into nosuch.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 a into sys.t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 a into t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter schema sys transfer t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create message type mt1 validation = none
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create message type mt1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create contract ct1 (mt1 sent by any)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create contract ct2 (nosuch sent by any)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create service sv1 on queue q1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create service sv2 on queue nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create service sv2 on queue q1 (nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create queue q1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create queue sys.q1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create queue nosuch.q1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create route r1 with address = 'local'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop route nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop remote service binding nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop broker priority nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter message type nosuch validation = none
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter queue nosuch with status = on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter service nosuch on queue q1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter route nosuch with address = 'local'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter broker priority nosuch for conversation set (priority_level = 3)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
drop service sv1; drop contract ct1; drop queue q1; drop message type mt1; drop route r1
go

-- ## failures 30 failures of less common statements
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran
go
insert ti (a) values (7)
go
create sequence sys.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create synonym nosuch.x for t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create synonym sys.x for t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create type sys.x from int
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create type sys.x as table (a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create xml schema collection sys.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create xml schema collection nosuch.x as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop xml schema collection nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop xml schema collection if exists nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop xml schema collection nosuch.x
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
alter xml schema collection nosuch add '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create trigger sys.tr on t after insert as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create trigger nosuch.tr on t after insert as select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create fulltext catalog ftx authorization nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop fulltext catalog nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop fulltext stoplist nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop fulltext stoplist nosuch;
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create primary xml index xi on t (s)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create primary xml index xi on t (x)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create primary xml index xi on h (x)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create primary xml index xi on nosuch (x)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create xml index xi on t (x) using xml index zz for path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create xml index xi on t (s) using xml index zz for path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
drop index xi on t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create json index ji on t (s)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create json index ji on t (j)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create json index ji on nosuch (j)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create vector index vi on t (s) with (metric = 'cosine')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create spatial index si on t (s)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
create spatial index si on t (g)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 31 failures of less common statements
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran
go
insert ti (a) values (7)
go
create spatial index si on nosuch (g)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v1 values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v1 values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v1 (a) values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v1 (a, comp) values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v1 default values
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v4 values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v4 values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v4 select 5
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v5 values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v5 values (5, 6, 7)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert v1 select 5
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
update v1 set comp = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
merge v1 using (select 1 a) s on 1 = 0 when not matched then insert values (5);
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
merge v1 using (select 1 a) s on 1 = 0 when not matched then insert values (5, 6);
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
with c as (select a, comp from t) insert c values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
with c as (select a, comp from t) insert c values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert ti values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert ti values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert vi values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert vi values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert rv values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert vrv values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert vrv values (5, 6)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
insert ts (a) values (5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select geography::Point(91, 0, 4326)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
declare @g geometry; set @g.STSrid = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
declare @x xml; set @x.modify('delete /a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('delete /a[')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
update t set lob.write('a', 0, 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 32 failures of less common statements
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran
go
insert ti (a) values (7)
go
update t set lob.write('a', -1, 1) where a = 2
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
declare @r dbo.ty; exec pr @r
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec pr2
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec pr3
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec ro
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select dbo.fn(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select dbo.fn()
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select dbo.fn(1, 2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from t where a in (select a, b from t)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from (values (1), (1, 2)) v (a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from (values (1)) v (a, b)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from t cross join (select zz) q
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select (select a, b from t)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from t where exists (select zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 union select 'x'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select cast(1 as xml)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select cast(getdate() as int) + cast('<a/>' as xml)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select convert(date, 5)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a % 0 from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select top 101 percent * from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from t order by (select zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from t order by 'a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from t order by 1 + 1, newid(), 99
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select count(distinct a, b) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select grouping(a) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a from t group by rollup (zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select avg(s) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select sum(x) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select min(x) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select count_big(*) over (partition by zz) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 33 failures of less common statements
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran
go
insert ti (a) values (7)
go
select first_value(a) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from sys.dm_exec_sql_text(null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select * from sys.dm_db_index_physical_stats(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select next value for sq over (order by zz) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select next value for sq where 1 = 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select distinct next value for sq from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec sp_describe_first_result_set N'select zz from t'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec sp_describe_undeclared_parameters N'select zz from t where a = @a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec sp_executesql N'select @a', N'@a nosuch', 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec sp_xml_preparedocument
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
declare @h int; exec sp_xml_preparedocument @h output, '<a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec sp_xml_removedocument 99
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
exec sp_xml_removedocument
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 for json auto
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a as [x.y], a as [x] from t for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a as [x.y], b as [x.y] from t for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a, b as a from t for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a as [@a], b as [b], s as [@s] from t for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a as [a/b/] from t for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 as tag from t for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select 1 as tag, null as parent from t for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml raw('1 a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml path, root('')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select x from t for xml raw, xmldata
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
begin tran
go
insert ti (a) values (7)
go
select a from t for browse, xml
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go

-- ## failures 34 failures of less common statements in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
create message type mt1
go
create contract ct1 (mt1 sent by any)
go
create queue q1
go
create service sv1 on queue q1 (ct1)
go
create route r1 with address = 'local'
go
begin tran; begin try exec (N'create schema sys') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create schema information_schema') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create schema zs authorization nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create schema zs create table nosuch.t (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 a into nosuch.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 a into sys.t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 a into t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter schema sys transfer t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create message type mt1 validation = none') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create message type mt1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create contract ct1 (mt1 sent by any)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create contract ct2 (nosuch sent by any)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create service sv1 on queue q1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create service sv2 on queue nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create service sv2 on queue q1 (nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue q1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue sys.q1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create queue nosuch.q1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create route r1 with address = ''local''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop route nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop remote service binding nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop broker priority nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter message type nosuch validation = none') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter queue nosuch with status = on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter service nosuch on queue q1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter route nosuch with address = ''local''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter broker priority nosuch for conversation set (priority_level = 3)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
drop service sv1; drop contract ct1; drop queue q1; drop message type mt1; drop route r1
go

-- ## failures 35 failures of less common statements in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran; begin try exec (N'create sequence sys.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym nosuch.x for t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create synonym sys.x for t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type sys.x from int') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create type sys.x as table (a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection sys.x as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml schema collection nosuch.x as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop xml schema collection nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop xml schema collection if exists nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop xml schema collection nosuch.x') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'alter xml schema collection nosuch add ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create trigger sys.tr on t after insert as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create trigger nosuch.tr on t after insert as select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create fulltext catalog ftx authorization nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext catalog nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext stoplist nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop fulltext stoplist nosuch;') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on t (s)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on t (x)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on h (x)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create primary xml index xi on nosuch (x)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml index xi on t (x) using xml index zz for path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create xml index xi on t (s) using xml index zz for path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'drop index xi on t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create json index ji on t (s)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create json index ji on t (j)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create json index ji on nosuch (j)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create vector index vi on t (s) with (metric = ''cosine'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create spatial index si on t (s)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'create spatial index si on t (g)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 36 failures of less common statements in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran; begin try exec (N'create spatial index si on nosuch (g)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 (a) values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 (a, comp) values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 default values') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v4 values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v4 values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v4 select 5') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v5 values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v5 values (5, 6, 7)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert v1 select 5') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update v1 set comp = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'merge v1 using (select 1 a) s on 1 = 0 when not matched then insert values (5);') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'merge v1 using (select 1 a) s on 1 = 0 when not matched then insert values (5, 6);') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'with c as (select a, comp from t) insert c values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'with c as (select a, comp from t) insert c values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert ti values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert ti values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert vi values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert vi values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert rv values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert vrv values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert vrv values (5, 6)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'insert ts (a) values (5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select geography::Point(91, 0, 4326)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @g geometry; set @g.STSrid = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @x xml; set @x.modify(''delete /a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set x.modify(''delete /a['')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'update t set lob.write(''a'', 0, 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 37 failures of less common statements in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran; begin try exec (N'update t set lob.write(''a'', -1, 1) where a = 2') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @r dbo.ty; exec pr @r') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec pr2') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec pr3') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec ro') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select dbo.fn(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select dbo.fn()') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select dbo.fn(1, 2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t where a in (select a, b from t)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from (values (1), (1, 2)) v (a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from (values (1)) v (a, b)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t cross join (select zz) q') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select (select a, b from t)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t where exists (select zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 union select ''x''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(1 as xml)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select cast(getdate() as int) + cast(''<a/>'' as xml)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select convert(date, 5)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a % 0 from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select top 101 percent * from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t order by (select zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t order by ''a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from t order by 1 + 1, newid(), 99') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select count(distinct a, b) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select grouping(a) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t group by rollup (zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select avg(s) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select sum(x) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select min(x) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select count_big(*) over (partition by zz) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 38 failures of less common statements in a TRY
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob) values (1, 1, 'x', 'y'), (2, 1, 'y', null); create table h (x xml); create table ti (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create type ty from int
go
create sequence sq
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view v5 as select a, b, comp from t
go
create view vi as select id, a from ti
go
create view vrv as select a, r from rv
go
create procedure pr @a int as select @a a
go
create procedure pr2 as select * from nosuch
go
create procedure pr3 as select zz from t
go
create procedure ro as rollback
go
create function fn (@a int) returns int as begin return @a end
go
begin tran; begin try exec (N'select first_value(a) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from sys.dm_exec_sql_text(null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select * from sys.dm_db_index_physical_stats(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select next value for sq over (order by zz) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select next value for sq where 1 = 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select distinct next value for sq from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_describe_first_result_set N''select zz from t''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_describe_undeclared_parameters N''select zz from t where a = @a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_executesql N''select @a'', N''@a nosuch'', 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_xml_preparedocument') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'declare @h int; exec sp_xml_preparedocument @h output, ''<a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_xml_removedocument 99') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'exec sp_xml_removedocument') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 for json auto') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a as [x.y], a as [x] from t for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a as [x.y], b as [x.y] from t for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a, b as a from t for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a as [@a], b as [b], s as [@s] from t for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a as [a/b/] from t for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 as tag from t for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select 1 as tag, null as parent from t for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t for xml raw(''1 a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t for xml path, root('''')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select x from t for xml raw, xmldata') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
begin tran; begin try exec (N'select a from t for browse, xml') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go

-- ## failures 39 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
select x.query('for $a in') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('<a>') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('<a></b>') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('$zz') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('if (1) then 2 else 3') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('(1, <a/>)') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('position()') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('zz()') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('zz:a') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('count()') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('1 + "a"') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('data(<a/>)') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('/a/b treat as xs:int') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('sql:variable("@zz")') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('sql:column("zz")') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('string-join(/a)') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('following::a') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('&zz;') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('"a" cast as xs:zz ?') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query('/a[1') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query(s) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.query() from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.value('/a', 'int') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.value('(/a)[1]', 'xml') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select x.exist('/a[') from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('replace value of /a with 1')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('insert /a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('insert <b/> into /a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('insert <b/> into (/a/@c)[1]')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('delete 1')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 40 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('/a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update t set x.modify('replace value of (/a)[1] with 1')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select tx.query('/zz') from ht
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select tx.value('(/r/@zz)[1]', 'int') from ht
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select tx.value('/r', 'int') from ht
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert ht (tx) values ('<zz/>')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert ht (tx) values ('<a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select convert(varchar(5), cast('<abcdefgh/>' as xml))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select convert(xml, 'a', 9)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select convert(varchar(10), cast('<a/>' as xml), 99)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('<a xmlns:b=""/>' as xml)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('<a>&zz;</a>' as xml)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast(N'<?xml version="1.0" encoding="utf-8"?><a/>' as xml)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create xml schema collection sc2 as '<zz/>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create xml schema collection sc2 as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="a" type="zz"/></xsd:schema>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create xml schema collection sc2 as '<a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
alter xml schema collection sc add '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
drop xml schema collection sc
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
declare @x xml(nosuch); select 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n1 (x xml(nosuch))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
with xmlnamespaces ('' as a) select 1 a for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
with xmlnamespaces ('u' as xml) select 1 a for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
with xmlnamespaces ('u' as a, 'v' as a) select 1 a for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
with xmlnamespaces ('u' as [1a]) select 1 a for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
with xmlnamespaces ('u' as a) select 1 tag, null parent, 1 [a!1!b] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 tag, null parent, 1 [zz] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 tag, null parent, 1 [a!2!b] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 0 tag, null parent, 1 [a!1!b] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 'x' tag, null parent, 1 [a!1!b] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 41 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
select 1 tag, 1 parent, 1 [a!1!b] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 tag, null parent, 1 [a!1!b!zz] for xml explicit
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 a for xml path('')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [@a] for xml path('')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 a for xml auto, xmlschema
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml auto('r')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [zz:a] for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [b], 1 [@a] for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [text()/a] for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [processing-instruction(xml)] for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 'a--b' [comment()] for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('<a/>' as xml) [@a] for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select char(2) a for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml path('1x')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml path, xmlschema
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml raw, xmldata, root('r')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a from t for xml raw, xmlschema('')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select lob, cast(1 as sql_variant) v from t for xml raw, xmlschema
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select (select 1 a for xml auto) b
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
declare @v int; select @v = a from t for xml auto
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
declare @v int; select @v = a from t for json auto
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a into q from t for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select a into q from t for xml path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert ti select a from t for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 a for json path, root('r'), without_array_wrapper
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [a..b] for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select 1 [] for json path
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_modify('{}', 'append lax $', 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_modify('{"a":1}', 'strict $.b', 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_value(null, 'zz')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 42 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
select json_value('{"a":1}', 'strict $.b')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openjson('{"a":"zz"}') with (a varbinary(10))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openjson('{"a":1}') with (a text)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openjson('{"a":1}') with (a geometry)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openjson('{"a":1}') with (a int as json)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openjson('[1') 
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_object('a':1, 'a':2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_object(null:1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_array(getdate(), x) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select json_objectagg(null:1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('{' as json)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select j.zz from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select vector_distance('zz', cast('[1]' as vector(1)), cast('[1]' as vector(1)))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select vector_distance('cosine', cast('[1]' as vector(1)), cast('[1,2]' as vector(2)))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select vector_norm(cast('[1]' as vector(1)), 'zz')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('[1' as vector(1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('[1,2]' as vector(1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('zz' as vector(1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('[1]' as vector(0))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from sys.dm_fts_parser(null, 1033, 0, 0)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from sys.dm_fts_parser('a', 99999, 0, 0)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from sys.dm_fts_parser('"', 1033, 0, 0)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select compress(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select decompress(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select decompress(0x01)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast(decompress(0x01) as varchar(10))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast(0x01 as hierarchyid)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select hierarchyid::Parse('zz')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('/1/' as hierarchyid).GetAncestor(-1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select cast('/1/' as hierarchyid).GetDescendant('/2/', null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 43 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
select geometry::STGeomFromText('zz', 0)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select geometry::Parse('POINT(1 2)').zz
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select geometry::Parse('POINT(1 2)').zz()
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select geometry::zz(1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select g.STArea(1) from t
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select geography::STGeomFromText('POLYGON((0 0, 1 1, 0 0))', 4326)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select geography::STGeomFromText('POINT(0 0)', 1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
set identity_insert v1 on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
set identity_insert ti on; set identity_insert ti3 on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
set identity_insert dbo.ti off; set identity_insert nosuchdb.dbo.ti on
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert ti (id, a) values (1, 2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert vrv (a, r) values (5, 0x01)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert v4 (z) values (1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert v6 values (1, 2, 3)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert v6 (a, b) values (1, 2)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
delete v6
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update v6 set a = 1, c = 2
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
update v7 set b = 5
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert v8 values (-1)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
insert v8 values (100)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openquery(nosuch, 'select 1')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from nosuch.a.b.c
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec ('select 1') at nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_serveroption nosuch, 'rpc', 'true'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select openxml(1, '/a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openxml(99, '/a')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from openxml(1, '/a') with (a int 'zz[')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_rename 'nosuch.a', 'b', 'column'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_rename 't', 'pr'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_rename 'zz', 'b', 'nosuch'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 44 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
exec sp_bindefault nosuch, 't.a'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_help_fulltext_columns nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_helptrigger nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_helpconstraint 'nosuch'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_columns_ex nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_estimate_data_compression_savings 'dbo', 'nosuch', null, null, 'page'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_sequence_get_range 'nosuch', 1, null
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_updateextendedproperty 'a', 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_describe_cursor 1
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_cursoropen
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_refreshsqlmodule nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_set_session_context 'a', 1, 2, 3
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_getapplock null, 'exclusive'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_getapplock 'a', 'zz'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_releaseapplock 'zz'
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
exec sp_dbcmptlevel nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
alter table t set (system_versioning = off)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
alter table t set (system_versioning = on)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
alter table t drop period for system_time
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
alter table t add period for system_time (a, b)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
select * from t for system_time all
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, period for system_time (a, a))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int) with (memory_optimized = on)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int) with (data_compression = zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int) on nosuch
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int) on nosuch (a)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int primary key, b int primary key)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int constraint c1 primary key, b int constraint c1 unique)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int references nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 45 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int references t (b))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a varchar(10) references t (a))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int check (b > 1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int check (zz > 1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int default zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int default (select 1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, b as zz)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, b as a + 'x')
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, b as (select 1))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, a int)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a varchar(99999))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a decimal(99))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int identity(1, 0))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int identity null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int null primary key)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a text primary key)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a char(8000), b char(8000))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a varchar(8000) primary key)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, index i (zz))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, index i (a), index i (a))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, constraint t primary key (a))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int collate nosuch)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int collate Latin1_General_BIN)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a xml(sc), constraint p primary key (a))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a timestamp, b rowversion)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, b int, constraint fk foreign key (a, b) references t (a))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int references t on delete set null on update cascade, b int not null references t on delete set null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int sparse not null)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int rowguidcol)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 46 XML, JSON, vector, spatial and table failures
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int identity, b int identity)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a cursor)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a table (b int))
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table #n2 (a int references t)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int filestream)
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran
go
insert ti (a) values (7)
go
create table n2 (a int, b int) as node
go
select @@trancount, xact_state()
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 47 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'select x.query(''for $a in'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''<a>'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''<a></b>'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''$zz'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''if (1) then 2 else 3'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''(1, <a/>)'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''position()'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''zz()'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''zz:a'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''count()'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''1 + "a"'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''data(<a/>)'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''/a/b treat as xs:int'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''sql:variable("@zz")'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''sql:column("zz")'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''string-join(/a)'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''following::a'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''&zz;'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''"a" cast as xs:zz ?'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(''/a[1'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query(s) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.query() from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.value(''/a'', ''int'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.value(''(/a)[1]'', ''xml'') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select x.exist(''/a['') from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update t set x.modify(''replace value of /a with 1'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update t set x.modify(''insert /a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update t set x.modify(''insert <b/> into /a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update t set x.modify(''insert <b/> into (/a/@c)[1]'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update t set x.modify(''delete 1'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 48 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'update t set x.modify(''/a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update t set x.modify(''replace value of (/a)[1] with 1'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select tx.query(''/zz'') from ht') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select tx.value(''(/r/@zz)[1]'', ''int'') from ht') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select tx.value(''/r'', ''int'') from ht') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert ht (tx) values (''<zz/>'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert ht (tx) values (''<a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select convert(varchar(5), cast(''<abcdefgh/>'' as xml))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select convert(xml, ''a'', 9)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select convert(varchar(10), cast(''<a/>'' as xml), 99)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''<a xmlns:b=""/>'' as xml)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''<a>&zz;</a>'' as xml)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(N''<?xml version="1.0" encoding="utf-8"?><a/>'' as xml)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create xml schema collection sc as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create xml schema collection sc2 as ''<zz/>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create xml schema collection sc2 as ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="a" type="zz"/></xsd:schema>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create xml schema collection sc2 as ''<a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'alter xml schema collection sc add ''<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r" type="xsd:int"/></xsd:schema>''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'drop xml schema collection sc') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'declare @x xml(nosuch); select 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n1 (x xml(nosuch))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'with xmlnamespaces ('''' as a) select 1 a for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'with xmlnamespaces (''u'' as xml) select 1 a for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'with xmlnamespaces (''u'' as a, ''v'' as a) select 1 a for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'with xmlnamespaces (''u'' as [1a]) select 1 a for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'with xmlnamespaces (''u'' as a) select 1 tag, null parent, 1 [a!1!b] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 tag, null parent, 1 [zz] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 tag, null parent, 1 [a!2!b] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 0 tag, null parent, 1 [a!1!b] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select ''x'' tag, null parent, 1 [a!1!b] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 49 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'select 1 tag, 1 parent, 1 [a!1!b] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 tag, null parent, 1 [a!1!b!zz] for xml explicit') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 a for xml path('''')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [@a] for xml path('''')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 a for xml auto, xmlschema') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a from t for xml auto(''r'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [zz:a] for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [b], 1 [@a] for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [text()/a] for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [processing-instruction(xml)] for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select ''a--b'' [comment()] for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''<a/>'' as xml) [@a] for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select char(2) a for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a from t for xml path(''1x'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a from t for xml path, xmlschema') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a from t for xml raw, xmldata, root(''r'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a from t for xml raw, xmlschema('''')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select lob, cast(1 as sql_variant) v from t for xml raw, xmlschema') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select (select 1 a for xml auto) b') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'declare @v int; select @v = a from t for xml auto') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'declare @v int; select @v = a from t for json auto') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a into q from t for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select a into q from t for xml path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert ti select a from t for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 a for json path, root(''r''), without_array_wrapper') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [a..b] for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select 1 [] for json path') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_modify(''{}'', ''append lax $'', 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_modify(''{"a":1}'', ''strict $.b'', 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_value(null, ''zz'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 50 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'select json_value(''{"a":1}'', ''strict $.b'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openjson(''{"a":"zz"}'') with (a varbinary(10))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openjson(''{"a":1}'') with (a text)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openjson(''{"a":1}'') with (a geometry)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openjson(''{"a":1}'') with (a int as json)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openjson(''[1'') ') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_object(''a'':1, ''a'':2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_object(null:1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_array(getdate(), x) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select json_objectagg(null:1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''{'' as json)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select j.zz from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select vector_distance(''zz'', cast(''[1]'' as vector(1)), cast(''[1]'' as vector(1)))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select vector_distance(''cosine'', cast(''[1]'' as vector(1)), cast(''[1,2]'' as vector(2)))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select vector_norm(cast(''[1]'' as vector(1)), ''zz'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''[1'' as vector(1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''[1,2]'' as vector(1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''zz'' as vector(1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''[1]'' as vector(0))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from sys.dm_fts_parser(null, 1033, 0, 0)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from sys.dm_fts_parser(''a'', 99999, 0, 0)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from sys.dm_fts_parser(''"'', 1033, 0, 0)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select compress(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select decompress(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select decompress(0x01)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(decompress(0x01) as varchar(10))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(0x01 as hierarchyid)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select hierarchyid::Parse(''zz'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''/1/'' as hierarchyid).GetAncestor(-1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select cast(''/1/'' as hierarchyid).GetDescendant(''/2/'', null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 51 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'select geometry::STGeomFromText(''zz'', 0)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select geometry::Parse(''POINT(1 2)'').zz') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select geometry::Parse(''POINT(1 2)'').zz()') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select geometry::zz(1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select g.STArea(1) from t') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select geography::STGeomFromText(''POLYGON((0 0, 1 1, 0 0))'', 4326)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select geography::STGeomFromText(''POINT(0 0)'', 1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'set identity_insert v1 on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'set identity_insert ti on; set identity_insert ti3 on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'set identity_insert dbo.ti off; set identity_insert nosuchdb.dbo.ti on') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert ti (id, a) values (1, 2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert vrv (a, r) values (5, 0x01)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert v4 (z) values (1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert v6 values (1, 2, 3)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert v6 (a, b) values (1, 2)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'delete v6') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update v6 set a = 1, c = 2') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'update v7 set b = 5') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert v8 values (-1)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'insert v8 values (100)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openquery(nosuch, ''select 1'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from nosuch.a.b.c') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec (''select 1'') at nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_serveroption nosuch, ''rpc'', ''true''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select openxml(1, ''/a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openxml(99, ''/a'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from openxml(1, ''/a'') with (a int ''zz['')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_rename ''nosuch.a'', ''b'', ''column''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_rename ''t'', ''pr''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_rename ''zz'', ''b'', ''nosuch''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 52 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'exec sp_bindefault nosuch, ''t.a''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_help_fulltext_columns nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_helptrigger nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_helpconstraint ''nosuch''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_columns_ex nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_estimate_data_compression_savings ''dbo'', ''nosuch'', null, null, ''page''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_sequence_get_range ''nosuch'', 1, null') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_updateextendedproperty ''a'', 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_describe_cursor 1') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_cursoropen') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_refreshsqlmodule nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_set_session_context ''a'', 1, 2, 3') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_getapplock null, ''exclusive''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_getapplock ''a'', ''zz''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_releaseapplock ''zz''') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'exec sp_dbcmptlevel nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'alter table t set (system_versioning = off)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'alter table t set (system_versioning = on)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'alter table t drop period for system_time') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'alter table t add period for system_time (a, b)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'select * from t for system_time all') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, period for system_time (a, a))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int) with (memory_optimized = on)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int) with (data_compression = zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int) on nosuch') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int) on nosuch (a)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int primary key, b int primary key)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int constraint c1 primary key, b int constraint c1 unique)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int references nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 53 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'create table n2 (a int references t (b))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a varchar(10) references t (a))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int check (b > 1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int check (zz > 1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int default zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int default (select 1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, b as zz)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, b as a + ''x'')') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, b as (select 1))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, a int)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a varchar(99999))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a decimal(99))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int identity(1, 0))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int identity null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int null primary key)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a text primary key)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a char(8000), b char(8000))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a varchar(8000) primary key)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, index i (zz))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, index i (a), index i (a))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, constraint t primary key (a))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int collate nosuch)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int collate Latin1_General_BIN)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a xml(sc), constraint p primary key (a))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a timestamp, b rowversion)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, b int, constraint fk foreign key (a, b) references t (a))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int references t on delete set null on update cascade, b int not null references t on delete set null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int sparse not null)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int rowguidcol)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go

-- ## failures 54 XML, JSON, vector, spatial and table failures in a TRY
create xml schema collection sc as '<xsd:schema xmlns:xsd="http://www.w3.org/2001/XMLSchema"><xsd:element name="r"><xsd:complexType><xsd:attribute name="a" type="xsd:int"/></xsd:complexType></xsd:element></xsd:schema>'
go
create table t (a int not null primary key check (a > 0), b int, s varchar(100), x xml, lob varchar(max), c date, comp as a + 1, g geometry, j json); insert t (a, b, s, lob, x) values (1, 1, 'x', 'y', '<a c="1">1</a>'), (2, 1, 'y', null, null); create table h (x xml); create table ht (id int identity primary key, tx xml(sc)); create table ti (id int identity, a int); create table ti3 (id int identity, a int); create table rv (a int, r rowversion); create table ts (a int, b int not null)
go
create view v1 as select a, comp from t
go
create view v4 as select a, a + 1 z from t
go
create view vrv as select a, r from rv
go
create view v6 as select t.a, ts.b, t.c from t join ts on ts.a = t.a
go
create view v7 as select top 1 b from t
go
create view v8 as select a from ti where a > 50 with check option
go
create procedure pr @a int as select @a a
go
begin tran; begin try exec (N'create table n2 (a int identity, b int identity)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a cursor)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a table (b int))') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table #n2 (a int references t)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int filestream)') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
begin tran; begin try exec (N'create table n2 (a int, b int) as node') end try begin catch select error_number(), xact_state(), @@trancount end catch
go
select @@trancount
go
if @@trancount > 0 rollback
go
set identity_insert ti off
go
