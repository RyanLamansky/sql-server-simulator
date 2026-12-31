-- ## collation-like 1 c00
begin try select case when 'a' = 'A' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 2 c01
begin try select case when 'a' = 'a  ' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 3 c02
begin try select case when 'a ' = 'a' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 4 c03
begin try select case when N'a' = 'a' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 5 c04
begin try select case when 'ä' = 'a' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 6 c05
begin try select case when 'ä' = 'a' collate Latin1_General_CI_AI then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 7 c06
begin try select case when 'ß' = 'ss' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 8 c07
begin try select case when N'ß' = N'ss' collate Latin1_General_100_CI_AS then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 9 c08
begin try select case when 'a' < 'B' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 10 c09
begin try select case when 'a' < 'B' collate Latin1_General_BIN then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 11 c10
begin try select case when 'Z' < 'a' collate Latin1_General_BIN2 then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 12 c11
begin try select case when N'æ' = N'ae' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 13 c12
begin try select case when 'abc' like 'a%' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 14 c13
begin try select case when 'abc' like 'A_C' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 15 c14
begin try select case when 'a%c' like 'a[%]c' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 16 c15
begin try select case when 'a_c' like 'a\_c' escape '\' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 17 c16
begin try select case when 'abc' like '[a-b]bc' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 18 c17
begin try select case when 'abc' like '[^a]bc' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 19 c18
begin try select case when 'a]c' like 'a]c' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 20 c19
begin try select case when 'abc ' like 'abc' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 21 c20
begin try select case when 'abc' like 'abc ' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 22 c21
begin try select case when N'abc' like N'%b%' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 23 c22
begin try select case when '' like '' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 24 c23
begin try select case when '' like '%' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 25 c24
begin try select case when null like '%' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 26 c25
begin try select case when 'ABC' like 'a%' collate Latin1_General_CS_AS then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 27 c26
begin try select case when 'a' like '[]a]' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 28 c27
begin try select case when '-' like '[a-]' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 29 c28
begin try select case when 'abc' like 'a[bc]%' escape 'a' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 30 c29
begin try select case when 'x' like 'x' escape 'xy' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 31 c30
begin try select case when 'a' collate Latin1_General_CI_AS = 'A' collate Latin1_General_CS_AS then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 32 c31
begin try select case when 'a' collate Latin1_General_CI_AS = N'A' then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 33 c32
begin try select difference('Smith', 'Smyth'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 34 c33
begin try select soundex('Robert'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 35 c34
begin try select soundex(''); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 36 c35
begin try select upper('ı'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 37 c36
begin try select case when 'I' = 'ı' collate Turkish_CI_AS then 1 else 0 end r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 38 c37
begin try select charindex('B', 'abc' collate Latin1_General_CS_AS); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 39 c38
begin try select charindex('B', 'abc'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 40 c39
begin try select replace('aAa' collate Latin1_General_CS_AS, 'a', 'x'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 41 c40
begin try select replace('aAa', 'a', 'x'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 42 c41
begin try select compare_greater = case when 'a' > 'A' collate Latin1_General_CS_AS then 1 else 0 end; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 43 c42
begin try select collationproperty('Latin1_General_CI_AS', 'CodePage'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 44 c43
begin try select collationproperty('Japanese_CI_AS', 'LCID'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 45 c44
begin try select collationproperty('nope', 'CodePage'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 46 c45
begin try select convert(varchar(10), N'Ā'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 47 c46
begin try select convert(varchar(10), N'€'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 48 c47
begin try select convert(varchar(10), N'€' collate Cyrillic_General_CI_AS); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 49 c48
begin try select len(convert(varchar(10), N'😀')); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 50 c49
begin try select string_agg(v, ',') within group (order by v) from (values ('b'), ('A'), ('a'), ('B')) t(v); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 51 c50
begin try select max(v) from (values ('b'), ('A'), ('a'), ('B')) t(v); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## collation-like 52 c51
begin try select count(distinct v) from (values ('b'), ('A'), ('a'), ('B ')) t(v); end try begin catch select error_number() en, error_message() em; end catch;
go
