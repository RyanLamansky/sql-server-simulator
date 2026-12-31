-- ## regexp 1
declare @s nvarchar(20) = N'a' + nchar(0xD83D) + nchar(0xDE00) + N'b' + nchar(0xD83D) + nchar(0xDE00) + N'c'; select regexp_instr(@s, N'c') i, regexp_instr(@s, N'c', 1, 1, 1) i1, regexp_instr(@s, N'b', 3) i3, regexp_instr(@s, N'b', 4) i4, regexp_count(@s, N'.') c, regexp_count(@s, N'.', 3) c3, len(regexp_substr(@s, N'..', 1)) su, regexp_substr(@s, N'..', 3) s3, regexp_replace(@s, N'.', N'x', 3) r3, regexp_replace(@s, N'.', N'x', 1, 2) r2
go
declare @s nvarchar(20) = N'a' + nchar(0xD83D) + nchar(0xDE00) + N'b' + nchar(0xD83D) + nchar(0xDE00) + N'c'; select match_id, start_position, end_position, match_value from regexp_matches(@s, N'[^a]')
go
declare @s nvarchar(20) = N'a' + nchar(0xD83D) + nchar(0xDE00) + N'b'; select regexp_instr(@s collate Latin1_General_100_CI_AS_SC, N'b') sc, regexp_instr(@s collate Latin1_General_BIN2, N'b') b2, regexp_instr(cast(@s as varchar(20)) collate Latin1_General_100_CI_AS_SC_UTF8, 'b') u8
go
declare @s nvarchar(20) = N'a' + nchar(0xD83D) + nchar(0xDE00) + N'b'; select * from regexp_split_to_table(@s, N'b')
go

-- ## regexp 2
select regexp_count(N'a😀b😁c', N'.'), regexp_count(N'a😀b😁c', N'[^a]'), regexp_count(N'a😀b😁c', N'😀'), regexp_count(N'a😀b😁c', N'[😀]'), regexp_count(N'a😀b😁c', N'[😀-😎]'), regexp_count(N'a😀b😁c', N'[^😀]'), regexp_count(N'a😀b😁c', N'\W'), regexp_count(N'a😀b😁c', N'\D'), regexp_count(N'a😀b😁c', N'\S'), regexp_count(N'a😀b😁c', N'[\W]'), regexp_count(N'a😀b😁c', N'[^\w]'), regexp_count(N'a😀b😁c', N'[^\W]'), regexp_count(N'a😀b😁c', N'.{2}'), regexp_count(N'a😀b😁c', N'\x{1F600}'), regexp_count(N'a😀b😁c', N'[\x{1F600}-\x{1F64F}]'), regexp_count(N'a😀b😁c', N'\p{So}'), regexp_count(N'a😀b😁c', N'[\p{So}]'), regexp_count(N'a😀b😁c', N'\P{L}'), regexp_count(N'a😀b😁c', N''), regexp_count(N'a😀b😁c', N'[^[:alpha:]]'), regexp_count(N'a😀b😁c', N'(?s).'), regexp_count(N'a😀b😁c', N'😀?b')
go
select regexp_instr(N'a😀b😁c', N'b'), regexp_instr(N'a😀b😁c', N'b', 3), regexp_instr(N'a😀b😁c', N'b', 4), regexp_instr(N'a😀b😁c', N'b', 1, 1, 1), regexp_instr(N'a😀b😁c', N'.', 2, 1, 1), regexp_instr(N'a😀b😁c', N'.', 3), regexp_instr(N'a😀b😁c', N'[^a]'), regexp_count(N'a😀b😁c', N'.', 2), regexp_count(N'a😀b😁c', N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(N'a😀b😁c', N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b😁c', N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b😁c', N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b😁c', N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b😁c', N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b😁c', N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b😁c', N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b😁c', N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b😁c', N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b😁c', N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(N'a😀b😁c', N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(N'a😀b😁c', N'[^a-z]')
go
select regexp_count(N'😀', N'.'), regexp_count(N'😀', N'[^a]'), regexp_count(N'😀', N'😀'), regexp_count(N'😀', N'[😀]'), regexp_count(N'😀', N'[😀-😎]'), regexp_count(N'😀', N'[^😀]'), regexp_count(N'😀', N'\W'), regexp_count(N'😀', N'\D'), regexp_count(N'😀', N'\S'), regexp_count(N'😀', N'[\W]'), regexp_count(N'😀', N'[^\w]'), regexp_count(N'😀', N'[^\W]'), regexp_count(N'😀', N'.{2}'), regexp_count(N'😀', N'\x{1F600}'), regexp_count(N'😀', N'[\x{1F600}-\x{1F64F}]'), regexp_count(N'😀', N'\p{So}'), regexp_count(N'😀', N'[\p{So}]'), regexp_count(N'😀', N'\P{L}'), regexp_count(N'😀', N''), regexp_count(N'😀', N'[^[:alpha:]]'), regexp_count(N'😀', N'(?s).'), regexp_count(N'😀', N'😀?b')
go
select regexp_instr(N'😀', N'b'), regexp_instr(N'😀', N'b', 3), regexp_instr(N'😀', N'b', 4), regexp_instr(N'😀', N'b', 1, 1, 1), regexp_instr(N'😀', N'.', 2, 1, 1), regexp_instr(N'😀', N'.', 3), regexp_instr(N'😀', N'[^a]'), regexp_count(N'😀', N'.', 2), regexp_count(N'😀', N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(N'😀', N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'😀', N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'😀', N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'😀', N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'😀', N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'😀', N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'😀', N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'😀', N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'😀', N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'😀', N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(N'😀', N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(N'😀', N'[^a-z]')
go
select regexp_count(N'a' + nchar(0xD83D) + N'b', N'.'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[^a]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'😀'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[😀]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[😀-😎]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[^😀]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'\W'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'\D'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'\S'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[\W]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[^\w]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[^\W]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'.{2}'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'\x{1F600}'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[\x{1F600}-\x{1F64F}]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'\p{So}'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[\p{So}]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'\P{L}'), regexp_count(N'a' + nchar(0xD83D) + N'b', N''), regexp_count(N'a' + nchar(0xD83D) + N'b', N'[^[:alpha:]]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'(?s).'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'😀?b')
go
select regexp_instr(N'a' + nchar(0xD83D) + N'b', N'b'), regexp_instr(N'a' + nchar(0xD83D) + N'b', N'b', 3), regexp_instr(N'a' + nchar(0xD83D) + N'b', N'b', 4), regexp_instr(N'a' + nchar(0xD83D) + N'b', N'b', 1, 1, 1), regexp_instr(N'a' + nchar(0xD83D) + N'b', N'.', 2, 1, 1), regexp_instr(N'a' + nchar(0xD83D) + N'b', N'.', 3), regexp_instr(N'a' + nchar(0xD83D) + N'b', N'[^a]'), regexp_count(N'a' + nchar(0xD83D) + N'b', N'.', 2), regexp_count(N'a' + nchar(0xD83D) + N'b', N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xD83D) + N'b', N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xD83D) + N'b', N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xD83D) + N'b', N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xD83D) + N'b', N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xD83D) + N'b', N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xD83D) + N'b', N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xD83D) + N'b', N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xD83D) + N'b', N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xD83D) + N'b', N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xD83D) + N'b', N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(N'a' + nchar(0xD83D) + N'b', N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(N'a' + nchar(0xD83D) + N'b', N'[^a-z]')
go
select regexp_count(N'a' + nchar(0xDE00) + N'b', N'.'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[^a]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'😀'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[😀]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[😀-😎]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[^😀]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'\W'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'\D'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'\S'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[\W]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[^\w]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[^\W]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'.{2}'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'\x{1F600}'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[\x{1F600}-\x{1F64F}]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'\p{So}'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[\p{So}]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'\P{L}'), regexp_count(N'a' + nchar(0xDE00) + N'b', N''), regexp_count(N'a' + nchar(0xDE00) + N'b', N'[^[:alpha:]]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'(?s).'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'😀?b')
go
select regexp_instr(N'a' + nchar(0xDE00) + N'b', N'b'), regexp_instr(N'a' + nchar(0xDE00) + N'b', N'b', 3), regexp_instr(N'a' + nchar(0xDE00) + N'b', N'b', 4), regexp_instr(N'a' + nchar(0xDE00) + N'b', N'b', 1, 1, 1), regexp_instr(N'a' + nchar(0xDE00) + N'b', N'.', 2, 1, 1), regexp_instr(N'a' + nchar(0xDE00) + N'b', N'.', 3), regexp_instr(N'a' + nchar(0xDE00) + N'b', N'[^a]'), regexp_count(N'a' + nchar(0xDE00) + N'b', N'.', 2), regexp_count(N'a' + nchar(0xDE00) + N'b', N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xDE00) + N'b', N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xDE00) + N'b', N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xDE00) + N'b', N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xDE00) + N'b', N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a' + nchar(0xDE00) + N'b', N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xDE00) + N'b', N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xDE00) + N'b', N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xDE00) + N'b', N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xDE00) + N'b', N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a' + nchar(0xDE00) + N'b', N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(N'a' + nchar(0xDE00) + N'b', N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(N'a' + nchar(0xDE00) + N'b', N'[^a-z]')
go
select regexp_count(N'❤️👍🏽x', N'.'), regexp_count(N'❤️👍🏽x', N'[^a]'), regexp_count(N'❤️👍🏽x', N'😀'), regexp_count(N'❤️👍🏽x', N'[😀]'), regexp_count(N'❤️👍🏽x', N'[😀-😎]'), regexp_count(N'❤️👍🏽x', N'[^😀]'), regexp_count(N'❤️👍🏽x', N'\W'), regexp_count(N'❤️👍🏽x', N'\D'), regexp_count(N'❤️👍🏽x', N'\S'), regexp_count(N'❤️👍🏽x', N'[\W]'), regexp_count(N'❤️👍🏽x', N'[^\w]'), regexp_count(N'❤️👍🏽x', N'[^\W]'), regexp_count(N'❤️👍🏽x', N'.{2}'), regexp_count(N'❤️👍🏽x', N'\x{1F600}'), regexp_count(N'❤️👍🏽x', N'[\x{1F600}-\x{1F64F}]'), regexp_count(N'❤️👍🏽x', N'\p{So}'), regexp_count(N'❤️👍🏽x', N'[\p{So}]'), regexp_count(N'❤️👍🏽x', N'\P{L}'), regexp_count(N'❤️👍🏽x', N''), regexp_count(N'❤️👍🏽x', N'[^[:alpha:]]'), regexp_count(N'❤️👍🏽x', N'(?s).'), regexp_count(N'❤️👍🏽x', N'😀?b')
go
select regexp_instr(N'❤️👍🏽x', N'b'), regexp_instr(N'❤️👍🏽x', N'b', 3), regexp_instr(N'❤️👍🏽x', N'b', 4), regexp_instr(N'❤️👍🏽x', N'b', 1, 1, 1), regexp_instr(N'❤️👍🏽x', N'.', 2, 1, 1), regexp_instr(N'❤️👍🏽x', N'.', 3), regexp_instr(N'❤️👍🏽x', N'[^a]'), regexp_count(N'❤️👍🏽x', N'.', 2), regexp_count(N'❤️👍🏽x', N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(N'❤️👍🏽x', N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'❤️👍🏽x', N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'❤️👍🏽x', N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'❤️👍🏽x', N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'❤️👍🏽x', N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'❤️👍🏽x', N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'❤️👍🏽x', N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'❤️👍🏽x', N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'❤️👍🏽x', N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'❤️👍🏽x', N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(N'❤️👍🏽x', N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(N'❤️👍🏽x', N'[^a-z]')
go
select regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^a]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'😀'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[😀]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[😀-😎]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^😀]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'\W'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'\D'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'\S'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[\W]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^\w]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^\W]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.{2}'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'\x{1F600}'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[\x{1F600}-\x{1F64F}]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'\p{So}'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[\p{So}]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'\P{L}'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N''), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^[:alpha:]]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'(?s).'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'😀?b')
go
select regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'b'), regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'b', 3), regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'b', 4), regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'b', 1, 1, 1), regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 2, 1, 1), regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 3), regexp_instr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^a]'), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 2), regexp_count(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(N'a😀b' collate Latin1_General_100_CI_AS_SC, N'[^a-z]')
go
select regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^a]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'😀'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[😀]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[😀-😎]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^😀]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'\W'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'\D'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'\S'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[\W]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^\w]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^\W]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.{2}'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'\x{1F600}'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[\x{1F600}-\x{1F64F}]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'\p{So}'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[\p{So}]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'\P{L}'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N''), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^[:alpha:]]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'(?s).'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'😀?b')
go
select regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'b'), regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'b', 3), regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'b', 4), regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'b', 1, 1, 1), regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 2, 1, 1), regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 3), regexp_instr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^a]'), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 2), regexp_count(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 3)
go
select convert(varchar(400), cast(regexp_substr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^a]') as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 3) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', 1, 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_substr(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.+') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'.', N'x') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'(.)', N'<\1>', 2) as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^a-z]', N'') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'b', N'😎') as varbinary(200)), 2), convert(varchar(400), cast(regexp_replace(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'', N'-') as varbinary(200)), 2)
go
select match_id, start_position, end_position, convert(varchar(400), cast(match_value as varbinary(200)), 2), cast(substring_matches as nvarchar(200)) from regexp_matches(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'([^a])(b)?')
go
select ordinal, convert(varchar(400), cast(value as varbinary(200)), 2) from regexp_split_to_table(cast(N'a😀b' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(20)), N'[^a-z]')
go
select iif(regexp_like(N'😀', N'^.$'), 1, 0), iif(regexp_like(N'😀', N'^..$'), 1, 0), iif(regexp_like(N'a😀', N'^[a-z]\W$'), 1, 0), iif(regexp_like(N'😀😁', N'^[😀-😎]+$'), 1, 0), iif(regexp_like(N'𐐀', N'𐐨', 'i'), 1, 0), iif(regexp_like(N'😀', N'[^😀]'), 1, 0)
go

-- ## regexp 3
create table #t (s varchar(20) collate Latin1_General_100_CI_AS, z int, f varchar(5)); insert #t values ('ab', 0, 'q')
go
select regexp_count(s, 'a', 0) from #t
go
select regexp_count('ab', 'a', 0)
go
select regexp_count(s, 'a', z) from #t
go
declare @z int = 0; select regexp_count('ab', 'a', @z)
go
select regexp_count(s, 'a', 1, 'q') from #t
go
select regexp_count('ab', 'a', 1, 'q')
go
select regexp_count(s, 'a', 1, f) from #t
go
select regexp_replace(s, 'a', 'b', 1, 0, f) from #t
go
select regexp_replace(s, 'a', 'b', 0) from #t
go
select regexp_replace('ab', 'a', 'b', 0)
go
select regexp_replace(s, 'a', 'b', 1, -1) from #t
go
select regexp_instr(s, 'a', 0) from #t
go
select regexp_instr(s, 'a', 1, 0) from #t
go
select regexp_instr(s, 'a', 1, 1, 2) from #t
go
select regexp_instr(s, 'a', 1, 1, 0, 'q') from #t
go
select regexp_instr(s, 'a', 1, 1, 0, 'c', -1) from #t
go
select regexp_substr(s, 'a', 0) from #t
go
select regexp_substr(s, 'a', 1, 0) from #t
go
select regexp_substr(s, 'a', 1, 1, 'q') from #t
go
select regexp_substr(s, 'a', 1, 1, 'c', -1) from #t
go
select 1 from #t where regexp_like(s, 'a', 'q')
go
select 1 from #t where regexp_like(s, 'a', f)
go
select 1 where regexp_like('ab', 'a', 'q')
go
select regexp_count(s, '(') from #t
go
select regexp_count('ab', '(')
go
select m.* from #t cross apply regexp_matches(s, 'a', 'q') m
go
select m.* from #t cross apply regexp_split_to_table(s, 'a', f) m
go

-- ## regexp 4
begin try select regexp_count('a', 'a', 0) end try begin catch select error_number(), error_state(), error_severity() end catch
go
begin try select regexp_replace('a', 'a', 'b', 0) end try begin catch select error_number(), error_state() end catch
go
begin try select regexp_instr('a', 'a', 1, 1, 2) end try begin catch select error_number(), error_state() end catch
go
begin try select regexp_substr('a', 'a', 0) end try begin catch select error_number(), error_state() end catch
go
begin try select regexp_count('a', '(') end try begin catch select error_number(), error_state() end catch
go
begin try select regexp_count('a', 'a', 1, 'q') end try begin catch select error_number(), error_state() end catch
go
select regexp_count('a', 'a', 0)
go
select regexp_replace('a', 'a', 'b', 0)
go
select regexp_instr('a', 'a', 1, 1, 2)
go
select regexp_count('a', '(')
go
select regexp_count('a', 'a', 1, 'q')
go

-- ## regexp 5
declare @i int = 0; begin try select regexp_count('a', 'a', @i) end try begin catch select error_number(), error_state() end catch
go
declare @i int = 0; begin try select regexp_replace('a', 'a', 'b', @i) end try begin catch select error_number(), error_state() end catch
go
declare @i int = 2; begin try select regexp_instr('a', 'a', 1, 1, @i) end try begin catch select error_number(), error_state() end catch
go
declare @f varchar(3) = 'q'; begin try select regexp_count('a', 'a', 1, @f) end try begin catch select error_number(), error_state() end catch
go
declare @f varchar(3) = 'q'; select regexp_count('a', 'a', 1, @f)
go
declare @i int = 0; select regexp_replace('a', 'a', 'b', @i)
go
declare @i int = 0; select regexp_count('a', 'a', @i)
go

-- ## regexp 6
select regexp_count(N'a😀b😁c', N'.'), 5
go
select regexp_count(N'a😀b😁c', N'[^a]'), 4
go
select regexp_count(N'a😀b😁c', N'😀'), 1
go
select regexp_count(N'a😀b😁c', N'[😀]'), 1
go
select regexp_count(N'a😀b😁c', N'[😀-😎]'), 2
go
select regexp_count(N'a😀b😁c', N'[^😀]'), 4
go
select regexp_count(N'a😀b😁c', N'\W'), 2
go
select regexp_count(N'a😀b😁c', N'\D'), 5
go
select regexp_count(N'a😀b😁c', N'[\W]'), 2
go
select regexp_count(N'a😀b😁c', N'[^\w]'), 2
go
select regexp_count(N'a😀b😁c', N'[^\W]'), 3
go
select regexp_count(N'a😀b😁c', N'.{2}'), 2
go
select regexp_count(N'a😀b😁c', N'\x{1F600}'), 1
go
select regexp_count(N'a😀b😁c', N'[\x{1F600}-\x{1F64F}]'), 2
go
select regexp_count(N'a😀b😁c', N'\p{So}'), 2
go
select regexp_count(N'a😀b😁c', N'[\p{So}]'), 2
go
select regexp_count(N'a😀b😁c', N'\P{L}'), 2
go
select regexp_count(N'a😀b😁c', N'\p{L}'), 3
go
select regexp_count(N'a😀b😁c', N'[^[:alpha:]]'), 2
go
select regexp_count(N'a😀b😁c', N'(?s).'), 5
go
select regexp_count(N'a😀b😁c', N'😀?b'), 1
go
select regexp_count(N'a😀b😁c', N'[😁-😎b]'), 2
go
select regexp_count(N'a😀b😁c', N'[a\p{So}]'), 3
go
select regexp_count(N'a😀b😁c', N'[日]'), 0
go
select regexp_count(N'a😀b😁c', N'😀|c'), 2
go
select regexp_count(N'a😀b😁c', N'(😀b)+'), 1
go
select regexp_count(N'a😀b😁c', N'\Q😀\E'), 1
go
select regexp_count(N'a😀b😁c', N'😎'), 0
go
select regexp_count(N'a😀b😁c', N'[^😎]'), 5
go
select regexp_count(N'a😀b😁c', N'[日-😀]'), 1
go
select regexp_count(N'a😀b😁c', N'\p{Any}'), 5
go
select cast(regexp_instr(N'a😀b😁c', N'b') as nvarchar(200)), N'4'
go
select cast(regexp_instr(N'a😀b😁c', N'b', 3) as nvarchar(200)), N'4'
go
select cast(regexp_instr(N'a😀b😁c', N'b', 4) as nvarchar(200)), N'0'
go
select cast(regexp_instr(N'a😀b😁c', N'.', 2, 1, 1) as nvarchar(200)), N'4'
go
select cast(regexp_substr(N'a😀b😁c', N'.', 2) as nvarchar(200)), N'😀'
go
select cast(regexp_substr(N'a😀b😁c', N'(.)(b)', 1, 1, '', 1) as nvarchar(200)), N'😀'
go
select cast(regexp_replace(N'a😀b😁c', N'(.)b', N'<\1>😎') as nvarchar(200)), N'a<😀>😎😁c'
go
select cast(regexp_replace(N'a😀b😁c', N'[^a-z]', N'') as nvarchar(200)), N'abc'
go
select cast(regexp_replace(N'a😀b😁c', N'.', N'x', 3) as nvarchar(200)), N'a😀xxx'
go
select cast((select string_agg(concat(start_position, '-', end_position, ':', match_value), ' ') from regexp_matches(N'a😀b😁c', N'[^a-z]b?')) as nvarchar(200)), N'2-3:😀b 4-4:😁'
go
select cast((select string_agg(value, '|') within group (order by ordinal) from regexp_split_to_table(N'a😀b😁c', N'[😀-😎]')) as nvarchar(200)), N'a|b|c'
go
select cast(unicode(regexp_substr(N'a' + nchar(0xD83D) + N'b', N'[^a]')) as nvarchar(200)), N'65533'
go
select cast(iif(regexp_like(N'😀', N'^.$'), 1, 0) as nvarchar(200)), N'1'
go
select cast(iif(regexp_like(N'𐐀', N'𐐨', 'i'), 1, 0) as nvarchar(200)), N'1'
go
select cast(iif(regexp_like(N'𐐀', N'𐐨'), 1, 0) as nvarchar(200)), N'0'
go
select cast(iif(regexp_like(N'𐐀', N'(?i)[𐐨-𐐩]'), 1, 0) as nvarchar(200)), N'1'
go
select top 1 concat_ws(' ', cast(sql_variant_property(value, 'BaseType') as varchar(20)), cast(sql_variant_property(value, 'MaxLength') as int)), 'varchar 50' from string_split(cast('a b' as varchar(50)), ' ')
go
select top 1 concat_ws(' ', cast(sql_variant_property(value, 'BaseType') as varchar(20)), cast(sql_variant_property(value, 'MaxLength') as int)), 'nvarchar 100' from string_split(cast('a b' as varchar(50)), N' ')
go
select top 1 concat_ws(' ', cast(sql_variant_property(value, 'BaseType') as varchar(20)), cast(sql_variant_property(value, 'MaxLength') as int)), 'nvarchar 6' from string_split(cast('ab' as char(3)), N'b')
go
select top 1 concat_ws(' ', cast(sql_variant_property(value, 'BaseType') as varchar(20)), cast(sql_variant_property(value, 'MaxLength') as int)), 'nvarchar 100' from string_split(cast('a b' as nvarchar(50)), ' ')
go
declare @h nchar(1) = nchar(0xD83D), @l nchar(1) = nchar(0xDE00), @w nchar(1) = nchar(888);
        select concat_ws(' ', charindex(@h, N'a😀b' collate Latin1_General_100_CI_AS), charindex(@l, N'a😀b' collate Latin1_General_100_CI_AS), charindex(N'😀', N'a😀b' collate Latin1_General_100_CI_AS), charindex(N'a' + @h, N'a😀b' collate Latin1_General_100_CI_AS), charindex(@l + N'b', N'a😀b' collate Latin1_General_100_CI_AS),
          charindex(@w, N'a' + @w + N'b' collate Latin1_General_100_CI_AS), charindex(@w + N'b', N'a' + @w + N'b' collate Latin1_General_100_CI_AS), charindex(@w + N'b', N'a' + @w + @w + N'b' collate Latin1_General_100_CI_AS), charindex(N'b', N'a' + nchar(0xDB40) + nchar(0xDC67) + N'b' collate Latin1_General_100_CI_AS)); select '2 3 2 1 3 0 3 4 4'
go
declare @h nchar(1) = nchar(0xD83D), @l nchar(1) = nchar(0xDE00), @w nchar(1) = nchar(888);
        select concat_ws(' ', charindex(@h, N'a😀b' collate Finnish_Swedish_100_CI_AS), charindex(@l, N'a😀b' collate Finnish_Swedish_100_CI_AS), charindex(N'😀', N'a😀b' collate Finnish_Swedish_100_CI_AS), charindex(N'a' + @h, N'a😀b' collate Finnish_Swedish_100_CI_AS), charindex(@l + N'b', N'a😀b' collate Finnish_Swedish_100_CI_AS),
          charindex(@w, N'a' + @w + N'b' collate Finnish_Swedish_100_CI_AS), charindex(@w + N'b', N'a' + @w + N'b' collate Finnish_Swedish_100_CI_AS), charindex(@w + N'b', N'a' + @w + @w + N'b' collate Finnish_Swedish_100_CI_AS), charindex(N'b', N'a' + nchar(0xDB40) + nchar(0xDC67) + N'b' collate Finnish_Swedish_100_CI_AS)); select '2 3 2 1 3 0 3 4 4'
go
declare @h nchar(1) = nchar(0xD83D), @l nchar(1) = nchar(0xDE00), @w nchar(1) = nchar(888);
        select concat_ws(' ', charindex(@h, N'a😀b' collate Latin1_General_100_CI_AS_SC), charindex(@l, N'a😀b' collate Latin1_General_100_CI_AS_SC), charindex(N'😀', N'a😀b' collate Latin1_General_100_CI_AS_SC), charindex(N'a' + @h, N'a😀b' collate Latin1_General_100_CI_AS_SC), charindex(@l + N'b', N'a😀b' collate Latin1_General_100_CI_AS_SC),
          charindex(@w, N'a' + @w + N'b' collate Latin1_General_100_CI_AS_SC), charindex(@w + N'b', N'a' + @w + N'b' collate Latin1_General_100_CI_AS_SC), charindex(@w + N'b', N'a' + @w + @w + N'b' collate Latin1_General_100_CI_AS_SC), charindex(N'b', N'a' + nchar(0xDB40) + nchar(0xDC67) + N'b' collate Latin1_General_100_CI_AS_SC)); select '0 0 2 0 0 0 3 4 3'
go
declare @h nchar(1) = nchar(0xD83D), @l nchar(1) = nchar(0xDE00), @w nchar(1) = nchar(888);
        select concat_ws(' ', charindex(@h, N'a😀b' collate Latin1_General_CI_AS), charindex(@l, N'a😀b' collate Latin1_General_CI_AS), charindex(N'😀', N'a😀b' collate Latin1_General_CI_AS), charindex(N'a' + @h, N'a😀b' collate Latin1_General_CI_AS), charindex(@l + N'b', N'a😀b' collate Latin1_General_CI_AS),
          charindex(@w, N'a' + @w + N'b' collate Latin1_General_CI_AS), charindex(@w + N'b', N'a' + @w + N'b' collate Latin1_General_CI_AS), charindex(@w + N'b', N'a' + @w + @w + N'b' collate Latin1_General_CI_AS), charindex(N'b', N'a' + nchar(0xDB40) + nchar(0xDC67) + N'b' collate Latin1_General_CI_AS)); select '0 0 0 1 4 0 3 4 4'
go
select datalength(replace(N'ab' + nchar(888) + nchar(888) + N'c', N'b' + nchar(888), N'')), 4
go
select datalength(replace(N'ab' + nchar(888) + nchar(888) + N'c', N'b', N'')), 8
go
select datalength(replace(N'a' + nchar(0x0E4C) + N'c', N'a', N'')), 2
go
select datalength(replace(N'a' + nchar(0x0DCA) + N'c' collate Latin1_General_100_CI_AS, N'a', N'')), 2
go
select datalength(replace(N'a' + nchar(0x0DCA) + N'c', N'a', N'')), 4
go
select datalength(replace(N'e' + nchar(0x301) + nchar(0xFE0F), nchar(0x301), N'')), 2
go
select concat_ws(' ', iif(N'😀' like N'[😀]' collate SQL_Latin1_General_CP1_CI_AS, 1, 0), iif(N'a😀b' like N'%[😀]%' collate SQL_Latin1_General_CP1_CI_AS, 1, 0), iif(N'a😁b' like N'%[😀]%' collate SQL_Latin1_General_CP1_CI_AS, 1, 0), iif(N'😀' like N'[😀][😀]' collate SQL_Latin1_General_CP1_CI_AS, 1, 0), iif(N'c' like N'[^😀]' collate SQL_Latin1_General_CP1_CI_AS, 1, 0), iif(N'😀 ' like N'%[ ]' collate SQL_Latin1_General_CP1_CI_AS, 1, 0), iif(N'😎' like N'%[😀-😏]%' collate SQL_Latin1_General_CP1_CI_AS, 1, 0)), '0 0 0 0 1 1 0'
go
select concat_ws(' ', iif(N'😀' like N'[😀]' collate Latin1_General_100_CI_AS, 1, 0), iif(N'a😀b' like N'%[😀]%' collate Latin1_General_100_CI_AS, 1, 0), iif(N'a😁b' like N'%[😀]%' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😀' like N'[😀][😀]' collate Latin1_General_100_CI_AS, 1, 0), iif(N'c' like N'[^😀]' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😀 ' like N'%[ ]' collate Latin1_General_100_CI_AS, 1, 0), iif(N'😎' like N'%[😀-😏]%' collate Latin1_General_100_CI_AS, 1, 0)), '0 1 1 1 1 0 1'
go
select concat_ws(' ', iif(N'😀' like N'[😀]' collate Finnish_Swedish_100_CI_AS, 1, 0), iif(N'a😀b' like N'%[😀]%' collate Finnish_Swedish_100_CI_AS, 1, 0), iif(N'a😁b' like N'%[😀]%' collate Finnish_Swedish_100_CI_AS, 1, 0), iif(N'😀' like N'[😀][😀]' collate Finnish_Swedish_100_CI_AS, 1, 0), iif(N'c' like N'[^😀]' collate Finnish_Swedish_100_CI_AS, 1, 0), iif(N'😀 ' like N'%[ ]' collate Finnish_Swedish_100_CI_AS, 1, 0), iif(N'😎' like N'%[😀-😏]%' collate Finnish_Swedish_100_CI_AS, 1, 0)), '0 1 1 1 1 0 1'
go
select concat_ws(' ', iif(N'😀' like N'[😀]' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'a😀b' like N'%[😀]%' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'a😁b' like N'%[😀]%' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'😀' like N'[😀][😀]' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'c' like N'[^😀]' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'😀 ' like N'%[ ]' collate Latin1_General_100_CI_AS_SC, 1, 0), iif(N'😎' like N'%[😀-😏]%' collate Latin1_General_100_CI_AS_SC, 1, 0)), '1 1 0 0 1 0 0'
go
select concat_ws(' ', iif(N'😀' like N'[😀]' collate Latin1_General_BIN2, 1, 0), iif(N'a😀b' like N'%[😀]%' collate Latin1_General_BIN2, 1, 0), iif(N'a😁b' like N'%[😀]%' collate Latin1_General_BIN2, 1, 0), iif(N'😀' like N'[😀][😀]' collate Latin1_General_BIN2, 1, 0), iif(N'c' like N'[^😀]' collate Latin1_General_BIN2, 1, 0), iif(N'😀 ' like N'%[ ]' collate Latin1_General_BIN2, 1, 0), iif(N'😎' like N'%[😀-😏]%' collate Latin1_General_BIN2, 1, 0)), '0 1 1 1 1 0 1'
go
declare @t table (u varchar(40) collate Latin1_General_100_CI_AS_SC_UTF8, n nvarchar(40) collate Latin1_General_100_CI_AS_SC);
        insert @t values (N'a❤️b👍!', N'a❤️b👍!');
        select concat_ws(' ', len(u), convert(varchar(90), cast(substring(u, 2, 1) as varbinary(40)), 2), convert(varchar(90), cast(left(u, 2) as varbinary(40)), 2), convert(varchar(90), cast(substring(u, 3, 2) as varbinary(40)), 2), charindex('b', u), patindex(N'%b%', u), convert(varchar(90), cast(reverse(left(u, 4)) as varbinary(40)), 2), convert(varchar(90), cast(cast(u as varchar(5)) as varbinary(40)), 2),
          convert(varchar(90), cast(replace(cast(cast(N'❤️' as nvarchar(9)) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)), cast(cast(N'❤' as nvarchar(9)) collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)), 'x') as varbinary(40)), 2),
          convert(varchar(90), cast(cast(N'x' + nchar(0xD83D) + N'y' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9)) as varbinary(40)), 2), len(n)) from @t; select '5 E29DA4EFB88F 61E29DA4EFB88F 62F09F918D 3 3 F09F918D62E29DA4EFB88F61 61 78 78EFBFBD79 6'
go
declare @s nvarchar(9) = N'a😀', @v nvarchar(2);
        set @v = @s collate Latin1_General_100_CI_AS_SC;
        select concat_ws(' ', datalength(cast(@s collate Latin1_General_100_CI_AS_SC as nvarchar(2))), datalength(cast(@s collate Latin1_General_100_CI_AS_SC as nchar(2))), datalength(cast(@s as nvarchar(2))),
          datalength(try_convert(nvarchar(2), @s collate Latin1_General_100_CI_AS_SC)), datalength(cast(cast(@s as nvarchar(max)) collate Latin1_General_100_CI_AS_SC as nvarchar(2))), datalength(@v),
          datalength(isnull(cast(null as nvarchar(2)), @s collate Latin1_General_100_CI_AS_SC)), datalength(replicate(N'a', 3999) + N'😀' collate Latin1_General_100_CI_AS_SC), datalength(replicate(N'a', 3999) + N'😀')); select '2 2 4 2 4 4 4 7998 8000'
go
declare @t table (e varchar(9) collate Latin1_General_100_CI_AS_SC_UTF8, l varchar(8000) collate Latin1_General_100_CI_AS_SC_UTF8);
        insert @t values (N'é', replicate(N'é', 4000));
        select concat_ws(' ', datalength(replicate(e, 5000)), datalength(l + 'abc'), datalength(replace(l, e, cast(N'日' collate Latin1_General_100_CI_AS_SC_UTF8 as varchar(9))))) from @t; select '8000 8000 7998'
go
declare @x xml = N'<a>😀b</a>', @y xml = N'<a>é😀b</a>';
        select concat_ws(' ', @x.value('string-length((/a)[1])', 'int'), @y.value('substring((/a)[1], 1, 2)', 'nvarchar(9)'), @y.value('substring((/a)[1], 3)', 'nvarchar(9)'), iif(checksum(N'Hi 😀!') = checksum(N'Hi !'), 1, 0)); select '2 é😀 b 1'
go
select concat_ws(' ', patindex(N'%E%' collate Latin1_General_CS_AS, N'abcde'), patindex(N'%e%' collate Latin1_General_CI_AI, N'abé'), patindex(N'%b%' collate Latin1_General_100_CI_AS_SC, N'a😀b'), patindex(N'%E%', N'abcde')); select '0 3 3 5'
go

