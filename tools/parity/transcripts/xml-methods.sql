-- ## xml-methods 1 x00
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i)[1]', 'varchar(10)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 2 x01
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/@a)[1]', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 3 x02
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i)[2]', 'varchar(10)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 4 x03
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i/@n)[3]', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 5 x04
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('count(/r/i)', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 6 x05
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('sum(/r/k)', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 7 x06
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/j)[1]', 'varchar(10)') + '|'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 8 x07
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('string((/r/j)[1])', 'varchar(10)') + '|'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 9 x08
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/k)[1] + (/r/k)[2]', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 10 x09
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('/r/i[1]', 'varchar(10)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 11 x10
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/nope)[1]', 'varchar(10)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 12 x11
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i)[1]', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 13 x12
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/k)[1]', 'tinyint'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 14 x13
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i)[1]', 'varchar(2)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 15 x14
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.exist('/r/i[@n=2]'), @x.exist('/r/i[@n=9]'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 16 x15
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.query('/r/i[@n>=2]'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 17 x16
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.query('for $i in /r/i order by $i/@n descending return string($i/@n)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 18 x17
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.query('<o>{/r/k}</o>'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 19 x18
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.query('data(/r/k)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 20 x19
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.query('/r/i/text()'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 21 x20
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select t.c.value('@n', 'int') n, t.c.value('.', 'varchar(10)') v from @x.nodes('/r/i') t(c); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 22 x21
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select t.c.query('.') from @x.nodes('/r/i[b]') t(c); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 23 x22
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try set @x.modify('insert <z/> as last into (/r)[1]'); select @x; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 24 x23
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try set @x.modify('delete /r/i[@n=1]'); select @x; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 25 x24
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try set @x.modify('replace value of (/r/k/text())[1] with "9"'); select @x.value('(/r/k)[1]', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 26 x25
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try set @x.modify('insert attribute q {"v"} into (/r)[1]'); select @x; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 27 x26
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('local-name((/r/*)[1])', 'varchar(10)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 28 x27
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i[last()])[1]/@n', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 29 x28
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/i[position()=2]/@n)[1]', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 30 x29
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('if (count(/r/k) > 1) then "many" else "one"', 'varchar(5)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 31 x30
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('(/r/k)[1] cast as xs:int?', 'int'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 32 x31
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('contains((/r/i)[2], "wo")', 'bit'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 33 x32
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('substring((/r/i)[1], 2, 2)', 'varchar(5)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 34 x33
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select @x.value('concat((/r/i)[1], "-", (/r/i)[2])', 'varchar(20)'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 35 x34
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select cast('<a>' as xml); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 36 x35
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select cast('<a></b>' as xml); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 37 x36
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select cast('<a x="1" x="2"/>' as xml); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 38 x37
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select cast(N'<?xml version="1.0" encoding="utf-16"?><a/>' as xml); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 39 x38
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select cast('<?xml version="1.0" encoding="utf-8"?><a>é</a>' as xml); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 40 x39
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select cast('<a> b </a>' as xml), cast('<a> b </a>' as xml).value('.', 'varchar(5)') + '|'; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 41 x40
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select convert(xml, '<a> <b/> </a>', 1); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 42 x41
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select 1 a, 'x' b for xml raw; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 43 x42
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select 1 a, null b for xml raw, elements xsinil; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 44 x43
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select 1 a, 'x' b for xml path('r'), root('top'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 45 x44
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select 1 as '@id', 'x' as 'n/m' for xml path('row'); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 46 x45
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select (select 1 a for xml path(''), type) t; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 47 x46
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select 'a<b' for xml path(''); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 48 x47
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select stuff((select ',' + v from (values ('x'), ('y')) t(v) for xml path('')), 1, 1, ''); end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 49 x48
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select 1 tag, null parent, 'v' [e!1!a] for xml explicit; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 50 x49
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select * from (values (1, 'x')) t(a, b) for xml auto; end try begin catch select error_number() en, error_message() em; end catch;
go

-- ## xml-methods 51 x50
declare @x xml = N'<r a="1"><i n="1">one</i><i n="2">two<b/></i><i n="3"/><j>  sp  </j><k>5</k><k>7</k></r>'; begin try select * from (values (1, 'x')) t(a, b) for json path; end try begin catch select error_number() en, error_message() em; end catch;
go
