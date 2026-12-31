-- ## windows 1
create table t(id int primary key, v int, g int)
go
insert t values(1,70,2),(2,50,2),(3,30,1),(4,20,1),(5,10,1),(6,60,2),(7,5,1)
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by 1 + id, cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by 1 + id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by v'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by v, g'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by v + 1'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by v + 1, g + 1'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by g * 2, id + 1'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by -id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by len(v), id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (order by id) by 1 + id, 2 + id'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by 1 + id, cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by id'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by 1 + id'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by v'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by v, g'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by v + 1'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by v + 1, g + 1'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by g * 2, id + 1'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by -id'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by len(v), id'
go
declare @n int = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'int rank() over (order by v) by 1 + id, 2 + id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by 1 + id, cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by 1 + id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by v'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by v, g'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by v + 1'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by v + 1, g + 1'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by g * 2, id + 1'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by -id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by len(v), id'
go
declare @n int = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'int row_number() over (partition by g order by id) by 1 + id, 2 + id'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by 1 + id, cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by id'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by 1 + id'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by v'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by v, g'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by v + 1'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by v + 1, g + 1'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by g * 2, id + 1'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by -id'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by len(v), id'
go
declare @n int = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'int count(*) over (partition by g) by 1 + id, 2 + id'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by 1 + id, cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by id'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by 1 + id'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by v'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by v, g'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by v + 1'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by v + 1, g + 1'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by v + 1, g'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by cast(id as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by cast(v as bigint)'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by g * 2, id + 1'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by -id'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by len(v), id'
go
declare @n int = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'int sum(v) over (order by id) by 1 + id, 2 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by 1 + id, cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by 1 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by v'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by v, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by v + 1, g + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by g * 2, id + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by -id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by len(v), id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (order by id) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (order by id) by 1 + id, 2 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by 1 + id, cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by id'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by 1 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by v'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by v, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by v + 1, g + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by g * 2, id + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by -id'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by len(v), id'
go
declare @n bigint = 0; select @n = @n + 1000000 + rank() over (order by v) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint rank() over (order by v) by 1 + id, 2 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by 1 + id, cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by 1 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by v'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by v, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by v + 1, g + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by g * 2, id + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by -id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by len(v), id'
go
declare @n bigint = 0; select @n = @n + 1000000 + row_number() over (partition by g order by id) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint row_number() over (partition by g order by id) by 1 + id, 2 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by 1 + id, cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by id'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by 1 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by v'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by v, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by v + 1, g + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by g * 2, id + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by -id'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by len(v), id'
go
declare @n bigint = 0; select @n = @n + 1000000 + count(*) over (partition by g) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint count(*) over (partition by g) by 1 + id, 2 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by 1 + id, cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by 1 + id, cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by id; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by id'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by 1 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by 1 + id'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by v'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v, g; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by v, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by v + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v + 1, g + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by v + 1, g + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by v + 1, g; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by v + 1, g'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by cast(id as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by cast(id as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by cast(v as bigint); select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by cast(v as bigint)'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by g * 2, id + 1; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by g * 2, id + 1'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by -id; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by -id'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by len(v), id; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by len(v), id'
go
declare @n bigint = 0; select @n = @n + 1000000 + sum(v) over (order by id) from t order by 1 + id, 2 + id; select iif(@n < 2000000, 'last', 'all'), 'bigint sum(v) over (order by id) by 1 + id, 2 + id'
go

