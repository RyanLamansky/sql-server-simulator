-- ## argument-types 1 x_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by x;
go

-- ## argument-types 2 x_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by x;
go

-- ## argument-types 3 x_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct x from t;
go

-- ## argument-types 4 x_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select x from t union select x from t;
go

-- ## argument-types 5 x_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where x = x;
go

-- ## argument-types 6 x_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where x < x;
go

-- ## argument-types 7 x_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where x in (select x from t);
go

-- ## argument-types 8 x_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where x between x and x;
go

-- ## argument-types 9 x_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.x = b.x;
go

-- ## argument-types 10 x_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case x when x then 1 end from t;
go

-- ## argument-types 11 x_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by x order by id) from t;
go

-- ## argument-types 12 x_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by x) from t;
go

-- ## argument-types 13 x_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where x is null;
go

-- ## argument-types 14 x_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where x like 'a%';
go

-- ## argument-types 15 g_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by g;
go

-- ## argument-types 16 g_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by g;
go

-- ## argument-types 17 g_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct g from t;
go

-- ## argument-types 18 g_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select g from t union select g from t;
go

-- ## argument-types 19 g_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where g = g;
go

-- ## argument-types 20 g_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where g < g;
go

-- ## argument-types 21 g_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where g in (select g from t);
go

-- ## argument-types 22 g_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where g between g and g;
go

-- ## argument-types 23 g_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.g = b.g;
go

-- ## argument-types 24 g_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case g when g then 1 end from t;
go

-- ## argument-types 25 g_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by g order by id) from t;
go

-- ## argument-types 26 g_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by g) from t;
go

-- ## argument-types 27 g_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where g is null;
go

-- ## argument-types 28 g_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where g like 'a%';
go

-- ## argument-types 29 tx_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by tx;
go

-- ## argument-types 30 tx_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by tx;
go

-- ## argument-types 31 tx_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct tx from t;
go

-- ## argument-types 32 tx_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select tx from t union select tx from t;
go

-- ## argument-types 33 tx_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where tx = tx;
go

-- ## argument-types 34 tx_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where tx < tx;
go

-- ## argument-types 35 tx_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where tx in (select tx from t);
go

-- ## argument-types 36 tx_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where tx between tx and tx;
go

-- ## argument-types 37 tx_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.tx = b.tx;
go

-- ## argument-types 38 tx_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case tx when tx then 1 end from t;
go

-- ## argument-types 39 tx_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by tx order by id) from t;
go

-- ## argument-types 40 tx_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by tx) from t;
go

-- ## argument-types 41 tx_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where tx is null;
go

-- ## argument-types 42 tx_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where tx like 'a%';
go

-- ## argument-types 43 nt_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by nt;
go

-- ## argument-types 44 nt_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by nt;
go

-- ## argument-types 45 nt_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct nt from t;
go

-- ## argument-types 46 nt_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select nt from t union select nt from t;
go

-- ## argument-types 47 nt_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where nt = nt;
go

-- ## argument-types 48 nt_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where nt < nt;
go

-- ## argument-types 49 nt_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where nt in (select nt from t);
go

-- ## argument-types 50 nt_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where nt between nt and nt;
go

-- ## argument-types 51 nt_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.nt = b.nt;
go

-- ## argument-types 52 nt_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case nt when nt then 1 end from t;
go

-- ## argument-types 53 nt_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by nt order by id) from t;
go

-- ## argument-types 54 nt_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by nt) from t;
go

-- ## argument-types 55 nt_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where nt is null;
go

-- ## argument-types 56 nt_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where nt like 'a%';
go

-- ## argument-types 57 im_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by im;
go

-- ## argument-types 58 im_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by im;
go

-- ## argument-types 59 im_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct im from t;
go

-- ## argument-types 60 im_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select im from t union select im from t;
go

-- ## argument-types 61 im_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where im = im;
go

-- ## argument-types 62 im_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where im < im;
go

-- ## argument-types 63 im_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where im in (select im from t);
go

-- ## argument-types 64 im_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where im between im and im;
go

-- ## argument-types 65 im_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.im = b.im;
go

-- ## argument-types 66 im_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case im when im then 1 end from t;
go

-- ## argument-types 67 im_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by im order by id) from t;
go

-- ## argument-types 68 im_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by im) from t;
go

-- ## argument-types 69 im_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where im is null;
go

-- ## argument-types 70 im_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where im like 'a%';
go

-- ## argument-types 71 j_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by j;
go

-- ## argument-types 72 j_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by j;
go

-- ## argument-types 73 j_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct j from t;
go

-- ## argument-types 74 j_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select j from t union select j from t;
go

-- ## argument-types 75 j_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where j = j;
go

-- ## argument-types 76 j_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where j < j;
go

-- ## argument-types 77 j_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where j in (select j from t);
go

-- ## argument-types 78 j_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where j between j and j;
go

-- ## argument-types 79 j_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.j = b.j;
go

-- ## argument-types 80 j_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case j when j then 1 end from t;
go

-- ## argument-types 81 j_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by j order by id) from t;
go

-- ## argument-types 82 j_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by j) from t;
go

-- ## argument-types 83 j_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where j is null;
go

-- ## argument-types 84 j_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where j like 'a%';
go

-- ## argument-types 85 v_order
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t order by v;
go

-- ## argument-types 86 v_group
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select count(*) from t group by v;
go

-- ## argument-types 87 v_distinct
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select distinct v from t;
go

-- ## argument-types 88 v_union
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select v from t union select v from t;
go

-- ## argument-types 89 v_eq
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where v = v;
go

-- ## argument-types 90 v_lt
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where v < v;
go

-- ## argument-types 91 v_in
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where v in (select v from t);
go

-- ## argument-types 92 v_between
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where v between v and v;
go

-- ## argument-types 93 v_join
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select a.id from t a join t b on a.v = b.v;
go

-- ## argument-types 94 v_case
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select case v when v then 1 end from t;
go

-- ## argument-types 95 v_partition
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (partition by v order by id) from t;
go

-- ## argument-types 96 v_overorder
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select row_number() over (order by v) from t;
go

-- ## argument-types 97 v_isnull_cmp
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where v is null;
go

-- ## argument-types 98 v_like
create table t (id int, x xml, g geography, tx text, nt ntext, im image, j json, v vector(2), h hierarchyid, u uniqueidentifier, s sql_variant)
go
select 'first'; select id from t where v like 'a%';
go

-- ## argument-types 99 a000
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select abs(s) from t;
go

-- ## argument-types 100 a001
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select abs(d) from t;
go

-- ## argument-types 101 a002
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select abs(u) from t;
go

-- ## argument-types 102 a003
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select ceiling(d) from t;
go

-- ## argument-types 103 a004
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select floor(bt) from t;
go

-- ## argument-types 104 a005
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select round(d, 1) from t;
go

-- ## argument-types 105 a006
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select round(i, s) from t;
go

-- ## argument-types 106 a007
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select power(d, 2) from t;
go

-- ## argument-types 107 a008
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select sqrt(u) from t;
go

-- ## argument-types 108 a009
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select sign(s) from t;
go

-- ## argument-types 109 a010
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select log(d) from t;
go

-- ## argument-types 110 a011
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select exp(b) from t;
go

-- ## argument-types 111 a012
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select len(i) from t;
go

-- ## argument-types 112 a013
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select len(x) from t;
go

-- ## argument-types 113 a014
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select upper(i) from t;
go

-- ## argument-types 114 a015
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select upper(d) from t;
go

-- ## argument-types 115 a016
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select left(i, 2) from t;
go

-- ## argument-types 116 a017
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select left(s, d) from t;
go

-- ## argument-types 117 a018
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select substring(i, 1, 1) from t;
go

-- ## argument-types 118 a019
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select substring(s, d, 1) from t;
go

-- ## argument-types 119 a020
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select replace(i, 1, 2) from t;
go

-- ## argument-types 120 a021
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select charindex(i, s) from t;
go

-- ## argument-types 121 a022
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select reverse(u) from t;
go

-- ## argument-types 122 a023
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select ltrim(i) from t;
go

-- ## argument-types 123 a024
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select replicate(i, 2) from t;
go

-- ## argument-types 124 a025
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select space(d) from t;
go

-- ## argument-types 125 a026
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select stuff(i, 1, 1, 'x') from t;
go

-- ## argument-types 126 a027
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select patindex('%a%', i) from t;
go

-- ## argument-types 127 a028
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select ascii(d) from t;
go

-- ## argument-types 128 a029
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select char(d) from t;
go

-- ## argument-types 129 a030
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select nchar(s) from t;
go

-- ## argument-types 130 a031
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select unicode(i) from t;
go

-- ## argument-types 131 a032
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select soundex(i) from t;
go

-- ## argument-types 132 a033
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select quotename(i) from t;
go

-- ## argument-types 133 a034
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select concat_ws(i, s) from t;
go

-- ## argument-types 134 a035
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select string_agg(i, ',') from t;
go

-- ## argument-types 135 a036
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select string_agg(s, i) from t;
go

-- ## argument-types 136 a037
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select translate(i, 'a', 'b') from t;
go

-- ## argument-types 137 a038
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select trim(i) from t;
go

-- ## argument-types 138 a039
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select format(s, 'N2') from t;
go

-- ## argument-types 139 a040
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select format(u, 'x') from t;
go

-- ## argument-types 140 a041
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select str(s) from t;
go

-- ## argument-types 141 a042
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select str(d) from t;
go

-- ## argument-types 142 a043
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select dateadd(day, 1, i) from t;
go

-- ## argument-types 143 a044
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select dateadd(day, 1, s) from t;
go

-- ## argument-types 144 a045
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select dateadd(day, s, d) from t;
go

-- ## argument-types 145 a046
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select dateadd(day, 1, tm) from t;
go

-- ## argument-types 146 a047
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datediff(day, i, d) from t;
go

-- ## argument-types 147 a048
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datediff(day, tm, d) from t;
go

-- ## argument-types 148 a049
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datepart(year, i) from t;
go

-- ## argument-types 149 a050
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datepart(hour, d) from t;
go

-- ## argument-types 150 a051
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datename(month, i) from t;
go

-- ## argument-types 151 a052
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select eomonth(i) from t;
go

-- ## argument-types 152 a053
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select eomonth(tm) from t;
go

-- ## argument-types 153 a054
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select eomonth(d, s) from t;
go

-- ## argument-types 154 a055
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datetrunc(day, i) from t;
go

-- ## argument-types 155 a056
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datetrunc(hour, d) from t;
go

-- ## argument-types 156 a057
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select datefromparts(d, 1, 1) from t;
go

-- ## argument-types 157 a058
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select year(i) from t;
go

-- ## argument-types 158 a059
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select month(tm) from t;
go

-- ## argument-types 159 a060
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select day(f) from t;
go

-- ## argument-types 160 a061
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select isdate(i) from t;
go

-- ## argument-types 161 a062
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select isnumeric(d) from t;
go

-- ## argument-types 162 a063
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select switchoffset(d, '+01:00') from t;
go

-- ## argument-types 163 a064
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select todatetimeoffset(i, 0) from t;
go

-- ## argument-types 164 a065
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select sum(s) from t;
go

-- ## argument-types 165 a066
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select avg(d) from t;
go

-- ## argument-types 166 a067
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select sum(u) from t;
go

-- ## argument-types 167 a068
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select avg(bt) from t;
go

-- ## argument-types 168 a069
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select stdev(s) from t;
go

-- ## argument-types 169 a070
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select max(x) from t;
go

-- ## argument-types 170 a071
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select min(g) from t;
go

-- ## argument-types 171 a072
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select count(x) from t;
go

-- ## argument-types 172 a073
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select checksum_agg(s) from t;
go

-- ## argument-types 173 a074
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select sum(b) from t;
go

-- ## argument-types 174 a075
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select iif(i, 1, 2) from t;
go

-- ## argument-types 175 a076
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select choose(s, 1, 2) from t;
go

-- ## argument-types 176 a077
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select coalesce(i, d) from t;
go

-- ## argument-types 177 a078
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select isnull(d, i) from t;
go

-- ## argument-types 178 a079
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select nullif(i, d) from t;
go

-- ## argument-types 179 a080
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select cast(d as int) from t;
go

-- ## argument-types 180 a081
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select cast(u as int) from t;
go

-- ## argument-types 181 a082
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select convert(int, d) from t;
go

-- ## argument-types 182 a083
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select hashbytes('MD5', i) from t;
go

-- ## argument-types 183 a084
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select compress(i) from t;
go

-- ## argument-types 184 a085
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select json_value(i, '$.a') from t;
go

-- ## argument-types 185 a086
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select isjson(i) from t;
go

-- ## argument-types 186 a087
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select json_query(d, '$') from t;
go

-- ## argument-types 187 a089
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select checksum(x) from t;
go

-- ## argument-types 188 a090
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select binary_checksum(g) from t;
go

-- ## argument-types 189 a091
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select i + d from t;
go

-- ## argument-types 190 a092
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select s * 2 from t;
go

-- ## argument-types 191 a093
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select d + d from t;
go

-- ## argument-types 192 a094
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select u + 1 from t;
go

-- ## argument-types 193 a095
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select -s from t;
go

-- ## argument-types 194 a096
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select ~f from t;
go

-- ## argument-types 195 a097
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select i & f from t;
go

-- ## argument-types 196 a098
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select b + 1 from t;
go

-- ## argument-types 197 a099
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select x + 'a' from t;
go

-- ## argument-types 198 a100
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select tm - 1 from t;
go

-- ## argument-types 199 a101
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select d - 1 from t;
go

-- ## argument-types 200 a102
create table t (i int, d date, tm time, dt datetime2, s varchar(20), n nvarchar(20), b varbinary(10), x xml, u uniqueidentifier, f float, m money, bt bit, g geography, h hierarchyid, j json, v sql_variant)
go
select 'first'; select dt + 1 from t;
go
