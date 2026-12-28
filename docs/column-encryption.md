# Always Encrypted

Columns whose values the client encrypts and the server never reads: column master keys and column encryption keys, the `ENCRYPTED WITH` clause, what ciphertext may meet, and how a client learns which parameters to encrypt.
Statements in `Simulation/Simulation.ColumnKeys.cs`, the types in `Storage/EncryptedSqlType.cs` and `Schemas/ColumnKeys.cs`, the variables' encryption in `Simulation/Simulation.ColumnEncryption.cs` and `Parser/EncryptionDeduction.cs`, the wire side in `Network/TdsTypeCodec.cs` and `Network/TdsColumnDecoder.cs`.
Everything here was probed 2026-12-28 against SQL Server 2025, and the client's side played through SqlClient 8.0 against both.

SqlClient over the [network listener](tds-endpoint.md) does the encrypting, with `Column Encryption Setting=Enabled` and a key store provider that knows the master key, as it does against real.
Attestation and secure enclaves aren't built, so randomized columns take no comparison at all.

## The encrypted type

An encrypted column's type is an `EncryptedSqlType`: the plain type it is declared as, its key, and whether the encryption is randomized.
Its values are the bytes the client sent, stored and returned as they are.
Each key interns its types, so two columns have one type where their plain type, key and kind of encryption agree.

The catalog describes the plain type — `sys.columns`, `INFORMATION_SCHEMA`, `sp_help`, `sp_columns` — with the encryption in columns of its own, and `HeapColumn.Described` is that view of a column.
`COL_LENGTH`, `sp_describe_first_result_set` and a client that asked for no column encryption see the ciphertext instead, a `varbinary` of its longest form: 81 bytes for any type but a string or a binary, 49 + 16 × (bytes / 16 + 1) for those, `varbinary(max)` past 8,000.

## What ciphertext may meet

Only a value of the same key and kind of encryption, in `SqlType.PairRules.cs`:

- **Equality** takes deterministic ciphertext of one family: the integers with one another, `money` with `smallmoney`, `char` with `varchar`, `nchar` with `nvarchar`, `binary` with `varbinary`, and `datetime2`, `time` and `datetimeoffset` whatever their scale; every other type only itself.
  `GROUP BY`, `DISTINCT`, `UNION`, `PARTITION BY`, a key or an index are equality too.
- **Assignment** and `CAST` keep the ciphertext and take a type that holds every value of the source's: `int` to `bigint`, `varchar(11)` to `varchar(20)`, `time(2)` to `time(4)`, never the reverse, and not `real` to `float` or a `decimal` to a wider one.
- **Nothing orders or computes with it**, and no function reads it.
  What passes a value on does take it: `CASE`, `COALESCE`, `ISNULL`, `NULLIF`, `IIF`, `CHOOSE`, `LAG`, `FIRST_VALUE`, `COLLATE`, `DATALENGTH`, `COUNT`, a subquery.

`ALTER COLUMN` follows the assignment rule under an unchanged encryption, and no index stands in its way; changing the encryption is what real does through an enclave and refuses here (Msg 33543, or 33544 beside a change of type).
A temporary table and a table variable look for the key in `tempdb`, so they have no encrypted columns, and `SELECT INTO` a permanent table copies the encryption.

## Which parameters are encrypted

A plain parameter where ciphertext goes is Msg 206 before the batch runs, and a client asks `sp_describe_parameter_encryption` beforehand.
The answer is found by walking the batch unrun (`EncryptionDeduction`): a variable compared with an encrypted value, assigned to one or from one, is encrypted alike.
So is one whose value reaches that place through a `CAST`, an arm of `CASE` or `COALESCE`, a subquery, a derived table's, CTE's or `MERGE` source's column, or a function's or procedure's parameter.
The walk repeats until it finds no more, a variable it found being declared so the next time, which carries an encryption from one variable to the next.
Text `sp_executesql` runs isn't looked into, nor a procedure called by a synonym, on real either.

A module's parameters and variables are found the same way (`Simulation.EncryptionOf`), for procedures, functions and triggers, and `sys.parameters` reports them.
They are kept by schema version, where real keeps what it found when it created the module until `sp_refresh_parameter_encryption` or an `ALTER`.

None of this runs until a table has declared an encrypted column (`Simulation.DeclaresColumnEncryption`).
A cached plan is keyed by its parameters' encryption, since their declarations are the same with it and without.

## On the wire

- LOGIN7's feature 0x04 is acknowledged at version 1 whatever version from 1 up the client asks for; without an enclave to offer, real acknowledges no more.
- From then on every COLMETADATA carries a table of column encryption keys after its column count, empty for most results, a transaction coordinator's address and an RPC cursor's included.
  An encrypted column sets the flag 0x08 in its second flags byte, travels as its `varbinary`, and is followed by its key's ordinal, the user type and TYPE_INFO of the plain type, the algorithm, the kind of encryption and the normalization version.
- An encrypted parameter arrives as a `varbinary` with its plain TYPE_INFO and the key's ids after the value, and goes back in a RETURNVALUE with the same, short of the ordinal.
- A bulk load's COLMETADATA carries the same table and the encryption of each column it writes.
  A column written without its encryption is Msg 4816, unless the statement says `ALLOW_ENCRYPTED_VALUE_MODIFICATIONS` (SqlClient's `AllowEncryptedValueModifications`): a `varbinary` is then the ciphertext itself, whatever its bytes.

A parameter that came otherwise than its statement or procedure needs it gets Msg 33514 after the Msg 206, on which SqlClient drops the metadata it cached and asks again.
The first run of a statement after a schema change is the exception: real compiles the plan it kept once more with the parameters it had, and what that meets — Msg 206 or 402 — is the answer by itself (`Simulation.EncryptVariables`).
Without the 33514 from the next run on, a client whose table was recreated under another key would fail until its cache expired, two hours later.

## Divergences

- Real parameterizes a simple `SELECT … WHERE ssn = 'x'` by itself, and so refuses its literal with Msg 206 where the same comparison elsewhere is Msg 402, which is what it always is here.
- A plain local variable that held a value before it met ciphertext is Msg 206, where real sends Msg 33277 naming it.
- Msg 206 for a function's argument names `varchar` as what the function takes; real names the type each converts to (`float` for `ABS`), and sends Msg 8116 for a few.
- One parameter needed under two encryptions is Msg 206 or 402, where real says so (Msg 33278).
- `sp_describe_parameter_encryption` lists the parameters as declared, real in an order of its own; the client reads them by name.

## Not modeled yet

- Secure enclaves: `ENCLAVE_COMPUTATIONS` is kept and reported, and nothing computes with it.
- A client in process: `SimulatedDbConnection` has no column encryption setting, so it reads ciphertext and sends no encrypted value.
- A scalar function returning ciphertext.
- A user's own `ALLOW_ENCRYPTED_VALUE_MODIFICATIONS = ON`, which parses; the bulk load has to say it.
- Encrypted columns in a BACPAC → [`bacpac-loader.md`](bacpac-loader.md).
