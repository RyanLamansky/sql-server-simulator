-- ## partitioning 1 int_left_00
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(null) p;
go

-- ## partitioning 2 int_left_01
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(-2147483648) p;
go

-- ## partitioning 3 int_left_02
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(9) p;
go

-- ## partitioning 4 int_left_03
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(10) p;
go

-- ## partitioning 5 int_left_04
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(11) p;
go

-- ## partitioning 6 int_left_05
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(19) p;
go

-- ## partitioning 7 int_left_06
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(20) p;
go

-- ## partitioning 8 int_left_07
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(21) p;
go

-- ## partitioning 9 int_left_08
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(30) p;
go

-- ## partitioning 10 int_left_09
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(31) p;
go

-- ## partitioning 11 int_left_10
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(2147483647) p;
go

-- ## partitioning 12 int_left_11
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf('15') p;
go

-- ## partitioning 13 int_left_12
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(15.9) p;
go

-- ## partitioning 14 int_left_13
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(-0.5) p;
go

-- ## partitioning 15 int_left_14
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(30.4) p;
go

-- ## partitioning 16 int_left_15
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(30.6) p;
go

-- ## partitioning 17 int_left_16
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf('x') p;
go

-- ## partitioning 18 int_left_17
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(2147483648) p;
go

-- ## partitioning 19 int_left_18
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(cast(20 as bigint)) p;
go

-- ## partitioning 20 int_left_19
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(cast(20 as tinyint)) p;
go

-- ## partitioning 21 int_left_20
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(N'20') p;
go

-- ## partitioning 22 int_left_21
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(0x14) p;
go

-- ## partitioning 23 int_left_22
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf('  20 ') p;
go

-- ## partitioning 24 int_left_23
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(1e1) p;
go

-- ## partitioning 25 int_left_24
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(cast(null as int)) p;
go

-- ## partitioning 26 int_left_25
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(cast('2020-01-01' as date)) p;
go

-- ## partitioning 27 int_left_26
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(cast(1 as bit)) p;
go

-- ## partitioning 28 int_left_27
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf($10) p;
go

-- ## partitioning 29 int_right_00
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(null) p;
go

-- ## partitioning 30 int_right_01
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(-2147483648) p;
go

-- ## partitioning 31 int_right_02
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(9) p;
go

-- ## partitioning 32 int_right_03
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(10) p;
go

-- ## partitioning 33 int_right_04
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(11) p;
go

-- ## partitioning 34 int_right_05
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(19) p;
go

-- ## partitioning 35 int_right_06
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(20) p;
go

-- ## partitioning 36 int_right_07
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(21) p;
go

-- ## partitioning 37 int_right_08
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(30) p;
go

-- ## partitioning 38 int_right_09
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(31) p;
go

-- ## partitioning 39 int_right_10
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(2147483647) p;
go

-- ## partitioning 40 int_right_11
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf('15') p;
go

-- ## partitioning 41 int_right_12
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(15.9) p;
go

-- ## partitioning 42 int_right_13
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(-0.5) p;
go

-- ## partitioning 43 int_right_14
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(30.4) p;
go

-- ## partitioning 44 int_right_15
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(30.6) p;
go

-- ## partitioning 45 int_right_16
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf('x') p;
go

-- ## partitioning 46 int_right_17
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(2147483648) p;
go

-- ## partitioning 47 int_right_18
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(cast(20 as bigint)) p;
go

-- ## partitioning 48 int_right_19
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(cast(20 as tinyint)) p;
go

-- ## partitioning 49 int_right_20
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(N'20') p;
go

-- ## partitioning 50 int_right_21
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(0x14) p;
go

-- ## partitioning 51 int_right_22
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf('  20 ') p;
go

-- ## partitioning 52 int_right_23
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(1e1) p;
go

-- ## partitioning 53 int_right_24
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(cast(null as int)) p;
go

-- ## partitioning 54 int_right_25
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(cast('2020-01-01' as date)) p;
go

-- ## partitioning 55 int_right_26
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf(cast(1 as bit)) p;
go

-- ## partitioning 56 int_right_27
create partition function pf (int) as range right for values (10, 20, 30);
go
select $partition.pf($10) p;
go

-- ## partitioning 57 date_left_00
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2020-01-01') p;
go

-- ## partitioning 58 date_left_01
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2019-12-31') p;
go

-- ## partitioning 59 date_left_02
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2020-01-01 00:00:00.001') p;
go

-- ## partitioning 60 date_left_03
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(cast('2020-01-01T23:59:59.999' as datetime)) p;
go

-- ## partitioning 61 date_left_04
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2021-06-30') p;
go

-- ## partitioning 62 date_left_05
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2022-01-01') p;
go

-- ## partitioning 63 date_left_06
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('9999-12-31') p;
go

-- ## partitioning 64 date_left_07
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(null) p;
go

-- ## partitioning 65 date_left_08
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('bogus') p;
go

-- ## partitioning 66 date_left_09
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(20200101) p;
go

-- ## partitioning 67 date_left_10
create partition function pf (date) as range left for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(cast('2020-01-01' as datetimeoffset)) p;
go

-- ## partitioning 68 date_right_00
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2020-01-01') p;
go

-- ## partitioning 69 date_right_01
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2019-12-31') p;
go

-- ## partitioning 70 date_right_02
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2020-01-01 00:00:00.001') p;
go

-- ## partitioning 71 date_right_03
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(cast('2020-01-01T23:59:59.999' as datetime)) p;
go

-- ## partitioning 72 date_right_04
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2021-06-30') p;
go

-- ## partitioning 73 date_right_05
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('2022-01-01') p;
go

-- ## partitioning 74 date_right_06
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('9999-12-31') p;
go

-- ## partitioning 75 date_right_07
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(null) p;
go

-- ## partitioning 76 date_right_08
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf('bogus') p;
go

-- ## partitioning 77 date_right_09
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(20200101) p;
go

-- ## partitioning 78 date_right_10
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
go
select $partition.pf(cast('2020-01-01' as datetimeoffset)) p;
go

-- ## partitioning 79 str_dflt_00
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('a') p;
go

-- ## partitioning 80 str_dflt_01
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('A') p;
go

-- ## partitioning 81 str_dflt_02
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('a ') p;
go

-- ## partitioning 82 str_dflt_03
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('b') p;
go

-- ## partitioning 83 str_dflt_04
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('B') p;
go

-- ## partitioning 84 str_dflt_05
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('ba') p;
go

-- ## partitioning 85 str_dflt_06
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('') p;
go

-- ## partitioning 86 str_dflt_07
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf(null) p;
go

-- ## partitioning 87 str_dflt_08
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('zzzzzzzzzzzz') p;
go

-- ## partitioning 88 str_dflt_09
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf(N'á') p;
go

-- ## partitioning 89 str_dflt_10
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('m') p;
go

-- ## partitioning 90 str_dflt_11
create partition function pf (varchar(5)) as range left for values ('a', 'B', 'm');
go
select $partition.pf('M ') p;
go

-- ## partitioning 91 str_Latin1_General_BIN_00
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('a') p;
go

-- ## partitioning 92 str_Latin1_General_BIN_01
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('A') p;
go

-- ## partitioning 93 str_Latin1_General_BIN_02
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('a ') p;
go

-- ## partitioning 94 str_Latin1_General_BIN_03
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('b') p;
go

-- ## partitioning 95 str_Latin1_General_BIN_04
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('B') p;
go

-- ## partitioning 96 str_Latin1_General_BIN_05
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('ba') p;
go

-- ## partitioning 97 str_Latin1_General_BIN_06
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('') p;
go

-- ## partitioning 98 str_Latin1_General_BIN_07
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf(null) p;
go

-- ## partitioning 99 str_Latin1_General_BIN_08
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('zzzzzzzzzzzz') p;
go

-- ## partitioning 100 str_Latin1_General_BIN_09
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf(N'á') p;
go

-- ## partitioning 101 str_Latin1_General_BIN_10
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('m') p;
go

-- ## partitioning 102 str_Latin1_General_BIN_11
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B', 'm');
go
select $partition.pf('M ') p;
go

-- ## partitioning 103 var_00
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(1) p;
go

-- ## partitioning 104 var_01
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf('a') p;
go

-- ## partitioning 105 var_02
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(2.5) p;
go

-- ## partitioning 106 var_03
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(cast('2020-01-01' as date)) p;
go

-- ## partitioning 107 var_04
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(null) p;
go

-- ## partitioning 108 var_05
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(cast(1 as bigint)) p;
go

-- ## partitioning 109 var_06
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(0x01) p;
go

-- ## partitioning 110 var_07
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(cast(5 as float)) p;
go

-- ## partitioning 111 var_08
create partition function pf (sql_variant) as range left for values (1, 'b', 3.5);
go
select $partition.pf(N'a') p;
go

-- ## partitioning 112 nullbound_left_0
create partition function pf (int) as range left for values (null, 0, 10);
go
select $partition.pf(null) p;
go

-- ## partitioning 113 nullbound_left_1
create partition function pf (int) as range left for values (null, 0, 10);
go
select $partition.pf(1) p;
go

-- ## partitioning 114 nullbound_left_2
create partition function pf (int) as range left for values (null, 0, 10);
go
select $partition.pf(0) p;
go

-- ## partitioning 115 nullbound_left_3
create partition function pf (int) as range left for values (null, 0, 10);
go
select $partition.pf(-5) p;
go

-- ## partitioning 116 nullbound_right_0
create partition function pf (int) as range right for values (null, 0, 10);
go
select $partition.pf(null) p;
go

-- ## partitioning 117 nullbound_right_1
create partition function pf (int) as range right for values (null, 0, 10);
go
select $partition.pf(1) p;
go

-- ## partitioning 118 nullbound_right_2
create partition function pf (int) as range right for values (null, 0, 10);
go
select $partition.pf(0) p;
go

-- ## partitioning 119 nullbound_right_3
create partition function pf (int) as range right for values (null, 0, 10);
go
select $partition.pf(-5) p;
go

-- ## partitioning 120 misc_args2
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(1, 2) p;
go

-- ## partitioning 121 misc_args0
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf() p;
go

-- ## partitioning 122 misc_nofunc
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.nosuch(1) p;
go

-- ## partitioning 123 misc_dbqual
create partition function pf (int) as range left for values (10, 20, 30);
go
select $(DB).$partition.pf(15) p;
go

-- ## partitioning 124 misc_dbqual_bad
create partition function pf (int) as range left for values (10, 20, 30);
go
select nosuchdb.$partition.pf(15) p;
go

-- ## partitioning 125 misc_schemaqual
create partition function pf (int) as range left for values (10, 20, 30);
go
select dbo.$partition.pf(15) p;
go

-- ## partitioning 126 misc_bracket
create partition function pf (int) as range left for values (10, 20, 30);
go
select [$partition].pf(15) p;
go

-- ## partitioning 127 misc_upper
create partition function pf (int) as range left for values (10, 20, 30);
go
select $PARTITION.PF(15) p;
go

-- ## partitioning 128 misc_noparen
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf p;
go

-- ## partitioning 129 misc_nodot
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition p;
go

-- ## partitioning 130 misc_type
create partition function pf (int) as range left for values (10, 20, 30);
go
select sql_variant_property($partition.pf(15), 'BaseType') bt;
go

-- ## partitioning 131 misc_where
create partition function pf (int) as range left for values (10, 20, 30);
go
select v from (values (5), (15), (25), (35)) x(v) where $partition.pf(v) = 2;
go

-- ## partitioning 132 misc_group
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(v) p, count(*) n from (values (5), (15), (25), (35), (36)) x(v) group by $partition.pf(v) order by 1;
go

-- ## partitioning 133 misc_var
create partition function pf (int) as range left for values (10, 20, 30);
go
declare @v int = 25; select $partition.pf(@v) p;
go

-- ## partitioning 134 misc_subq
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf((select 25)) p;
go

-- ## partitioning 135 misc_insel
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(v) p from (values (1), (null)) x(v) order by 1;
go

-- ## partitioning 136 misc_computed
create partition function pf (int) as range left for values (10, 20, 30);
go
create table dbo.c (a int, p as $partition.pf(a)); insert dbo.c (a) values (5), (25); select a, p from dbo.c order by a;
go

-- ## partitioning 137 misc_computed_persisted
create partition function pf (int) as range left for values (10, 20, 30);
go
create table dbo.c (a int, p as $partition.pf(a) persisted); insert dbo.c (a) values (5), (25); select a, p from dbo.c order by a;
go

-- ## partitioning 138 misc_check
create partition function pf (int) as range left for values (10, 20, 30);
go
create table dbo.c (a int check ($partition.pf(a) = 1)); insert dbo.c values (5); insert dbo.c values (25); select a from dbo.c;
go

-- ## partitioning 139 misc_default
create partition function pf (int) as range left for values (10, 20, 30);
go
create table dbo.c (a int, b int default $partition.pf(15)); insert dbo.c (a) values (1); select b from dbo.c;
go

-- ## partitioning 140 misc_view_sb
create partition function pf (int) as range left for values (10, 20, 30);
go
exec ('create view dbo.v with schemabinding as select $partition.pf(1) p'); select p from dbo.v; drop partition function pf;
go

-- ## partitioning 141 misc_func_sb
create partition function pf (int) as range left for values (10, 20, 30);
go
exec ('create function dbo.f (@x int) returns int with schemabinding as begin return $partition.pf(@x) end'); select dbo.f(25) p; drop partition function pf;
go

-- ## partitioning 142 misc_view_nosb
create partition function pf (int) as range left for values (10, 20, 30);
go
exec ('create view dbo.v as select $partition.pf(1) p'); drop partition function pf; select p from dbo.v;
go

-- ## partitioning 143 misc_order
create partition function pf (int) as range left for values (10, 20, 30);
go
select v from (values (5), (15), (25), (35)) x(v) order by $partition.pf(v) desc;
go

-- ## partitioning 144 misc_cached
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(15) p;
go
alter partition function pf () merge range (10);
go
select $partition.pf(15) p;
go

-- ## partitioning 145 misc_after_drop
create partition function pf (int) as range left for values (10, 20, 30);
go
drop partition function pf;
go
select $partition.pf(15) p;
go

-- ## partitioning 146 misc_int_overflow_expr
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(2147483647 + 1) p;
go

-- ## partitioning 147 misc_string_overflow
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf('99999999999') p;
go

-- ## partitioning 148 misc_xml_arg
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(cast('<a/>' as xml)) p;
go

-- ## partitioning 149 misc_guid_arg
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(newid()) p;
go

-- ## partitioning 150 misc_in_join_on
create partition function pf (int) as range left for values (10, 20, 30);
go
select x.v from (values (5), (15)) x(v) join (values (1), (2)) y(p) on $partition.pf(x.v) = y.p order by 1;
go

-- ## partitioning 151 misc_aggregate_arg
create partition function pf (int) as range left for values (10, 20, 30);
go
select $partition.pf(max(v)) p from (values (5), (15)) x(v);
go

-- ## partitioning 152 misc_window
create partition function pf (int) as range left for values (10, 20, 30);
go
select v, $partition.pf(v) p, row_number() over (partition by $partition.pf(v) order by v) rn from (values (5), (6), (15)) x(v) order by v;
go

-- ## partitioning 153 misc_set_var
create partition function pf (int) as range left for values (10, 20, 30);
go
declare @p int; set @p = $partition.pf(31); select @p p;
go

-- ## partitioning 154 misc_tempdb_func
create partition function pf (int) as range left for values (10, 20, 30);
go
select tempdb.$partition.pf(5) p;
go

-- ## partitioning 155 misc_master_func
create partition function pf (int) as range left for values (10, 20, 30);
go
select master.$partition.pf(5) p;
go

-- ## partitioning 156 g00
create partition function pf (int) as range for values (1, 2)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 157 g01
create partition function pf (int) as range left for values (1, 2,)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 158 g02
create partition function pf (int) as range left for values 1, 2
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 159 g03
create partition function dbo.pf (int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 160 g04
create partition function [pf x] (int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 161 g05
create partition function "pf q" (int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 162 g06
create partition function pf () as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 163 g07
create partition function pf (int, int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 164 g08
create partition function pf int as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 165 g09
create partition function pf (int) as range middle for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 166 g10
create partition function pf (int) as range left values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 167 g11
create partition function pf (int) as range left for values (@v)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 168 g12
declare @v int = 1; create partition function pf (int) as range left for values (@v)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 169 g13
create partition function pf (int) as range left for values ((select 1))
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 170 g14
create partition function pf (int) as range left for values (abs(-5), len('abc'))
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 171 g15
create partition function pf (int) as range left for values (getdate())
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 172 g16
create partition function pf (datetime) as range left for values (getdate())
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 173 g17
create partition function pf (int) as range left for values (rand())
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 174 g18
create partition function pf (int) as range left for values (case when 1 = 1 then 5 end)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 175 g19
create partition function pf (int) as range right for values (1) ;
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 176 g20
create partition function pf (int) as range left for values ()
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 177 g21
create partition function pf(int)as range left for values(1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 178 g22
create partition function pf (int) as range left for values (1) with (x = 1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 179 g23
create partition function pf (int) as range left for values (-(-3))
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 180 g24
create partition function pf (int) as range left for values (default)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 181 g25
create partition function pf (int) as range left for values (1), (2)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 182 g26
create partition function #pf (int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 183 g27
create partition function @pf (int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 184 g28
create partition function pf (int null) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 185 g29
create partition function pf (int not null) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 186 g30
create partition function pf (varchar(10) collate nosuch) as range left for values ('a')
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 187 g31
create partition function pf (varchar(10) collate Latin1_General_CS_AS) as range left for values ('a', 'A')
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 188 g32
create partition function pf (int) as range left for values (1, 2) go
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 189 g33
create partition function pf (sys.int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 190 g34
create partition function pf ([int]) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 191 g35
create partition function pf (INT) AS RANGE LEFT FOR VALUES (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 192 g36
create partition function pf (int) as range left for values (0x7fffffff)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 193 g37
create partition function pf (int) as range left for values (N'1', '2')
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 194 g38
create partition function pf (int) as range left for values (1.99999999999999999999999)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 195 g39
create partition function pf (int) as range left for values (-2147483648.5)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 196 g40
create partition function pf (bigint) as range left for values (2147483648)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 197 g41
create partition function pf (int) as range left for values ('  12  ')
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 198 g42
create partition function pf (date) as range left for values (cast('2020-01-01' as datetime) + 1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 199 g43
create partition function pf (int) as range left for values (null)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 200 g44
create partition function pf (int) as range right for values (null)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 201 g45
create partition function pf (int) as range right for values (null, null)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 202 g46
create partition function pf (varchar(3)) as range left for values ('a  ', 'a')
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 203 g47
create partition function pf (nvarchar(3)) as range left for values ('ab', N'AB')
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 204 g48
alter partition function pf () split range (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 205 g49
create partition function [pf] (int) as range left for values (1); create partition function PF (int) as range left for values (2)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 206 g50
create partition function pf (int) as range left for values (1); drop partition function pf; create partition function pf (int) as range left for values (2)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 207 g51
drop partition function pf
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 208 g52
drop partition function if exists pf
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 209 g53
drop partition function pf, pf2
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 210 g54
drop partition function dbo.pf
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 211 g55
create partition function pf (int) as range left for values (1); create partition function pf (bigint) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 212 g56
create table dbo.pf (a int); create partition function pf (int) as range left for values (1)
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 213 g57
create partition function pf (int) as range left for values (1); create partition scheme pf as partition pf all to ([primary])
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 214 limit_14999
declare @s nvarchar(max) = N'create partition function pf (int) as range left for values (' + (select string_agg(cast(value as nvarchar(max)), ',') from generate_series(1, 14999)) + N')'; exec (@s);
go
select fanout from sys.partition_functions;
go

-- ## partitioning 215 limit_15000
declare @s nvarchar(max) = N'create partition function pf (int) as range left for values (' + (select string_agg(cast(value as nvarchar(max)), ',') from generate_series(1, 15000)) + N')'; exec (@s);
go
select fanout from sys.partition_functions;
go

-- ## partitioning 216 ids_spent
create partition function a (int) as range left for values (1);
go
create partition function a (int) as range left for values (1);
go
create partition function b (nosuch) as range left for values (1);
go
create partition function c (int) as range left for values ('x');
go
create partition function d (int) as range left for values (5, 5);
go
create partition function e (int) as range left for values (1);
go
drop partition function e;
go
create partition function f (int) as range left for values (1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go

-- ## partitioning 217 ddl_trigger
create trigger tr on database for create_partition_function, alter_partition_function, drop_partition_function, create_partition_scheme, alter_partition_scheme, drop_partition_scheme as select eventdata().value('(/EVENT_INSTANCE/EventType)[1]', 'sysname') et, eventdata().value('(/EVENT_INSTANCE/ObjectName)[1]', 'sysname') obn, eventdata().value('(/EVENT_INSTANCE/ObjectType)[1]', 'sysname') obt, eventdata().value('(/EVENT_INSTANCE/SchemaName)[1]', 'sysname') sch, eventdata().value('(/EVENT_INSTANCE/TSQLCommand/CommandText)[1]', 'nvarchar(max)') cmd;
go
create partition function pf (int) as range left for values (1);
go
create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps next used [primary];
go
alter partition function pf () split range (5);
go
alter partition function pf () merge range (1);
go
drop partition scheme ps;
go
drop partition function pf;
go
drop trigger tr on database;
go

-- ## partitioning 218 tran_rollback
begin tran; create partition function pf (int) as range left for values (1); create partition scheme ps as partition pf all to ([primary]); rollback;
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
go

-- ## partitioning 219 tran_split_rollback
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
begin tran; alter partition scheme ps next used [primary]; alter partition function pf () split range (25); select @@trancount tc; rollback;
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 220 tran_error
begin tran; create table dbo.x (a int); create partition function pf (int) as range left for values (5, 5);
go
select @@trancount tc, object_id('dbo.x') o;
go

-- ## partitioning 221 try_catch
begin try create partition function pf (int) as range left for values (5, 5); end try begin catch select error_number() n, error_state() s, error_line() l, error_message() m; end catch; select 'after' x;
go

-- ## partitioning 222 try_catch_xact
set xact_abort off; begin try create partition function pf (int) as range left for values ('x'); end try begin catch select error_number() n, error_severity() sv; end catch; select 'after' x;
go

-- ## partitioning 223 unsorted_warn_then_ok
create partition function pf (int) as range left for values (3, 1, 2); select 'next' x;
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 224 unsorted_and_dup
create partition function pf (int) as range left for values (3, 1, 3);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 225 dup_three
create partition function pf (int) as range left for values (1, 2, 1, 2);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 226 dup_converted
create partition function pf (int) as range left for values (1.2, 1.7);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 227 dup_after_round
create partition function pf (decimal(3,1)) as range left for values (1.04, 1.01);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 228 objectproperty
create partition function pf (int) as range left for values (10, 20, 30);
go
select object_id('pf') o, objectproperty(object_id('pf'), 'IsTable') t;
go

-- ## partitioning 229 in_proc
create proc dbo.p as create partition function pf (int) as range left for values (1);
go
exec dbo.p;
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go
exec dbo.p;
go

-- ## partitioning 230 in_dynamic
exec ('create partition function pf (int) as range left for values (1)'); exec sp_executesql N'create partition function pf2 (int) as range left for values (@x)', N'@x int', 1;
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go

-- ## partitioning 231 t00_0
create partition function pf (tinyint) as range left for values (0, 100, 255);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 232 t00_1
create partition function pf (tinyint) as range left for values (256);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 233 t00_2
create partition function pf (tinyint) as range left for values (-1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 234 t00_3
create partition function pf (tinyint) as range left for values ('7', 3);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 235 t01_0
create partition function pf (smallint) as range left for values (-32768, 0, 32767);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 236 t01_1
create partition function pf (smallint) as range left for values (32768);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 237 t01_2
create partition function pf (smallint) as range left for values (1.9, -1.9);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 238 t02_0
create partition function pf (int) as range left for values (-2147483648, 0, 2147483647);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 239 t02_1
create partition function pf (int) as range left for values (2147483648);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 240 t02_2
create partition function pf (int) as range left for values ('10', 5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 241 t02_3
create partition function pf (int) as range left for values (1.5, 2.5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 242 t02_4
create partition function pf (int) as range left for values ('abc');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 243 t02_5
create partition function pf (int) as range left for values (10, 5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 244 t02_6
create partition function pf (int) as range left for values (5, 5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 245 t02_7
create partition function pf (int) as range left for values (null, 5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 246 t02_8
create partition function pf (int) as range left for values ();
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 247 t02_9
create partition function pf (int) as range left for values (5, null, null);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 248 t02_10
create partition function pf (int) as range left for values (1+1, 2*3);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 249 t02_11
create partition function pf (int) as range left for values (0x10);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 250 t02_12
create partition function pf (int) as range left for values ('1e3');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 251 t02_13
create partition function pf (int) as range left for values ($5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 252 t02_14
create partition function pf (int) as range left for values (cast(7 as bigint));
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 253 t02_15
create partition function pf (int) as range left for values (N'12');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 254 t02_16
create partition function pf (int) as range left for values (10, 5, 1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 255 t02_17
create partition function pf (int) as range left for values (1, 3, 2, 3);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 256 t03_0
create partition function pf (bigint) as range left for values (-9223372036854775808, 9223372036854775807);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 257 t03_1
create partition function pf (bigint) as range left for values (9223372036854775808);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 258 t03_2
create partition function pf (bigint) as range left for values (1e10);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 259 t04_0
create partition function pf (bit) as range left for values (0, 1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 260 t04_1
create partition function pf (bit) as range left for values (0, 1, 2);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 261 t04_2
create partition function pf (bit) as range left for values ('true');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 262 t04_3
create partition function pf (bit) as range left for values ('false', 'true');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 263 t04_4
create partition function pf (bit) as range left for values (2);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 264 t04_5
create partition function pf (bit) as range left for values (-1, 0);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 265 t05_0
create partition function pf (decimal(5,2)) as range left for values (1.234, 2.5, 999.99);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 266 t05_1
create partition function pf (decimal(5,2)) as range left for values (1000);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 267 t05_2
create partition function pf (decimal(5,2)) as range left for values (1.235, 1.2349);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 268 t05_3
create partition function pf (decimal(5,2)) as range left for values (-999.995);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 269 t05_4
create partition function pf (decimal(5,2)) as range left for values (1.004, 1.001);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 270 t06_0
create partition function pf (numeric(10,0)) as range left for values (1.5, 2.5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 271 t06_1
create partition function pf (numeric(10,0)) as range left for values (1.4, 1.6);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 272 t06_2
create partition function pf (numeric(10,0)) as range left for values (9999999999);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 273 t06_3
create partition function pf (numeric(10,0)) as range left for values (10000000000);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 274 t07_0
create partition function pf (float) as range left for values (1e308, -1e308, 0.1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 275 t07_1
create partition function pf (float) as range left for values (1.5, 1.50);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 276 t07_2
create partition function pf (float) as range left for values ('1e400');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 277 t07_3
create partition function pf (float) as range left for values ('nan');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 278 t08_0
create partition function pf (real) as range left for values (1.5, 3.4e38);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 279 t08_1
create partition function pf (real) as range left for values (1e39);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 280 t08_2
create partition function pf (real) as range left for values (0.1, 0.10000001);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 281 t09_0
create partition function pf (money) as range left for values (1.23456, 922337203685477.5807);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 282 t09_1
create partition function pf (money) as range left for values (922337203685477.5808);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 283 t09_2
create partition function pf (money) as range left for values ('$1,000.50');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 284 t10_0
create partition function pf (smallmoney) as range left for values (214748.3647);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 285 t10_1
create partition function pf (smallmoney) as range left for values (214748.3648);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 286 t10_2
create partition function pf (smallmoney) as range left for values (1.00004, 1.00005);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 287 t11_0
create partition function pf (date) as range left for values ('2020-01-01', '9999-12-31', '0001-01-01');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 288 t11_1
create partition function pf (date) as range left for values ('2020-13-01');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 289 t11_2
create partition function pf (date) as range left for values ('20200101', '2020-01-02T10:00:00');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 290 t11_3
create partition function pf (date) as range left for values (20200101);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 291 t12_0
create partition function pf (datetime) as range left for values ('1753-01-01', '2020-01-01 10:00:00.003');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 292 t12_1
create partition function pf (datetime) as range left for values ('1752-12-31');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 293 t12_2
create partition function pf (datetime) as range left for values ('2020-01-01 10:00:00.001', '2020-01-01 10:00:00.002');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 294 t12_3
create partition function pf (datetime) as range left for values (1, 0);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 295 t13_0
create partition function pf (datetime2(3)) as range left for values ('2020-01-01 10:00:00.1234567');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 296 t13_1
create partition function pf (datetime2(3)) as range left for values ('2020-01-01 10:00:00.1235', '2020-01-01 10:00:00.1236');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 297 t14_0
create partition function pf (datetime2) as range left for values ('0001-01-01', '9999-12-31 23:59:59.9999999');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 298 t15_0
create partition function pf (smalldatetime) as range left for values ('2020-01-01 10:00:29', '2020-01-01 10:00:30');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 299 t15_1
create partition function pf (smalldatetime) as range left for values ('2020-01-01 10:00:29', '2020-01-01 10:00:01');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 300 t15_2
create partition function pf (smalldatetime) as range left for values ('2079-06-07');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 301 t16_0
create partition function pf (time(2)) as range left for values ('10:00:00.555', '23:59:59.999');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 302 t16_1
create partition function pf (time(2)) as range left for values ('10:00:00.554', '10:00:00.555');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 303 t16_2
create partition function pf (time(2)) as range left for values ('25:00');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 304 t17_0
create partition function pf (datetimeoffset) as range left for values ('2020-01-01 10:00 +02:00', '2020-01-01 08:00 +00:00');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 305 t17_1
create partition function pf (datetimeoffset) as range left for values ('2020-01-01 10:00 +02:00', '2020-01-01 09:00 +00:00');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 306 t18_0
create partition function pf (char(3)) as range left for values ('a', 'b ', 'c');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 307 t18_1
create partition function pf (char(3)) as range left for values ('abcd');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 308 t18_2
create partition function pf (char(3)) as range left for values ('abc   ');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 309 t18_3
create partition function pf (char(3)) as range left for values ('a', 'A');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 310 t19_0
create partition function pf (varchar(5)) as range left for values ('A', 'a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 311 t19_1
create partition function pf (varchar(5)) as range left for values ('a', 'b');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 312 t19_2
create partition function pf (varchar(5)) as range left for values ('b', 'a ');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 313 t19_3
create partition function pf (varchar(5)) as range left for values ('abcdef');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 314 t19_4
create partition function pf (varchar(5)) as range left for values ('', ' ');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 315 t19_5
create partition function pf (varchar(5)) as range left for values (N'é', 'e');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 316 t19_6
create partition function pf (varchar(5)) as range left for values ('é', 'e');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 317 t20_0
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'B');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 318 t20_1
create partition function pf (varchar(5) collate Latin1_General_BIN) as range left for values ('a', 'A');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 319 t21_0
create partition function pf (nvarchar(5)) as range left for values (N'a', N'b');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 320 t21_1
create partition function pf (nvarchar(5)) as range left for values (N'abcdef');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 321 t21_2
create partition function pf (nvarchar(5)) as range left for values (N'ß', N'ss');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 322 t22_0
create partition function pf (nchar(2)) as range left for values (N'ab', N'a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 323 t22_1
create partition function pf (nchar(2)) as range left for values (N'abc');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 324 t23_0
create partition function pf (binary(2)) as range left for values (0x01, 0x0102);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 325 t23_1
create partition function pf (binary(2)) as range left for values (0x010203);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 326 t23_2
create partition function pf (binary(2)) as range left for values (0x0100, 0x01);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 327 t24_0
create partition function pf (varbinary(4)) as range left for values (0x01, 0x0100, 0x02);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 328 t24_1
create partition function pf (varbinary(4)) as range left for values (0x0102030405);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 329 t24_2
create partition function pf (varbinary(4)) as range left for values (0x, 0x00);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 330 t25_0
create partition function pf (uniqueidentifier) as range left for values ('00000000-0000-0000-0000-000000000001', '01000000-0000-0000-0000-000000000000');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 331 t25_1
create partition function pf (uniqueidentifier) as range left for values ('bogus');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 332 t25_2
create partition function pf (uniqueidentifier) as range left for values (newid());
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 333 t26_0
create partition function pf (sql_variant) as range left for values (1, 'a', 2.5, cast('2020-01-01' as date));
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 334 t26_1
create partition function pf (sql_variant) as range left for values (1, 1.0);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 335 t26_2
create partition function pf (sql_variant) as range left for values (N'a', 'a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 336 t26_3
create partition function pf (sql_variant) as range left for values (cast(1 as int), cast(1 as bigint));
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 337 t27_0
create partition function pf (sysname) as range left for values ('a', 'b');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 338 t28_0
create partition function pf (varchar(max)) as range left for values ('a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 339 t29_0
create partition function pf (nvarchar(max)) as range left for values (N'a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 340 t30_0
create partition function pf (varbinary(max)) as range left for values (0x01);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 341 t31_0
create partition function pf (text) as range left for values ('a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 342 t32_0
create partition function pf (ntext) as range left for values (N'a');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 343 t33_0
create partition function pf (image) as range left for values (0x01);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 344 t34_0
create partition function pf (xml) as range left for values ('<a/>');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 345 t35_0
create partition function pf (timestamp) as range left for values (0x01);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 346 t36_0
create partition function pf (rowversion) as range left for values (0x01);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 347 t37_0
create partition function pf (json) as range left for values ('{}');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 348 t38_0
create partition function pf (geography) as range left for values (null);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 349 t39_0
create partition function pf (geometry) as range left for values (null);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 350 t40_0
create partition function pf (hierarchyid) as range left for values ('/1/');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 351 t41_0
create partition function pf (nosuchtype) as range left for values (1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 352 t42_0
create partition function pf (vector(3)) as range left for values ('[1,2,3]');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 353 t43_0
create type dbo.myint from int;
create partition function pf (dbo.myint) as range left for values (1);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 354 t44_0
create type dbo.myint from int;
create partition function pf (myint) as range left for values (1, 2);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 355 t45_0
create partition function pf (decimal(38,38)) as range left for values (0.5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 356 t46_0
create partition function pf (char) as range left for values ('a', 'b');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 357 t47_0
create partition function pf (varchar) as range left for values ('ab');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 358 t48_0
create partition function pf (decimal) as range left for values (1.5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 359 t49_0
create partition function pf (float(24)) as range left for values (1.5);
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 360 t50_0
create partition function pf (datetime2(0)) as range left for values ('2020-01-01 10:00:00.5');
go
select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
select pf.name, pp.parameter_id, pp.system_type_id, pp.max_length, pp.precision, pp.scale, pp.collation_name, pp.user_type_id from sys.partition_parameters pp join sys.partition_functions pf on pf.function_id = pp.function_id order by pf.name;
go

-- ## partitioning 361 q00
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a between 11 and 20 order by id;
go

-- ## partitioning 362 q01
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where $partition.pf(a) = 2 order by id;
go

-- ## partitioning 363 q02
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where $partition.pf(a) in (1, 4) order by id;
go

-- ## partitioning 364 q03
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a is null;
go

-- ## partitioning 365 q04
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a > 30 or a is null order by id;
go

-- ## partitioning 366 q05
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a = 20;
go

-- ## partitioning 367 q06
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a = '20';
go

-- ## partitioning 368 q07
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a = 20.0;
go

-- ## partitioning 369 q08
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a in (10, 20, 30) order by id;
go

-- ## partitioning 370 q09
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a < 0;
go

-- ## partitioning 371 q10
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select count(*) n, $partition.pf(a) p from dbo.t group by $partition.pf(a) order by p;
go

-- ## partitioning 372 q11
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select top (2) id, a from dbo.t order by a desc;
go

-- ## partitioning 373 q12
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select t.id, o.n from dbo.t t join dbo.o o on o.a = t.a order by t.id;
go

-- ## partitioning 374 q13
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select t.id, o.n from dbo.t t left join dbo.o o on o.a = t.a where t.a <= 20 order by t.id;
go

-- ## partitioning 375 q14
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select max(a) mx, min(a) mn from dbo.t where a > 15;
go

-- ## partitioning 376 q15
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where b = 'c';
go

-- ## partitioning 377 q16
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t with (index(ix)) where b >= 'f' order by id;
go

-- ## partitioning 378 q17
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t with (forceseek) where id = 3;
go

-- ## partitioning 379 q18
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where a between 11 and 20 and $partition.pf(a) = 3;
go

-- ## partitioning 380 q19
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where $partition.pf(a) = $partition.pf(15) order by id;
go

-- ## partitioning 381 q20
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
declare @lo int = 15; select id from dbo.t where a >= @lo order by id option (recompile);
go

-- ## partitioning 382 q21
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select a, count(*) over (partition by $partition.pf(a)) n from dbo.t order by id;
go

-- ## partitioning 383 q22
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select distinct $partition.pf(a) p from dbo.t order by p;
go

-- ## partitioning 384 q23
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select (select count(*) from dbo.t i where $partition.pf(i.a) = $partition.pf(o.a)) n, o.a from dbo.o o order by o.a;
go

-- ## partitioning 385 q24
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
update dbo.t set b = 'X' where a between 11 and 20; select id, b from dbo.t order by id;
go

-- ## partitioning 386 q25
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
delete dbo.t where $partition.pf(a) = 4; select id from dbo.t order by id;
go

-- ## partitioning 387 q26
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
update dbo.t set a = 31 where id = 1; select id, a, $partition.pf(a) p from dbo.t where id = 1;
go

-- ## partitioning 388 q27
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
merge dbo.t as tg using dbo.o as s on tg.a = s.a when matched then update set b = s.n; select id, b from dbo.t order by id;
go

-- ## partitioning 389 q28
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select * from dbo.t where a = 15 union all select * from dbo.t where a = 25 order by id;
go

-- ## partitioning 390 q29
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t tablesample (100 percent) order by id;
go

-- ## partitioning 391 q30
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select $partition.pf(a) p, string_agg(b, ',') within group (order by b) s from dbo.t group by $partition.pf(a) order by 1;
go

-- ## partitioning 392 q31
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t where a not between 11 and 30 order by id;
go

-- ## partitioning 393 q32
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where a like '1%' order by id;
go

-- ## partitioning 394 q33
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select cast(a as varchar(5)) s from dbo.t where a = 2.0e1;
go

-- ## partitioning 395 q34
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where a = 2147483648;
go

-- ## partitioning 396 q35
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where a = 'x';
go

-- ## partitioning 397 q36
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select count(*) n from dbo.t where a in (select a from dbo.o);
go

-- ## partitioning 398 q37
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select count(*) n from dbo.t where exists (select 1 from dbo.o where o.a = t.a);
go

-- ## partitioning 399 q38
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id from dbo.t where a > all (select a from dbo.o where a is not null) order by id;
go

-- ## partitioning 400 q39
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10), primary key nonclustered (id) on [primary]) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
create table dbo.o (a int, n varchar(10));
insert dbo.o values (5, 'five'), (15, 'fifteen'), (25, 'twentyfive'), (null, 'null');
go
select id, a from dbo.t order by $partition.pf(a) desc, id;
go

-- ## partitioning 401 d00
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id, d from dbo.t where d >= '2020-01-01' and d < '2021-01-01' order by id;
go

-- ## partitioning 402 d01
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where year(d) = 2021;
go

-- ## partitioning 403 d02
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where d = '20200101';
go

-- ## partitioning 404 d03
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where d = cast('2020-01-01T10:00' as datetime) order by id;
go

-- ## partitioning 405 d04
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where d between '2021-01-01' and '2022-01-01' order by id;
go

-- ## partitioning 406 d05
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select $partition.pf(d) p, sum(v) s from dbo.t group by $partition.pf(d) order by p;
go

-- ## partitioning 407 d06
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where $partition.pf(d) = $partition.pf('2020-06-06') order by id;
go

-- ## partitioning 408 d07
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where d > sysdatetime() order by id;
go

-- ## partitioning 409 d08
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
select id from dbo.t where datediff(day, d, '2020-01-01') = 0;
go

-- ## partitioning 410 d09
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01', '2022-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity primary key nonclustered on [primary], d date not null, v int) on ps(d);
insert dbo.t (d, v) values ('2019-05-05', 1), ('2020-01-01', 2), ('2020-07-04', 3), ('2021-12-31', 4), ('2022-01-01', 5), ('2023-03-03', 6);
go
declare @d datetime2 = '2020-01-01'; select id from dbo.t where d = @d;
go

-- ## partitioning 411 r00
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 412 r01
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 5;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 413 r02
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 0;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 414 r03
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = all;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 415 r04
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (online = on);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 416 r05
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (data_compression = page);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 417 r06
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = all with (data_compression = page on partitions (1, 2));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 418 r07
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild with (data_compression = row on partitions (2 to 3));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 419 r08
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild with (data_compression = row on partitions (5));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 420 r09
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (data_compression = page on partitions (2));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 421 r10
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (fillfactor = 50);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 422 r11
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (sort_in_tempdb = on, maxdop = 1);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 423 r12
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (pad_index = on);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 424 r13
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (online = on (wait_at_low_priority (max_duration = 1, abort_after_wait = self)));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 425 r14
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 2 with (resumable = on, online = on);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 426 r15
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = '2';
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 427 r16
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = 1 + 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 428 r17
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
declare @p int = 2; alter index ix on dbo.t rebuild partition = @p;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 429 r18
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t rebuild partition = $partition.pf(15);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 430 r19
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t reorganize partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 431 r20
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t reorganize partition = 9;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 432 r21
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t reorganize partition = all;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 433 r22
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t reorganize partition = 2 with (lob_compaction = on);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 434 r23
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ixu on dbo.t rebuild partition = 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 435 r24
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ixu on dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 436 r25
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ixu on dbo.t reorganize partition = 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 437 r26
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index all on dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 438 r27
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index all on dbo.t rebuild partition = 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 439 r28
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index all on dbo.t reorganize partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 440 r29
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index [PK_x] on dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 441 r30
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter index ix on dbo.t disable; alter index ix on dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 442 r31
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 443 r32
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild partition = 9;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 444 r33
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild partition = all;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 445 r34
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild partition = 2 with (data_compression = page);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 446 r35
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild partition = all with (data_compression = page on partitions (1));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 447 r36
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild with (data_compression = row on partitions (1 to 2), data_compression = page on partitions (3));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 448 r37
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild with (data_compression = row on partitions (1, 1));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 449 r38
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild with (data_compression = row on partitions (2 to 1));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 450 r39
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
alter table dbo.t rebuild partition = 2 with (online = on);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 451 r40
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
update statistics dbo.t with resample on partitions (2);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 452 r41
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
update statistics dbo.t (ix) with resample on partitions (9);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 453 r42
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ixu on dbo.t (id) on [primary];
insert dbo.t values (1, 5, 'a'), (2, 15, 'b');
go
update statistics dbo.t with fullscan, incremental = on;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 454 u00
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter index ix on dbo.u rebuild partition = 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 455 u01
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter index ix on dbo.u rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 456 u02
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter index ix on dbo.u rebuild partition = all;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 457 u03
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter table dbo.u rebuild partition = 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 458 u04
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter table dbo.u rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 459 u05
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter index ix on dbo.u reorganize partition = 1;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 460 u06
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter index ix on dbo.u rebuild with (data_compression = page on partitions (1));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 461 u07
create table dbo.u (id int, b varchar(10)); create index ix on dbo.u (b);
go
alter table dbo.u rebuild with (data_compression = page on partitions (1));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.u') order by p.index_id, p.partition_number;
go

-- ## partitioning 462 heap00
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
go
alter table dbo.t rebuild partition = 2;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 463 heap01
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
go
alter table dbo.t rebuild partition = 5;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 464 heap02
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
go
alter table dbo.t rebuild partition = all;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 465 heap03
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
go
alter table dbo.t rebuild partition = 2 with (data_compression = row);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 466 to_exact
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ([primary], [primary], [primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 467 to_short
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ([primary], [primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 468 to_extra1
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ([primary], [primary], [primary], [primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 469 to_extra2
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ([primary], [primary], [primary], [primary], [primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 470 to_extra3
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ([primary], [primary], [primary], [primary], [primary], [primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 471 all_to
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 472 all_to_two
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to ([primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 473 to_unknown_fg
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ([primary], nosuch, [primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 474 all_unknown_fg
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to (nosuch);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 475 string_fg
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to ('primary');
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 476 bare_primary
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to (primary);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 477 default_fg
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to ([default]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 478 default_fg_bare
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to (default);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 479 nofunc
create partition scheme ps as partition nosuch all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 480 dup_scheme
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
create partition scheme ps as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 481 primary_name_clash
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme [primary] as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 482 pf_name_ok
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme pf as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 483 table_name_ok
create partition function pf (int) as range left for values (10, 20, 30);
create table dbo.ps (a int);
go
create partition scheme ps as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 484 dotted
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme dbo.ps as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 485 no_as
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 486 no_to
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 487 empty_list
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf to ();
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 488 one_part_func
create partition function pf (int) as range left for values ();
go
create partition scheme ps as partition pf to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 489 one_part_func_two
create partition function pf (int) as range left for values ();
go
create partition scheme ps as partition pf to ([primary], [primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 490 nextused_unknown
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps next used nosuch;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 491 nextused_string
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps next used 'primary';
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 492 nextused_noscheme
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition scheme nosuch next used [primary];
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 493 nextused_bare_primary
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps next used primary;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 494 alter_bad
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps add [primary];
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 495 drop_scheme
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
drop partition scheme ps;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 496 drop_scheme_missing
drop partition scheme nosuch;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 497 drop_scheme_ifexists
drop partition scheme if exists nosuch;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 498 drop_func_used
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
drop partition function pf;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 499 drop_scheme_used
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (a int) on ps(a);
go
drop partition scheme ps;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 500 drop_scheme_used_index
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (a int);
create index ix on dbo.t (a) on ps(a);
go
drop partition scheme ps;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 501 drop_scheme_after_table
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (a int) on ps(a);
drop table dbo.t;
go
drop partition scheme ps; drop partition function pf;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 502 drop_scheme_tran
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
begin tran; drop partition scheme ps; rollback;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 503 sch_in_sys_objects
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
select count(*) n from sys.objects where name in ('ps', 'pf');
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 504 schemes_two_funcs
create partition function pf (int) as range left for values (10, 20, 30);create partition function pf2 (bigint) as range right for values (1);
create partition scheme ps2 as partition pf2 all to ([primary]);
create partition scheme ps as partition pf all to ([primary]);
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 505 default_scheme_ddl
create partition function pf (int) as range left for values (10, 20, 30);
go
create partition scheme ps as partition pf all to ([primary]) ;
go
select is_default from sys.data_spaces where name = 'ps';
go
select ps.name, ps.data_space_id, ps.type, ps.type_desc, ps.is_default, ps.is_system, pf.name pf from sys.partition_schemes ps join sys.partition_functions pf on pf.function_id = ps.function_id order by ps.name;
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 506 split_ok
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps next used [primary]; alter partition function pf () split range (25);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go

-- ## partitioning 507 split_noscheme
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (25);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 508 split_nonextused
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition function pf () split range (25);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 509 split_allto_nextused
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition function pf () split range (25);
go
alter partition function pf () split range (26);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 510 split_existing
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (20);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 511 split_existing_conv
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range ('20');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 512 split_null
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (null);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 513 split_null_twice
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (null);
go
alter partition function pf () split range (null);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 514 split_bad
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range ('x');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 515 split_overflow
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (2147483648);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 516 split_two
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (1, 2);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 517 split_empty
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range ();
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 518 split_var
create partition function pf (int) as range left for values (10, 20, 30);
go
declare @v int = 25; alter partition function pf () split range (@v);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 519 split_expr
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (5 * 5);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 520 split_first
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (1);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 521 split_last
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (100);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 522 split_decimal
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (25.7);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 523 split_decimal_dup
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (20.2);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 524 split_nofunc
alter partition function nosuch () split range (1);
go

-- ## partitioning 525 split_noparen
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf split range (1);
go

-- ## partitioning 526 split_withparam
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf (int) split range (1);
go

-- ## partitioning 527 merge_ok
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range (20);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go

-- ## partitioning 528 merge_missing
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range (25);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 529 merge_missing_conv
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range ('20');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 530 merge_bad
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range ('x');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 531 merge_all
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range (10); alter partition function pf () merge range (20); alter partition function pf () merge range (30);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go

-- ## partitioning 532 merge_past_all
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range (10); alter partition function pf () merge range (20); alter partition function pf () merge range (30);
go
alter partition function pf () merge range (30);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;select name, function_id, type, type_desc, fanout, boundary_value_on_right, is_system from sys.partition_functions order by name;
go

-- ## partitioning 533 merge_empty_func
create partition function pf (int) as range left for values ();
go
alter partition function pf () merge range (1);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 534 merge_null
create partition function pf (int) as range left for values (null, 5);
go
alter partition function pf () merge range (null);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 535 merge_null_missing
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () merge range (null);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 536 split_with_rows
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
alter partition scheme ps next used [primary]; alter partition function pf () split range (25);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
go

-- ## partitioning 537 merge_with_rows
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
alter partition function pf () merge range (20);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
go

-- ## partitioning 538 merge_with_rows_cl
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int not null, b varchar(10), primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e');
go
alter partition function pf () merge range (10);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
go

-- ## partitioning 539 split_with_rows_index
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
alter partition scheme ps next used [primary]; alter partition function pf () split range (12);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 540 modify_date
create partition function pf (int) as range left for values (10, 20, 30);
go
select case when modify_date >= create_date then 1 else 0 end x from sys.partition_functions;
go
alter partition function pf () merge range (20);
go
select case when modify_date >= create_date then 1 else 0 end x from sys.partition_functions;
go

-- ## partitioning 541 split_date
create partition function pf (date) as range right for values ('2020-01-01', '2022-01-01');
go
alter partition function pf () split range ('2021-01-01');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 542 split_string_ci
create partition function pf (varchar(5)) as range right for values ('a', 'm');
go
alter partition function pf () split range ('A');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 543 split_string_long
create partition function pf (varchar(2)) as range right for values ('a', 'm');
go
alter partition function pf () split range ('abc');
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 544 split_variant
create partition function pf (sql_variant) as range right for values (1, 'a');
go
alter partition function pf () split range (2.5);
go
alter partition function pf () split range (cast(1 as bigint));
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 545 split_14999
declare @s nvarchar(max) = N'create partition function pf (int) as range left for values (' + (select string_agg(cast(value as nvarchar(max)), ',') from generate_series(1, 14999)) + N')'; exec (@s);
go
alter partition function pf () split range (0);
go
select fanout from sys.partition_functions;
go

-- ## partitioning 546 unsorted_split
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () split range (25); alter partition function pf () split range (5);
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 547 split_merge_trancount
create partition function pf (int) as range left for values (10, 20, 30);
go
begin tran; alter partition function pf () split range (25); alter partition function pf () merge range (25); select @@trancount t; commit;
go
select pf.name, rv.boundary_id, rv.parameter_id, rv.value, sql_variant_property(rv.value, 'BaseType') bt from sys.partition_range_values rv join sys.partition_functions pf on pf.function_id = rv.function_id order by pf.name, rv.boundary_id;
go

-- ## partitioning 548 alter_bad_verb
create partition function pf (int) as range left for values (10, 20, 30);
go
alter partition function pf () drop range (10);
go

-- ## partitioning 549 alter_nextused_nofg
create partition function pf (int) as range left for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
go
alter partition scheme ps next used;
go
alter partition scheme ps next used;
go
select ps.name, dds.destination_id, ds.name ds, ds.type from sys.destination_data_spaces dds join sys.partition_schemes ps on ps.data_space_id = dds.partition_scheme_id join sys.data_spaces ds on ds.data_space_id = dds.data_space_id order by ps.name, dds.destination_id;
go

-- ## partitioning 550 out_ok
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 551 out_to_part_number
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s partition 1;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 552 out_nopartnum
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 553 out_part0
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 0 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 554 out_part5
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 5 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 555 out_part_expr
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition $partition.pf(25) to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 556 out_part_var
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
declare @p int = 3; alter table dbo.t switch partition @p to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 557 out_part_str
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition '3' to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 558 out_part_null
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition null to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 559 out_nonempty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (9, 99, 'z');
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 560 out_empty_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 561 out_unknown_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
go
alter table dbo.t switch partition 2 to dbo.nosuch;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 562 out_self
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
go
alter table dbo.t switch partition 2 to dbo.t;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 563 out_self_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
go
alter table dbo.t switch partition 2 to dbo.t partition 3;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 564 out_unqualified
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table t switch partition 2 to s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 565 out_extra_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, c int);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 566 out_missing_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 567 out_col_name
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, bb varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 568 out_col_order
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (a int not null, id int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 569 out_col_type
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id bigint not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 570 out_col_len
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(11) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 571 out_col_null
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 572 out_col_notnull
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) not null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 573 out_col_coll
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) collate Latin1_General_BIN null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 574 out_identity_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int identity not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 575 out_default_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null default 1, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 576 out_computed_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, c as id + 1);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, c as id + 2);
go
alter table dbo.t switch to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 577 out_computed_same
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, c as id + 1) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, c as id + 1);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 578 out_computed_persisted_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, c as id + 1 persisted) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, c as id + 1);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 579 out_sparse_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) sparse null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 580 out_rowguid_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, g uniqueidentifier rowguidcol null) on ps(a);
insert dbo.t (id, a) values (1, 15);
create table dbo.s (id int not null, a int not null, g uniqueidentifier null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 581 out_check_on_target_ok
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 582 out_check_on_target_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 100));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 583 out_check_on_target_other_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (id > 0));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 584 out_check_on_target_other_col_same
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, check (id > 0)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (id > 0));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 585 out_check_on_target_disabled
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, constraint ck check (a > 100));
alter table dbo.s nocheck constraint ck;
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 586 out_fk_on_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.r (id int primary key); insert dbo.r values (1), (2), (3), (4);
create table dbo.s (id int not null, a int not null, b varchar(10) null, foreign key (id) references dbo.r (id));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 587 out_fk_on_both
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.r (id int primary key); insert dbo.r values (1), (2), (3), (4);
create table dbo.t (id int not null, a int not null, b varchar(10) null, foreign key (id) references dbo.r (id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, foreign key (id) references dbo.r (id));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 588 out_fk_on_source_only
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.r (id int primary key); insert dbo.r values (1), (2), (3), (4);
create table dbo.t (id int not null, a int not null, b varchar(10) null, foreign key (id) references dbo.r (id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 589 out_referenced
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (id, a)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.c (id int, a int, foreign key (id, a) references dbo.t (id, a));
create table dbo.s (id int not null, a int not null, b varchar(10) null, primary key (id, a));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 590 out_cl_source_only
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 591 out_cl_target_only
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create clustered index cx on dbo.s (a);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 592 out_cl_both
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, primary key (a, id));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 593 out_cl_diff_key
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, primary key (id, a));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 594 out_cl_desc
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, primary key (a desc, id));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 595 out_cl_pk_vs_index
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create unique clustered index cx on dbo.s (a, id);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 596 out_nc_source_only
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 597 out_nc_target_only
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create index ix on dbo.s (b);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 598 out_nc_both
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create index ix2 on dbo.s (b);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 599 out_nc_include_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create index ix on dbo.s (b) include (id);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 600 out_nc_unique_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b, a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create unique index ix on dbo.s (b, a);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 601 out_nc_filtered
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b) where b > 'a';
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create index ix on dbo.s (b) where b > 'a';
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 602 out_nc_nonaligned
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b) on [primary];
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 603 out_nc_disabled_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create index ix on dbo.s (b);
alter index ix on dbo.s disable;
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 604 out_trigger
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
create trigger tr on dbo.s after insert as select 'fired' x;
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 605 out_rowcount
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s; select @@rowcount rc;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 606 out_tran_rollback
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
begin tran; alter table dbo.t switch partition 2 to dbo.s; select count(*) n from dbo.s; rollback;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 607 out_wait_low
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s with (wait_at_low_priority (max_duration = 1 minutes, abort_after_wait = none));
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 608 out_wait_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s with (wait_at_low_priority (max_duration = 1, abort_after_wait = nosuch));
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 609 out_with_other
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s with (truncate_target = on);
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 610 out_truncate_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (9, 99, 'z');
go
alter table dbo.t switch partition 2 to dbo.s with (truncate_target = on);
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 611 out_identity
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (15, 'b'), (25, 'c');
create table dbo.s (id int identity(100, 1) not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s; insert dbo.s (a, b) values (16, 'x');
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 612 out_other_schema
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
exec ('create schema x');
create table x.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to x.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 613 out_temp_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table #s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to #s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 614 out_view_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
create view dbo.v as select * from dbo.s;
go
alter table dbo.t switch partition 2 to dbo.v;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 615 out_lob
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(max) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(max) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 616 out_lob_textimage
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(max) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(max) null) textimage_on [primary];
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 617 in_nocheck
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 618 in_check_ok
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 619 in_check_ok_between
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a between 11 and 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 620 in_check_ok_ge
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a >= 11 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 621 in_check_too_wide
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a >= 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 622 in_check_wrong_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 3;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 623 in_check_part1
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a <= 10));
insert dbo.s values (1, 5, 'a');
go
alter table dbo.s switch to dbo.t partition 1;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 624 in_check_part4
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 30));
insert dbo.s values (1, 35, 'a');
go
alter table dbo.s switch to dbo.t partition 4;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 625 in_check_part4_nullable
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int null, b varchar(10) null, check (a > 30));
insert dbo.s values (1, 35, 'a');
go
alter table dbo.s switch to dbo.t partition 4;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 626 in_check_part4_nullable_notnull
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int null, b varchar(10) null, check (a > 30 and a is not null));
insert dbo.s values (1, 35, 'a');
go
alter table dbo.s switch to dbo.t partition 4;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 627 in_check_part1_nullable
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int null, b varchar(10) null, check (a <= 10));
insert dbo.s values (1, null, 'a');
go
alter table dbo.s switch to dbo.t partition 1;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 628 in_check_nocheck
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, constraint ck check (a > 10 and a <= 20));
alter table dbo.s nocheck constraint ck;
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 629 in_check_untrusted
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
alter table dbo.s with nocheck add constraint ck check (a > 10 and a <= 20);
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 630 in_check_retrusted
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
alter table dbo.s with nocheck add constraint ck check (a > 10 and a <= 20);
alter table dbo.s with check check constraint ck;
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 631 in_check_two_cols
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20 and id > 0));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 632 in_check_split
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10), check (a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 633 in_check_in
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a in (11, 15, 20)));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 634 in_check_in_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a in (11, 15, 21)));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 635 in_check_or
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a = 11 or a = 12));
insert dbo.s values (1, 11, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 636 in_check_reversed
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (10 < a and 20 >= a));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 637 in_check_not
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (not (a <= 10 or a > 20)));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 638 in_check_ne
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20 and a <> 15));
insert dbo.s values (1, 16, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 639 in_check_eq
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a = 15));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 640 in_check_func
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (abs(a) > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 641 in_check_decimal
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10.5 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 642 in_check_string_const
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > '10' and a <= '20'));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 643 in_target_nonempty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (9, 16, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 644 in_target_other_nonempty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (9, 16, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 645 in_no_partnum
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
go
alter table dbo.s switch to dbo.t;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 646 in_partnum_source_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
go
alter table dbo.s switch partition 1 to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 647 in_partnum_source_unpart_2
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
go
alter table dbo.s switch partition 2 to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 648 in_empty_source_nocheck
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 649 in_check_on_target_tbl
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, check (b <> 'zz')) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 650 in_check_on_target_tbl_same
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, check (b <> 'zz')) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20), check (b <> 'zz'));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 651 in_check_on_target_partcol
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, check (a > 0)) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 652 in_check_on_target_partcol_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, check (a > 12)) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 653 in_right
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a >= 10 and a < 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 654 in_right_bad
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 655 in_date
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, d date not null) on ps(d);
create table dbo.s (id int not null, d date not null, check (d >= '2020-01-01' and d < '2021-01-01'));
insert dbo.s values (1, '2020-06-01');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 656 in_date_le
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, d date not null) on ps(d);
create table dbo.s (id int not null, d date not null, check (d >= '2020-01-01' and d <= '2020-12-31'));
insert dbo.s values (1, '2020-06-01');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 657 in_datetime
create partition function pf (datetime) as range right for values ('2020-01-01', '2021-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, d datetime not null) on ps(d);
create table dbo.s (id int not null, d datetime not null, check (d >= '2020-01-01' and d < '2021-01-01'));
insert dbo.s values (1, '2020-06-01');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 658 in_string
create partition function pf (varchar(10)) as range left for values ('b', 'm');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, s varchar(10) not null) on ps(s);
create table dbo.s (id int not null, s varchar(10) not null, check (s > 'b' and s <= 'm'));
insert dbo.s values (1, 'c');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 659 in_bigint
create partition function pf (bigint) as range left for values (10, 20);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a bigint not null) on ps(a);
create table dbo.s (id int not null, a bigint not null, check (a > 10 and a <= 20));
insert dbo.s values (1, 15);
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 660 in_from_table_no_check_unpart_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
create table dbo.u (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.s switch to dbo.u;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 661 unpart_to_unpart_nonempty
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
create table dbo.u (id int not null, a int not null, b varchar(10) null);
insert dbo.u values (2, 2, 'b');
go
alter table dbo.s switch to dbo.u;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 662 unpart_to_unpart_partnum
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
create table dbo.u (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.s switch partition 1 to dbo.u partition 1;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 663 unpart_to_unpart_bad_partnum
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create table dbo.u (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.s switch partition 2 to dbo.u partition 3;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 664 p2p_same_func
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 665 p2p_diff_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 3;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 666 p2p_no_target_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch partition 2 to dbo.t2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 667 p2p_no_source_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 668 p2p_no_parts
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch to dbo.t2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 669 p2p_target_nonempty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t2 values (9, 16, 'z');
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 670 p2p_target_other_nonempty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t2 values (9, 26, 'z');
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 671 p2p_other_func_same_bounds
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create partition function pf2 (int) as range left for values (10, 20, 30);
create partition scheme ps2 as partition pf2 all to ([primary]);
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps2(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 672 p2p_other_func_diff_bounds
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create partition function pf2 (int) as range left for values (10, 25, 30);
create partition scheme ps2 as partition pf2 all to ([primary]);
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps2(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 673 p2p_other_func_wider
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create partition function pf2 (int) as range left for values (5, 25);
create partition scheme ps2 as partition pf2 all to ([primary]);
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps2(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 674 p2p_other_func_right
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create partition function pf2 (int) as range right for values (11, 21, 31);
create partition scheme ps2 as partition pf2 all to ([primary]);
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps2(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 675 p2p_other_partcol
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(id);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 676 p2p_part_out_of_range
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 9;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 677 p2p_rollback
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
begin tran; alter table dbo.t switch partition 2 to dbo.t2 partition 2; select count(*) n from dbo.t2; rollback;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 678 p2p_nonaligned_src
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b) on [primary];
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 679 p2p_nonaligned_tgt
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
create index ix on dbo.t2 (b) on [primary];
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 680 p2p_nonaligned_both
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b) on [primary];
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps(a);
create index ix on dbo.t2 (b) on [primary];
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 681 out_nonaligned_to_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create index ix on dbo.t (b) on [primary];
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create index ix on dbo.s (b);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 682 p2p_aligned_other_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create partition scheme ps2 as partition pf all to ([primary]);
create table dbo.t2 (id int not null, a int not null, b varchar(10) null) on ps2(a);
go
alter table dbo.t switch partition 2 to dbo.t2 partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 683 p2p_self
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
go
alter table dbo.t switch partition 1 to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 684 temporal_src
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null primary key, a int not null, vf datetime2 generated always as row start not null, vt datetime2 generated always as row end not null, period for system_time (vf, vt)) with (system_versioning = on (history_table = dbo.th));
create table dbo.s (id int not null primary key, a int not null, vf datetime2 not null, vt datetime2 not null);
go
alter table dbo.t switch to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 685 period_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.s (id int not null primary key, a int not null, vf datetime2 not null, vt datetime2 not null);
create table dbo.t (id int not null primary key, a int not null, vf datetime2 generated always as row start not null, vt datetime2 generated always as row end not null, period for system_time (vf, vt));
go
alter table dbo.s switch to dbo.t;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 686 indexed_view_on_source
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
create view dbo.v with schemabinding as select id, a from dbo.t;
go
create unique clustered index cv on dbo.v (id);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 687 indexed_view_on_target
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
create view dbo.v with schemabinding as select id, a from dbo.s;
go
create unique clustered index cv on dbo.v (id);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 688 noschema_view_ref
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
create view dbo.v with schemabinding as select id, a from dbo.t;
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 689 syntax_no_to
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 690 syntax_to_partition_noval
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s partition;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 691 syntax_trailing
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s garbage;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 692 in_try
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null);
insert dbo.s values (1, 15, 'a');
go
begin try alter table dbo.s switch to dbo.t partition 2; end try begin catch select error_number() n, error_state() st; end catch; select 'after' x;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 693 multi_switch
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create table dbo.s2 (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s; alter table dbo.t switch partition 3 to dbo.s2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 694 switch_back
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null);
go
alter table dbo.t switch partition 2 to dbo.s;
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 695 switch_back_with_check
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, check (a > 10 and a <= 20));
go
alter table dbo.t switch partition 2 to dbo.s;
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 696 switch_heap_to_partcl
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
create table dbo.s (id int not null, a int not null, b varchar(10) null, primary key (a, id), check (a > 10 and a <= 20));
insert dbo.s values (1, 15, 'a');
go
alter table dbo.s switch to dbo.t partition 2;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 697 columnstore_switch
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create clustered columnstore index cci on dbo.t;
create table dbo.s (id int not null, a int not null, b varchar(10) null);
create clustered columnstore index cci on dbo.s;
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 698 compression_diff
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null) with (data_compression = page);
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 699 compression_diff_cl
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, b varchar(10) null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5, 'a'), (2, 15, 'b'), (3, 25, 'c'), (4, 35, 'd');
create table dbo.s (id int not null, a int not null, b varchar(10) null, primary key (a, id) with (data_compression = page));
go
alter table dbo.t switch partition 2 to dbo.s;
go
select 'after' x;
if object_id('dbo.t') is not null select 'dbo.t' tbl, * from dbo.t order by 1, 2;
if object_id('dbo.s') is not null select 'dbo.s' tbl, * from dbo.s order by 1, 2;
if object_id('dbo.t2') is not null select 'dbo.t2' tbl, * from dbo.t2 order by 1, 2;
if object_id('dbo.s2') is not null select 'dbo.s2' tbl, * from dbo.s2 order by 1, 2;
if object_id('dbo.u') is not null select 'dbo.u' tbl, * from dbo.u order by 1, 2;
if object_id('x.s') is not null select 'x.s' tbl, * from x.s order by 1, 2;
select o.name, p.partition_number, p.rows from sys.partitions p join sys.objects o on o.object_id = p.object_id where o.name in ('t', 's', 't2', 's2', 'u') and p.index_id in (0, 1) order by 1, 2;
go

-- ## partitioning 700 heap
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 701 heap_notnull
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int not null, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 702 cl_pk_a
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int not null primary key, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 703 cl_pk_id
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null primary key, a int, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 704 cl_pk_id_a
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (id, a)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 705 cl_pk_a_id
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10), constraint pk primary key (a, id)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 706 nc_pk_id
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null primary key nonclustered, a int, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 707 nc_pk_id_primary
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null primary key nonclustered on [primary], a int, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 708 nc_pk_id_a
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10), primary key nonclustered (id, a)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 709 uq_b
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10) unique) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 710 uq_b_primary
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10) unique on [primary]) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 711 uq_b_a
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10), unique (b, a)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 712 uq_cl_b
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10), unique clustered (b)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 713 pk_on_ps
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10), primary key (id, a) on ps(a));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 714 pk_on_ps_id
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int, b varchar(10), primary key (id) on ps(id));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 715 pk_on_ps_b
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int, b varchar(10) not null, primary key (b) on ps(b));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 716 noscheme_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 717 unknown_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(nosuch);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 718 two_cols
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a, id);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 719 dup_cols
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a, a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 720 unknown_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on nosuch(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 721 func_as_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on pf(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 722 type_bigint
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a bigint, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 723 type_smallint
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a smallint, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 724 type_varchar
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a varchar(10), b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 725 type_alias
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create type dbo.myint from int;
go
create table dbo.t (id int, a dbo.myint, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 726 computed_persisted
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, x int, b varchar(10), a as x + 0 persisted) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 727 computed_persisted_notnull
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, x int, b varchar(10), a as isnull(x, 0) persisted not null) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 728 computed_nonpersisted
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, x int, b varchar(10), a as x + 0) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 729 computed_wrongtype
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, x bigint, b varchar(10), a as x + 0 persisted) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 730 computed_cast
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, x bigint, b varchar(10), a as cast(x as int) persisted) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 731 computed_nondeterministic
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, x int, b varchar(10), a as datepart(year, getdate()) persisted) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 732 textimage
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(max)) on ps(a) textimage_on [primary];
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 733 lob
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(max)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 734 sparse
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int sparse, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 735 identity
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int identity, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 736 rowversion
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10), rv rowversion) on ps(rv);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 737 temp
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table #t (id int, a int, b varchar(10)) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('#t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('#t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('#t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 738 tablevar
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
declare @t table (id int, a int) ; select 1 x;
go

-- ## partitioning 739 cl_index_later
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create clustered index cx on dbo.t (a) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 740 cl_index_later_id
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create clustered index cx on dbo.t (id) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 741 ucl_index_later_id
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create unique clustered index cx on dbo.t (id) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 742 ucl_index_later_ida
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create unique clustered index cx on dbo.t (id, a) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 743 nc_index_aligned
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 744 nc_index_aligned_incl
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b) include (id);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 745 nc_index_nonaligned
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b) on [primary];
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 746 nc_index_other_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b) on ps(id);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 747 nc_unique_index
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create unique index ix on dbo.t (b);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 748 nc_unique_index_primary
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create unique index ix on dbo.t (b) on [primary];
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 749 nc_unique_index_inc_a
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create unique index ix on dbo.t (b) include (a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 750 nc_filtered
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b) where b > 'c';
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 751 nc_index_on_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create index ix on dbo.t (b) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 752 nc_unique_on_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create unique index ix on dbo.t (b) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 753 cl_on_primary_moves
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (a) on [primary];
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 754 cl_dropped
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create clustered index cx on dbo.t (a) on ps(a);
drop index cx on dbo.t;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 755 cl_drop_existing
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create clustered index cx on dbo.t (a);
create clustered index cx on dbo.t (a) with (drop_existing = on) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 756 pk_add_later
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10)) on ps(a);
alter table dbo.t add constraint pk primary key (id);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 757 pk_add_later_ok
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10)) on ps(a);
alter table dbo.t add constraint pk primary key (id, a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 758 pk_add_later_nc_primary
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10)) on ps(a);
alter table dbo.t add constraint pk primary key nonclustered (id) on [primary];
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 759 uq_add_later
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10)) on ps(a);
alter table dbo.t add constraint uq unique (b);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 760 drop_partcol
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
alter table dbo.t drop column a;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 761 alter_partcol
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
alter table dbo.t alter column a int not null;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 762 alter_partcol_type
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
alter table dbo.t alter column a bigint;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 763 alter_other_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
alter table dbo.t alter column b varchar(20);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 764 add_col
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
alter table dbo.t add c int;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 765 rename_partcol
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
exec sp_rename 'dbo.t.a', 'aa', 'COLUMN';
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 766 columnstore
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered columnstore index cci on dbo.t;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 767 columnstore_nc
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create nonclustered columnstore index ncci on dbo.t (b);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 768 select_into
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.s (id int, a int, b varchar(10)) on ps(a);
insert dbo.s values (1, 5, 'a'), (2, 25, 'b');
select * into dbo.t from dbo.s;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 769 two_tables_one_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create table dbo.t2 (a int) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 770 index_view
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, b varchar(10)) on ps(a);
go
create view dbo.v with schemabinding as select id, a from dbo.t;
go
create unique clustered index cv on dbo.v (id, a) on ps(a);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 771 fk_to_part
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int not null primary key, b varchar(10)) on ps(a);
create table dbo.c (x int references dbo.t (a));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 772 create_stats
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create statistics st on dbo.t (b);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 773 incremental_stats
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create statistics st on dbo.t (a) with incremental = on;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 774 incremental_stats_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10));
create statistics st on dbo.t (a) with incremental = on;
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 775 index_incremental
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b) with (statistics_incremental = on);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 776 lock_escalation_auto
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
alter table dbo.t set (lock_escalation = auto);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 777 data_compression_parts
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a) with (data_compression = page on partitions (1, 3));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 778 data_compression_range
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a) with (data_compression = row on partitions (2 to 4));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 779 data_compression_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a) with (data_compression = row on partitions (5));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 780 data_compression_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) with (data_compression = row on partitions (1));
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 781 xml_index
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int not null, a int not null, x xml, primary key (id, a)) on ps(a);
create primary xml index px on dbo.t (x);
go
select i.name, i.index_id, i.type_desc, i.is_unique, i.is_primary_key, i.is_unique_constraint, ds.name ds, ds.type dstype from sys.indexes i left join sys.data_spaces ds on ds.data_space_id = i.data_space_id where i.object_id = object_id('dbo.t') order by i.index_id;
select ic.index_id, ic.index_column_id, c.name col, ic.key_ordinal, ic.partition_ordinal, ic.is_included_column from sys.index_columns ic join sys.columns c on c.object_id = ic.object_id and c.column_id = ic.column_id where ic.object_id = object_id('dbo.t') order by ic.index_id, ic.index_column_id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select name, lob_data_space_id from sys.tables where object_id = object_id('dbo.t');
go

-- ## partitioning 782 ft_none
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
exec sp_help 'dbo.t';
go

-- ## partitioning 783 rows_heap_insert
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 784 rows_heap_insert_delete
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
delete dbo.t where a in (10, 30);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 785 rows_heap_insert_update_move
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = a + 10 where a < 20;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 786 rows_heap_insert_update_null
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = null where a = 35;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 787 rows_heap_truncate
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
truncate table dbo.t;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 788 rows_heap_empty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 789 rows_clpk_insert
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null default 0, b varchar(10), primary key (a, id)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, 0, 'h');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 790 rows_clpk_insert_delete
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null default 0, b varchar(10), primary key (a, id)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, 0, 'h');
delete dbo.t where a in (10, 30);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 791 rows_clpk_insert_update_move
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null default 0, b varchar(10), primary key (a, id)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, 0, 'h');
update dbo.t set a = a + 10 where a < 20;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 792 rows_clpk_truncate
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null default 0, b varchar(10), primary key (a, id)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, 0, 'h');
truncate table dbo.t;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 793 rows_clpk_empty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null default 0, b varchar(10), primary key (a, id)) on ps(a);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 794 rows_clix_insert
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (b) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 795 rows_clix_insert_delete
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (b) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
delete dbo.t where a in (10, 30);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 796 rows_clix_insert_update_move
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (b) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = a + 10 where a < 20;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 797 rows_clix_insert_update_null
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (b) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = null where a = 35;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 798 rows_clix_truncate
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (b) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
truncate table dbo.t;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 799 rows_clix_empty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create clustered index cx on dbo.t (b) on ps(a);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 800 rows_ncix_insert
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 801 rows_ncix_insert_delete
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
delete dbo.t where a in (10, 30);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 802 rows_ncix_insert_update_move
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = a + 10 where a < 20;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 803 rows_ncix_insert_update_null
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = null where a = 35;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 804 rows_ncix_truncate
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
truncate table dbo.t;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 805 rows_ncix_empty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 806 rows_right_insert
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 807 rows_right_insert_delete
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
delete dbo.t where a in (10, 30);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 808 rows_right_insert_update_move
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = a + 10 where a < 20;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 809 rows_right_insert_update_null
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
update dbo.t set a = null where a = 35;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 810 rows_right_truncate
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
truncate table dbo.t;
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 811 rows_right_empty
create partition function pf (int) as range right for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
select $partition.pf(a) p, count(*) n, min(a) mn, max(a) mx from dbo.t group by $partition.pf(a) order by p;
select p.index_id, p.partition_number, au.type_desc, ds.name from sys.allocation_units au join sys.partitions p on (au.type in (1, 3) and au.container_id = p.hobt_id) or (au.type = 2 and au.container_id = p.partition_id) join sys.data_spaces ds on ds.data_space_id = au.data_space_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number, au.type;
go

-- ## partitioning 812 rows_date
create partition function pf (date) as range right for values ('2020-01-01', '2021-01-01');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, d date) on ps(d);
insert dbo.t values (1, '2019-06-01'), (2, '2020-01-01'), (3, '2020-12-31'), (4, '2021-01-01'), (5, null);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select $partition.pf(d) p, count(*) n, min(d) mn, max(d) mx from dbo.t group by $partition.pf(d) order by p;
go

-- ## partitioning 813 rows_string_ci
create partition function pf (varchar(10)) as range left for values ('b', 'm');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, s varchar(10)) on ps(s);
insert dbo.t values (1, 'A'), (2, 'B'), (3, 'b '), (4, 'c'), (5, 'M'), (6, 'z'), (7, '');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select $partition.pf(s) p, count(*) n, min(s) mn, max(s) mx from dbo.t group by $partition.pf(s) order by p;
go

-- ## partitioning 814 rows_string_collmismatch
create partition function pf (varchar(10) collate Latin1_General_BIN) as range left for values ('b', 'm');
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, s varchar(10)) on ps(s);
go
create table dbo.t2 (id int, s varchar(10) collate Latin1_General_BIN) on ps(s);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t2') order by p.index_id, p.partition_number;
go

-- ## partitioning 815 rows_string_len_mismatch
create partition function pf (varchar(10)) as range left for values ('b', 'm');
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (id int, s varchar(20)) on ps(s);
go
create table dbo.t (id int, s nvarchar(10)) on ps(s);
go
create table dbo.t (id int, s char(10)) on ps(s);
go

-- ## partitioning 816 rows_decimal_mismatch
create partition function pf (decimal(10,2)) as range left for values (1.5);
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (a decimal(10,3)) on ps(a);
go
create table dbo.t (a decimal(11,2)) on ps(a);
go
create table dbo.t (a numeric(10,2)) on ps(a);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 817 rows_datetime2_mismatch
create partition function pf (datetime2(3)) as range left for values ('2020-01-01');
create partition scheme ps as partition pf all to ([primary]);
go
create table dbo.t (a datetime2) on ps(a);
go
create table dbo.t (a datetime2(3)) on ps(a);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 818 rows_variant
create partition function pf (sql_variant) as range left for values (1, 'b');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (v sql_variant) on ps(v);
insert dbo.t values (0), (1), (2), ('a'), ('c'), (null), (cast('2020-01-01' as date));
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select $partition.pf(v) p, count(*) n from dbo.t group by $partition.pf(v) order by 1;
go

-- ## partitioning 819 rows_float
create partition function pf (float) as range right for values (0, 1.5);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (f float) on ps(f);
insert dbo.t values (-1), (0), (1.4999999), (1.5), (1e300);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 820 rows_guid
create partition function pf (uniqueidentifier) as range right for values ('00000000-0000-0000-0000-000000000100');
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (g uniqueidentifier) on ps(g);
insert dbo.t values ('00000000-0000-0000-0000-000000000001'), ('00000000-0000-0000-0000-000000000200'), ('01000000-0000-0000-0000-000000000000'), ('00000000-0000-0000-0001-000000000000');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 821 rows_bit
create partition function pf (bit) as range left for values (0);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (b bit) on ps(b);
insert dbo.t values (0), (1), (null), (1);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 822 insert_select_partition
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
select id, a, $partition.pf(a) p from dbo.t order by id;
go

-- ## partitioning 823 fill_8000
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) select value, value % 40, 'x' from generate_series(1, 2000);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;select index_id, partition_number, row_count from sys.dm_db_partition_stats where object_id = object_id('dbo.t') order by index_id, partition_number;
go

-- ## partitioning 824 nullable_null_rows_right
create partition function pf (int) as range right for values (10, 20, 30);create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int, b varchar(10)) on ps(a);
insert dbo.t (id, a, b) values (1, 5, 'a'), (2, 10, 'b'), (3, 15, 'c'), (4, 20, 'd'), (5, 25, 'e'), (6, 30, 'f'), (7, 35, 'g'), (8, null, 'h');
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 825 rightnull
create partition function pf (int) as range right for values (null, 10);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
insert dbo.t values (1, null), (2, 5), (3, 10), (4, -100);
go
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 826 drop_table_then_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
insert dbo.t values (1, 1);
go
drop table dbo.t; drop partition scheme ps; drop partition function pf; select count(*) n from sys.partition_functions;
go

-- ## partitioning 827 sp_helpindex
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b);
create index ix2 on dbo.t (id) on [primary];
go
exec sp_helpindex 'dbo.t';
go

-- ## partitioning 828 indexproperty
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int not null, b varchar(10), primary key (a, id)) on ps(a);
go
select indexproperty(object_id('dbo.t'), 'PK__t', 'IsClustered') x, objectpropertyex(object_id('dbo.t'), 'TableHasClustIndex') c;
go

-- ## partitioning 829 stats_columns
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int not null, b varchar(10), primary key (a, id)) on ps(a);
create index ix on dbo.t (b) include (id);
go
select s.stats_id, sc.stats_column_id, c.name from sys.stats s join sys.stats_columns sc on sc.object_id = s.object_id and sc.stats_id = s.stats_id join sys.columns c on c.object_id = sc.object_id and c.column_id = sc.column_id where s.object_id = object_id('dbo.t') and s.auto_created = 0 order by 1, 2;
go

-- ## partitioning 830 sp_help_locations
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int not null, b varchar(10), primary key (a, id)) on ps(a);
go
create table #h (index_name sysname, index_description varchar(210), index_keys nvarchar(2126));
insert #h exec sp_helpindex 'dbo.t';
select * from #h;
go

-- ## partitioning 831 p00
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 832 p01
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1, 2));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 833 p02
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1 to 3));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 834 p03
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (3 to 1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 835 p04
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (5));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 836 p05
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (0));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 837 p06
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (-1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 838 p07
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1, 1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 839 p08
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1 to 2, 2));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 840 p09
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions ('2'));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 841 p10
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1.9));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 842 p11
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions ($partition.pf(15)));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 843 p12
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (null));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 844 p13
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions ('x'));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 845 p14
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (4));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 846 p15
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (2 to 4));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 847 p16
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1, 3));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 848 p17
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1 to 1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 849 p18
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1 to 4));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 850 p19
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1, 2, 3, 4));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 851 p20
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (2 to 5));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 852 p21
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (2147483648));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 853 p22
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1e0));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 854 p23
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (4, 1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 855 p24
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions ((1)));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 856 p25
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions ());
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 857 p26
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1 to));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 858 p27
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1,));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 859 p28
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
declare @p int = 3; truncate table dbo.t with (partitions (@p));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 860 p29
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
declare @p int = 3; truncate table dbo.t with (partitions (1 to @p));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 861 p30
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (0 to 1));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 862 p31
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (3 to 3, 1 to 2));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 863 p32
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (cast(2 as bigint)));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 864 p33
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (0x02));
go
select id, a from dbo.t order by id;
select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 865 x_unpart
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int);
insert dbo.t values (1, 1);
go
truncate table dbo.t with (partitions (1));
go

-- ## partitioning 866 x_unpart_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int);
go
truncate table dbo.t with (partitions (99));
go

-- ## partitioning 867 x_unpart_reversed
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int);
go
truncate table dbo.t with (partitions (3 to 1));
go

-- ## partitioning 868 x_nonaligned
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
create index ix on dbo.t (b) on [primary];
go
truncate table dbo.t with (partitions (1));
go

-- ## partitioning 869 x_nonaligned_other_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
create partition function pf2 (int) as range left for values (1);
create partition scheme ps2 as partition pf2 all to ([primary]);
create index ix on dbo.t (b) on ps2(id);
go
truncate table dbo.t with (partitions (1));
go

-- ## partitioning 870 x_aligned_same_fn_other_scheme
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
create partition scheme ps2 as partition pf all to ([primary]);
create index ix on dbo.t (b) on ps2(a);
go
truncate table dbo.t with (partitions (1));
go

-- ## partitioning 871 x_aligned_index
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
create index ix on dbo.t (b);
go
truncate table dbo.t with (partitions (2));
go

-- ## partitioning 872 x_identity
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1));
go
insert dbo.t (a, b) values (1, 'z'); select ident_current('dbo.t') ic, max(id) mx from dbo.t;
go

-- ## partitioning 873 x_identity_full
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t;
go
insert dbo.t (a, b) values (1, 'z'); select ident_current('dbo.t') ic, max(id) mx from dbo.t;
go

-- ## partitioning 874 x_tran_rollback
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
begin tran; truncate table dbo.t with (partitions (1 to 2)); select count(*) n from dbo.t; rollback; select count(*) n from dbo.t;
go

-- ## partitioning 875 x_rowcount
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1)); select @@rowcount rc;
go

-- ## partitioning 876 x_fk_ref
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int not null primary key) on ps(a);
create table dbo.c (x int references dbo.t (a));
insert dbo.t values (1, 5);
go
truncate table dbo.t with (partitions (1));
go

-- ## partitioning 877 x_trigger
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
create trigger tr on dbo.t after delete as select 'fired' x;
go
truncate table dbo.t with (partitions (1));
go
select count(*) n from dbo.t;
go

-- ## partitioning 878 x_indexed_view
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null) on ps(a);
insert dbo.t values (1, 5);
go
create view dbo.v with schemabinding as select id, a from dbo.t;
go
create unique clustered index cv on dbo.v (id);
go
truncate table dbo.t with (partitions (1));
go

-- ## partitioning 879 x_temporal
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
go
truncate table nosuch with (partitions (1));
go

-- ## partitioning 880 x_clustered
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int not null, a int not null, primary key (a, id)) on ps(a);
insert dbo.t values (1, 5), (2, 15), (3, 25);
go
truncate table dbo.t with (partitions (2));
go
select * from dbo.t order by id;select i.name, p.index_id, p.partition_number, p.rows, p.data_compression_desc from sys.partitions p left join sys.indexes i on i.object_id = p.object_id and i.index_id = p.index_id where p.object_id = object_id('dbo.t') order by p.index_id, p.partition_number;
go

-- ## partitioning 881 x_columnstore
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int, a int) on ps(a);
insert dbo.t values (1, 5), (2, 15);
create clustered columnstore index cci on dbo.t;
go
truncate table dbo.t with (partitions (2));
go
select * from dbo.t order by id;
go

-- ## partitioning 882 x_option_bad
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partition (1));
go

-- ## partitioning 883 x_option_other
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (maxdop = 1);
go

-- ## partitioning 884 x_two_options
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
truncate table dbo.t with (partitions (1), partitions (2));
go

-- ## partitioning 885 x_permissions_view
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
create view dbo.v as select * from dbo.t;
go
truncate table dbo.v with (partitions (1));
go

-- ## partitioning 886 x_in_proc
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
create proc dbo.p as truncate table dbo.t with (partitions (9));
go
exec dbo.p; select 'after' x;
go

-- ## partitioning 887 x_try
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
begin try truncate table dbo.t with (partitions (9)); end try begin catch select error_number() n, error_message() m; end catch; select 'after' x;
go

-- ## partitioning 888 x_xact_state
create partition function pf (int) as range left for values (10, 20, 30);
create partition scheme ps as partition pf all to ([primary]);
create table dbo.t (id int identity, a int, b varchar(10)) on ps(a);
insert dbo.t (a, b) values (5, 'a'), (10, 'b'), (15, 'c'), (20, 'd'), (25, 'e'), (30, 'f'), (35, 'g'), (null, 'h');
go
begin tran; begin try truncate table dbo.t with (partitions (9)); end try begin catch select error_number() n, xact_state() xs; end catch; select @@trancount tc; if @@trancount > 0 rollback;
go
