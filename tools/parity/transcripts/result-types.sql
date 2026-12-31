-- ## result-types 1 r00
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1 + 1.5 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1 + 1.5 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 2 r01
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1 + cast(1 as bigint) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1 + cast(1 as bigint) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 3 r02
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as tinyint) + cast(1 as tinyint) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as tinyint) + cast(1 as tinyint) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 4 r03
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(255 as tinyint) + cast(1 as tinyint) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(255 as tinyint) + cast(1 as tinyint) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 5 r04
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1.5 * 2.25 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1.5 * 2.25 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 6 r05
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as decimal(38,10)) * cast(1 as decimal(38,10)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as decimal(38,10)) * cast(1 as decimal(38,10)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 7 r06
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as decimal(10,2)) / cast(3 as decimal(5,1)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as decimal(10,2)) / cast(3 as decimal(5,1)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 8 r07
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1 / 3.0 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1 / 3.0 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 9 r08
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(10 % 3.5 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 10 % 3.5 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 10 r09
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as money) * 2 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as money) * 2 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 11 r10
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as money) / cast(3 as money) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as money) / cast(3 as money) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 12 r11
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as smallmoney) + 1.5 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as smallmoney) + 1.5 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 13 r12
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1e0 + 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1e0 + 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 14 r13
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as real) + 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as real) + 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 15 r14
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as real) + cast(1 as decimal(5,2)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as real) + cast(1 as decimal(5,2)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 16 r15
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast('1' + 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select '1' + 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 17 r16
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1 + '1.5' as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1 + '1.5' into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 18 r17
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(N'a' + 'b' as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select N'a' + 'b' into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 19 r18
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast('a' + cast('b' as varchar(max)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 'a' + cast('b' as varchar(max)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 20 r19
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(case when 1 = 1 then 1 else 2.5 end as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select case when 1 = 1 then 1 else 2.5 end into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 21 r20
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(case when 1 = 1 then 'a' else 1 end as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select case when 1 = 1 then 'a' else 1 end into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 22 r21
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(case when 1 = 1 then 'abc' else N'x' end as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select case when 1 = 1 then 'abc' else N'x' end into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 23 r22
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(case when 1=0 then 1 end as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select case when 1=0 then 1 end into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 24 r23
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(coalesce(1, 2.5) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select coalesce(1, 2.5) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 25 r24
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(coalesce(null, 'abc', N'x') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select coalesce(null, 'abc', N'x') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 26 r25
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(isnull(cast(null as varchar(2)), 'abcdef') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select isnull(cast(null as varchar(2)), 'abcdef') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 27 r26
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(isnull(null, 5) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select isnull(null, 5) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 28 r27
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(nullif(1, 1.5) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select nullif(1, 1.5) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 29 r28
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(iif(1 = 1, 1, 'x') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select iif(1 = 1, 1, 'x') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 30 r29
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(iif(1 = 1, cast(1 as tinyint), cast(2 as smallint)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select iif(1 = 1, cast(1 as tinyint), cast(2 as smallint)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 31 r30
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(choose(1, 1, 2.5, 'x') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select choose(1, 1, 2.5, 'x') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 32 r31
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(abs(cast(-1 as tinyint)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select abs(cast(-1 as tinyint)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 33 r32
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(abs(cast(-1 as smallint)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select abs(cast(-1 as smallint)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 34 r33
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(-cast(1 as tinyint) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select -cast(1 as tinyint) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 35 r34
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(~cast(1 as tinyint) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select ~cast(1 as tinyint) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 36 r35
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(power(2, 3.5) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select power(2, 3.5) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 37 r36
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(power(cast(2 as bigint), 3) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select power(cast(2 as bigint), 3) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 38 r37
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(sqrt(4) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select sqrt(4) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 39 r38
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(round(1.255, 2) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select round(1.255, 2) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 40 r39
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(round(cast(1.5 as real), 0) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select round(cast(1.5 as real), 0) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 41 r40
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(floor(1.5) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select floor(1.5) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 42 r41
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(ceiling(cast(1.5 as money)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select ceiling(cast(1.5 as money)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 43 r42
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(sign(cast(-1 as decimal(5,2))) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select sign(cast(-1 as decimal(5,2))) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 44 r43
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(sum(x) as sql_variant) z from (values (cast(1 as tinyint))) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select sum(x) into #r from (values (cast(1 as tinyint))) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 45 r44
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(avg(x) as sql_variant) z from (values (1), (2)) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select avg(x) into #r from (values (1), (2)) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 46 r45
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(avg(x) as sql_variant) z from (values (1.5), (2)) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select avg(x) into #r from (values (1.5), (2)) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 47 r46
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(sum(x) as sql_variant) z from (values (cast(1 as money))) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select sum(x) into #r from (values (cast(1 as money))) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 48 r47
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(count_big(*) as sql_variant) z from (values (1)) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select count_big(*) into #r from (values (1)) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 49 r48
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(max(x) as sql_variant) z from (values ('a'), ('bb')) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select max(x) into #r from (values ('a'), ('bb')) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 50 r49
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(stdev(x) as sql_variant) z from (values (1), (2)) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select stdev(x) into #r from (values (1), (2)) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 51 r50
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(datediff(day, '2020-01-01', '2020-02-01') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select datediff(day, '2020-01-01', '2020-02-01') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 52 r51
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(dateadd(day, 1, '2020-01-01') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select dateadd(day, 1, '2020-01-01') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 53 r52
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(dateadd(day, 1, cast('2020-01-01' as date)) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select dateadd(day, 1, cast('2020-01-01' as date)) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 54 r53
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(getdate() - 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select getdate() - 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 55 r54
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast('2020-01-01' as datetime) + 1.5 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast('2020-01-01' as datetime) + 1.5 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 56 r55
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast('2020-01-01' as smalldatetime) + 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast('2020-01-01' as smalldatetime) + 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 57 r56
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(len('abc') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select len('abc') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 58 r57
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(len(cast('abc' as varchar(max))) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select len(cast('abc' as varchar(max))) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 59 r58
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(charindex('a', cast('abc' as varchar(max))) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select charindex('a', cast('abc' as varchar(max))) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 60 r59
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(left(N'abc', 2) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select left(N'abc', 2) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 61 r60
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(substring(cast('abc' as varbinary(3)), 1, 2) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select substring(cast('abc' as varbinary(3)), 1, 2) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 62 r61
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(replicate('a', 3) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select replicate('a', 3) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 63 r62
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(replicate(cast('a' as varchar(max)), 3) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select replicate(cast('a' as varchar(max)), 3) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 64 r63
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(concat(1, 2.5, 'x') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select concat(1, 2.5, 'x') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 65 r64
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(concat(N'a', 'b') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select concat(N'a', 'b') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 66 r65
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(upper(cast('a' as char(3))) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select upper(cast('a' as char(3))) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 67 r66
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(string_agg(cast(x as varchar(10)), ',') as sql_variant) z from (values (1)) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select string_agg(cast(x as varchar(10)), ',') into #r from (values (1)) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 68 r67
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(string_agg(x, ',') as sql_variant) z from (values (cast('a' as nvarchar(10)))) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select string_agg(x, ',') into #r from (values (cast('a' as nvarchar(10)))) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 69 r68
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(format(1, 'N0') as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select format(1, 'N0') into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 70 r69
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(str(1.5) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select str(1.5) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 71 r70
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(space(3) as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select space(3) into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 72 r71
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as bit) + 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as bit) + 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 73 r72
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(cast(1 as bit) & 1 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select cast(1 as bit) & 1 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 74 r73
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(newid() as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select newid() into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 75 r74
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(@@rowcount as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select @@rowcount into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 76 r75
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(@@identity as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select @@identity into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 77 r76
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(scope_identity() as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select scope_identity() into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 78 r77
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(rand() as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select rand() into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 79 r78
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(pi() as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select pi() into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 80 r79
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(1 between 0 and 2.5 as sql_variant) z) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select 1 between 0 and 2.5 into #r; select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 81 r80
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(x as sql_variant) z from (select 1 union all select 2.5) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select x into #r from (select 1 union all select 2.5) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 82 r81
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(x as sql_variant) z from (select 'a' union all select N'bb') v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select x into #r from (select 'a' union all select N'bb') v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 83 r82
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(x as sql_variant) z from (select cast(1 as tinyint) union select cast(1 as smallint)) v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select x into #r from (select cast(1 as tinyint) union select cast(1 as smallint)) v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 84 r83
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(x as sql_variant) z from (select 'ab' union all select 'abcd') v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select x into #r from (select 'ab' union all select 'abcd') v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## result-types 85 r84
begin try select sql_variant_property(z, 'BaseType') bt, sql_variant_property(z, 'Precision') p, sql_variant_property(z, 'Scale') s, sql_variant_property(z, 'MaxLength') ml from (select cast(x as sql_variant) z from (select cast('ab' as char(2)) union all select 'abcd') v(x)) q; end try begin catch select error_number() en, error_message() em; end catch;
go
begin try select x into #r from (select cast('ab' as char(2)) union all select 'abcd') v(x); select type_name(system_type_id) t, max_length, precision, scale, is_nullable from tempdb.sys.columns where object_id = object_id('tempdb..#r'); end try begin catch select error_number() en, error_message() em; end catch;
go
