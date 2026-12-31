-- ## newer-types 1 y00
begin try select hierarchyid::Parse('/1/2/').ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 2 y01
begin try select hierarchyid::Parse('/1/2/').GetLevel() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 3 y02
begin try select hierarchyid::GetRoot().ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 4 y03
begin try select cast('/1/2.5/' as hierarchyid).ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 5 y04
begin try select hierarchyid::Parse('/1/').GetDescendant(null, null).ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 6 y05
begin try select hierarchyid::Parse('/1/').GetDescendant(hierarchyid::Parse('/1/1/'), hierarchyid::Parse('/1/2/')).ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 7 y06
begin try select hierarchyid::Parse('/1/2/3/').GetAncestor(2).ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 8 y07
begin try select hierarchyid::Parse('/1/2/3/').GetAncestor(5) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 9 y08
begin try select hierarchyid::Parse('/1/2/').IsDescendantOf(hierarchyid::Parse('/1/')) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 10 y09
begin try select hierarchyid::Parse('/1/2/').GetReparentedValue(hierarchyid::Parse('/1/'), hierarchyid::Parse('/9/')).ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 11 y10
begin try select cast(hierarchyid::Parse('/1/2/') as varbinary(10)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 12 y11
begin try select hierarchyid::Parse('/-1/').ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 13 y12
begin try select hierarchyid::Parse('1/2') r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 14 y13
begin try select cast(0x5AC0 as hierarchyid).ToString() r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 15 y14
begin try select hierarchyid::Parse('/1/') < hierarchyid::Parse('/1/1/') r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 16 y15
begin try select cast('{"a":1, "a":2, "b" : [1, 2.50, true, null]}' as json) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 17 y16
begin try select datalength(cast('{"a":1}' as json)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 18 y17
begin try select json_value(cast('{"a":"x"}' as json), '$.a') r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 19 y18
begin try select cast(cast('[1,2]' as json) as nvarchar(max)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 20 y19
begin try select cast('{bad' as json) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 21 y20
begin try select isjson(cast('{"a":1}' as json)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 22 y21
begin try select json_object('a': 1, 'b': json_array(1, 2)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 23 y22
begin try select json_arrayagg(x) from (values (1), (2)) v(x); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 24 y23
begin try select json_objectagg(k: v) from (values ('a', 1), ('b', 2)) v(k, v); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 25 y24
begin try select cast('1e2' as json) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 26 y25
begin try select cast('"\u0041"' as json) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 27 y26
begin try select json_modify('{"a":1}', '$.b', 2) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 28 y27
begin try select json_query('{"a":[1,2]}', '$.a') r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 29 y28
begin try select json_query('{"a":[1,2]}', '$.a[*]' with array wrapper) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 30 y29
begin try select cast('[1,2,3]' as vector(3)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 31 y30
begin try select cast(cast('[1,2,3]' as vector(3)) as varchar(max)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 32 y31
begin try select cast('[1,2]' as vector(3)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 33 y32
begin try select vector_distance('cosine', cast('[1,0]' as vector(2)), cast('[0,1]' as vector(2))) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 34 y33
begin try select vector_distance('euclidean', cast('[1,2]' as vector(2)), cast('[4,6]' as vector(2))) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 35 y34
begin try select vector_distance('dot', cast('[1,2]' as vector(2)), cast('[3,4]' as vector(2))) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 36 y35
begin try select vector_norm(cast('[3,4]' as vector(2)), 'norm2') r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 37 y36
begin try select cast(vector_normalize(cast('[3,4]' as vector(2)), 'norm2') as varchar(100)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 38 y37
begin try select vectorproperty(cast('[1,2]' as vector(2)), 'Dimensions') r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 39 y38
begin try select datalength(cast('[1,2,3]' as vector(3))) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 40 y39
begin try select cast('[1e40]' as vector(1)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 41 y40
begin try select cast('[]' as vector(1)) r; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## newer-types 42 y41
begin try select cast('[1,2]' as vector(2)) = cast('[1,2]' as vector(2)) r; end try begin catch select error_number() en, error_message() em; end catch;
go
