-- ## calls 1 positional
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 5, 'x'; select count(*) logged from log;
go

-- ## calls 2 named
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 @b = 'y', @a = 6; select count(*) logged from log;
go

-- ## calls 3 mixed
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 7, @b = 'z'; select count(*) logged from log;
go

-- ## calls 4 named_then_positional
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 @a = 7, 'z'; select count(*) logged from log;
go

-- ## calls 5 missing_required
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1; select count(*) logged from log;
go

-- ## calls 6 too_many
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 1, 'a', null, 4; select count(*) logged from log;
go

-- ## calls 7 unknown_name
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 @a = 1, @zz = 2; select count(*) logged from log;
go

-- ## calls 8 default_kw
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 1, default; select count(*) logged from log;
go

-- ## calls 9 output
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
declare @o int; exec p1 3, 'o', @o output; select @o o; select count(*) logged from log;
go

-- ## calls 10 output_not_declared_output
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
declare @o int; exec p1 @a = @o output; select @o; select count(*) logged from log;
go

-- ## calls 11 output_literal
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 1, 'a', 5 output; select count(*) logged from log;
go

-- ## calls 12 return_value
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
declare @r int; exec @r = p1 4; select @r r; select count(*) logged from log;
go

-- ## calls 13 return_empty
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
declare @r int; exec @r = p8; select @r r; select count(*) logged from log;
go

-- ## calls 14 trunc_param
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 1, 'toolongvalue'; select count(*) logged from log;
go

-- ## calls 15 conv_param
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 'abc'; select count(*) logged from log;
go

-- ## calls 16 conv_param_ok
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 '12'; select count(*) logged from log;
go

-- ## calls 17 decimal_round
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p2 1.239; select count(*) logged from log;
go

-- ## calls 18 decimal_over
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p2 12345.6; select count(*) logged from log;
go

-- ## calls 19 string_to_decimal
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p2 '3.5'; select count(*) logged from log;
go

-- ## calls 20 error_mid
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p3; select 'after'; select count(*) logged from log;
go

-- ## calls 21 error_mid_try
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
begin try exec p3; end try begin catch select error_number(), error_procedure(), error_line(); end catch; select count(*) logged from log;
go

-- ## calls 22 recursion
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p4 2; select count(*) logged from log;
go

-- ## calls 23 recursion_deep
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p4 40; select count(*) logged from log;
go

-- ## calls 24 dyn_inner
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p5 N'select 5 v'; select count(*) logged from log;
go

-- ## calls 25 dyn_error
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
begin try exec p5 N'select 1/0'; end try begin catch select error_number(), error_procedure() end catch; select count(*) logged from log;
go

-- ## calls 26 nocount_proc
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p6; select count(*) logged from log;
go

-- ## calls 27 date_default
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p7; select count(*) logged from log;
go

-- ## calls 28 date_param_string
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p7 '2021-02-03T04:05:06'; select count(*) logged from log;
go

-- ## calls 29 date_param_bad
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p7 'nope'; select count(*) logged from log;
go

-- ## calls 30 missing_proc
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec nope 1; select count(*) logged from log;
go

-- ## calls 31 missing_proc_try
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
begin try exec nope; end try begin catch select error_number() end catch; select count(*) logged from log;
go

-- ## calls 32 var_proc_name
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
declare @p sysname = 'p8'; exec @p; select count(*) logged from log;
go

-- ## calls 33 tran_count
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p9; select @@trancount tc; if @@trancount > 0 rollback; select count(*) logged from log;
go

-- ## calls 34 with_recompile
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 9 with recompile; select count(*) logged from log;
go

-- ## calls 35 result_sets
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 9 with result sets ((a int, b varchar(5))); select count(*) logged from log;
go

-- ## calls 36 result_sets_bad
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec p1 9 with result sets ((a int)); select count(*) logged from log;
go

-- ## calls 37 sp_executesql_out
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
declare @o int; exec sp_executesql N'set @x = 42', N'@x int output', @x = @o output; select @o; select count(*) logged from log;
go

-- ## calls 38 sp_executesql_missing
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec sp_executesql N'select @x', N'@x int'; select count(*) logged from log;
go

-- ## calls 39 procid
create table log (n int identity, msg nvarchar(100))
go
create proc p1 @a int, @b varchar(5) = 'dflt', @c int = null output as begin set @c = @a * 2; insert log (msg) values (concat(@a, ':', @b)); select @a a, @b b; return @a + 1; end
go
create proc p2 @x decimal(5, 2) as select @x x, sql_variant_property(@x, 'BaseType') t
go
create proc p3 as begin select 1 r; raiserror('mid', 16, 1); select 2 r; end
go
create proc p4 @n int as begin if @n > 0 begin declare @m int = @n - 1; exec p4 @m; end select @n n, @@nestlevel lvl; end
go
create proc p5 @t nvarchar(max) as exec(@t)
go
create proc p6 as begin set nocount on; insert log (msg) values ('a'); select @@rowcount rc; end
go
create proc p7 @d datetime = '2020-01-01' as select @d d
go
create proc p8 as return
go
create proc p9 as begin begin tran; insert log (msg) values ('tx'); end
go
exec('create proc p10 as select object_name(@@procid) n'); exec p10; select count(*) logged from log;
go
-- ## calls 40 a signed constant as an argument and as a default
create procedure q @d decimal(9, 2) as select @d
go
exec q -1.5
go
exec q @d = -1.5
go
create procedure f @d float as select @d
go
exec f -1e3
go
exec f -1.5
go
create procedure m @d money as select @d
go
exec m -$5.25
go
create procedure d @d decimal(9, 2) = -2.5 as select @d
go
exec d
go
exec sp_executesql N'select @d', N'@d decimal(9,2)', -1.5
go
exec sp_executesql N'select @d', N'@d decimal(9,2)', @d = -1.5
go
create procedure v @v sql_variant as select @v, sql_variant_property(@v, 'BaseType'), sql_variant_property(@v, 'Precision'), sql_variant_property(@v, 'Scale')
go
exec v -1.5
go
exec v -5
go
exec v -2147483648
go
exec v -2147483649
go
exec v -1e3
go
exec v -$1.5
go
exec v +1.5
go
exec v -0.0
go
exec v -0
go
exec v -0x10
go
exec v -'5'
go
exec v --5
go
exec v - 5
go
exec v -.5
go
exec v -null
go
create procedure i @i int = -2147483648, @b bigint = -9223372036854775808, @s smallint = -32768, @f float = -1.5e-3, @m money = -$3.25, @n numeric(5, 1) = -7.25, @c varchar(9) = -1.5 as select @i, @b, @s, @f, @m, @n, @c
go
exec i
go
exec i -2147483648, -9223372036854775808, -32768, -2.5, -1.5, -2, -3.75
go
exec i -2147483649
go
exec i 1.7, -1.7
go
exec i @m = -1
go
select name, default_value from sys.parameters where object_id = object_id('i') order by parameter_id
go
create function fn(@d decimal(5, 2) = -1.25, @i int = -2147483648) returns varchar(40) as begin return concat(@d, ' ', @i) end
go
select dbo.fn(default, default), dbo.fn(-2.5, -3)
go
exec fn -2.5
go
declare @r varchar(40); exec @r = fn -2.5, -2147483648; select @r
go
set lock_timeout -1; select @@lock_timeout
go
create table t (d decimal(5, 2) default -1.5, i int default -2147483648, check (d > -3.5)); insert t default values; select * from t
go
waitfor delay '00:00:00'; raiserror ('%d', 16, 1, -5)
go
