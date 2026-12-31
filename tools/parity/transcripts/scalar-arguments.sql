-- ## scalar-arguments 1 f000
begin try select left('abc', -1) r, sql_variant_property(left('abc', -1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 2 f001
begin try select right('abc', 0) r, sql_variant_property(right('abc', 0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 3 f002
begin try select substring('abc', 0, 2) r, sql_variant_property(substring('abc', 0, 2), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 4 f003
begin try select substring('abc', -5, 7) r, sql_variant_property(substring('abc', -5, 7), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 5 f004
begin try select substring('abc', 2, -1) r, sql_variant_property(substring('abc', 2, -1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 6 f005
begin try select stuff('abcdef', 0, 1, 'x') r, sql_variant_property(stuff('abcdef', 0, 1, 'x'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 7 f006
begin try select stuff('abcdef', 7, 1, 'x') r, sql_variant_property(stuff('abcdef', 7, 1, 'x'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 8 f007
begin try select stuff('abcdef', 6, 10, 'x') r, sql_variant_property(stuff('abcdef', 6, 10, 'x'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 9 f008
begin try select stuff('abc', 2, -1, 'x') r, sql_variant_property(stuff('abc', 2, -1, 'x'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 10 f009
begin try select replicate('ab', -1) r, sql_variant_property(replicate('ab', -1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 11 f010
begin try select replicate('ab', 0) r, sql_variant_property(replicate('ab', 0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 12 f011
begin try select replicate(N'ab', 5000) r, sql_variant_property(replicate(N'ab', 5000), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 13 f012
begin try select space(-1) r, sql_variant_property(space(-1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 14 f013
begin try select space(9000) r, sql_variant_property(space(9000), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 15 f014
begin try select charindex('', 'abc') r, sql_variant_property(charindex('', 'abc'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 16 f015
begin try select charindex('b', 'abcb', -3) r, sql_variant_property(charindex('b', 'abcb', -3), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 17 f016
begin try select charindex('b', 'abcb', 3) r, sql_variant_property(charindex('b', 'abcb', 3), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 18 f017
begin try select patindex('%[^a]%', 'aab') r, sql_variant_property(patindex('%[^a]%', 'aab'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 19 f018
begin try select replace('abc', '', 'x') r, sql_variant_property(replace('abc', '', 'x'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 20 f019
begin try select replace('aaa', 'aa', 'b') r, sql_variant_property(replace('aaa', 'aa', 'b'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 21 f020
begin try select replace(null, 'a', 'b') r, sql_variant_property(replace(null, 'a', 'b'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 22 f021
begin try select reverse(N'a😀b') r, sql_variant_property(reverse(N'a😀b'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 23 f022
begin try select len('ab  ') r, sql_variant_property(len('ab  '), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 24 f023
begin try select datalength('ab  ') r, sql_variant_property(datalength('ab  '), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 25 f024
begin try select len(N'😀') r, sql_variant_property(len(N'😀'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 26 f025
begin try select datalength(N'😀') r, sql_variant_property(datalength(N'😀'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 27 f026
begin try select ltrim('  a  ') r, sql_variant_property(ltrim('  a  '), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 28 f027
begin try select trim('x' from 'xxaxx') r, sql_variant_property(trim('x' from 'xxaxx'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 29 f028
begin try select trim('  ') r, sql_variant_property(trim('  '), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 30 f029
begin try select upper(N'ß') r, sql_variant_property(upper(N'ß'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 31 f030
begin try select lower(N'İ') r, sql_variant_property(lower(N'İ'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 32 f031
begin try select ascii('') r, sql_variant_property(ascii(''), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 33 f032
begin try select char(256) r, sql_variant_property(char(256), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 34 f033
begin try select char(-1) r, sql_variant_property(char(-1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 35 f034
begin try select nchar(65536) r, sql_variant_property(nchar(65536), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 36 f035
begin try select unicode(N'😀') r, sql_variant_property(unicode(N'😀'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 37 f036
begin try select concat(null, null) r, sql_variant_property(concat(null, null), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 38 f037
begin try select concat_ws(',', null, 'a', null, 'b') r, sql_variant_property(concat_ws(',', null, 'a', null, 'b'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 39 f038
begin try select string_agg(null, ',') r, sql_variant_property(string_agg(null, ','), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 40 f039
begin try select format(1234.5, 'N2') r, sql_variant_property(format(1234.5, 'N2'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 41 f040
begin try select format(getdate(), 'xx') r, sql_variant_property(format(getdate(), 'xx'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 42 f041
begin try select str(1234.567, 6, 2) r, sql_variant_property(str(1234.567, 6, 2), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 43 f042
begin try select str(1e300) r, sql_variant_property(str(1e300), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 44 f043
begin try select str(-0.5) r, sql_variant_property(str(-0.5), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 45 f044
begin try select round(2.5, 0) r, sql_variant_property(round(2.5, 0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 46 f045
begin try select round(-2.5, 0) r, sql_variant_property(round(-2.5, 0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 47 f046
begin try select round(1.25, 1) r, sql_variant_property(round(1.25, 1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 48 f047
begin try select round(125, -1) r, sql_variant_property(round(125, -1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 49 f048
begin try select round(125, -3) r, sql_variant_property(round(125, -3), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 50 f049
begin try select round(1.5, 0, 1) r, sql_variant_property(round(1.5, 0, 1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 51 f050
begin try select round(cast(9.99 as decimal(3,2)), 1) r, sql_variant_property(round(cast(9.99 as decimal(3,2)), 1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 52 f051
begin try select ceiling(-0.5) r, sql_variant_property(ceiling(-0.5), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 53 f052
begin try select floor(-0.5) r, sql_variant_property(floor(-0.5), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 54 f053
begin try select abs(-2147483648) r, sql_variant_property(abs(-2147483648), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 55 f054
begin try select abs(cast(-128 as smallint)) r, sql_variant_property(abs(cast(-128 as smallint)), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 56 f055
begin try select sign(-0.0) r, sql_variant_property(sign(-0.0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 57 f056
begin try select power(2, -1) r, sql_variant_property(power(2, -1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 58 f057
begin try select power(2.0, -1) r, sql_variant_property(power(2.0, -1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 59 f058
begin try select power(-8, 1.0/3) r, sql_variant_property(power(-8, 1.0/3), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 60 f059
begin try select sqrt(-1) r, sql_variant_property(sqrt(-1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 61 f060
begin try select log(0) r, sql_variant_property(log(0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 62 f061
begin try select log(-1) r, sql_variant_property(log(-1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 63 f062
begin try select log(8, 2) r, sql_variant_property(log(8, 2), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 64 f063
begin try select exp(1000) r, sql_variant_property(exp(1000), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 65 f064
begin try select square(1e200) r, sql_variant_property(square(1e200), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 66 f065
begin try select pi() * 2 r, sql_variant_property(pi() * 2, 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 67 f066
begin try select rand(1) r, sql_variant_property(rand(1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 68 f067
begin try select atn2(0, 0) r, sql_variant_property(atn2(0, 0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 69 f068
begin try select isnumeric('1e5') r, sql_variant_property(isnumeric('1e5'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 70 f069
begin try select isnumeric('$') r, sql_variant_property(isnumeric('$'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 71 f070
begin try select isnumeric('.') r, sql_variant_property(isnumeric('.'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 72 f071
begin try select isnumeric('-') r, sql_variant_property(isnumeric('-'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 73 f072
begin try select isnumeric('1d2') r, sql_variant_property(isnumeric('1d2'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 74 f073
begin try select try_cast('1e5' as int) r, sql_variant_property(try_cast('1e5' as int), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 75 f074
begin try select dateadd(month, 1, '2020-01-31') r, sql_variant_property(dateadd(month, 1, '2020-01-31'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 76 f075
begin try select dateadd(year, 1, '2020-02-29') r, sql_variant_property(dateadd(year, 1, '2020-02-29'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 77 f076
begin try select datediff(year, '2020-12-31', '2021-01-01') r, sql_variant_property(datediff(year, '2020-12-31', '2021-01-01'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 78 f077
begin try select datediff(week, '2023-01-07', '2023-01-08') r, sql_variant_property(datediff(week, '2023-01-07', '2023-01-08'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 79 f078
begin try select datediff(millisecond, '1900-01-01', '2020-01-01') r, sql_variant_property(datediff(millisecond, '1900-01-01', '2020-01-01'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 80 f079
begin try select datediff_big(millisecond, '1900-01-01', '2020-01-01') r, sql_variant_property(datediff_big(millisecond, '1900-01-01', '2020-01-01'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 81 f080
begin try select eomonth('2020-02-10', 1) r, sql_variant_property(eomonth('2020-02-10', 1), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 82 f081
begin try select datefromparts(2020, 2, 30) r, sql_variant_property(datefromparts(2020, 2, 30), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 83 f082
begin try select datename(weekday, '2020-01-01') r, sql_variant_property(datename(weekday, '2020-01-01'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 84 f083
begin try select datepart(iso_week, '2021-01-03') r, sql_variant_property(datepart(iso_week, '2021-01-03'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 85 f084
begin try select datepart(dy, '2020-12-31') r, sql_variant_property(datepart(dy, '2020-12-31'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 86 f085
begin try select datetrunc(quarter, '2020-05-17') r, sql_variant_property(datetrunc(quarter, '2020-05-17'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 87 f086
begin try select isdate('2020-02-30') r, sql_variant_property(isdate('2020-02-30'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 88 f087
begin try select isdate('20200230') r, sql_variant_property(isdate('20200230'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 89 f088
begin try select cast('2020-13-01' as date) r, sql_variant_property(cast('2020-13-01' as date), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 90 f089
begin try select convert(varchar, cast('2020-01-02 03:04:05.678' as datetime), 121) r, sql_variant_property(convert(varchar, cast('2020-01-02 03:04:05.678' as datetime), 121), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 91 f090
begin try select convert(varchar(30), 1.0e0/3, 2) r, sql_variant_property(convert(varchar(30), 1.0e0/3, 2), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 92 f091
begin try select convert(int, 2.9) r, sql_variant_property(convert(int, 2.9), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 93 f092
begin try select convert(int, -2.9) r, sql_variant_property(convert(int, -2.9), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 94 f093
begin try select cast(2.5 as int) r, sql_variant_property(cast(2.5 as int), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 95 f094
begin try select cast('2.5' as int) r, sql_variant_property(cast('2.5' as int), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 96 f095
begin try select cast(1e10 as int) r, sql_variant_property(cast(1e10 as int), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 97 f096
begin try select iif(null, 1, 2) r, sql_variant_property(iif(null, 1, 2), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 98 f097
begin try select choose(0, 'a', 'b') r, sql_variant_property(choose(0, 'a', 'b'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 99 f098
begin try select choose(2, 'a', 'b') r, sql_variant_property(choose(2, 'a', 'b'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 100 f099
begin try select nullif(1, 1.0) r, sql_variant_property(nullif(1, 1.0), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 101 f100
begin try select coalesce(null, null) r, sql_variant_property(coalesce(null, null), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 102 f101
begin try select isnull(null, 1.5) r, sql_variant_property(isnull(null, 1.5), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 103 f102
begin try select isnull(cast(null as int), 1.5) r, sql_variant_property(isnull(cast(null as int), 1.5), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 104 f103
begin try select checksum('a', null) r, sql_variant_property(checksum('a', null), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 105 f104
begin try select binary_checksum('a') r, sql_variant_property(binary_checksum('a'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 106 f105
begin try select hashbytes('MD5', 'abc') r, sql_variant_property(hashbytes('MD5', 'abc'), 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 107 f106
begin try select newid() is not null r, sql_variant_property(newid() is not null, 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 108 f107
begin try select @@max_precision r, sql_variant_property(@@max_precision, 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## scalar-arguments 109 f108
begin try select len(@@version) > 0 r, sql_variant_property(len(@@version) > 0, 'BaseType') t; end try begin catch select error_number() en, error_message() em; end catch;
go
