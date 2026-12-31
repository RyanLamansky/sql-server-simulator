-- ## syntax-recovery 1 s000
create table t (i int, j int)
go
select 1 + from t
go

-- ## syntax-recovery 2 s001
create table t (i int, j int)
go
select 1 + from t where 1 +
go

-- ## syntax-recovery 3 s002
create table t (i int, j int)
go
select 1 + from t where i = 1 group by
go

-- ## syntax-recovery 4 s003
create table t (i int, j int)
go
select 1 + from t order by
go

-- ## syntax-recovery 5 s004
create table t (i int, j int)
go
select 1 + from t a join t b on
go

-- ## syntax-recovery 6 s005
create table t (i int, j int)
go
select 1 + union select 1 +
go

-- ## syntax-recovery 7 s006
create table t (i int, j int)
go
select 1 + where i in (1,
go

-- ## syntax-recovery 8 s007
create table t (i int, j int)
go
select 1 + ; select 2 +
go

-- ## syntax-recovery 9 s008
create table t (i int, j int)
go
select 1 + from t; select 3 +
go

-- ## syntax-recovery 10 s009
create table t (i int, j int)
go
select 1 + as x from t having
go

-- ## syntax-recovery 11 s010
create table t (i int, j int)
go
select iif(i, 1, 2) from t
go

-- ## syntax-recovery 12 s011
create table t (i int, j int)
go
select iif(i, 1, 2) from t where 1 +
go

-- ## syntax-recovery 13 s012
create table t (i int, j int)
go
select iif(i, 1, 2) from t where i = 1 group by
go

-- ## syntax-recovery 14 s013
create table t (i int, j int)
go
select iif(i, 1, 2) from t order by
go

-- ## syntax-recovery 15 s014
create table t (i int, j int)
go
select iif(i, 1, 2) from t a join t b on
go

-- ## syntax-recovery 16 s015
create table t (i int, j int)
go
select iif(i, 1, 2) union select 1 +
go

-- ## syntax-recovery 17 s016
create table t (i int, j int)
go
select iif(i, 1, 2) where i in (1,
go

-- ## syntax-recovery 18 s017
create table t (i int, j int)
go
select iif(i, 1, 2) ; select 2 +
go

-- ## syntax-recovery 19 s018
create table t (i int, j int)
go
select iif(i, 1, 2) from t; select 3 +
go

-- ## syntax-recovery 20 s019
create table t (i int, j int)
go
select iif(i, 1, 2) as x from t having
go

-- ## syntax-recovery 21 s020
create table t (i int, j int)
go
select (1 from t
go

-- ## syntax-recovery 22 s021
create table t (i int, j int)
go
select (1 from t where 1 +
go

-- ## syntax-recovery 23 s022
create table t (i int, j int)
go
select (1 from t where i = 1 group by
go

-- ## syntax-recovery 24 s023
create table t (i int, j int)
go
select (1 from t order by
go

-- ## syntax-recovery 25 s024
create table t (i int, j int)
go
select (1 from t a join t b on
go

-- ## syntax-recovery 26 s025
create table t (i int, j int)
go
select (1 union select 1 +
go

-- ## syntax-recovery 27 s026
create table t (i int, j int)
go
select (1 where i in (1,
go

-- ## syntax-recovery 28 s027
create table t (i int, j int)
go
select (1 ; select 2 +
go

-- ## syntax-recovery 29 s028
create table t (i int, j int)
go
select (1 from t; select 3 +
go

-- ## syntax-recovery 30 s029
create table t (i int, j int)
go
select (1 as x from t having
go

-- ## syntax-recovery 31 s030
create table t (i int, j int)
go
select 1 frm from t
go

-- ## syntax-recovery 32 s031
create table t (i int, j int)
go
select 1 frm from t where 1 +
go

-- ## syntax-recovery 33 s032
create table t (i int, j int)
go
select 1 frm from t where i = 1 group by
go

-- ## syntax-recovery 34 s033
create table t (i int, j int)
go
select 1 frm from t order by
go

-- ## syntax-recovery 35 s034
create table t (i int, j int)
go
select 1 frm from t a join t b on
go

-- ## syntax-recovery 36 s035
create table t (i int, j int)
go
select 1 frm union select 1 +
go

-- ## syntax-recovery 37 s036
create table t (i int, j int)
go
select 1 frm where i in (1,
go

-- ## syntax-recovery 38 s037
create table t (i int, j int)
go
select 1 frm ; select 2 +
go

-- ## syntax-recovery 39 s038
create table t (i int, j int)
go
select 1 frm from t; select 3 +
go

-- ## syntax-recovery 40 s039
create table t (i int, j int)
go
select 1 frm as x from t having
go

-- ## syntax-recovery 41 s040
create table t (i int, j int)
go
select from from t
go

-- ## syntax-recovery 42 s041
create table t (i int, j int)
go
select from from t where 1 +
go

-- ## syntax-recovery 43 s042
create table t (i int, j int)
go
select from from t where i = 1 group by
go

-- ## syntax-recovery 44 s043
create table t (i int, j int)
go
select from from t order by
go

-- ## syntax-recovery 45 s044
create table t (i int, j int)
go
select from from t a join t b on
go

-- ## syntax-recovery 46 s045
create table t (i int, j int)
go
select from union select 1 +
go

-- ## syntax-recovery 47 s046
create table t (i int, j int)
go
select from where i in (1,
go

-- ## syntax-recovery 48 s047
create table t (i int, j int)
go
select from ; select 2 +
go

-- ## syntax-recovery 49 s048
create table t (i int, j int)
go
select from from t; select 3 +
go

-- ## syntax-recovery 50 s049
create table t (i int, j int)
go
select from as x from t having
go

-- ## syntax-recovery 51 s050
create table t (i int, j int)
go
select * from where from t
go

-- ## syntax-recovery 52 s051
create table t (i int, j int)
go
select * from where from t where 1 +
go

-- ## syntax-recovery 53 s052
create table t (i int, j int)
go
select * from where from t where i = 1 group by
go

-- ## syntax-recovery 54 s053
create table t (i int, j int)
go
select * from where from t order by
go

-- ## syntax-recovery 55 s054
create table t (i int, j int)
go
select * from where from t a join t b on
go

-- ## syntax-recovery 56 s055
create table t (i int, j int)
go
select * from where union select 1 +
go

-- ## syntax-recovery 57 s056
create table t (i int, j int)
go
select * from where where i in (1,
go

-- ## syntax-recovery 58 s057
create table t (i int, j int)
go
select * from where ; select 2 +
go

-- ## syntax-recovery 59 s058
create table t (i int, j int)
go
select * from where from t; select 3 +
go

-- ## syntax-recovery 60 s059
create table t (i int, j int)
go
select * from where as x from t having
go

-- ## syntax-recovery 61 s060
create table t (i int, j int)
go
select @a from t
go

-- ## syntax-recovery 62 s061
create table t (i int, j int)
go
select @a from t where 1 +
go

-- ## syntax-recovery 63 s062
create table t (i int, j int)
go
select @a from t where i = 1 group by
go

-- ## syntax-recovery 64 s063
create table t (i int, j int)
go
select @a from t order by
go

-- ## syntax-recovery 65 s064
create table t (i int, j int)
go
select @a from t a join t b on
go

-- ## syntax-recovery 66 s065
create table t (i int, j int)
go
select @a union select 1 +
go

-- ## syntax-recovery 67 s066
create table t (i int, j int)
go
select @a where i in (1,
go

-- ## syntax-recovery 68 s067
create table t (i int, j int)
go
select @a ; select 2 +
go

-- ## syntax-recovery 69 s068
create table t (i int, j int)
go
select @a from t; select 3 +
go

-- ## syntax-recovery 70 s069
create table t (i int, j int)
go
select @a as x from t having
go
