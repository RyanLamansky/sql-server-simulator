-- ## dbcc-arguments 1 a table under quotes, a bare dotted name
create schema s1
go
create table s1.t (a int constraint pk_t primary key, b int); create index ix on s1.t (b); insert s1.t values (1, 2), (2, 3)
go
dbcc show_statistics ("s1.t", ix) with stat_header, no_infomsgs
go
dbcc show_statistics ([s1.t], ix) with density_vector, no_infomsgs
go
dbcc show_statistics ("s1.t", "ix") with density_vector, no_infomsgs
go
dbcc show_statistics (s1.t, ix) with density_vector, no_infomsgs
go
dbcc show_statistics ("[s1].[t]", ix) with density_vector, no_infomsgs
go
dbcc show_statistics ('s1.t', 'ix') with density_vector, no_infomsgs
go
dbcc show_statistics ("s1.nope", ix) with density_vector, no_infomsgs
go
dbcc checktable ("s1.t") with no_infomsgs
go
dbcc checktable ([s1.t])
go
dbcc checkident ("s1.t")
go
dbcc checkident ([s1.t])
go
dbcc dbreindex ("s1.t", ix, 90) with no_infomsgs
go
dbcc cleantable (0, "s1.t") with no_infomsgs
go
dbcc indexdefrag (0, "s1.t", ix) with no_infomsgs
go
dbcc updateusage (0, "s1.t") with no_infomsgs
go
dbcc showcontig ("s1.t") with no_infomsgs
go
dbcc checkconstraints ("s1.t")
go
update statistics "s1.t"
go

-- ## dbcc-arguments 2 names token by token
create schema s1
go
create table s1.t (a int identity constraint pk_t primary key, b int); create index ix on s1.t (b); insert s1.t (b) values (2), (3)
go
create table [a b] (a int identity); create table [a.b] (a int identity); create table [x]]y] (a int identity); create table q (a int identity)
go
dbcc checkident (s1.t)
go
dbcc checkident ([s1].[t])
go
dbcc checkident ("s1"."t")
go
dbcc checkident (s1.t, reseed, 7)
go
dbcc checkident (q)
go
dbcc checkident ([q])
go
dbcc checkident ("s1.t", reseed, 7)
go
select ident_current('s1.t')
go
dbcc checkident ([a b])
go
dbcc checkident ("[a b]")
go
dbcc checkident ([a.b])
go
dbcc checkident ("[a.b]")
go
dbcc checkident ([x]]y])
go
dbcc checkident ("[x]]y]")
go
dbcc checkident ("""q""")
go
dbcc checkident ("dbo.q", noreseed)
go
dbcc checkident ("nope.q", noreseed)
go
dbcc checkident ("master.dbo.q", noreseed)
go
dbcc checkident ("..q", noreseed)
go
dbcc checkident ("", noreseed)
go
dbcc checktable (s1.t)
go
dbcc checktable ([s1].[t]) with no_infomsgs
go
dbcc checkconstraints (s1.t)
go
dbcc show_statistics (s1.t, ix)
go
dbcc show_statistics (q, [pk.t]) with no_infomsgs
go
dbcc showcontig (s1.t)
go
dbcc cleantable (0, s1.t)
go
dbcc updateusage (0, s1.t)
go
dbcc dbreindex (s1.t)
go
dbcc indexdefrag (0, s1.t, ix)
go
set quoted_identifier off; dbcc checkident ("s1.t"); dbcc checkident ("q")
go
dbcc checkident ('s1.t', reseed, 3); dbcc checkident (@t)
go
declare @t sysname = 's1.t'; dbcc checkident (@t, reseed, 4); dbcc checkident (@t)
go
create table #tt (a int identity); dbcc checkident ("#tt"); dbcc checkident (#tt); dbcc checkident ("tempdb..#tt")
go
dbcc checkident ([ q ])
go
dbcc checkident ("q ")
go
dbcc checkident (" q")
go

-- ## dbcc-arguments 3 variables and index names
create table q (a int identity constraint [p.k] primary key, b int); create index [i.x] on q (b); create statistics [s.t] on q (b); create index ix on q (b); insert q (b) values (1), (2); create table w (a int identity primary key)
go
declare @t varchar(10) = 'q'; dbcc checkident (@t)
go
declare @t nvarchar(10) = N'dbo.q'; dbcc checkident (@t)
go
declare @t char(10) = 'q'; dbcc checkident (@t, noreseed)
go
declare @t int = 5; dbcc checkident (@t)
go
declare @t int = object_id('q'); dbcc checkident (@t)
go
declare @t varchar(10); dbcc checkident (@t)
go
declare @t varchar(10) = ''; dbcc checkident (@t)
go
declare @t varchar(10) = 'nope'; dbcc checkident (@t)
go
declare @t varchar(10) = 'a.b.c.d.e'; dbcc checkident (@t)
go
declare @t varchar(10) = 'q'; dbcc checkident (@t, 'reseed')
go
declare @t varchar(10) = 'q', @r varchar(10) = 'reseed'; dbcc checkident (@t, @r, 5)
go
declare @t varchar(10) = 'q', @n varchar(10) = '12'; dbcc checkident (@t, reseed, @n)
go
declare @t varchar(10) = 'q', @n bigint = 12; dbcc checkident (@t, reseed, @n)
go
declare @t varchar(10) = 'q', @n int; dbcc checkident (@t, reseed, @n)
go
dbcc checkident (5)
go
dbcc checkident (null)
go
dbcc checkident ('q', reseed, '5')
go
dbcc checkident (q, "reseed", 5)
go
dbcc checkident (q, [noreseed])
go
declare @t table (a int identity); dbcc checkident ('@t')
go
dbcc checkident (@nosuch)
go
dbcc checkident ('q', reseed, @nosuch)
go
dbcc show_statistics (q, [s.t]) with no_infomsgs, stat_header
go
dbcc show_statistics (q, "[s.t]") with no_infomsgs, stat_header
go
dbcc show_statistics (q, 's.t') with no_infomsgs, stat_header
go
dbcc show_statistics (q, [i.x]) with no_infomsgs, stat_header
go
dbcc show_statistics (q, s.t) with no_infomsgs, stat_header
go
dbcc dbreindex (q, [i.x]) with no_infomsgs
go
dbcc dbreindex (q, '[ix]') with no_infomsgs
go
dbcc dbreindex (q, "ix") with no_infomsgs
go
dbcc indexdefrag (0, q, [i.x]) with no_infomsgs
go
dbcc checktable (q, [i.x]) with no_infomsgs
go
dbcc showcontig (q, [i.x]) with no_infomsgs
go
dbcc checkconstraints ([ck.1]) with no_infomsgs
go
dbcc checkconstraints ("dbo.nope") with no_infomsgs
go
dbcc inputbuffer ([5.1])
go
dbcc checkdb ("a.b")
go
dbcc shrinkfile ("a.b")
go
dbcc shrinkfile (a.b)
go
dbcc checkdb (a.b)
go
dbcc opentran (a.b)
go
dbcc checkident q
go

-- ## dbcc-arguments 4 CHECKIDENT
create table q (a int identity primary key, b int); insert q (b) values (1), (2); create table w (b int); create index [i.x] on q (b); create statistics [s.t] on q (b)
go
dbcc checkident
go
dbcc checkident ()
go
dbcc checkident (q, noreseed, 5)
go
dbcc checkident (q, reseed, 5, 6)
go
dbcc checkident (q, nonsense, 5)
go
dbcc checkident (q, reseed, null)
go
dbcc checkident (q, null)
go
dbcc checkident (q, 5)
go
dbcc checkident (q, reseed, 5.5); dbcc checkident (q, noreseed)
go
dbcc checkident (q, reseed, -5); dbcc checkident (q, noreseed)
go
dbcc checkident (q, reseed, 99999999999)
go
dbcc checkident (q, reseed, 5) with no_infomsgs, tableresults
go
dbcc checkident (q, reseed, 5) with tableresults
go
dbcc checkident (q, reseed, 5) with nosuch
go
dbcc checkident (q, reseed, 5) with all_errormsgs
go
dbcc checkident (w)
go
dbcc checkident (nope, nonsense)
go
dbcc checkident (nope, reseed, '5')
go
dbcc checkident (w, reseed, '5')
go
dbcc checkident (q,)
go
dbcc checkident (q reseed)
go
dbcc checkident (q, reseed, abc)
go
dbcc checkident (q, reseed, 5); select ident_current('q')
go
dbcc checkident ('q', reseed, +7); select ident_current('q')
go
declare @n decimal(10, 0) = 9; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n decimal(10, 2) = 9.7; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n float = 9.7; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n money = 9.7; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n smallint = 4; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n bit = 1; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n bigint = -3; dbcc checkident ('q', reseed, @n); select ident_current('q')
go
declare @n int = 3; dbcc checkident ('q', reseed, -@n); select ident_current('q')
go
dbcc checkident (q, reseed, 0x05)
go
create view v as select 1 a
go
dbcc checkident (v)
go
dbcc checkident ("v")
go
declare @n int = 3; dbcc show_statistics (@n, ix)
go
declare @n sysname = 'i.x', @t sysname = 'dbo.q'; dbcc dbreindex (@t, @n) with no_infomsgs
go

-- ## dbcc-arguments 5 SHOW_STATISTICS and the counts
create table q (a int identity primary key, b int); create index ix on q (b)
go
dbcc show_statistics ('a.b.c.d.e', ix)
go
dbcc show_statistics ('', ix)
go
dbcc show_statistics ("a.b.c.d.e", ix)
go
dbcc show_statistics ('q', '')
go
dbcc show_statistics ('q', null)
go
dbcc show_statistics ('q', 5)
go
dbcc show_statistics (0x71, 'ix')
go
dbcc show_statistics (q)
go
dbcc show_statistics
go
dbcc show_statistics ()
go
dbcc show_statistics (q, ix, 5)
go
dbcc show_statistics (q, +5)
go
dbcc show_statistics (@q, ix)
go
dbcc traceon (+1234)
go
dbcc traceon (-@x)
go
dbcc checktable ('a.b.c.d.e')
go
dbcc checktable ('')
go
dbcc checktable (@nosuch)
go
dbcc inputbuffer (@nosuch)
go
declare @f int = 1; dbcc shrinkfile (@f, 1) with no_infomsgs
go
dbcc shrinkfile (1, truncateonly) with no_infomsgs
go
dbcc shrinkfile (1, 'truncateonly') with no_infomsgs
go
dbcc shrinkfile (1, 5, notruncate) with no_infomsgs
go
dbcc shrinkfile (1, 5, 6, 7) with no_infomsgs
go
dbcc shrinkfile (1, nonsense) with no_infomsgs
go
dbcc shrinkfile
go
dbcc shrinkfile ()
go
dbcc inputbuffer
go
dbcc inputbuffer (null)
go
dbcc inputbuffer ("5")
go
dbcc inputbuffer (abc)
go

-- ## dbcc-arguments 6 SHRINKFILE and INPUTBUFFER
create table q (a int identity primary key, b int); create index ix on q (b)
go
dbcc shrinkfile (nope)
go
dbcc shrinkfile ('nope', 1)
go
declare @f sysname = 'nope'; dbcc shrinkfile (@f, 1)
go
declare @f int = 77; dbcc shrinkfile (@f, 1)
go
dbcc shrinkfile (77)
go
dbcc shrinkfile (-1)
go
dbcc shrinkfile (0)
go
dbcc shrinkfile (null)
go
dbcc shrinkfile (1.5, 1) with no_infomsgs
go
dbcc shrinkfile ('1', 1) with no_infomsgs
go
declare @f sysname = (select name from sys.database_files where file_id = 1); dbcc shrinkfile (@f, 1) with no_infomsgs
go
declare @f sysname = (select name from sys.database_files where file_id = 1), @n int = 7; dbcc shrinkfile (@f, @n) with no_infomsgs
go
declare @n varchar(10) = '7'; dbcc shrinkfile (1, @n) with no_infomsgs
go
declare @n varchar(20) = 'truncateonly'; dbcc shrinkfile (1, @n) with no_infomsgs
go
dbcc shrinkfile (1, -7) with no_infomsgs
go
dbcc shrinkfile (1, null) with no_infomsgs
go
dbcc shrinkfile (2, 1, truncateonly) with no_infomsgs
go
dbcc shrinkfile (2, emptyfile) with no_infomsgs
go
dbcc shrinkfile (1, truncateonly, 5) with no_infomsgs
go
dbcc shrinkfile (1, 1, nonsense) with no_infomsgs
go
dbcc shrinkfile (1, 1, 1, 1, 1) with no_infomsgs
go
dbcc shrinkfile (1, 1) with tableresults
go
dbcc inputbuffer (5, 6, 7)
go
dbcc inputbuffer (32000)
go
dbcc inputbuffer (-5)
go
dbcc inputbuffer (1.5)
go
dbcc inputbuffer ()
go
