-- ## conversions 1
exec sp_describe_first_result_set N'select * from ai_generate_chunks(source = ''abc'', chunk_type = fixed, chunk_size = 2, overlap = 0, enable_chunk_set_id = 1)'
go
exec sp_describe_first_result_set N'select * from ai_generate_chunks(source = N''abc'', chunk_type = fixed, chunk_size = 2)'
go
exec sp_describe_first_result_set N'select * from ai_generate_chunks(source = cast(N''abc'' as nvarchar(max)), chunk_type = fixed, chunk_size = 2)'
go
exec sp_describe_first_result_set N'declare @c char(20) = ''abc'' select * from ai_generate_chunks(source = @c, chunk_type = fixed, chunk_size = 2)'
go
declare @c char(5) = 'abc' select chunk + '|', chunk_length from ai_generate_chunks(source = @c, chunk_type = fixed, chunk_size = 2)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = 0)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = 5, overlap = 51)
go
select * from ai_generate_chunks(source = 'abcdefghij', chunk_type = fixed, chunk_size = null)
go
select * from ai_generate_chunks(source = 123, chunk_type = fixed, chunk_size = 5)
go
declare @n int; select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = @n)
go
declare @o int; select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3, overlap = @o)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3, enable_chunk_set_id = 0)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3, enable_chunk_set_id = 2)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3, overlap = 10, enable_chunk_set_id = null)
go
declare @e bit = 1; select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3, enable_chunk_set_id = @e)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3, enable_chunk_set_id = 1, overlap = 10)
go
select chunk, chunk_offset, chunk_length, datalength(chunk) from ai_generate_chunks(source = N'a😀b😀c', chunk_type = fixed, chunk_size = 2)
go
select chunk, chunk_offset, chunk_length from ai_generate_chunks(source = N'a😀b😀c' collate Latin1_General_100_CI_AS_SC, chunk_type = fixed, chunk_size = 2)
go
select * from ai_generate_chunks(source = cast('a' as text), chunk_type = fixed, chunk_size = 2)
go
select * from ai_generate_chunks(source = cast('[1]' as json), chunk_type = fixed, chunk_size = 2)
go
select * from ai_generate_chunks(source = cast('<a/>' as xml), chunk_type = fixed, chunk_size = 2)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3) as x (a, b, c, d)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3) as x (a, b)
go
select * from ai_generate_chunks(source = 'ab' + 'cd', chunk_type = fixed, chunk_size = 1 + 1, overlap = 5 * 2)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = 'fixed', chunk_size = 3)
go
select * from ai_generate_chunks(source = 'abcd', chunk_type = [fixed], chunk_size = 3)
go
select * from dbo.ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3)
go
select ai_generate_chunks(source = 'abcd', chunk_type = fixed, chunk_size = 3)
go
select count(*), max(chunk_order), max(chunk_offset) from ai_generate_chunks(source = replicate(cast('ab ' as varchar(max)), 20000), chunk_type = fixed, chunk_size = 100, overlap = 10)
go
select * from ai_generate_chunks(source = 'abcdefg', chunk_type = fixed, chunk_size = 1, overlap = 50)
go
select chunk_offset from ai_generate_chunks(source = 'abcdefghijklmnopqrstuvwxyz', chunk_type = fixed, chunk_size = 7, overlap = 33)
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = cast(2 as bigint), overlap = cast(10 as tinyint))
go
select * from ai_generate_chunks(source = 'abc', chunk_type = fixed, chunk_size = cast(3000000000 as bigint))
go
select * from ai_generate_chunks(source = 'abc  ', chunk_type = fixed, chunk_size = 2)
go

-- ## conversions 2
select checksum(cast('a' as sql_variant)), checksum('a'), checksum(cast('ab' as sql_variant)), checksum('ab'), checksum(cast('abc' as sql_variant)), checksum('abc'), checksum(cast('' as sql_variant)), checksum('')
go
select checksum(cast(N'a' as sql_variant)), checksum(N'a'), checksum(cast(N'abc' as sql_variant)), checksum(N'abc'), checksum(cast('A' as sql_variant)), checksum(cast('a ' as sql_variant)), checksum(cast(cast('a' as char(5)) as sql_variant))
go
select checksum(cast('a' collate Latin1_General_CI_AS as sql_variant)), checksum('a' collate Latin1_General_CI_AS), checksum(cast('a' collate Latin1_General_BIN2 as sql_variant)), checksum('a' collate Latin1_General_BIN2), checksum(cast('abc' collate Latin1_General_BIN2 as sql_variant)), checksum('abc' collate Latin1_General_BIN2), checksum(cast(N'abc' collate Latin1_General_BIN2 as sql_variant)), checksum(N'abc' collate Latin1_General_BIN2)
go
select checksum(cast(0x61 as sql_variant)), checksum(0x61), checksum(cast(0x616263 as sql_variant)), checksum(0x616263), checksum(cast(0xBD as sql_variant)), checksum(0xBD), checksum(cast(cast(0xBD as binary(4)) as sql_variant))
go
select checksum(cast(5 as sql_variant)), checksum(5), checksum(cast(cast(5 as bigint) as sql_variant)), checksum(cast(5 as bigint)), checksum(cast(cast(5 as tinyint) as sql_variant)), checksum(cast(1.5 as sql_variant)), checksum(1.5), checksum(cast(1.5e0 as sql_variant)), checksum(1.5e0)
go
select checksum(cast(cast('2020-01-02' as datetime) as sql_variant)), checksum(cast('2020-01-02' as datetime)), checksum(cast(cast('2020-01-02' as date) as sql_variant)), checksum(cast('2020-01-02' as date)), checksum(cast(cast('10:20' as time) as sql_variant)), checksum(cast('10:20' as time)), checksum(cast(cast('6F9619FF-8B86-D011-B42D-00C04FC964FF' as uniqueidentifier) as sql_variant)), checksum(cast('6F9619FF-8B86-D011-B42D-00C04FC964FF' as uniqueidentifier))
go
select binary_checksum(cast('a' as sql_variant)), binary_checksum('a'), binary_checksum(cast('abc' as sql_variant)), binary_checksum('abc'), binary_checksum(cast(N'abc' as sql_variant)), binary_checksum(N'abc'), binary_checksum(cast('A' as sql_variant))
go
select checksum(cast(nchar(189) collate Latin1_General_BIN2 as sql_variant)), checksum(cast(cast(nchar(189) as varchar(5)) collate Latin1_General_BIN2 as sql_variant)), checksum(cast(cast(nchar(189) as varchar(5)) as sql_variant)), checksum(cast(nchar(189) as varchar(5))), checksum(cast(cast(N'½½' as varchar(5)) collate Latin1_General_BIN2 as sql_variant)), checksum(cast(N'½½' as varchar(5)) collate Latin1_General_BIN2)
go
select checksum(cast(null as sql_variant)), checksum(cast('a' as sql_variant), 1), checksum(1, cast('a' as sql_variant)), checksum(1, 'a')
go

-- ## conversions 3
select patindex(N'%b%' collate Latin1_General_100_CI_AS_SC, N'a😀b'), patindex(N'%b%', N'a😀b' collate Latin1_General_100_CI_AS_SC), patindex(N'%E%' collate Latin1_General_CS_AS, N'abcde'), patindex(N'%e%' collate Latin1_General_CI_AI, N'abé'), charindex(N'E' collate Latin1_General_CS_AS, N'abcde'), charindex(N'b' collate Latin1_General_100_CI_AS_SC, N'a😀b'), charindex(N'b', N'a😀b' collate Latin1_General_100_CI_AS_SC)
go
select iif(N'e' like N'[e' + nchar(0x301) + N']' collate Latin1_General_BIN2, 1, 0), iif(nchar(0x301) like N'[e' + nchar(0x301) + N']' collate Latin1_General_BIN2, 1, 0), iif(N'é' like N'[e' + nchar(0x301) + N']' collate Latin1_General_BIN2, 1, 0), iif(N'😀' like N'[😀][😀]' collate Latin1_General_BIN2, 1, 0), iif(N'😀' like N'[😀][😀]' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😀' like N'[^a][^a]' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😀' like N'__' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😎' like N'%[😀-😏]%' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😎' like N'[😀-😏]' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'a' like N'[a😀-b]' collate Latin1_General_CI_AS, 1, 0), iif(N'-' like N'[a😀-b]' collate Latin1_General_CI_AS, 1, 0), iif(N'c' like N'[😀-d]' collate Latin1_General_CI_AS, 1, 0), iif(N'c' like N'[a-😀]' collate Latin1_General_CI_AS, 1, 0)
go
select iif(N' ' like N'[😀]', 1, 0), iif(N'' like N'[😀]', 1, 0), iif(N'b' like N'[😀b]', 1, 0), iif(N'😀b' like N'[b]', 1, 0), iif(N'😀b' like N'[😀b]', 1, 0), iif(N'😀b' like N'[^b]', 1, 0), iif(N'😀c' like N'[^b]', 1, 0), iif(N'b😀' like N'[b]', 1, 0), iif(N'c' like N'[^😀]', 1, 0), iif(N'😀' like N'[^😀]', 1, 0), iif(N'a c' like N'a[😀]c', 1, 0), iif(N'ac' like N'a[😀]c', 1, 0), iif(N' ' like N'%[' + nchar(888) + N']%', 1, 0), iif(N' ' like N'[' + nchar(0x200D) + N']', 1, 0)
go
select datalength(replicate(cast(N'é' as varchar(9)) collate Latin1_General_100_CI_AS_SC_UTF8, 5000)), datalength(replicate(cast(N'é' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)), 5000)), datalength(cast(replicate(N'é', 4000) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(8000)) + 'abc'), datalength(concat(cast(replicate(N'é', 4000) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(8000)), 'abc')), datalength(replace(cast(replicate(N'e', 4000) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(8000)), 'e', cast(N'日' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)))), datalength(stuff(cast(replicate(N'é', 4000) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(8000)), 1, 1, cast(N'日' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)))), datalength(upper(cast(replicate(N'é', 4000) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(8000))))
go
select convert(varchar(400), cast(cast(N'x' + nchar(0xD83D) + N'y' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)) as varbinary(200)), 2), convert(varchar(400), cast(cast(nchar(0xDE00) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)) as varbinary(200)), 2), convert(varchar(400), cast(cast(nchar(0xD83D) + nchar(0xD83D) + nchar(0xDE00) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(19)) as varbinary(200)), 2), convert(varchar(400), cast(cast(nchar(0xD83D) + nchar(0xD83D) + nchar(0xDE00) collate Latin1_General_100_BIN2_UTF8 as varchar(19)) as varbinary(200)), 2), convert(varchar(400), cast(cast(nchar(0xD83D) + N'a' collate Latin1_General_100_CI_AS_SC_UTF8 as char(4)) as varbinary(200)), 2), convert(varchar(400), cast(cast(nchar(0xD83D) + N'a' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(3)) as varbinary(200)), 2), convert(varchar(400), cast(cast(nchar(0xD83D) + N'a' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(2)) as varbinary(200)), 2)
go
declare @t table (u varchar(20) collate Latin1_General_100_CI_AS_SC_UTF8, b varchar(20) collate Latin1_General_100_BIN2_UTF8); insert @t values (nchar(0xD83D) + N'a', nchar(0xD83D) + N'a'); insert @t select n, n from (select nchar(0xDE00) + N'b' n) q; declare @p nvarchar(9) = nchar(0xD83D) + N'c'; insert @t values (@p, @p); update @t set u = @p + N'd' where u like N'%b'; select convert(varchar(400), cast(u as varbinary(200)), 2), convert(varchar(400), cast(b as varbinary(200)), 2), unicode(u), iif(u = @p, 1, 0), iif(u = nchar(0xFFFD) + N'c', 1, 0), iif(b = @p, 1, 0) from @t
go
declare @t table (u varchar(20) collate Latin1_General_100_CI_AS_SC_UTF8, b varchar(20) collate Latin1_General_100_BIN2_UTF8); insert @t values (N'a❤️b👍🏽', N'a❤️b👍🏽'); select len(u), len(b), convert(varchar(400), cast(substring(u, 2, 1) as varbinary(200)), 2), convert(varchar(400), cast(stuff(u, 2, 1, N'x') as varbinary(200)), 2), convert(varchar(400), cast(right(u, 3) as varbinary(200)), 2), charindex('b', u), charindex(N'b', b), patindex('%b%', u), convert(varchar(400), cast(translate(u, N'❤', N'z') as varbinary(200)), 2), convert(varchar(400), cast(reverse(b) as varbinary(200)), 2), convert(varchar(400), cast(left(b, 2) as varbinary(200)), 2), iif(u like N'a_b%', 1, 0), iif(b like N'a_b%', 1, 0), iif(b like N'a__b%', 1, 0), convert(varchar(400), cast(replace(u, N'❤', N'z') as varbinary(200)), 2), convert(varchar(400), cast(replace(u, 'a', '') as varbinary(200)), 2), convert(varchar(400), cast(trim('a' from u) as varbinary(200)), 2), unicode(substring(u, 2, 1)), iif(substring(u, 2, 1) = N'❤', 1, 0), convert(varchar(400), cast(cast(u as nvarchar(2)) as varbinary(200)), 2), convert(varchar(400), cast(cast(u as nvarchar(3)) as varbinary(200)), 2), convert(varchar(400), cast(cast(b as nvarchar(6)) as varbinary(200)), 2), convert(varchar(400), cast(cast(u as varchar(7)) as varbinary(200)), 2), convert(varchar(400), cast(cast(b as varchar(6)) as varbinary(200)), 2) from @t
go
declare @t table (n nvarchar(20) collate Latin1_General_100_BIN2_UTF8); insert @t values (N'a😀b'); select convert(varchar(400), cast(cast(n as nvarchar(2)) as varbinary(200)), 2), convert(varchar(400), cast(cast(n as nchar(2)) as varbinary(200)), 2), len(n) from @t
go
select convert(varchar(400), cast(cast(N'a😀' collate Latin1_General_100_CI_AS_SC as nchar(2)) as varbinary(200)), 2), len(cast(N'a😀' collate Latin1_General_100_CI_AS_SC as nchar(2)) + N'|'), convert(varchar(400), cast(convert(nchar(2), N'a😀' collate Latin1_General_100_CI_AS_SC) as varbinary(200)), 2), convert(varchar(400), cast(cast(cast(N'a😀' as nvarchar(max)) collate Latin1_General_100_CI_AS_SC as nvarchar(2)) as varbinary(200)), 2), convert(varchar(400), cast(cast(N'a😀' as nvarchar(2)) collate Latin1_General_100_CI_AS_SC as varbinary(200)), 2), convert(varchar(400), cast(left(N'a😀' collate Latin1_General_100_CI_AS_SC, 2) as varbinary(200)), 2)
go
create table s6 (n nvarchar(30) collate Latin1_General_100_CI_AS_SC); insert s6 values (N'a;😀b;c'); select convert(varchar(400), cast(value as varbinary(200)), 2) from s6 cross apply string_split(n, ';')
go
select value from string_split('a b', N' ') union all select value from string_split(N'c d', ' ')
go
select sql_variant_property(value, 'BaseType'), sql_variant_property(value, 'MaxLength') from string_split(cast('a b' as varchar(50)), N' ')
go
select sql_variant_property(value, 'BaseType'), sql_variant_property(value, 'MaxLength') from string_split(cast('a b' as varchar(50)), ' ')
go
select sql_variant_property(value, 'BaseType'), sql_variant_property(value, 'MaxLength') from string_split(cast('a b' as char(50)), ' ')
go
select sql_variant_property(value, 'BaseType'), sql_variant_property(value, 'MaxLength') from string_split(cast('a b' as char(50)), N' ')
go
select sql_variant_property(value, 'BaseType'), sql_variant_property(value, 'MaxLength') from string_split(cast('a b' as nchar(50)), ' ')
go
declare @s nchar(1) = N' '; select datalength(value), value from string_split(cast('a b' as varchar(50)), @s)
go
exec sp_describe_first_result_set N'select * from string_split(cast(''a b'' as varchar(5000)), N'' '')'
go
exec sp_describe_first_result_set N'select * from string_split(cast(''a b'' as varchar(max)), N'' '')'
go
select checksum(N'a' + nchar(0x200D) + N'b'), checksum(N'a' + nchar(888) + N'b'), checksum(N'ab'), checksum(N'ab' collate Latin1_General_100_CI_AS), checksum(N'a' + nchar(0x200D) + N'b' collate Latin1_General_100_CI_AS), checksum(N'a' + nchar(0xFE0F) + N'b' collate Latin1_General_100_CI_AS_SC), checksum(N'😀ab')
go

-- ## conversions 4
begin try select vector_distance('nope', cast('[1,2]' as vector(2)), cast('[1,2]' as vector(2))) x end try begin catch select error_number(), xact_state() end catch
go
declare @m varchar(20) = 'nope'; begin try select vector_distance(@m, cast('[1,2]' as vector(2)), cast('[1,2]' as vector(2))) x end try begin catch select error_number(), xact_state() end catch
go
begin tran; select vector_distance('nope', cast('[1,2]' as vector(2)), cast('[1,2]' as vector(2))) x; select @@trancount; rollback
go
select 1; select vector_distance('nope', cast('[1,2]' as vector(2)), cast('[1,2]' as vector(2))) x
go
if 1 = 0 select vector_distance('nope', cast('[1,2]' as vector(2)), cast('[1,2]' as vector(2))) x
go
select count(*) from fn_helpcollations()
go
select name, description from fn_helpcollations() where name like '%EBCDIC930%'
go
select * from openjson('{"a%":[1],"ab":[2],"a_":[3],"a[b":[4]}', '$."a%"')
go
select * from openjson('{"ab":[2],"a%":[1]}', '$."a%"')
go
select * from openjson('{"ab":[2],"a_":[3]}', '$."a_"')
go
select * from openjson('{"ab":{"x":1},"a%":{"x":2}}') with (v int '$."a%".x')
go
select left_shift(cast(1 as int), 40), right_shift(cast(-1 as int), 33), left_shift(cast(1 as int), -1), left_shift(cast(0x01 as varbinary(1)), 100000)
go

-- ## conversions 5
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as date), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as smalldatetime), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(3)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetime2(7)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as datetimeoffset(3)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(3)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(minute, 7, cast('10:20:30' as time(7)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as varchar(30)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast('2024-03-05' as nvarchar(30)), cast(1 as int)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as date)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as datetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as smalldatetime)), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as datetime2(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as datetime2(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as datetimeoffset(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('01:00' as time(3))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('01:00' as time(7))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as varchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast('2020-01-01' as nvarchar(30))), 121) a
go
select convert(varchar(40), date_bucket(day, 7, cast(1 as int), cast(1 as int)), 121) a
go
select date_bucket(day, 7, '2024-03-05', '2020-01-01') a
go
select date_bucket(day, 7, cast('2024-03-05' as date), '2020-01-01') a
go
select date_bucket(day, 7, '2024-03-05', cast('2020-01-01' as date)) a
go
select date_bucket(day, 7, cast('2024-03-05' as date), null) a
go
select date_bucket(day, 7, cast('2024-03-05' as datetime2), getdate()) a
go
select date_bucket(day, 7, null, null) a
go
select date_bucket(day, 7, null, cast('2020-01-01' as date)) a
go

-- ## conversions 6
create table base (i int)
go
create table w0 (a rowversion, c as concat(a, 'x'), p as concat_ws('-', a, 'xy'), q as concat(a, a), r as isnull(convert(varchar(9), a), '')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w0') and is_computed = 1 order by column_id
go
create table w01 (a rowversion, n as concat(a, N'x'))
go
create table w02 (v sql_variant, c as convert(varchar(30), v, 121) persisted)
go
create table w03 (v sql_variant, i int, c as convert(sql_variant, i) persisted, d as isnull(v, 1) persisted)
go
create table w04 (v sql_variant, c as try_convert(int, v) persisted)
go
create table w05 (v sql_variant, c as convert(int, isnull(v, 1)) persisted)
go
create table w16 (a smallmoney, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w16') and is_computed = 1 order by column_id
go
create table w17 (a numeric(5, 5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w17') and is_computed = 1 order by column_id
go
create table w18 (a datetime, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w18') and is_computed = 1 order by column_id
go
create table w19 (a datetime2(3), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w19') and is_computed = 1 order by column_id
go
create table w20 (a smallint, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w20') and is_computed = 1 order by column_id
go
create table w21 (a char(5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w21') and is_computed = 1 order by column_id
go
create table w22 (a nchar(5), c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w22') and is_computed = 1 order by column_id
go
create table w23 (a sysname, c as concat(a, 'x'), n as concat(a, N'x'), p as concat_ws('-', a, 'xy')); select name, type_name(user_type_id), max_length from sys.columns where object_id = object_id('w23') and is_computed = 1 order by column_id
go
select concat(cast(0x0000000000000A41 as rowversion), 'x'), datalength(concat(cast(0x4142434400000A41 as rowversion), 'x'))
go
select concat(cast(0x0000000000000A41 as rowversion), N'x')
go
create table s1 (a int null sparse)
go
create table s2 (a int default 1 sparse)
go
create table s3 (a int not null sparse)
go
create table s4 (a int constraint q check (a > 1) sparse)
go
create table s5 (a varchar(5) collate Latin1_General_CI_AS sparse null)
go
create table s6 (a varchar(5) sparse collate Latin1_General_CI_AS null)
go
create table s7 (a int unique sparse)
go
create table s8 (a varchar(5) null collate Latin1_General_CI_AS)
go
create table s9 (a varchar(5) not null collate Latin1_General_CI_AS)
go
create table t1 (a varchar(5) default 'x' collate Latin1_General_CI_AS)
go
create table t2 (a int null identity)
go
create table t3 (a int not null identity)
go
create table t4 (a int default 1 identity)
go
create table t5 (a int primary key identity)
go
create table t6 (a uniqueidentifier not null rowguidcol)
go
create table t9 (a int identity not null primary key)
go
create table u1 (a int check (a > 1) identity)
go
create table u2 (a varchar(5) unique collate Latin1_General_CI_AS)
go
create table u3 (a int identity not null not for replication)
go
create table u4 (a uniqueidentifier rowguidcol not null)
go
create table u5 (a uniqueidentifier primary key rowguidcol)
go

-- ## conversions 7
create table a1 (x int, index i (x) where x is not null, y int)
go
create table a2 (x int, index i (x) where x is not null, c as (x + 1))
go
create table a3 (x int, index i (x) where x is not null, c2 as (convert(varchar(10), x)))
go
create table a4 (x int, index i (x) where x > 1, c2 as (convert(varchar(10), x)))
go
create table a5 (b varbinary(16) not null primary key nonclustered, c1x int, index ix0 (c1x desc) where C1X is not null, c2 as (convert(varchar(10), c1x)))
go
create table a6 (x int, index i (x) where x is not null and x > 1, c2 as (convert(varchar(10), x)))
go
create table a7 (x int, index i (x) where x is not null, primary key (y), y int not null)
go
create table a8 (x int check (x is not null), c2 as x)
go
create table a9 (x int index i where x is not null, y int)
go
create table b1 (v varchar(max), n nvarchar(max), s varchar(20), b varbinary(max), t text, x xml, c1 as isnull(v, 0), c2 as isnull(v, 'x'), c3 as isnull(v, N'x'), c4 as isnull(n, 0), c5 as isnull(n, 'x'), c6 as isnull(s, 0), c7 as isnull(b, 0x01), c8 as isnull(convert(varchar(max), s), 'x'), c9 as isnull(v, s), d1 as isnull(v, convert(varchar(max), 'x')), d2 as isnull(s, convert(varchar(max), 'x')), d3 as isnull(v, getdate()), d4 as isnull(n, N'x'), d5 as isnull(b, 1), d6 as concat(v, 'a'), d7 as isnull(s, N'x'), d8 as coalesce(v, 'x'), d9 as isnull(convert(nvarchar(max), s), 'x'))
go
select name, is_nullable from sys.columns where object_id = object_id('b1') and is_computed = 1 order by column_id
go
create table b2 (r rowversion sparse null)
go
create table b3 (r rowversion null); alter table b3 alter column r add sparse
go
create table b4 (g uniqueidentifier sparse null, h hierarchyid sparse null, v sql_variant sparse null, x xml sparse null, m varchar(max) sparse null, vb varbinary(max) sparse null)
go

-- ## conversions 8
select datalength(replace('A' + char(0), 'A', 'B')), datalength(replace('A' + char(0) + 'c', 'A', 'B')), datalength(replace(N'A' + nchar(0), N'A', N'B')), datalength(replace('xA' + char(0) + 'A', 'A', 'BB'))
go
select datalength(replace(0x4100, 'A', 'B')), datalength(replace(0x410041, 'A', '')), datalength(replace(0x00, 'A', 'B')), datalength(replace(0x0041, 'A', 'B'))
go
select datalength(translate('A' + char(0) + 'c', 'A', 'B')), datalength(translate(0x4100, 'A', 'B')), datalength(translate(0x4100, N'A', N'B')), datalength(translate(N'A' + nchar(0), 'A', 'B'))
go
select translate(0x414243, 'AB', 'xy'), translate('ABC', 0x4142, 0x7879)
go
select charindex('A', 0x0041), charindex(0x41, 'xA'), charindex('A' + char(0), 'xA' + char(0)), stuff(0x414243, 1, 1, 'z'), datalength(stuff(0x410043, 1, 1, 'z'))
go
create table t (b varbinary(5), c binary(3)); insert t values (0x410042, 0x4100); select datalength(translate(b, 'A', 'z')), datalength(replace(b, 'A', 'z')), datalength(replace(c, 'A', 'zz')), translate(c, 'A', 'z'), len(c), len(b) from t
go
select quotename(cast(0x41 as rowversion))
go
select datalength(substring(cast(0x4142434445464748 as rowversion), 2, 10)); select substring(cast(0x4142434445464748 as rowversion), 2, 10) x into y1; select max_length from sys.columns where object_id = object_id('y1')
go

-- ## conversions 9
create table em (id int identity primary key, n nvarchar(40), v varchar(40), u varchar(60) collate Latin1_General_100_CI_AS_SC_UTF8, s nvarchar(40) collate Latin1_General_100_CI_AS_SC, m nvarchar(max), c nchar(8))
go
insert em (n, v, u, s, m, c) select x, x, x, x, x, left(x, 8) from (values (N'Hi 😀!'), (N'😀'), (N'❤️ you'), (N'👨‍👩‍👧 fam'), (N'a👍🏽b'), (N'🇫🇮 é ñ'), (N'x' + nchar(0xD83D) + N'y'), (N'plain'), (N'Zoë 𝒜𝒷 𠀀'), (N'1️⃣ 2'), (N'  😀  ')) q (x)
go
select id, convert(varchar(400), cast(upper(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(lower(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(n, 4) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(right(n, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(substring(n, 2, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(reverse(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(ltrim(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(rtrim(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(trim(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(stuff(n, 2, 2, N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(quotename(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(string_escape(n, 'json') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat(n, N'|', n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(n + N'!' as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(replicate(n, 2) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(n as varchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(n as nvarchar(4)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(n as varchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(n as nchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(n as char(6)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(convert(varbinary(60), n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(hashbytes('md5', n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(isnull(n, N'') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(coalesce(n, N'q') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(nullif(n, N'😀') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(format(0, n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat_ws(N'😀', n, n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(translate(n, N'aé', N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(n as varbinary(80)) as nvarchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(n as xml) as nvarchar(max)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(parsename(n, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(base64_encode(cast(n as varbinary(40))) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(n, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(unistr(n) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(space(1) + n as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(iif(n > N'a', n, N'') as varbinary(200)), 2) from em order by id
go
select id, len(n) from em order by id
go
select id, datalength(n) from em order by id
go
select id, unicode(n) from em order by id
go
select id, ascii(n) from em order by id
go
select id, charindex(N' ', n) from em order by id
go
select id, charindex(N'y', n) from em order by id
go
select id, patindex(N'%[a-z]%', n) from em order by id
go
select id, soundex(n) from em order by id
go
select id, isnumeric(n) from em order by id
go
select id, try_cast(n as int) from em order by id
go
select id, checksum(n) from em order by id
go
select id, binary_checksum(n) from em order by id
go
select id, case when n like N'%😀%' then 1 else 0 end from em order by id
go
select id, case when n like N'%[😀]%' then 1 else 0 end from em order by id
go
select id, case when n like N'_' then 1 else 0 end from em order by id
go
select id, isjson(n) from em order by id
go
select id, try_cast(n as uniqueidentifier) from em order by id
go
select id, difference(n, N'you') from em order by id
go
select id, case when n = N'😀' then 1 else 0 end from em order by id
go
select id, case when n in (N'😀', N'plain') then 1 else 0 end from em order by id
go
select convert(varchar(400), cast(string_agg(cast(n as nvarchar(max)), N'·') within group (order by id) as varbinary(200)), 2) from em
go
select id, convert(varchar(400), cast(value as varbinary(200)), 2) from em cross apply string_split(n, N' ', 1) order by id, ordinal
go
select count(distinct n), min(len(n)) from em
go
select string_agg(id, ',') within group (order by n, id) from em
go
select min(n), max(n) from em where id <> 7
go
select string_agg(k, ';') within group (order by k) from (select count(*) * 100 + min(id) k from em group by n) q
go
select id, convert(varchar(400), cast(upper(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(lower(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(v, 4) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(right(v, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(substring(v, 2, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(reverse(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(ltrim(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(rtrim(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(trim(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(stuff(v, 2, 2, N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(quotename(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(string_escape(v, 'json') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat(v, N'|', v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(v + N'!' as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(replicate(v, 2) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(v as varchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(v as nvarchar(4)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(v as varchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(v as nchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(v as char(6)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(convert(varbinary(60), v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(hashbytes('md5', v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(isnull(v, N'') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(coalesce(v, N'q') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(nullif(v, N'😀') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(format(0, v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat_ws(N'😀', v, v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(translate(v, N'aé', N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(v as varbinary(80)) as nvarchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(v as xml) as nvarchar(max)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(parsename(v, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(base64_encode(cast(v as varbinary(40))) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(v, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(unistr(v) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(space(1) + v as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(iif(v > N'a', v, N'') as varbinary(200)), 2) from em order by id
go
select id, len(v) from em order by id
go
select id, datalength(v) from em order by id
go
select id, unicode(v) from em order by id
go
select id, ascii(v) from em order by id
go
select id, charindex(N' ', v) from em order by id
go
select id, charindex(N'y', v) from em order by id
go
select id, patindex(N'%[a-z]%', v) from em order by id
go
select id, soundex(v) from em order by id
go
select id, isnumeric(v) from em order by id
go
select id, try_cast(v as int) from em order by id
go
select id, checksum(v) from em order by id
go
select id, binary_checksum(v) from em order by id
go
select id, case when v like N'%😀%' then 1 else 0 end from em order by id
go
select id, case when v like N'%[😀]%' then 1 else 0 end from em order by id
go
select id, case when v like N'_' then 1 else 0 end from em order by id
go
select id, isjson(v) from em order by id
go
select id, try_cast(v as uniqueidentifier) from em order by id
go
select id, difference(v, N'you') from em order by id
go
select id, case when v = N'😀' then 1 else 0 end from em order by id
go
select id, case when v in (N'😀', N'plain') then 1 else 0 end from em order by id
go
select convert(varchar(400), cast(string_agg(cast(v as nvarchar(max)), N'·') within group (order by id) as varbinary(200)), 2) from em
go
select id, convert(varchar(400), cast(value as varbinary(200)), 2) from em cross apply string_split(v, N' ', 1) order by id, ordinal
go
select count(distinct v), min(len(v)) from em
go
select string_agg(id, ',') within group (order by v, id) from em
go
select min(v), max(v) from em where id <> 7
go
select string_agg(k, ';') within group (order by k) from (select count(*) * 100 + min(id) k from em group by v) q
go
select id, convert(varchar(400), cast(upper(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(lower(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(u, 4) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(right(u, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(substring(u, 2, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(reverse(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(ltrim(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(rtrim(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(trim(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(stuff(u, 2, 2, N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(quotename(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(string_escape(u, 'json') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat(u, N'|', u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(u + N'!' as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(replicate(u, 2) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(u as varchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(u as nvarchar(4)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(u as varchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(u as nchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(u as char(6)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(convert(varbinary(60), u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(hashbytes('md5', u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(isnull(u, N'') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(coalesce(u, N'q') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(nullif(u, N'😀') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(format(0, u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat_ws(N'😀', u, u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(translate(u, N'aé', N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(u as varbinary(80)) as nvarchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(u as xml) as nvarchar(max)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(parsename(u, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(base64_encode(cast(u as varbinary(40))) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(u, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(unistr(u) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(space(1) + u as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(iif(u > N'a', u, N'') as varbinary(200)), 2) from em order by id
go
select id, len(u) from em order by id
go
select id, datalength(u) from em order by id
go
select id, unicode(u) from em order by id
go
select id, ascii(u) from em order by id
go
select id, charindex(N' ', u) from em order by id
go
select id, charindex(N'y', u) from em order by id
go
select id, patindex(N'%[a-z]%', u) from em order by id
go
select id, soundex(u) from em order by id
go
select id, isnumeric(u) from em order by id
go
select id, try_cast(u as int) from em order by id
go
select id, checksum(u) from em order by id
go
select id, binary_checksum(u) from em order by id
go
select id, case when u like N'%😀%' then 1 else 0 end from em order by id
go
select id, case when u like N'%[😀]%' then 1 else 0 end from em order by id
go
select id, case when u like N'_' then 1 else 0 end from em order by id
go
select id, isjson(u) from em order by id
go
select id, try_cast(u as uniqueidentifier) from em order by id
go
select id, difference(u, N'you') from em order by id
go
select id, case when u = N'😀' then 1 else 0 end from em order by id
go
select id, case when u in (N'😀', N'plain') then 1 else 0 end from em order by id
go
select convert(varchar(400), cast(string_agg(cast(u as nvarchar(max)), N'·') within group (order by id) as varbinary(200)), 2) from em
go
select id, convert(varchar(400), cast(value as varbinary(200)), 2) from em cross apply string_split(u, N' ', 1) order by id, ordinal
go
select count(distinct u), min(len(u)) from em
go
select string_agg(id, ',') within group (order by u, id) from em
go
select min(u), max(u) from em where id <> 7
go
select string_agg(k, ';') within group (order by k) from (select count(*) * 100 + min(id) k from em group by u) q
go
select id, convert(varchar(400), cast(upper(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(lower(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(s, 4) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(right(s, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(substring(s, 2, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(reverse(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(ltrim(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(rtrim(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(trim(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(stuff(s, 2, 2, N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(quotename(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(string_escape(s, 'json') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat(s, N'|', s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(s + N'!' as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(replicate(s, 2) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(s as varchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(s as nvarchar(4)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(s as varchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(s as nchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(s as char(6)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(convert(varbinary(60), s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(hashbytes('md5', s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(isnull(s, N'') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(coalesce(s, N'q') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(nullif(s, N'😀') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(format(0, s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat_ws(N'😀', s, s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(translate(s, N'aé', N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(s as varbinary(80)) as nvarchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(s as xml) as nvarchar(max)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(parsename(s, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(base64_encode(cast(s as varbinary(40))) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(s, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(unistr(s) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(space(1) + s as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(iif(s > N'a', s, N'') as varbinary(200)), 2) from em order by id
go
select id, len(s) from em order by id
go
select id, datalength(s) from em order by id
go
select id, unicode(s) from em order by id
go
select id, ascii(s) from em order by id
go
select id, charindex(N' ', s) from em order by id
go
select id, charindex(N'y', s) from em order by id
go
select id, patindex(N'%[a-z]%', s) from em order by id
go
select id, soundex(s) from em order by id
go
select id, isnumeric(s) from em order by id
go
select id, try_cast(s as int) from em order by id
go
select id, checksum(s) from em order by id
go
select id, binary_checksum(s) from em order by id
go
select id, case when s like N'%😀%' then 1 else 0 end from em order by id
go
select id, case when s like N'%[😀]%' then 1 else 0 end from em order by id
go
select id, case when s like N'_' then 1 else 0 end from em order by id
go
select id, isjson(s) from em order by id
go
select id, try_cast(s as uniqueidentifier) from em order by id
go
select id, difference(s, N'you') from em order by id
go
select id, case when s = N'😀' then 1 else 0 end from em order by id
go
select id, case when s in (N'😀', N'plain') then 1 else 0 end from em order by id
go
select convert(varchar(400), cast(string_agg(cast(s as nvarchar(max)), N'·') within group (order by id) as varbinary(200)), 2) from em
go
select id, convert(varchar(400), cast(value as varbinary(200)), 2) from em cross apply string_split(s, N' ', 1) order by id, ordinal
go
select count(distinct s), min(len(s)) from em
go
select string_agg(id, ',') within group (order by s, id) from em
go
select min(s), max(s) from em where id <> 7
go
select string_agg(k, ';') within group (order by k) from (select count(*) * 100 + min(id) k from em group by s) q
go
select id, convert(varchar(400), cast(upper(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(lower(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(m, 4) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(right(m, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(substring(m, 2, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(reverse(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(ltrim(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(rtrim(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(trim(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(stuff(m, 2, 2, N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(quotename(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(string_escape(m, 'json') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat(m, N'|', m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(m + N'!' as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(replicate(m, 2) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(m as varchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(m as nvarchar(4)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(m as varchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(m as nchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(m as char(6)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(convert(varbinary(60), m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(hashbytes('md5', m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(isnull(m, N'') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(coalesce(m, N'q') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(nullif(m, N'😀') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(format(0, m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat_ws(N'😀', m, m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(translate(m, N'aé', N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(m as varbinary(80)) as nvarchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(m as xml) as nvarchar(max)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(parsename(m, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(base64_encode(cast(m as varbinary(40))) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(m, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(unistr(m) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(space(1) + m as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(iif(m > N'a', m, N'') as varbinary(200)), 2) from em order by id
go
select id, len(m) from em order by id
go
select id, datalength(m) from em order by id
go
select id, unicode(m) from em order by id
go
select id, ascii(m) from em order by id
go
select id, charindex(N' ', m) from em order by id
go
select id, charindex(N'y', m) from em order by id
go
select id, patindex(N'%[a-z]%', m) from em order by id
go
select id, soundex(m) from em order by id
go
select id, isnumeric(m) from em order by id
go
select id, try_cast(m as int) from em order by id
go
select id, checksum(m) from em order by id
go
select id, binary_checksum(m) from em order by id
go
select id, case when m like N'%😀%' then 1 else 0 end from em order by id
go
select id, case when m like N'%[😀]%' then 1 else 0 end from em order by id
go
select id, case when m like N'_' then 1 else 0 end from em order by id
go
select id, isjson(m) from em order by id
go
select id, try_cast(m as uniqueidentifier) from em order by id
go
select id, difference(m, N'you') from em order by id
go
select id, case when m = N'😀' then 1 else 0 end from em order by id
go
select id, case when m in (N'😀', N'plain') then 1 else 0 end from em order by id
go
select convert(varchar(400), cast(string_agg(cast(m as nvarchar(max)), N'·') within group (order by id) as varbinary(200)), 2) from em
go
select id, convert(varchar(400), cast(value as varbinary(200)), 2) from em cross apply string_split(m, N' ', 1) order by id, ordinal
go
select count(distinct m), min(len(m)) from em
go
select string_agg(id, ',') within group (order by m, id) from em
go
select min(m), max(m) from em where id <> 7
go
select string_agg(k, ';') within group (order by k) from (select count(*) * 100 + min(id) k from em group by m) q
go
select id, convert(varchar(400), cast(upper(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(lower(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(c, 4) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(right(c, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(substring(c, 2, 3) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(reverse(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(ltrim(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(rtrim(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(trim(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(stuff(c, 2, 2, N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(quotename(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(string_escape(c, 'json') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat(c, N'|', c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(c + N'!' as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(replicate(c, 2) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(c as varchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(c as nvarchar(4)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(c as varchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(c as nchar(5)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(c as char(6)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(convert(varbinary(60), c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(hashbytes('md5', c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(isnull(c, N'') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(coalesce(c, N'q') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(nullif(c, N'😀') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(format(0, c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(concat_ws(N'😀', c, c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(translate(c, N'aé', N'zz') as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(c as varbinary(80)) as nvarchar(40)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(cast(cast(c as xml) as nvarchar(max)) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(parsename(c, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(base64_encode(cast(c as varbinary(40))) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(left(c, 1) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(unistr(c) as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(space(1) + c as varbinary(200)), 2) from em order by id
go
select id, convert(varchar(400), cast(iif(c > N'a', c, N'') as varbinary(200)), 2) from em order by id
go
select id, len(c) from em order by id
go
select id, datalength(c) from em order by id
go
select id, unicode(c) from em order by id
go
select id, ascii(c) from em order by id
go
select id, charindex(N' ', c) from em order by id
go
select id, charindex(N'y', c) from em order by id
go
select id, patindex(N'%[a-z]%', c) from em order by id
go
select id, soundex(c) from em order by id
go
select id, isnumeric(c) from em order by id
go
select id, try_cast(c as int) from em order by id
go
select id, checksum(c) from em order by id
go
select id, binary_checksum(c) from em order by id
go
select id, case when c like N'%😀%' then 1 else 0 end from em order by id
go
select id, case when c like N'%[😀]%' then 1 else 0 end from em order by id
go
select id, case when c like N'_' then 1 else 0 end from em order by id
go
select id, isjson(c) from em order by id
go
select id, try_cast(c as uniqueidentifier) from em order by id
go
select id, difference(c, N'you') from em order by id
go
select id, case when c = N'😀' then 1 else 0 end from em order by id
go
select id, case when c in (N'😀', N'plain') then 1 else 0 end from em order by id
go
select convert(varchar(400), cast(string_agg(cast(c as nvarchar(max)), N'·') within group (order by id) as varbinary(200)), 2) from em
go
select id, convert(varchar(400), cast(value as varbinary(200)), 2) from em cross apply string_split(c, N' ', 1) order by id, ordinal
go
select count(distinct c), min(len(c)) from em
go
select string_agg(id, ',') within group (order by c, id) from em
go
select min(c), max(c) from em where id <> 7
go
select string_agg(k, ';') within group (order by k) from (select count(*) * 100 + min(id) k from em group by c) q
go
select convert(varchar(400), cast((select id, n from em where id <> 7 for json path) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select id, v, u from em where id <> 7 for json path) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select n as [😀key] from em where id = 1 for json path) as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_object('a': N'😀', N'k😀': 1) as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_array(N'😀', N'é') as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_modify(N'{"a":"x"}', '$.a', N'😀') as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_modify(N'{}', N'$."😀"', 1) as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_value(N'{"a":"\ud83d\ude00"}', '$.a') as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_value(N'{"😀":"v"}', N'$."😀"') as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_query(N'{"a":["😀"]}', '$.a') as varbinary(200)), 2)
go
select convert(varchar(400), cast(cast(cast(N'{"a":"\ud83d\ude00"}' as json) as nvarchar(100)) as varbinary(200)), 2)
go
select convert(varchar(400), cast(cast(cast(N'{"a":"\ud83d"}' as json) as nvarchar(100)) as varbinary(200)), 2)
go
select convert(varchar(400), cast(json_value(N'{"a":"\ud83d"}', '$.a') as varbinary(200)), 2)
go
select convert(varchar(400), cast((select n from em where id <> 7 for xml path('r')) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select n as [@a] from em where id <> 7 for xml path('r')) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select n from em where id = 1 for xml auto) as varbinary(200)), 2)
go
select convert(varchar(400), cast(cast(N'<a>😀</a>' as xml).value('(/a)[1]', 'nvarchar(9)') as varbinary(200)), 2)
go
select convert(varchar(400), cast(cast(N'<a>&#128512;</a>' as xml).value('(/a)[1]', 'nvarchar(9)') as varbinary(200)), 2)
go
select convert(varchar(400), cast(cast(cast(N'<a>&#x1F600;</a>' as xml) as nvarchar(90)) as varbinary(200)), 2)
go
select cast(N'<a>😀b</a>' as xml).value('string-length((/a)[1])', 'int')
go
select convert(varchar(400), cast(cast(N'<a>😀b</a>' as xml).value('substring((/a)[1], 2, 1)', 'nvarchar(5)') as varbinary(200)), 2)
go
select cast(N'<a>😀b</a>' as xml).value('contains((/a)[1], "😀")', 'bit')
go
select decompress(compress(N'😀'))
go
select convert(varchar(400), cast(cast(decompress(compress(N'a😀')) as nvarchar(9)) as varbinary(200)), 2)
go
select convert(varchar(400), cast(unistr(N'\+01F600') as varbinary(200)), 2)
go
select convert(varchar(400), cast(unistr(N'\D83D\DE00') as varbinary(200)), 2)
go
select convert(varchar(400), cast(nchar(128512) as varbinary(200)), 2)
go
select convert(varchar(400), cast(nchar(128512 collate Latin1_General_100_CI_AS_SC) as varbinary(200)), 2)
go
select char(240)+char(159)
go
select convert(varchar(400), cast((select value from openjson(N'["😀"]')) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select [key] from openjson(N'{"😀":1}')) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select a from openjson(N'{"a":"😀"}') with (a nvarchar(1))) as varbinary(200)), 2)
go
select convert(varchar(400), cast((select a from openjson(N'{"a":"😀"}') with (a varchar(9))) as varbinary(200)), 2)
go
select convert(varchar(400), cast(regexp_replace(N'a😀b', N'.', N'x') as varbinary(200)), 2)
go
select regexp_count(N'a😀b', N'.')
go
select convert(varchar(400), cast(regexp_substr(N'a😀b', N'[^a]') as varbinary(200)), 2)
go
select regexp_instr(N'a😀b', N'b')
go
select convert(varchar(400), cast(regexp_replace(N'a😀b', N'😀', N'x') as varbinary(200)), 2)
go
select edit_distance(N'a😀', N'a😁')
go
select jaro_winkler_distance(N'a😀b', N'a😀c')
go
select convert(varchar(400), cast(formatmessage(N'%s!', N'😀') as varbinary(200)), 2)
go
select convert(varchar(400), cast(formatmessage(N'%.2s!', N'😀😀') as varbinary(200)), 2)
go
select convert(varchar(400), cast(formatmessage(N'%10s!', N'😀') as varbinary(200)), 2)
go
select datename(month, '20260101') + N'😀'
go
select sql_variant_property(cast(N'😀' as sql_variant), 'MaxLength')
go
create table [t😀] ([c😀] int, [é] int)
go
insert [t😀] values (1, 2)
go
select [c😀], [é] from [t😀]
go
select name, len(name), datalength(name) from sys.columns where object_id = object_id(N'[t😀]') order by column_id
go
select object_name(object_id(N't😀'))
go
select [c😁] from [t😀]
go
declare @é int = 1, @x😀 int = 2; select @é
go
select 1 as 😀
go
select 1 as [😀]
go
drop table [t😀]
go
create table tr1 (a nvarchar(3), b varchar(3), c varchar(5) collate Latin1_General_100_CI_AS_SC_UTF8)
go
insert tr1 (a) values (N'ab😀')
go
insert tr1 (b) values (N'ab😀')
go
insert tr1 (c) values (N'ab😀')
go
insert tr1 (a) values (N'a😀')
go
insert tr1 (c) values (N'a😀')
go
select datalength(a), datalength(b), datalength(c) from tr1
go
update tr1 set a = a + N'x'
go
raiserror(N'bad 😀 %s', 16, 1, N'👍')
go
throw 50001, N'oh 😀', 1
go
print N'😀'
go
declare @j nvarchar(max) = N'[{"n":"😀","q":2}]'; select * from openjson(@j) with (n nvarchar(10), q int)
go
exec sp_executesql N'select N''😀'' as a, @p as b', N'@p nvarchar(5)', N'👍'
go

-- ## conversions 10
select concat(N'a', 0x41424344), concat('a', 0x41424344), concat(0x41424344, N'a', 'b'), concat_ws(N'-', 'a', 0x41424344), concat_ws('-', N'a', 0x41424344), concat_ws('-', 'a', 0x41424344), concat_ws(N'-', 1, 0x4142)
go
create table t (vb varbinary(10), b binary(4), n nvarchar(9), r real); insert t values (0x41424344, 0x4142, N'x', 100002.25), (0x414243, 0x, N'y', 1.05)
go
select concat(n, vb), concat(vb, n), concat(n, b), concat_ws(n, 1, vb), concat_ws(n, vb, b), n + cast(vb as nvarchar(9)) from t
go
select concat('', vb), concat_ws(',', vb, 1), concat(vb, vb) from t
go
select format(r, 'N1'), format(-r, 'N1'), format(r, 'P1'), format(r, 'F1'), format(r, '0.0'), format(r, 'E5'), format(r, 'G6') from t
go
select format(cast(1000001.5 as real), 'N0'), format(cast(1234567.5 as real), 'N0'), format(cast(12345678 as real), 'N0'), format(cast(0.125 as real), 'N2'), format(cast(2.5 as real), 'N0'), format(cast(16777216 as real), 'N0'), format(cast(1000025 as real), 'P0'), format(cast(100002.35 as real), 'N1')
go
select format(cast(100000000000000.25 as float), 'N1'), format(cast(10000000000000.125 as float), 'N2'), format(cast(0.125 as float), 'N2'), format(cast(2.5 as float), 'N0'), format(cast(1000000000000002.5 as float), 'N0'), format(cast(123456789012345.5 as float), 'N0'), format(cast(12345678901234.55 as float), 'N1')
go
select format(cast(100000000000000.5 as float), 'N0'), format(cast(100000000000002.5 as float), 'N0'), format(cast(-100000000000002.5 as float), 'N0'), format(cast(9999999.5 as real), 'N1'), format(cast(99999.95 as real), 'N1'), format(cast(8388607.5 as real), 'N0'), format(cast(0.00390625 as real), 'N8'), format(cast(1.0000005 as real), 'N7'), format(cast(33554434 as real), 'N0'), format(cast(3355443.25 as real), 'N1'), format(cast(100002.25 as real), 'C1'), format(cast(100002.25 as real), 'E6'), format(cast(100002.25 as real), 'G')
go
select nullif('abc def', concat_ws(ltrim(null, N'x'), char(0), 'abc def')), datalength(concat(ltrim(null, N'x'), 'a')), datalength(isnull(ltrim(null, N'x'), 'ab'))
go

-- ## conversions 11
create table g (i int, s varchar(9), d date, n int not null); insert g values (null, 'abc', null, 1); create table e (i int, s varchar(9), d date, n int not null); create table k (i int primary key, v int); insert k values (1, null), (2, 5)
go
select nullif(s, null) from g; select nullif(s, cast(null as int)) from g; select case s when null then 1 when 'abc' then 2 end from g; select s + iif(i > 0, 'x', null) from g; select count(*) from g where s + case when i > 0 then 'x' else null end = 'abcx' or n = 1; select count(*) from g where s = (select null)
go
select count(*) from g join (select null c) x on g.s = x.c; select count(*) from g left join (select null c union all select null) x on g.s = x.c; select count(*) from g cross join (select null c) x where g.s = x.c or n = 1; select count(*) from g where s between null and i
go
select count(*) from g where 1 = 1 or i = 'x'; select count(*) from g where i = 'x' or 1 = 1; select count(*) from g where (1 = 0 and i = 'x') or n = 1; select count(*) from g where n = 1 and not (1 = 0 and i = 1 / 0); select count(*) from g a join g b on 1 = 1 or a.i = 'x'
go
select eomonth(coalesce(d, null)) from g; select eomonth(case when i > 0 then d else null end) from g; select datetrunc(month, iif(i > 0, d, null)) from g; select -coalesce(i, cast(null as bit)) from g; select hashbytes('MD5', cast(null as varchar(9)) + null)
go
select s + (null + null) from g
go
select datalength(ltrim('ab', N'a')), datalength(trim(N'a' from 'ab')), datalength(rtrim('ab', N'b')), sql_variant_property(ltrim('ab', N'a'), 'BaseType')
go
select substring(cast('abc' as varchar(max)), 5000000000, 1), left(cast('abc' as varchar(max)), 5000000000), right(cast('abc' as varchar(max)), 5000000000), stuff(cast('abc' as varchar(max)), 2, 5000000000, 'x'), charindex('c', cast('abc' as varchar(max)), 5000000000), stuff(cast('abc' as varchar(max)), 5000000000, 1, 'x')
go

-- ## conversions 12
create table t (a int, i int, tt text, nt ntext, im image, r rowversion, id int identity primary key); create table u (x int primary key, y text); insert t (a, i, tt) values (1, 1, 'x'); insert u values (1, 'q')
go
create view vj as select t.id, t.a, t.r, t.tt, u.x, u.y from t join u on u.x = t.id
go
create view v1 as select id, a, r, tt from t
go
create view vl as select t.id, u.x from t left join u on u.x = t.id
go
create view vu as select t.id from t where exists (select 1 from u where u.x = t.id)
go
create view vv as select id, a from v1
go
select name, is_nullable from sys.columns where object_id = object_id('t') order by column_id
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select a from t where a = @p
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4000); select a from t where a = @p
go
declare @p nvarchar(max) = N'12'; select a from t where a = @p
go
declare @p varchar(max) = replicate(cast('x' as varchar(max)), 8001); select a from t where a = @p
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(@p as int)
go
declare @p varchar(max) = replicate(cast(' ' as varchar(max)), 9000) + '5'; select cast(@p as int)
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select cast(@p as float)
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select cast(@p as decimal(9,2))
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select cast(@p as date)
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select cast(@p as bigint)
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select try_cast(@p as int), try_cast(@p as money)
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select cast(@p as uniqueidentifier)
go
declare @p nvarchar(max) = replicate(cast(N'x' as nvarchar(max)), 4001); select cast(@p as bit)
go
declare @p varchar(max) = replicate(cast('x' as varchar(max)), 8000); select cast(@p as int)
go
declare @p varchar(max) = replicate(cast('x' as varchar(max)), 300); select cast(@p as int)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select isnumeric(@p)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select isdate(@p)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select try_convert(date, @p)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select try_parse(@p as int)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select datalength(cast(@p as varbinary(max))), datalength(cast(@p as varchar(max)))
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select cast(@p as sql_variant)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select datalength(cast(@p as varbinary(10)))
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select @p + 1
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select 1 where @p > 5
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select 1 where @p between 1 and 2
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select case when @p = 1 then 1 else 2 end
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); declare @i int = @p
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select abs(@p)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select dateadd(day, 1, @p)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select left('abc', @p)
go
declare @p nvarchar(max) = replicate(cast(N'1' as nvarchar(max)), 4001); select sum(cast(v as int)) from (select @p v) q
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select 1 where @p = 5
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select try_cast(@p as money)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(@p as xml)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); insert t (a) values (@p)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); update t set a = @p
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(@p as datetime2)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(@p as time)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(@p as hierarchyid)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(@p as rowversion)
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select cast(left(@p, 8000) as int)
go
select cast(replicate(cast('1' as varchar(max)), 8000) as int)
go
declare @p varchar(max) = '5' + replicate(cast(' ' as varchar(max)), 9000); select cast(@p as int), try_cast(@p as float)
go
declare @p varbinary(max) = cast(replicate(cast('1' as varchar(max)), 8001) as varbinary(max)); select cast(@p as int), cast(@p as bigint)
go
declare @p varbinary(max) = cast(replicate(cast('1' as varchar(max)), 8001) as varbinary(max)); select cast(@p as uniqueidentifier)
go
declare @p varbinary(max) = cast(replicate(cast('1' as varchar(max)), 8001) as varbinary(max)); select cast(@p as decimal(9,2))
go
declare @t table (n text); insert @t values (replicate(cast('1' as varchar(max)), 8001)); select cast(cast(n as varchar(max)) as int) from @t
go

-- ## conversions 13
declare @p varbinary(max) = cast(replicate(cast(char(0) as varchar(max)), 8001) as varbinary(max)); select cast(@p as int), datalength(@p)
go
declare @p varbinary(max) = 0x05 + cast(replicate(cast(char(0) as varchar(max)), 8001) as varbinary(max)); select cast(@p as int), datalength(@p)
go
declare @p varbinary(max) = cast(replicate(cast(char(0) as varchar(max)), 8001) as varbinary(max)) + 0x05; select cast(@p as int), datalength(@p)
go
declare @p varbinary(max) = cast(replicate(cast(char(0) as varchar(max)), 8001) as varbinary(max)) + 0x05; select 1 where 5 = @p
go
declare @p varbinary(max) = cast(replicate(cast(char(1) as varchar(max)), 8001) as varbinary(max)); select 1 where 5 = @p
go
create table t (a int); insert t values (5)
go
declare @p varbinary(max) = cast(replicate(cast(char(1) as varchar(max)), 8001) as varbinary(max)); select a from t where a = @p
go
declare @p varbinary(max) = cast(replicate(cast(char(1) as varchar(max)), 8001) as varbinary(max)); select a + @p from t
go
declare @p varbinary(max) = cast(replicate(cast(char(1) as varchar(max)), 8001) as varbinary(max)); insert t values (@p); select a from t
go
create procedure pp @i int as select @i
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); exec pp @p
go
declare @p varbinary(max) = cast(replicate(cast(char(1) as varchar(max)), 8001) as varbinary(max)); exec pp @p
go
create function ff (@i int) returns int as begin return @i end
go
declare @p varchar(max) = replicate(cast('1' as varchar(max)), 8001); select dbo.ff(@p)
go

-- ## conversions 14
create table p (id int identity primary key, a int); create table t (a int); insert t values (1)
go
create view v as select id from p
go
select columnproperty(object_id('v'), 'id', 'IsIdentity')
go
select cast('9223372036854775807x' as bigint)
go
select cast('99999999999x' as bit)
go
set transaction isolation level snapshot; select a from t with (nolock)
go
set transaction isolation level read committed; begin tran; begin try select convert(varchar(20), getdate(), 9999) end try begin catch select concat(error_number(), '|', xact_state()) end catch; rollback
go
begin tran; begin try select cast(0x010203040506 as datetime) end try begin catch select concat(error_number(), '|', xact_state()) end catch; rollback
go

-- ## conversions 15
declare @c char(3) = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select @c
go
declare @c nchar(3); set @c = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select @c
go
declare @c varchar(3); set @c = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select @c
go
declare @c nvarchar(35); set @c = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select @c
go
select cast(cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) as char(35))
go
select cast(cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) as nchar(35))
go
select try_cast(cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) as char(35)), try_convert(nchar(3), cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)), try_cast(cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) as varchar(35))
go
create table t (c char(3), n nchar(3), v varchar(3)); insert t (c) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier))
go
insert t (n) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier))
go
insert t (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier))
go
insert t (v) values ('a'); update t set c = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)
go
create procedure cp @c char(3) as select @c
go
declare @g uniqueidentifier = '11112222-3333-4444-5555-666677778888'; exec cp @g
go
create function cf (@c char(3)) returns char(5) as begin return cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) end
go
select dbo.cf('a')
go
select dbo.cf(cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier))
go
declare @v sql_variant = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select cast(@v as char(3))
go
declare @v sql_variant = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select cast(@v as varchar(3))
go
select coalesce(cast('ab' as char(2)), cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier))
go

-- ## conversions 16
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v binary(4) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v char(3) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nchar(2) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(max) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(-123456789012.55 as decimal(20,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(7 as bigint)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(258 as int)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(1.5 as float)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(1.5 as money)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(0x414243444546 as varbinary(10))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(0x4142 as binary(6))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast('2024-05-06' as date)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08' as datetime)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast('07:08' as time(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast('2024-05-06 07:08:09.123' as datetime2(3))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(1 as bit)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (N'abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values ('abcdef'); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(5 as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast('abcdef' as sql_variant)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(max) null, k int default 1); insert b (v) values (cast(1.5 as decimal(38,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (k) values (1); update b set v = cast(1.5 as decimal(10,2)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) select cast(1.5 as decimal(10,2)) from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); merge b using (select cast(1.5 as decimal(10,2)) y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null default (cast(1.5 as decimal(10,2))), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varbinary(4) null); insert @b values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varbinary(4) null); declare @t table (o int); insert b (v) output inserted.v into b values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, x int); insert b (x) values (1); alter table b add w varbinary(4) not null default (cast(1.5 as decimal(10,2))) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (k) values (1); update b set v = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) select cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); merge b using (select cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null default (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varbinary(4) null); insert @b values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varbinary(4) null); declare @t table (o int); insert b (v) output inserted.v into b values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, x int); insert b (x) values (1); alter table b add w varbinary(4) not null default (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (k) values (1); update b set v = 0x414243444546; select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) select 0x414243444546 from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); merge b using (select 0x414243444546 y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null default (0x414243444546), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varbinary(4) null); insert @b values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varbinary(4) null); declare @t table (o int); insert b (v) output inserted.v into b values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, x int); insert b (x) values (1); alter table b add w varbinary(4) not null default (0x414243444546) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (k) values (1); update b set v = 123456789012; select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); insert b (v) select 123456789012 from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, k int default 1); merge b using (select 123456789012 y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null default (123456789012), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varbinary(4) null); insert @b values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varbinary(4) null); declare @t table (o int); insert b (v) output inserted.v into b values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varbinary(4) null, x int); insert b (x) values (1); alter table b add w varbinary(4) not null default (123456789012) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (k) values (1); update b set v = cast(1.5 as decimal(10,2)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) select cast(1.5 as decimal(10,2)) from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); merge b using (select cast(1.5 as decimal(10,2)) y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null default (cast(1.5 as decimal(10,2))), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varchar(5) null); insert @b values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varchar(5) null); declare @t table (o int); insert b (v) output inserted.v into b values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, x int); insert b (x) values (1); alter table b add w varchar(5) not null default (cast(1.5 as decimal(10,2))) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (k) values (1); update b set v = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) select cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); merge b using (select cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null default (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varchar(5) null); insert @b values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varchar(5) null); declare @t table (o int); insert b (v) output inserted.v into b values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, x int); insert b (x) values (1); alter table b add w varchar(5) not null default (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (k) values (1); update b set v = 0x414243444546; select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) select 0x414243444546 from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); merge b using (select 0x414243444546 y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null default (0x414243444546), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varchar(5) null); insert @b values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varchar(5) null); declare @t table (o int); insert b (v) output inserted.v into b values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, x int); insert b (x) values (1); alter table b add w varchar(5) not null default (0x414243444546) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (k) values (1); update b set v = 123456789012; select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); insert b (v) select 123456789012 from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, k int default 1); merge b using (select 123456789012 y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null default (123456789012), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v varchar(5) null); insert @b values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v varchar(5) null); declare @t table (o int); insert b (v) output inserted.v into b values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v varchar(5) null, x int); insert b (x) values (1); alter table b add w varchar(5) not null default (123456789012) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (k) values (1); update b set v = cast(1.5 as decimal(10,2)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) select cast(1.5 as decimal(10,2)) from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); merge b using (select cast(1.5 as decimal(10,2)) y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null default (cast(1.5 as decimal(10,2))), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v nvarchar(2) null); insert @b values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v nvarchar(2) null); declare @t table (o int); insert b (v) output inserted.v into b values (cast(1.5 as decimal(10,2))); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, x int); insert b (x) values (1); alter table b add w nvarchar(2) not null default (cast(1.5 as decimal(10,2))) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (k) values (1); update b set v = cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) select cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); merge b using (select cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier) y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null default (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v nvarchar(2) null); insert @b values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v nvarchar(2) null); declare @t table (o int); insert b (v) output inserted.v into b values (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, x int); insert b (x) values (1); alter table b add w nvarchar(2) not null default (cast('11112222-3333-4444-5555-666677778888' as uniqueidentifier)) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (k) values (1); update b set v = 0x414243444546; select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) select 0x414243444546 from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); merge b using (select 0x414243444546 y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null default (0x414243444546), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v nvarchar(2) null); insert @b values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v nvarchar(2) null); declare @t table (o int); insert b (v) output inserted.v into b values (0x414243444546); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, x int); insert b (x) values (1); alter table b add w nvarchar(2) not null default (0x414243444546) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (k) values (1); update b set v = 123456789012; select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); insert b (v) select 123456789012 from (values (1)) x(y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, k int default 1); merge b using (select 123456789012 y) s on 1 = 0 when not matched then insert (v) values (s.y); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null default (123456789012), k int); insert b (k) values (1); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
declare @b table (v nvarchar(2) null); insert @b values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from @b
go
drop table if exists b; create table b (v nvarchar(2) null); declare @t table (o int); insert b (v) output inserted.v into b values (123456789012); select datalength(v), convert(varchar(80), convert(varbinary(40), v), 1) from b
go
drop table if exists b; create table b (v nvarchar(2) null, x int); insert b (x) values (1); alter table b add w nvarchar(2) not null default (123456789012) with values; select datalength(w), convert(varchar(80), convert(varbinary(40), w), 1) from b
go

-- ## conversions 17
create table b (b varbinary(4) null, f binary(4) null, i int, x xml); create table rv (r rowversion, k int); insert rv (k) values (1)
go
select datalength(cast(r as varchar(5))), datalength(cast(r as char(5))), datalength(convert(varchar(5), r)), datalength(cast(r as varbinary(3))) from rv
go
insert b (b, f) values (cast('2024-05-06 07:08' as datetime), cast('2024-05-06 07:08' as datetime))
go
insert b (b, i) values (cast('2024-05-06 07:08' as datetime), cast('2024-05-06 07:08' as datetime))
go
insert b (b, f) select cast('2024-05-06 07:08' as datetime), cast('2024-05-06 07:08' as datetime)
go
insert b (b, f) values (cast('2024-05-06 07:08' as datetime), 1), (2, cast('2024-05-06 07:08' as datetime))
go
insert b (b, x) values (cast('2024-05-06 07:08' as datetime), 5)
go
insert b (x, b) values (5, cast('2024-05-06 07:08' as datetime))
go
insert b (x, i) values (5, cast('<a/>' as xml))
go
update b set b = cast('2024-05-06 07:08' as datetime), f = cast('2024-05-06 07:08' as datetime)
go
update b set x = 5, b = cast('2024-05-06 07:08' as datetime)
go
insert b (b, f) values (cast('2024-05-06' as date), nope)
go
insert b (b, f) values (N'x', 'x')
go
insert b (b, f) values (N'x', N'x')
go
insert b (b, f) values (N'x', N'x') insert b (b, f) values (cast('2024-05-06' as date), 5)
go
merge b using (select 1 i) s on 1 = 0 when matched then update set b = N'x', f = N'x' when not matched then insert (b, f) values (N'x', N'x');
go
merge b using (select N'x' i) s on 1 = 0 when matched then update set b = s.i, f = s.i when not matched then insert (b, f) values (s.i, s.i);
go
declare @t table (b varbinary(4)); insert b (b, f) output N'x' into @t values (N'x', N'x')
go
declare @t table (b varbinary(4), c varbinary(4)); insert b (b, f) output N'x', N'x' into @t values (1, 2)
go
update b set b = N'x', f = nope, i = cast('2024-05-06' as date)
go
insert b (b, f) select r, N'x' from rv union all select N'x', r from rv
go
insert b (b, f, i) values (N'x', 1 + N'a', cast('2024-05-06' as date))
go

-- ## conversions 18
drop table if exists zz_o, zz_l; create table zz_o (oid int not null constraint zz_opk primary key, cust varchar(20), odate smalldatetime, doc xml, js nvarchar(max), price decimal(10,2), qty int, total as price * qty persisted); insert zz_o (oid, cust, odate, doc, js, price, qty) values (1, 'A', '20240105 10:00', '<o><i n="1">a</i><i n="2">b</i></o>', '{"a":1,"b":[1,2],"c":{"d":"x"}}', 9.99, 3), (2, 'B', '20240210 11:30', '<o/>', '{"a":2,"b":[]}', 1.5, 10), (3, 'A', '20240301', null, null, null, null); create table zz_l (lid int identity, oid int references zz_o (oid) on delete cascade, sku varchar(10)); insert zz_l values (1, 'x'), (1, 'y'), (2, 'x'); create index zz_ix on zz_o (cust, odate) include (price)
go
select * from zz_o (nolock) where oid = 1 and cust = 'A'
go
select oid from zz_o with (nolock, index = zz_ix) where cust = 'A' order by oid
go
select oid from zz_o with (nolock index(zz_ix)) where cust = 'A' order by oid
go
select o.oid from zz_o o with (updlock, holdlock) join zz_l l (nolock) on l.oid = o.oid order by 1
go
select o.oid, i.value('@n', 'int') n, i.value('.', 'varchar(5)') v from zz_o o cross apply o.doc.nodes('/o/i') x(i) order by 1, 2
go
select oid, doc.value('(/o/i/@n)[1]', 'int') a, doc.exist('/o/i[@n=2]') e, doc.query('/o/i[1]') q from zz_o order by oid
go
select oid, json_value(js, '$.a') a, json_query(js, '$.b') b, json_value(js, '$.c.d') d, isjson(js) from zz_o order by oid
go
select o.oid, j.[key], j.value from zz_o o cross apply openjson(o.js) j order by 1, 2
go
select * from openjson('[{"id":1,"n":"a"},{"id":2}]') with (id int, n varchar(10) '$.n')
go
select oid, cust from zz_o where oid < 3 for json path, root('r')
go
select oid '@id', cust 'c/n' from zz_o where oid < 3 for xml path('o'), root('r')
go
select oid, cust from zz_o where oid = 1 for xml raw, elements
go
select o.oid, l.sku from zz_o o join zz_l l on l.oid = o.oid order by 1, 2 for xml auto
go
merge zz_o as t using (values (3, 'C'), (4, 'D')) as s (oid, cust) on t.oid = s.oid when matched then update set cust = s.cust when not matched by target then insert (oid, cust) values (s.oid, s.cust) when not matched by source and t.oid = 2 then delete output $action, inserted.oid, deleted.oid;
go
select value from string_split('a,b,,c', ',') where rtrim(value) <> ''
go
select string_agg(cust, ',') within group (order by oid) from zz_o
go
select concat('a', null, 1, 'b'), concat_ws('-', 'a', null, 'b'), choose(2, 'a', 'b'), iif(1 > 2, 'y', 'n'), format(1234.5, 'N2'), format(cast('20240105' as date), 'dd/MM/yyyy'), format(5, '000')
go
select try_cast('x' as int), try_convert(date, '2024-02-30'), try_parse('1.5' as decimal(5, 1)), parse('01/02/2024' as date using 'en-GB')
go
select oid from zz_o order by oid offset 1 rows fetch next 1 rows only
go
select first_value(oid) over (partition by cust order by odate) f, last_value(oid) over (partition by cust order by odate rows between unbounded preceding and unbounded following) l from zz_o order by oid
go
select percentile_cont(0.5) within group (order by oid) over () from zz_o
go
select oid from zz_o except select oid from zz_l intersect select 1
go
declare @o table (a varchar(10), i int); insert zz_l output 'ins', inserted.lid into @o values (1, 'z'); delete zz_l output 'del', deleted.lid into @o where sku = 'z'; update zz_l set sku = 'q' output deleted.sku, inserted.lid into @o where lid = 1; select * from @o
go
dbcc checkident ('zz_l', reseed, 100) with no_infomsgs; insert zz_l values (1, 'n'); select scope_identity()
go
set rowcount 1 select oid from zz_o order by oid desc set rowcount 0
go
set dateformat dmy; select cast('31/12/2024' as datetime); set dateformat mdy
go
set language french; select datename(month, '20240201'), cast('01/02/2024' as datetime); set language us_english
go
select cast('Jan 5 2024 3:04PM' as datetime), cast('5 January 2024' as datetime2(0)), convert(datetime, '05/01/2024', 103), convert(varchar, cast('20240105' as datetime), 106), convert(varchar(20), cast('20240105 15:04' as datetime), 100)
go
select column_name, data_type, character_maximum_length, is_nullable from information_schema.columns where table_name = 'zz_o' order by ordinal_position
go
select name, type_desc from sys.indexes where object_id = object_id('zz_o') order by index_id
go
select c.name, t.name, c.max_length from sys.columns c join sys.types t on t.user_type_id = c.user_type_id where c.object_id = object_id(N'dbo.zz_o') order by c.column_id
go
select constraint_name, constraint_type from information_schema.table_constraints where table_name in ('zz_o', 'zz_l') and constraint_type <> 'FOREIGN KEY'
go
if not exists (select * from sys.objects where object_id = object_id(N'[dbo].[zz_x]') and type in (N'U')) begin create table zz_x (a int) end; select count(*) from zz_x; drop table zz_x
go
if col_length('zz_o', 'newc') is null alter table zz_o add newc int not null constraint zz_dfn default 7
go
select newc from zz_o; alter table zz_o drop constraint zz_dfn; alter table zz_o drop column newc
go
exec sp_rename 'zz_l.sku', 'sku2', 'column'
go
select sku2 from zz_l where lid = 2
go
select t.name, sum(p.rows) from sys.tables t join sys.partitions p on p.object_id = t.object_id where t.name like 'zz[_][ol]' and p.index_id < 2 group by t.name order by t.name
go
select top 1 with ties oid, cust from zz_o order by row_number() over (partition by cust order by oid desc)
go
select cust, [1] jan, [2] feb, [3] mar from (select cust, month(odate) m, price from zz_o) s pivot (sum(price) for m in ([1], [2], [3])) p order by cust
go
select oid, k, v from (select oid, cast(cust as varchar(20)) cust, cast(qty as varchar(20)) qty from zz_o) s unpivot (v for k in (cust, qty)) u order by oid, k
go
select x.oid, y.total from zz_o x outer apply (select top 1 total from zz_o y where y.cust = x.cust order by odate desc) y order by 1
go
select n = 1 + row_number() over (order by (select null)) from sys.all_columns a order by 1 offset 0 rows fetch first 3 rows only
go
with n as (select 1 i union all select i + 1 from n where i < 5) select sum(i) from n option (maxrecursion 10)
go
select hashbytes('md5', 'a'), checksum('a'), binary_checksum(1, 'a'), convert(varchar(32), hashbytes('MD5', 'a'), 2)
go
select cast(cast('a' as varbinary(5)) as varchar(5)), convert(varbinary, 255), convert(varchar(20), 0x41, 1), cast(0xFF as int), convert(int, 0x0100)
go
declare @x xml = '<r><p id="1"/><p id="2"/></r>'; select t.c.value('@id', 'int') from @x.nodes('/r/p') t(c)
go
declare @h int, @x varchar(100) = '<r><p id="1" n="a"/></r>'; exec sp_xml_preparedocument @h output, @x; select * from openxml(@h, '/r/p', 1) with (id int, n varchar(5)); exec sp_xml_removedocument @h
go
select 1 as a union select 2 order by a desc
go
select distinct cust from zz_o where cust is not null order by cust desc
go
select max(oid) from zz_o group by () having count(*) > 0
go
select sum(qty) from zz_o where 1 = 0; select isnull(sum(qty), 0) from zz_o where 1 = 0; select count(*) from zz_o where null = null
go
select * from zz_o where oid = (select max(oid) from zz_o) or oid in (select oid from zz_l where sku2 = 'x') order by oid
go
update top (1) zz_o set cust = 'Z' where cust = 'A'; update zz_o set cust = 'A' where cust = 'Z' select @@rowcount
go
declare @a int, @b int; select @a = 1, @b = @a + 1; select @a, @b; select @a = oid from zz_o where 1 = 0; select @a
go
declare @r int; update zz_o set @r = qty = isnull(qty, 0) + 1 where oid = 1; select @r
go
select left('abc', 2) + right('abc', 1), substring('abc', 0, 2), stuff('abc', 2, 1, 'XY'), quotename('a]b'), parsename('a.b.c', 1), soundex('Robert'), difference('a', 'b')
go
select error_number(), @@error, @@rowcount, @@trancount, @@nestlevel, db_name(), object_name(object_id('zz_o')), type_name(56), col_name(object_id('zz_o'), 2)
go
select 'it''s', N'x', 'a' 'b'
go
select 'a' + 1
go
select '1' + 1, 1 + '2', 'a' + cast(1 as varchar), 10 / 4, 10 / 4.0, 10 % 4, -10 / 4, 5 & 3, 5 | 3, 5 ^ 3, ~5
go
select case when null is null then 1 end, case 1 when 2 then 'a' end, isnull(nullif('', ''), 'empty'), len('a '), datalength('a ')
go
print 'a' + char(10) + 'b' print 5 print null
go
raiserror('msg %s %d', 10, 1, 'x', 5) with nowait
go
throw 50001, 'custom', 1
go
drop table zz_l, zz_o
go

-- ## conversions 19
create database zz_own_jpn collate Japanese_CI_AS
go
use zz_own_jpn; select unicode('ß'), datalength('ß'), convert(varbinary(4), 'ß'), 'ß'
go
use zz_own_jpn; select convert(varbinary(4), 'é'), convert(varbinary(4), 'ü'), convert(varbinary(4), 'æ'), convert(varbinary(4), '©')
go
use zz_own_jpn; declare @straße int = 5; select @strasse
go
use zz_own_jpn; exec('declare @straße int = 5; select @strasse')
go
use zz_own_jpn; exec(N'declare @straße int = 5; select @strasse')
go
use zz_own_jpn; exec('select N''straße'', unicode(N''ß'')')
go
use zz_own_jpn; exec('create procedure pz @straße int, @x int = 2 as select @strasse + @X')
go
use zz_own_jpn; exec pz @STRASSE = 1
go
use zz_own_jpn; select name, unicode(substring(name, 5, 1)) from sys.parameters where object_id = object_id('pz')
go

-- ## conversions 20
select coalesce from zz_t
go
select nullif from zz_t
go
select left from zz_t
go
select right from zz_t
go
select convert from zz_t
go
select try_convert from zz_t
go
select coalesce, 1 from zz_t
go
select coalesce
go
select left + 1
go
select 1 + coalesce
go
select current_user(), 1
go
select current_timestamp()
go
select user from missing
go
select update from missing
go
select contains from missing
go
select 1 where left = 1
go
select 1 coalesce
go
select iif from missing
go
select iif from zz_t
go
select cast from zz_t
go
select count from zz_t
go

-- ## conversions 21
select convert(varchar(40), convert(varbinary(20), 'a\
b'), 2)
go
select convert(varchar(40), convert(varbinary(20), 'a\

b'), 2), convert(varchar(40), convert(varbinary(20), 'a\

b'), 2)
go
select convert(varchar(40), convert(varbinary(20), 'a\

b'), 2)
go
select convert(varchar(40), convert(varbinary(20), 'a\

b'), 2)
go
select convert(varchar(40), convert(varbinary(20), 'a\\
b'), 2)
go
select convert(varchar(40), 0x12\
34, 2)
go
select convert(varchar(40), 0x12\
34, 2)
go
select convert(varchar(40), 0x12\
\
34, 2)
go
select convert(varchar(40), 0x12\

34, 2)
go
select convert(varchar(40), 0x1\
23, 2), convert(varchar(40), 0x1\
2\
3, 2)
go
select 0x12\
go
select convert(varchar(40), 0x12\
, 2)
go
select convert(varchar(40), 0x12\
+ 0x34, 2)
go
select convert(varchar(40), 0x12\, 2)
go
select convert(varchar(40), 0x12\ 
34, 2)
go
select convert(varchar(40), 0x\
, 2)
go
select convert(varchar(40), 0x12\
gh, 2)
go
select convert(varchar(40), convert(varbinary(20), 'a\ b'), 2), len(N'a\b')
go
select 'a\
b' as x

, 1/0
go
select 'abc\
def
go
select '\
\
\
x'
go
select 'it''s\
it''s'
go
select '\
''\
'
go
select $\
12
go
select 1e\
2
go
select N'x\
y' as [a\
b], 'c\
d' as 'e\
f' into #t; select name, len(name) from tempdb.sys.columns where object_id = object_id('tempdb..#t')
go
declare @t table (a varbinary(max)); insert @t values (0x4D5A\
9000\
03); select datalength(a), convert(varchar(40), a, 2) from @t
go

-- ## conversions 22
select try_cast('-$-5' as money), try_cast('$-5' as money), try_cast('-$5' as money), try_cast('- $ 5' as money), try_cast('$ - 5' as money), try_cast(', 5' as money), try_cast('5 ,' as money), try_cast('5 5' as money), try_cast('- ' as money), try_cast('$ ' as money), try_cast('-,5' as money), try_cast('1 .5' as money)
go
select try_cast('5'+char(0)+'x' as float), try_cast(char(0) as float), try_cast(char(9)+char(0) as float), try_cast('5'+char(0)+'6' as real), try_cast('x'+char(0) as float), try_cast('5e'+char(0) as float), try_cast('5 '+char(0) as float)
go
select try_cast('5'+char(0) as int), try_cast('5'+char(0) as decimal(9,2)), try_cast('5'+char(0) as money), try_cast('5'+char(0) as bigint), try_cast(char(0) as int), try_cast('1'+char(0) as bit)
go

-- ## conversions 23
create proc px @a int, @b xml = null output as select 1 r set @b = '<a/>'
go
create proc pd @a int, @b datetime = null output as select 1 r set @b = '2024-02-03'
go
create proc pv @a int, @b sql_variant = null output as select 1 r set @b = 1
go
create proc pc @a int, @b varchar(9) = null output as select 1 r set @b = 'x'
go
create proc pi @a int, @b int = null output as select 1 r set @b = 300
go
declare @o varchar(9); exec px 1, @o output; select convert(varchar(30), @o) o
go
declare @o nvarchar(max); exec px 1, @o output; select convert(varchar(30), @o) o
go
declare @o int; exec pd 1, @o output; select convert(varchar(30), @o) o
go
declare @o varbinary(9); exec pd 1, @o output; select convert(varchar(30), @o) o
go
declare @o varchar(30); exec pd 1, @o output; select convert(varchar(30), @o) o
go
declare @o int; exec pv 1, @o output; select convert(varchar(30), @o) o
go
declare @o varbinary(9); exec pc 1, @o output; select convert(varchar(30), @o) o
go
declare @o int; exec pc 1, @o output; select convert(varchar(30), @o) o
go
declare @o tinyint; exec pi 1, @o output; select convert(varchar(30), @o) o
go
declare @o datetime; exec pi 1, @o output; select convert(varchar(30), @o) o
go
declare @o varchar(2); exec pi 1, @o output; select convert(varchar(30), @o) o
go
declare @o xml; exec pi 1, @o output; select convert(varchar(30), @o) o
go
declare @o tinyint = 5; exec pi 1, @o output; select @o o
go
begin try declare @o int; exec pd 1, @o output; select 'after' end try begin catch select error_number() n, error_procedure() p end catch
go
declare @o int; exec pd 1, @o; select 'fine' a
go
exec sp_executesql N'set @b = getdate(); select 1 r', N'@b datetime output', null
go
declare @o int; exec sp_executesql N'set @b = getdate(); select 1 r', N'@b datetime output', @o output
go

-- ## conversions 24
drop table if exists zz_p; set ansi_padding off
go
create table zz_p (id int identity, v varbinary(9), t varbinary(3))
go
set ansi_padding on
go
insert zz_p (v) values (cast(1.5 as decimal(9,3)))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(1.5 as decimal(9,3))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(1.5 as decimal(9,3)) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (256)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select 256
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = 256 where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(256 as varbinary(4)))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(256 as varbinary(4))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(256 as varbinary(4)) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(256 as bigint))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(256 as bigint)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(256 as bigint) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values ($1)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select $1
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = $1 where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast('2020-01-01' as datetime))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast('2020-01-01' as datetime)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast('2020-01-01' as datetime) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast('2020-01-01' as date))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast('2020-01-01' as date)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast('2020-01-01' as date) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (0x410000)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select 0x410000
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = 0x410000 where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast('A' + char(0) as varbinary(9)))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast('A' + char(0) as varbinary(9))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast('A' + char(0) as varbinary(9)) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(1e0 as float))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(1e0 as float)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(1e0 as float) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(0 as int))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(0 as int)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(0 as int) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(0 as decimal(5,2)))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(0 as decimal(5,2))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(0 as decimal(5,2)) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(cast(256 as varbinary(4)) as sql_variant))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(cast(256 as varbinary(4)) as sql_variant)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(cast(256 as varbinary(4)) as sql_variant) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast(1 as bit))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast(1 as bit)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast(1 as bit) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
insert zz_p (v) values (cast('6F9619FF-8B86-D011-B42D-00C04FC96400' as uniqueidentifier))
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
insert zz_p (v) select cast('6F9619FF-8B86-D011-B42D-00C04FC96400' as uniqueidentifier)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
update zz_p set v = cast('6F9619FF-8B86-D011-B42D-00C04FC96400' as uniqueidentifier) where id = 1
go
select convert(varchar(40), v, 1) from zz_p where id = 1
go
declare @i int = 256; insert zz_p (v) values (@i)
go
select top 1 convert(varchar(40), v, 1) from zz_p order by id desc
go
drop table zz_p
go

-- ## conversions 25
drop table if exists zz_w; create table zz_w (id int identity, v varchar(2), n nvarchar(2), c char(2), d nchar(2))
go
set ansi_warnings off; set arithabort off
go
insert zz_w (v) values (12345); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = 12345; select @x
go
select cast(12345 as varchar(2))
go
insert zz_w (v) values (cast(12345 as bigint)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast(12345 as bigint); select @x
go
select cast(cast(12345 as bigint) as varchar(2))
go
insert zz_w (v) values (cast(123 as smallint)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast(123 as smallint); select @x
go
select cast(cast(123 as smallint) as varchar(2))
go
insert zz_w (v) values (cast(255 as tinyint)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast(255 as tinyint); select @x
go
select cast(cast(255 as tinyint) as varchar(2))
go
insert zz_w (v) values (12.345); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = 12.345; select @x
go
select cast(12.345 as varchar(2))
go
insert zz_w (v) values ($1234.5); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = $1234.5; select @x
go
select cast($1234.5 as varchar(2))
go
insert zz_w (v) values (cast(1234.5 as float)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast(1234.5 as float); select @x
go
select cast(cast(1234.5 as float) as varchar(2))
go
insert zz_w (v) values (cast(1234.5 as real)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast(1234.5 as real); select @x
go
select cast(cast(1234.5 as real) as varchar(2))
go
insert zz_w (v) values (cast('2020-01-01' as date)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast('2020-01-01' as date); select @x
go
select cast(cast('2020-01-01' as date) as varchar(2))
go
insert zz_w (v) values (cast('2020-01-01' as datetime)); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast('2020-01-01' as datetime); select @x
go
select cast(cast('2020-01-01' as datetime) as varchar(2))
go
insert zz_w (v) values ('abcde'); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = 'abcde'; select @x
go
select cast('abcde' as varchar(2))
go
insert zz_w (v) values (cast(12345 as varchar(9))); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = cast(12345 as varchar(9)); select @x
go
select cast(cast(12345 as varchar(9)) as varchar(2))
go
insert zz_w (v) values (-123); select top 1 v, @@rowcount from zz_w order by id desc
go
declare @x varchar(2) = -123; select @x
go
select cast(-123 as varchar(2))
go
insert zz_w (n) values (12345); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = 12345; select @x
go
select cast(12345 as nvarchar(2))
go
insert zz_w (n) values (cast(12345 as bigint)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast(12345 as bigint); select @x
go
select cast(cast(12345 as bigint) as nvarchar(2))
go
insert zz_w (n) values (cast(123 as smallint)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast(123 as smallint); select @x
go
select cast(cast(123 as smallint) as nvarchar(2))
go
insert zz_w (n) values (cast(255 as tinyint)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast(255 as tinyint); select @x
go
select cast(cast(255 as tinyint) as nvarchar(2))
go
insert zz_w (n) values (12.345); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = 12.345; select @x
go
select cast(12.345 as nvarchar(2))
go
insert zz_w (n) values ($1234.5); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = $1234.5; select @x
go
select cast($1234.5 as nvarchar(2))
go
insert zz_w (n) values (cast(1234.5 as float)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast(1234.5 as float); select @x
go
select cast(cast(1234.5 as float) as nvarchar(2))
go
insert zz_w (n) values (cast(1234.5 as real)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast(1234.5 as real); select @x
go
select cast(cast(1234.5 as real) as nvarchar(2))
go
insert zz_w (n) values (cast('2020-01-01' as date)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast('2020-01-01' as date); select @x
go
select cast(cast('2020-01-01' as date) as nvarchar(2))
go
insert zz_w (n) values (cast('2020-01-01' as datetime)); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast('2020-01-01' as datetime); select @x
go
select cast(cast('2020-01-01' as datetime) as nvarchar(2))
go
insert zz_w (n) values ('abcde'); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = 'abcde'; select @x
go
select cast('abcde' as nvarchar(2))
go
insert zz_w (n) values (cast(12345 as varchar(9))); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = cast(12345 as varchar(9)); select @x
go
select cast(cast(12345 as varchar(9)) as nvarchar(2))
go
insert zz_w (n) values (-123); select top 1 n, @@rowcount from zz_w order by id desc
go
declare @x nvarchar(2) = -123; select @x
go
select cast(-123 as nvarchar(2))
go
insert zz_w (c) values (12345); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = 12345; select @x
go
select cast(12345 as char(2))
go
insert zz_w (c) values (cast(12345 as bigint)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast(12345 as bigint); select @x
go
select cast(cast(12345 as bigint) as char(2))
go
insert zz_w (c) values (cast(123 as smallint)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast(123 as smallint); select @x
go
select cast(cast(123 as smallint) as char(2))
go
insert zz_w (c) values (cast(255 as tinyint)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast(255 as tinyint); select @x
go
select cast(cast(255 as tinyint) as char(2))
go
insert zz_w (c) values (12.345); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = 12.345; select @x
go
select cast(12.345 as char(2))
go
insert zz_w (c) values ($1234.5); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = $1234.5; select @x
go
select cast($1234.5 as char(2))
go
insert zz_w (c) values (cast(1234.5 as float)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast(1234.5 as float); select @x
go
select cast(cast(1234.5 as float) as char(2))
go
insert zz_w (c) values (cast(1234.5 as real)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast(1234.5 as real); select @x
go
select cast(cast(1234.5 as real) as char(2))
go
insert zz_w (c) values (cast('2020-01-01' as date)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast('2020-01-01' as date); select @x
go
select cast(cast('2020-01-01' as date) as char(2))
go
insert zz_w (c) values (cast('2020-01-01' as datetime)); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast('2020-01-01' as datetime); select @x
go
select cast(cast('2020-01-01' as datetime) as char(2))
go
insert zz_w (c) values ('abcde'); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = 'abcde'; select @x
go
select cast('abcde' as char(2))
go
insert zz_w (c) values (cast(12345 as varchar(9))); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = cast(12345 as varchar(9)); select @x
go
select cast(cast(12345 as varchar(9)) as char(2))
go
insert zz_w (c) values (-123); select top 1 c, @@rowcount from zz_w order by id desc
go
declare @x char(2) = -123; select @x
go
select cast(-123 as char(2))
go
insert zz_w (d) values (12345); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = 12345; select @x
go
select cast(12345 as nchar(2))
go
insert zz_w (d) values (cast(12345 as bigint)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast(12345 as bigint); select @x
go
select cast(cast(12345 as bigint) as nchar(2))
go
insert zz_w (d) values (cast(123 as smallint)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast(123 as smallint); select @x
go
select cast(cast(123 as smallint) as nchar(2))
go
insert zz_w (d) values (cast(255 as tinyint)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast(255 as tinyint); select @x
go
select cast(cast(255 as tinyint) as nchar(2))
go
insert zz_w (d) values (12.345); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = 12.345; select @x
go
select cast(12.345 as nchar(2))
go
insert zz_w (d) values ($1234.5); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = $1234.5; select @x
go
select cast($1234.5 as nchar(2))
go
insert zz_w (d) values (cast(1234.5 as float)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast(1234.5 as float); select @x
go
select cast(cast(1234.5 as float) as nchar(2))
go
insert zz_w (d) values (cast(1234.5 as real)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast(1234.5 as real); select @x
go
select cast(cast(1234.5 as real) as nchar(2))
go
insert zz_w (d) values (cast('2020-01-01' as date)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast('2020-01-01' as date); select @x
go
select cast(cast('2020-01-01' as date) as nchar(2))
go
insert zz_w (d) values (cast('2020-01-01' as datetime)); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast('2020-01-01' as datetime); select @x
go
select cast(cast('2020-01-01' as datetime) as nchar(2))
go
insert zz_w (d) values ('abcde'); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = 'abcde'; select @x
go
select cast('abcde' as nchar(2))
go
insert zz_w (d) values (cast(12345 as varchar(9))); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = cast(12345 as varchar(9)); select @x
go
select cast(cast(12345 as varchar(9)) as nchar(2))
go
insert zz_w (d) values (-123); select top 1 d, @@rowcount from zz_w order by id desc
go
declare @x nchar(2) = -123; select @x
go
select cast(-123 as nchar(2))
go
set ansi_warnings on; set arithabort on
go
drop table zz_w
go

-- ## conversions 26
select 1 from (select coalesce(string_agg(1, ',') within group (order by cast(value as varchar)), 'abc') c1 from generate_series(1, 3)) x1 where exists (select c1)
go
select 1 from (select coalesce(string_agg(1, ',') within group (order by cast(value as varchar)), 'abc') c1 from generate_series(1, 3)) x1
go
select c1 from (select coalesce(string_agg(1, ',') within group (order by cast(value as varchar)), 'abc') c1 from generate_series(1, 3)) x1
go
with c0 as (select 1 c0 from (select coalesce(string_agg(1, ',') within group (order by cast(value as varchar)), 'abc') c1 from generate_series(1, 3)) x1 where exists (select c1)), c1 as (select 1 c2 from c0) select 1 from c1
go
select 1 from (select 1 c0, coalesce(string_agg(1, ',') within group (order by cast(value as varchar)), 'a') c2 from generate_series(1, 5) union select 1, 1 from openjson('[1]')) x
go
select isnull(string_agg(1, ',') within group (order by cast(value as varchar)), 'a') c2 from generate_series(1, 5)
go
select coalesce(string_agg(1, ',') within group (order by cast(value as varchar(9))), 'a') c2 from generate_series(1, 5)
go
select lag(case when 1 = 1 then 0.50 end, 0, 5.00) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(case when 1 = 1 then 0.50 end, 1, 5.00) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(0.5 as decimal(2, 2)), 1, 5.00) over (order by c1) from (values (1), (2)) x(c1) where c1 > 5
go
select lead(cast(0.5 as decimal(2, 2)), 0, 5.00) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(c1 as tinyint), 0, 500) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(c1 as tinyint), 1, 500) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(c1 as int), 0, 'x') over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(c1 as int), 1, 'x') over (order by c1) from (values (1), (2)) x(c1)
go
declare @d varchar(5) = 'x'; select lag(cast(c1 as int), 0, @d) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(c1 as int), 0, 1/0) over (order by c1) from (values (1), (2)) x(c1)
go
select lag(cast(c1 as int), 0, 1/(c1-c1)) over (order by c1) from (values (1), (2)) x(c1)
go

-- ## conversions 27
drop function if exists dbo.zz_isn
go
create function dbo.zz_isn (@v varchar(9)) returns int as begin return isnumeric(@v) end
go
drop table if exists zz_gp, zz_gd; create table zz_gp (id int primary key, v varchar(9), ok int); insert zz_gp values (1, '5', 1), (2, 'n/a', 0), (3, '6', 1); create table zz_gd (id int primary key); insert zz_gd values (1), (2), (3)
go
select id from zz_gp p where iif(isnumeric(p.v) = 1, 1, 0) = 1 and cast(p.v as int) in (5, 6)
go
select id from zz_gp p where cast(p.v as int) in (5, 6) and iif(isnumeric(p.v) = 1, 1, 0) = 1
go
select id from zz_gp p where dbo.zz_isn(p.v) = 1 and cast(p.v as int) in (5, 6)
go
select id from zz_gp p where cast(p.v as int) in (5, 6) and dbo.zz_isn(p.v) = 1
go
select id from zz_gp p where dbo.zz_isn(p.v) = 1 and cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and dbo.zz_isn(p.v) = 1 where cast(p.v as int) in (5, 6)
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and dbo.zz_isn(p.v) = 1 where cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id where dbo.zz_isn(p.v) = 1 and cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id where cast(p.v as int) > 1 and dbo.zz_isn(p.v) = 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and cast(p.v as int) > 1 where dbo.zz_isn(p.v) = 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and iif(isnumeric(p.v) = 1, 1, 0) = 1 where cast(p.v as int) in (5, 6)
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and iif(isnumeric(p.v) = 1, 1, 0) = 1 where cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id where iif(isnumeric(p.v) = 1, 1, 0) = 1 and cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id where iif(isnumeric(p.v) = 1, 1, 0) = 1 and cast(p.v as int) in (5, 6)
go
select p.id from zz_gp p join zz_gd d on d.id = p.id where cast(p.v as int) > 1 and iif(isnumeric(p.v) = 1, 1, 0) = 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and p.ok = (select 1) where cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and exists (select 1 where p.ok = 1) where cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and p.v like '[0-9]' where cast(p.v as int) > 1
go
select p.id from zz_gp p join zz_gd d on d.id = p.id and p.v like '[0-9]' where cast(p.v as int) in (5, 6)
go
drop table zz_gp, zz_gd; drop function dbo.zz_isn
go
create table b (id int primary key); create table a (id int primary key, k int); insert a values (1, 10), (2, 20); insert b values (1)
go
declare c cursor for select a.k from a left join (select id from b) v on a.id = v.id; open c; fetch next from c; fetch next from c; close c; deallocate c
go
declare c cursor keyset for select a.k from a left join (select id from b) v on a.id = v.id; open c; fetch next from c; fetch next from c; close c; deallocate c
go
declare c cursor dynamic for select a.k from (select id from b) v right join a on a.id = v.id; open c; fetch next from c; fetch next from c; close c; deallocate c
go
declare c cursor for select a.k from a left join (select id from b) v on a.id = v.id for update; open c; fetch next from c; update a set k = 11 where current of c; close c; deallocate c; select * from a order by id
go

-- ## conversions 28
create table t (id int primary key, s varchar(20), kind char(1), d varchar(20)); insert t values (1, '1', 'n', '2024-01-02'), (2, 'x', 't', 'nope'), (3, '5', 'n', '2024-05-06'), (4, null, 't', null), (5, '1,5', 't', '20240101'); create table n (k int primary key, v varchar(9), at date); insert n values (1, 'one', '2024-01-02'), (5, 'five', '2024-05-06'), (7, 'seven', null)
go
select t.id from n join t on n.k = 1 and t.kind = (select 'n') where cast(t.s as int) > 0 order by 1
go
select t.id from t join n on n.k = 1 and exists (select 1 where t.kind = 'n') where cast(t.s as int) > 0 order by 1
go
select t.id from n join t on n.k = 1 and exists (select 1 where t.kind = 'n') where cast(t.s as int) > 0 order by 1
go
select t.id from n join t on n.k = 1 and exists (select 1 from n m where m.v = 'one' and t.kind = 'n') where cast(t.s as int) > 0 order by 1
go

-- ## conversions 29
select convert(varchar(200), user_sid(), 1), convert(varchar(200), (select sid from sys.database_principals where name = user_name()), 1)
go
select convert(varchar(200), user_sid(0), 1), convert(varchar(200), user_sid(1), 1), convert(varchar(200), user_sid(2), 1), convert(varchar(200), user_sid(3), 1), convert(varchar(200), user_sid(16384), 1), convert(varchar(200), user_sid(99), 1), convert(varchar(200), user_sid(null), 1)
go
select user_sid(1, 2)
go
select user_sid('dbo')
go
select convert(varchar(100), user_sid('1'), 1)
go
select user_sid() as x into #u
go
select t.name, c.max_length, c.is_nullable from tempdb.sys.columns c join sys.types t on t.user_type_id = c.user_type_id where object_id = object_id('tempdb..#u')
go
select convert(varchar(100), suser_sid(), 1), convert(varchar(100), user_sid(-1), 1)
go

-- ## conversions 30
create table t (a int, b int); insert t values (1, 1), (2, 5)
go
create function tf (@x int) returns table as return select @x + 1 a, @x b
go
create function tm (@x int) returns @r table (a int, b int) as begin insert @r values (@x + 1, @x) return end
go
select concat(sql_variant_property(1.5 / nullif(4, 0), 'precision'), ',', sql_variant_property(1.5 / nullif(4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / 4, 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / 4, 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(4, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(40, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(40, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(4000, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(4000, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(-4, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(-4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / isnull(4, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / isnull(4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / coalesce(4, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / coalesce(4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / case when 1 = 1 then 4 end, 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / case when 1 = 1 then 4 end, 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / case when 1 = 1 then 4 else 40 end, 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / case when 1 = 1 then 4 else 40 end, 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / (4), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / (4), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / abs(4), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / abs(4), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(4, a), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(4, a), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(a, 4), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(a, 4), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / iif(a = 1, 4, 5), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / iif(a = 1, 4, 5), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(4 + 1, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(4 + 1, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) + nullif(4, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) + nullif(4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) * nullif(4, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) * nullif(4, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(100000, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(100000, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(300, 0), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(300, 0), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / 300, 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / 300, 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / nullif(nullif(4, 0), 1), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / nullif(nullif(4, 0), 1), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / choose(1, 4, 5), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / choose(1, 4, 5), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / isnull(nullif(4, 0), 1), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / isnull(nullif(4, 0), 1), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / isnull(null, 4), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / isnull(null, 4), 'scale')) from t where a = 1
go
select concat(sql_variant_property(cast(1 as decimal(18,4)) / isnull(a, 4), 'precision'), ',', sql_variant_property(cast(1 as decimal(18,4)) / isnull(a, 4), 'scale')) from t where a = 1
go
select (select max(s.a) from dbo.tf(s.a) s) from t s
go
select (select max(s.a) from dbo.tm(s.a) s) from t s
go
select (select max(s.a) from dbo.tm(b) s) from t s
go
select s.a, x.* from t s cross apply (select s.a q from dbo.tf(s.b) s) x
go
select s.a, x.a from t s cross apply dbo.tf(s.b) x where exists (select 1 from dbo.tm(s.b + x.a) s where s.b = x.a)
go
select s.a from t s where exists (select 1 from string_split(cast(s.a as varchar(9)), ',') s where s.value = '1')
go
select s.a from t s where 1 in (select s.a from (select s.b a) s)
go
select s.a, (select max(s.value) from openjson(concat('[', s.a, ',', s.b, ']')) s) from t s
go
select s.a, (select max(s.value) from generate_series(s.a, s.b) s) from t s
go
select (select max(s.a) from t u cross apply dbo.tf(s.a) s) from t s
go
select (select max(s.a) from t s cross apply dbo.tf(s.a) x) from t s
go
select (select count(*) from t u cross apply dbo.tf(u.a) s join dbo.tf(s.a) v on 1 = 1) from t s
go
update s set b = (select max(s.a) from dbo.tf(s.a) s) from t s; select * from t
go
select s.a from t s where s.a in (select s.b from dbo.tf(s.a) s)
go

