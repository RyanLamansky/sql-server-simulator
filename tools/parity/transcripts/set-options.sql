-- ## set-options 1 ansi_nulls_off
begin try set ansi_nulls off; select case when null = null then 1 else 0 end a, case when 1 <> null then 1 else 0 end b; set ansi_nulls on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 2 ansi_nulls_off_in
begin try set ansi_nulls off; select count(*) from (values (1), (null)) v(x) where x not in (2, null); set ansi_nulls on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 3 concat_null_off
begin try set concat_null_yields_null off; select 'a' + null; set concat_null_yields_null on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 4 arithabort_off
begin try set arithabort off; set ansi_warnings off; select 1/0 a, cast(300 as tinyint) b; set ansi_warnings on; set arithabort on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 5 ansi_warnings_off_trunc
begin try set ansi_warnings off; declare @t table (s varchar(2)); insert @t values ('abcd'); select s from @t; set ansi_warnings on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 6 ansi_warnings_off_agg
begin try set ansi_warnings off; select sum(x) from (values (1), (null)) v(x); set ansi_warnings on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 7 arithignore
begin try set arithignore on; set arithabort off; set ansi_warnings off; select 1/0; set ansi_warnings on; set arithabort on; set arithignore off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 8 numeric_roundabort
begin try set numeric_roundabort on; set arithabort off; select cast(1.555 as decimal(3,2)); set numeric_roundabort off; set arithabort on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 9 numeric_roundabort_err
begin try set numeric_roundabort on; select cast(1.555 as decimal(3,2)); set numeric_roundabort off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 10 dateformat
begin try set dateformat dmy; select cast('01/02/2020' as datetime) a, cast('2020-01-02' as datetime) b, cast('2020-01-02' as date) c; set dateformat mdy; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 11 dateformat_ydm
begin try set dateformat ydm; select cast('2020-02-01' as datetime) a, isdate('2020-31-01') b; set dateformat mdy; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 12 datefirst
begin try set datefirst 1; select datepart(weekday, '2020-01-05') a, @@datefirst b; set datefirst 7; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 13 language
begin try set language british; select datename(month, '2020-01-05') a, cast('01/02/2020' as datetime) b, @@language l; set language us_english; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 14 language_german
begin try set language german; select datename(weekday, '2020-01-05'), datename(month, '2020-03-05'); set language us_english; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 15 rowcount
begin try set rowcount 2; select * from (values (1), (2), (3)) v(x) order by x; set rowcount 0; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 16 nocount
begin try set nocount on; declare @t table (a int); insert @t values (1); select @@rowcount; set nocount off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 17 textsize
begin try set textsize 3; select cast('abcdef' as varchar(max)) a, cast(N'abcdef' as nvarchar(max)) b; set textsize -1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 18 xact_abort_options
begin try set xact_abort on; select @@options & 16384; set xact_abort off; select @@options & 16384; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 19 options_default
begin try select @@options; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 20 quoted_identifier_off
begin try set quoted_identifier off; select "abc" a; set quoted_identifier on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 21 implicit_tran
begin try set implicit_transactions on; declare @t table (a int); select @@trancount a; insert @t values (1); select @@trancount b; if @@trancount > 0 rollback; set implicit_transactions off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 22 lock_timeout
begin try set lock_timeout 1234; select @@lock_timeout; set lock_timeout -1; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 23 isolation_dbcc
begin try set transaction isolation level serializable; dbcc useroptions; set transaction isolation level read committed; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 24 fmtonly
begin try set fmtonly on; select 1 a, 'x' b; set fmtonly off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 25 noexec
begin try set noexec on; select 1/0; set noexec off; select 'after'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 26 parseonly
begin try set parseonly on; select nosuch from nowhere; set parseonly off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 27 showplan_text
begin try set showplan_text on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 28 statistics_io
begin try set statistics io on; declare @t table (a int); select * from @t; set statistics io off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 29 set_bad
begin try set nosuch on; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 30 set_two
begin try set ansi_nulls, quoted_identifier on; select sessionproperty('ANSI_NULLS'), sessionproperty('QUOTED_IDENTIFIER'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 31 cursor_close_on_commit
begin try set cursor_close_on_commit on; select @@options & 4; set cursor_close_on_commit off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 32 ansi_null_dflt
begin try set ansi_null_dflt_off on; create table #t (a int); select is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#t'); set ansi_null_dflt_off off; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 33 context_info
begin try set context_info 0x0102; select context_info(); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## set-options 34 query_governor
begin try set query_governor_cost_limit 10; select 1; end try begin catch select error_number() en, error_message() em; end catch;
go
