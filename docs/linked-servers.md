# Linked servers

Cross-`Simulation` four-part names, `OPENQUERY`, `EXEC … AT` and remote procedure calls.
Activation is two-step:

1. Host code calls `Simulation.AddRemoteSimulation(name, otherSim)` to bind the remote `Simulation` under a server name.
2. SQL text calls `EXEC sp_addlinkedserver @server = 'name'` to activate SQL-visible routing.

Both steps are required — a bare `AddRemoteSimulation` is silent until `sp_addlinkedserver` reads from `Simulation.AvailableRemotes` and stamps an entry into `Simulation.ActiveLinkedServers`.
`sp_addlinkedserver` and its sibling procedures take `ALTER ANY LINKED SERVER` — see [`permissions.md`](permissions.md#statement-gates).
A `Simulation` may name itself, which is a **loopback** and behaves as real's loopback linked server does where the two differ (the transaction refusal below).
The other direction — a real server's MSOLEDBSQL linked server pointed at the simulator's TDS endpoint — rests on the OLE DB schema-rowset procedures and the wire shapes its provider sends, in [`catalog-views.md`](catalog-views.md#ole-db-schema-rowsets-a-real-servers-linked-server).

The public API expansion is one method: `Simulation.AddRemoteSimulation(string, Simulation)`.
Listed in [`QualityTests.PublicApiWhitelist`](../tests/SqlServerSimulator.Tests/QualityTests.cs).

Everything below was probed 2026-09-28 against SQL Server 2025 through a loopback MSOLEDBSQL linked server, and — for what a loopback can't show, the distributed-transaction refusal — against a second SQL Server 2025 instance; a 717-case differential sweep (2026-10-05, `.vs/edge-probe` `zzls_*`) re-probed and extended it where a statement says so.
The edge-probe harness (`.vs/edge-probe`, `--linked`) maps a loopback `lb` on both sides.

## Reads

Four-part-name `srv.db.schema.t` references in FROM (parsed in [`Selection.FromClause.cs::ParseSingleFromSource`](../src/SqlServerSimulator/Parser/Selection.FromClause.cs)), and a MERGE's `USING` source, route through [`BatchContext.TryResolveLinkedServerTable`](../src/SqlServerSimulator/Parser/BatchContext.Resolution.cs): leading segment → `Simulation.ActiveLinkedServers`, then 2nd/3rd/4th segments → the remote's table or view (direct in-process dict access, matching real SQL Server's "metadata at compile, data at execute" linked-server contract).
A `sys` or `INFORMATION_SCHEMA` name reads the remote's catalog view, its columns found by running it once as `OPENQUERY` does.

Execution opens a fresh `SimulatedDbConnection` on the remote, in the named database, and issues `SELECT <the columns the query names> FROM [db].[schema].[t]` through the remote's full pipeline: parser, planner, lock manager, exception factories, session state.
An error the remote raises compiling the query comes back as the remote raised it; one it raises reading the rows (a view's `1 / 0`, a failed conversion) reaches the reader after the rows ahead of it, relayed at the remote's line, and ends the batch — a `TRY` catches it (probed 2026-10-05 against SQL Server 2025).
A synonym over a four-part name reads the server's table under the synonym's name, and a four-part name called as a function is Msg 4122.
Names past the four-part grammar, probed 2026-10-06 against SQL Server 2025: `srv...t` leaves the database and schema to the server's defaults, so a missing table's Msg 7314 names it bare (`"t"`), and `EXEC srv...p` calls `p` there; a fifth part is Msg 117 naming the whole name; a four-part name over the server's own synonym is Msg 7357, the provider listing no columns for it; a four-part scalar function call is Msg 344 (`Remote function reference … is not allowed …`); and a `#temp` name reads the session's own table whatever server and database it names — the server needn't exist — with the class-0 Msg 2701 state 99 (`Database name 'db' ignored, referencing object in tempdb.`) for its database, sent as the batch compiles at the line of the token after the name, as it is for a three-part `tempdb..#t`, and again as it runs for a table the batch itself creates (see [`temp-tables.md`](temp-tables.md)).
A missing table's Msg 7314 names the server as the query wrote it (`LB`), and like the provider's other metadata refusals (Msg 7325, 7357, 9514) stops the batch at the first statement meeting it — one run through dynamic SQL ending its caller's too.
The remote materializes the projection via `RowEncoder.EncodeRow(SqlType[], SqlValue[])` (no LOB store), so the byte rows are self-contained and cross-`Simulation`-portable — the local plan reads them via the same `RowDecoder` path as any other `FromSource`.
`RemoteWrite.RunRemoteQuery` buffers the rows before the remote connection disposes, which drops remote locks promptly; matches the "fresh remote session per remote query" semantic of real SQL Server.

A read inside a local transaction needs no distributed transaction — only a `BEGIN DISTRIBUTED TRANSACTION` makes one enlist (see [Transactions](#transactions)).

## OPENQUERY

`OPENQUERY(server, 'query')` is the inline ad-hoc pass-through form over the same remote-execution seam as four-part-name reads.
It's a FROM / JOIN / derived-table source that runs a verbatim query string on a linked server and returns its **first result set** as a rowset, and a write target (see [Writes](#writes)).

Grammar (probed against SQL Server 2025): exactly two arguments — a bare **identifier** (plain or bracketed) naming the linked server, and a bare **string literal** (`'...'` / `N'...'`, doubled-quote `''` escaping handled by the tokenizer) carrying the pass-through query.
Parsed in [`Selection.LinkedServer.cs::ParseOpenQueryArguments`](../src/SqlServerSimulator/Parser/Selection.LinkedServer.cs); dispatched from a `ReservedKeyword { Keyword: OpenQuery }` arm in `Selection.FromClause.cs::ParseSingleFromSourceCore` (OPENQUERY is a reserved keyword, so it never rides the Name-token rowset dispatch used by OPENJSON / STRING_SPLIT), from a keyword check in `ParseLateralFromSource` so it works in the JOIN / APPLY position too, and from the INSERT / UPDATE / DELETE target positions.
Syntax errors fire **before** server resolution:

- Server slot a literal / number / dotted `a.b` → **Msg 102** (the token after the identifier isn't `,`).
- Query slot a variable (`@q`), a concatenation (`'a'+'b'`), or a 3rd argument → **Msg 102** (the token after the string literal isn't `)`).
- Too few args (`OPENQUERY(Srv)`) → **Msg 102**.
- Column-alias list (`OPENQUERY(...) q(c1, c2)`) → **Msg 102** near the first alias name.
  The simulator's general FROM parser otherwise *tolerates and ignores* a trailing column-alias list on any source, so OPENQUERY carries an explicit guard to reject it.

**Compile-time description + per-execution row fetch.**
OPENQUERY's columns aren't known until the server describes the query, so `ParseOpenQuery` runs it **once at parse time under `SET FMTONLY ON`**, which reads its first rowset's shape — types, names and nullability, a key column NOT NULL — without running a statement.
`Selection.ForOpenQuery` then builds a `Selection` whose `rowSource` runs the query on each `Execute`, streaming the first result set's rows.
The batch is disqualified from plan-cache promotion (`HasSessionScopedReference = true`) because it reads external remote state.

What real's provider refuses describing the query, each at the statement's line unless said (probed 2026-10-05 against SQL Server 2025):
- an empty query: the provider's Msg 7412 (`Command text was not set for the command object.`), then Msg 7399 and Msg 7321;
- a name that doesn't bind: Msg 7412 (`Deferred prepare could not be completed.`), then Msg 8180 and the server's error, both at line 1;
- a query that doesn't parse (`'selec 1'`): Msg 11529 and the server's error, both from `sys.sp_describe_first_result_set` at line 1;
- no rowset — a `DECLARE`, a `PRINT`, a `RAISERROR` alone: Msg 7357 quoting the query as the object with no columns;
- two columns of one name: Msg 492.

An error the query raises running reaches the reader after the rows ahead of it and ends the batch, as a four-part read's does.
A column alias list after the source is Msg 102 near its first name, as real reports it.

In a scalar position (`SELECT OPENQUERY(…)`) it is Msg 156, as on real.

## Writes

`INSERT`, `UPDATE` and `DELETE` take a four-part name (a table or a view, directly or through a synonym) or an `OPENQUERY` as their target, and the joined `UPDATE` / `DELETE … FROM` forms take either through its alias.
[`RemoteWrite`](../src/SqlServerSimulator/Parser/RemoteWrite.cs) makes it work in two halves:

- **Locally**, the statement runs unchanged against a stand-in: a table-variable-shaped `HeapTable` with the remote table's columns, nullable and unconstrained, loaded with the remote rows (none for an INSERT).
  So every source shape, join, `TOP`, conversion and length check the local engine has applies as-is, and so does `@@ROWCOUNT`.
  The stand-in heap records which addresses the statement's `UpdateAt` / `DeleteAt` reached (`Heap.TouchedSlots`), which is what an UPDATE setting a column to its own value needs.
- **Remotely**, once the local statement succeeds, `RemoteWrite.Replay` sends what it did as parameterized statements inside one remote transaction — the server's constraints, triggers, identity and rowversion judge them there, and the whole write commits or rolls back as one.

The replay's shape follows what real's provider sends, which a remote trigger's firings reveal:
an INSERT goes **row by row** (a two-row insert fires the trigger twice), an UPDATE or DELETE with no FROM clause as **one statement** (one firing for all its rows, and one with none when it matched nothing), and a joined one, like every `OPENQUERY` write, **row by row** through a cursor.
Rows are found again by the key browse mode reports — the primary key, a unique constraint or index, else a `rowversion` column — and on a table with none by matching every column, one row at a time (`UPDATE TOP (1)`), so duplicate rows are touched one each.
A `text`, `ntext`, `image` or `vector` column, which `=` can't compare, matches on its bytes through the MAX type it converts to; real positions its cursor by bookmark instead, which finds a keyless row whatever its types (probed 2026-09-28).

What real reports, all modeled:
- `@@ROWCOUNT` counts the write's rows; `SCOPE_IDENTITY()` and `@@IDENTITY` read NULL after it, whatever identity the server drew — even after a remote INSERT of no rows, and over an earlier local identity.
- **A failing expression in a four-part `UPDATE`'s SET list** is the server's, which evaluates it row by row: it arrives relayed at line 1, ending the batch, behind the server's Msg 3621 when the error ended only its statement there — `SET b = 1 / 0` over no row raises nothing (probed 2026-10-05 and 2026-10-06 against SQL Server 2025).
- **An error the server raises** arrives relayed: every entry in reverse order, so the Msg 3621 the server follows a failed write with, and a trigger's Msg 3609, come ahead of the error; each at the remote statement's line (1) with its own state, save a state of 0, which arrives as 1.
  It **ends the batch** where the same error on a local table ends only the statement, and a `TRY` catches it.
- A value too long for a remote column is the provider's legacy **Msg 8152 at state 14**, raised locally and ending only the statement — where a local column raises Msg 2628.
- An INSERT listing the remote **identity column**, a **computed** one or a **`rowversion`** is Msg 7344 after the provider's Msg 7412, as the statement runs, as is one giving a NOT NULL column a NULL, in its `The data value violated the integrity constraints for the column.` wording (probed 2026-10-05); an UPDATE setting an identity, computed or `rowversion` column is **Msg 8180** ahead of the server's own Msg 8102 / 271 / 272.
- An `INSERT … EXEC` into a remote table needs a distributed transaction whether or not one is open — Msg 3910 for a loopback, Msg 7391 otherwise — and a transaction holding a savepoint can't be promoted at all (Msg 3933, for a remote call too; probed 2026-10-05).
  So does any write through a distributed partitioned view, a union over a remote member — see [`programmable.md`](programmable.md#partitioned-views).
- An `OUTPUT` clause on a remote target, or a nested DML source feeding one, is **Msg 405**; a remote `MERGE` target is **Msg 5315** (a remote `USING` source reads as any four-part source does).
- `srv.db..t` as a target is **Msg 7313**; a missing database, schema or table **Msg 7314** naming the written segments in double quotes, as a read's miss is; an unknown server **Msg 7202**.
- An `OPENQUERY` target whose query the provider can't open an updatable cursor over — no table, or no base column at all, as an aggregate's — is **Msg 16955** at line 1 after Msg 7412; one whose SET column reads an expression beside base columns is Msg 7344 state 2 naming the table `[MSOLEDBSQL19]` (probed 2026-10-05).
  The query runs under browse mode on the server, whose metadata names the one base table its columns write.

## Remote calls

`EXEC ('text' [, argument [OUTPUT]] …) AT server` and `EXEC [@rc =] server.db.schema.proc …` run in a fresh session of the server ([`Simulation.RemoteCalls.cs`](../src/SqlServerSimulator/Simulation/Simulation.RemoteCalls.cs)), and hand their result sets, messages, counts, `@@ROWCOUNT`, `OUTPUT` values and return code back.
- Each `?` in `EXEC … AT`'s text outside a string, comment or bracketed name binds the next argument, a character one sent as `nvarchar` and a `decimal` the call computed — a variable — as `numeric`, where a literal arrives as `decimal` (probed 2026-10-06 against SQL Server 2025); an `OUTPUT` constant is Msg 179, and arguments without `AT` are Msg 102 at state 3.
- The server's batch runs on past an error, as a batch of its own does, and the error reaches the client in its place among the results, relayed in reverse as a write's is — but **outside the caller's control flow**: no `TRY` of the caller's catches it, and the caller's batch carries on.
  An `EXEC … AT` whose **last** statement fails is the exception: that error is the call's own failure, which a `TRY` catches, `@@ERROR` reads and `XACT_ABORT` ends the batch on; a procedure call's is only an error no procedure ran to raise — the procedure not found, its arguments refused (probed 2026-10-05).
  A procedure call's errors name the procedure as the call spelled it, without the server (`ep0.dbo.p`), and a procedure it ran by schema and name (`dbo.inner`).
- The provider's session is a MARS one: a call leaving a transaction open sends Msg 3997 at line 1 ahead of the procedure's one Msg 266, and the transaction rolls back.
- The provider refuses an `EXEC … AT` whose text is empty, or whose arguments outnumber or fall short of its `?` placeholders, with Msg 7412 (`Command text was not set …`, `Multiple-step OLE DB operation …`, `No value given for one or more required parameters.`) then the class-17 Msg 7215, ending the batch.
- A procedure call's session starts in the procedure's database; `EXEC … AT`'s, like `OPENQUERY`'s, starts in the server's `@catalog` when `sp_addlinkedserver` named one, else in the login's default database — `master`, as real's `sa` has it (`LinkedServer.SessionDatabaseName`, which a name omitting its database segment reads too).
- The caller's `@@ROWCOUNT` reads the last count the call reported — the rows of its last rowset or its last DML count, whatever `RETURN`, `DECLARE` or `SET` followed — 0 after an error or for a count the server's `NOCOUNT` withheld (probed 2026-10-05), and stays as it was when the call reported none.
- Both need the server's `rpc out` option (Msg 7411 `… not configured for RPC.`), which `sp_addlinkedserver` turns on for a `SQL Server` product only; `INSERT … EXEC … AT` feeds a local insert.
- **On the wire a call is a procedure scope as the provider relays it** (`Simulation.ProviderRelayed`; captured 2026-10-17 against SQL Server 2025): each rowset closes in a DONEINPROC counting its rows, an `EXEC … AT`'s followed by a RETURNSTATUS 0; each count the server's statements report — a write's, never an assignment's — closes in a DONEINPROC of the call's own kind (`0x00E0`); an error the server's batch ran on past closes in one with the error bit; and the server's other statements reach the client as nothing but their messages, a message with no result after it, or a call returning no result at all, closing in a count-less DONEINPROC.
  The scope closes with no RETURNSTATUS — a procedure call's return code reaches only its `EXEC @rc =` — in a DONEPROC carrying the error bit when the server's last outcome was an error, which closes in it alone.
  The caller's `NOCOUNT` drops the counts and the count-less DONEINPROCs as in any scope, the server's own `NOCOUNT` the counts of its writes; inside a procedure the scope closes in a DONEINPROC and the RETURNSTATUS after each rowset goes unsent.
- **Outside a transaction every use of a server takes the provider's pooled session** — an `EXEC … AT`, a procedure call, an `OPENQUERY`, a four-part read or write — reset as a pooled connection is: its `@@SPID` kept, so the same one answers use after use, across the caller's batches and sessions, and everything else the last use left gone, its temporary tables, options and database (`LinkedServer.OpenSession`; probed 2026-10-17 against SQL Server 2025).
  Between uses it sleeps on the server, as real's does.

## Types the provider can't carry

What the provider exposes of a four-part name's table or view (`RemoteWrite.ProviderColumns`), for reads and writes alike, probed 2026-09-28:

- An **`xml`** column anywhere in it refuses the object with Msg 9514 naming it as written (`lb.db.dbo.t`), reported at line 12 wherever the statement sits, while the batch compiles — so nothing in the batch runs.
  A rowset with one is refused too: `OPENQUERY`'s as Msg 9514 naming `OPENQUERY`, and `EXEC … AT`'s or a remote procedure call's naming `IROWSET` after what the call sent ahead of it, each at the statement's line, ending the batch.
- A **CLR-typed** column — `geography`, `geometry`, `hierarchyid` — refuses the object with Msg 7325, which a pass-through query avoids: `OPENQUERY` and `EXEC … AT` return those values.
- A **`json`** column isn't listed: `SELECT *` leaves it out, naming it is Msg 207, and an object whose only columns are `json` is Msg 7357.
- A **`decimal`** column is listed as `numeric`, a **`smallmoney`** as `money` and a **`sysname`** as `nvarchar(128)` (probed 2026-10-05), which a `SELECT … INTO` keeps.
- A column under a **supplementary-character collation** is listed under the collation without its `_SC`, so `LEN` counts a surrogate pair as two characters through it; a UTF-8 collation keeps its `_SC` (probed 2026-10-06 against SQL Server 2025).

A pass-through rowset — `OPENQUERY`'s, `EXEC … AT`'s, a remote procedure call's — reads a `smallmoney` as `money`, a `sysname` as `nvarchar(128)`, and a `json` or `vector` as its text in a `varchar(max)` under `Latin1_General_100_BIN2_UTF8` (`RemoteWrite.ProviderRowsetType`, probed 2026-10-05).
- A **`vector(n)`** column is listed as `varbinary(8 + 4n)`, its storage form's length; a NULL reads as NULL and a value is Msg 7346, raised as its row is reached and ending the batch, while a read whose query never names the column, and a write whose statement doesn't set it, work.

## Procedures

What the linked-server procedures check and report, probed 2026-10-05 against SQL Server 2025 (each refusal's line and procedure live in `Simulation.SystemProcedureErrorSite`):

- **`sp_addlinkedserver`**: an omitted or NULL `@srvproduct` with no provider is `SQL Server` (any spelling of it is recorded as `SQL Server`), which takes neither a provider (Msg 15428) nor `@datasrc` / `@location` / `@provstr` / `@catalog` (Msg 15426, the error any properties without a provider earn) and names the server itself as its data source; another product needs a provider (Msg 15427), a NULL product with one is Msg 15429.
  Then a transaction is Msg 15002; then, inside the procedure's own transaction, a NULL or empty name is Msg 15004 from `sys.sp_validname`, `@linkedstyle = 0` Msg 15663 from `sys.sp_MSaddserver_internal`, ending the batch as `XACT_ABORT` would, and a provider other than SQL Server's own — `SQLNCLI*`, `MSOLEDBSQL*`, `SQLOLEDB`, the last recorded as `SQLNCLI` — Msg 7222 from there too, a failed statement's error no `TRY` around the call sees; and a name already taken is Msg 15028 naming it as written, after the rollback (probed 2026-10-17: the product is judged ahead of the name, so `sp_addlinkedserver NULL, 'SQL Server', 'SQLNCLI'` is Msg 15428).
  Each refusal but Msg 15663 is a `RAISERROR` the procedure goes on past — `XACT_ABORT` leaves the batch running, the call returns 1, and a `TRY` around it catches Msg 15004 with the procedure's transaction still open — and the statements around each follow real's ([`tds-endpoint.md`](tds-endpoint.md#per-statement-done-tokens)).
  The nvarchar(4000) properties keep what fits, the product its first 128 characters.
- **Login mappings**: a new server maps every login to itself — principal 0, `uses_self_credential` 1 — and `sp_addlinkedsrvlogin (@rmtsrvname, @useself = 'TRUE', @locallogin, @rmtuser, @rmtpassword)` replaces a login's mapping, every login's when `@locallogin` is NULL; a caller's transaction is Msg 15002, `@useself` other than true / false Msg 15600, an unknown server Msg 15015 and an unknown login Msg 15007, each raised and gone on past with the statements real runs around it ([`tds-endpoint.md`](tds-endpoint.md#per-statement-done-tokens)).
  `sp_droplinkedsrvlogin (@rmtsrvname, @locallogin)` needs both (Msg 201) and removes a mapping, doing nothing when there is none, refusing a transaction, a server and a login as its pair does; `sp_helplinkedsrvlogin` lists them.
  A server mapping no login refuses every access with Msg 7416.
  **A session runs on the server as the login it is mapped to** (`LinkedServer.SignInFor`): its own mapping's or else every login's, whose remote login signs in with its password, or as itself, with the password it signed in with (Msg 18456 where the server takes neither).
  A session of the host's own, which presented none, is the server's administrator, and so is everyone on a server with no login set up.
  Under an impersonation of any kind, `EXECUTE AS OWNER` in a module included, there is no password to present: Msg 7437 without a mapping of the impersonated login's own (the message's own words; Microsoft documents it for `EXECUTE AS LOGIN`, the others are unprobed).
- **`sp_dropserver`**: Msg 15002 inside a transaction, Msg 15015 for an unknown server, and Msg 15190 while it maps a login other than its default self-mapping, unless `@droplogins` is `'droplogins'`; the last two after it rolls its own transaction back, each a `RAISERROR` it goes on past.
- **`sp_linkedservers`** lists every server `sys.servers` holds, the instance's own row included, as `SRV_NAME`, `SRV_PROVIDERNAME`, `SRV_PRODUCT`, `SRV_DATASOURCE`, `SRV_PROVIDERSTRING`, `SRV_LOCATION` and `SRV_CAT` (probed 2026-10-06).
- **`sp_testlinkedserver @servername`**, an extended procedure reporting everything at line 1, opens a session and returns 0 quietly; its parameter takes only a Unicode string — a bare word, an `N''` literal, an `nvarchar` or `sysname` variable — so a `'…'` literal or NULL is Msg 214, and an unknown server is Msg 7202 with return code 1, ending only the call.
- **`sp_catalogs @server_name`** lists the server's databases in its collation's order, `DESCRIPTION` NULL; an unknown server is Msg 7202 at line 7.
- **`sp_tables_ex` and `sp_columns_ex`**, the provider's schema rowsets, read the server's own catalog in the named database — the one its sessions start in when none is named, nothing for one it lacks — by type, schema and name (probed 2026-10-06).
  `sp_tables_ex` lists tables, views and synonyms, a shipped object as `SYSTEM TABLE` / `SYSTEM VIEW`; `sp_columns_ex` describes the columns of tables and views in the provider's down-level terms, leaving out a `hierarchyid`, spatial, `json` or CLR type's column (`Simulation.ProviderColumnRow` holds the mapping).
  An unknown server is Msg 7202 leaving the batch running — after `sp_tables_ex`'s empty listing at line 41, and before `sp_columns_ex`'s Msg 3621 and empty listing at line 177.
- **`sp_primarykeys` and `sp_foreignkeys`** list the server's key columns by exact name — by schema, table and key position, and by primary-key then foreign-key table — with neither key's name reported and a rule in ODBC's terms (cascade 0, no action 1, set NULL 2, set default 3); `sp_foreignkeys` reads the database either catalog argument names, and an unknown server is Msg 7202 after an empty listing, at line 10 and 13 (probed 2026-10-16 against SQL Server 2025 through an MSOLEDBSQL loopback).
- **`sp_table_privileges_ex` and `sp_column_privileges_ex`** report the server's own `sp_table_privileges` / `sp_column_privileges` rows — the owner's implicit set granted by `dbo`, then each standing GRANT, its catalog views beside the user's objects — under the provider's `TABLE_CAT` / `TABLE_SCHEM` names, every name column and `PRIVILEGE` a `nvarchar(128)` (probed 2026-10-17 against SQL Server 2025 through a loopback).
  `sp_table_privileges_ex`'s name and schema are `LIKE` patterns unless `@fUsePattern` is 0; `sp_column_privileges_ex`'s table and schema are exact (all when NULL) and its column a pattern.
  An unknown server is Msg 7202 after an empty listing, at line 34 and 11, returning -1.
- **`sp_indexes`** asks the provider for its INDEXES rowset, which SQL Server's own provider can't hand back: whenever a row would come — an index the exact, case-blind table, schema and index restrictions take (unique under `@is_unique = 1`), or a system base table's, which every database holds in `sys` — the empty listing is followed by Msg 7412 (`Binding information is invalid.`) and Msg 7346 naming a `(null)` linked server, which acts as under `XACT_ABORT`; with nothing to report the listing is empty, and an unknown server is Msg 7202 at line 12.
  **Divergence**: a system base table's indexes go unnamed here, so an `@index_name` restriction never finds one, where real's might.
- **An unknown server fails the schema-rowset query itself**: each of the procedures above but `sp_columns_ex` sends its listing's metadata and ORDER, then Msg 7202 closing that result's DONEINPROC with the error bit, and returns -1; `sp_columns_ex` fails the INSERT filling its work table (Msg 7202, Msg 3621, a DONEINPROC of `0x00C3` with the error bit), then sends its empty listing with no count and returns -1 too, and a `TRY` catching either ends the procedure there (captured 2026-10-17 against SQL Server 2025).
  A NULL server is state 1, a name state 2, and `sp_tables_ex` and `sp_table_privileges_ex` close two conditions ahead of the query, then an assignment and a condition unless `@fUsePattern` is 0.
  Not modeled yet: the statements those two run ahead of a found server's query, which differ (three conditions for a named table).

## Server options

`sp_serveroption` keeps every option real takes, which `sys.servers` projects: `rpc out`, `data access` (off: four-part names and `OPENQUERY` are Msg 7411 `… not configured for DATA ACCESS.`, while remote calls still run), `remote proc transaction promotion` and `query timeout` (see [The provider's query timeout](#the-providers-query-timeout)), which behavior reads, and `rpc` (`is_remote_login_enabled`), `collation compatible`, `use remote collation`, `collation name`, `lazy schema validation`, `pub`, `sub`, `dist`, `system` and `connect timeout`, which only the catalog reports (probed 2026-10-05).
An on/off option takes `true` / `on` / `false` / `off`, `system` only the first two; a timeout takes a whole number of seconds and `collation name` a known collation or NULL.
Any other value, or an unknown name, is Msg 15600, an unknown server Msg 15015.
Msg 7411 ends the batch and rolls back an open transaction.

### The provider's query timeout

A query or call on the server runs under the provider's timeout: the server's `query timeout` when it is set, else the instance's `remote query timeout (s)` — 600 as installed, 0 for no limit (`LinkedServer.QueryTimeoutSeconds`, probed 2026-10-17 against SQL Server 2025 through a loopback, a server's 6 outlasting the instance's 3 and the instance's 3 ending a five-second call while the server's was 0).
What running past it does depends on what was running:

- **A read** — `OPENQUERY` or a four-part name — is the provider's Msg 7412 (`Query timeout expired`), then Msg 7399 and Msg 7320 quoting the query, ending the batch and rolling an open transaction back as under `XACT_ABORT`; a `TRY` catches Msg 7320 (`SimulatedSqlException.ProviderQueryTimeout`).
- **A four-part write** ends the same way, an `UPDATE` or `DELETE` quoting the statement the provider sent and an `INSERT` with Msg 7306 (`Cannot open the table ""db"."schema"."t"" …`, the name quoted twice over) in Msg 7320's place.
- **A remote call** — `EXEC … AT` or a procedure call — sends only the provider's message: the rows, messages and counts the call produced ahead of it are discarded, and the caller's batch goes on with `@@ERROR` 0 and `@@ROWCOUNT` as it was, inside a `TRY`, under `XACT_ABORT` and in a transaction alike.
  `OUTPUT` variables keep their values and a return code variable reads NULL; what the server's batch wrote before it gave up stays written, in the caller's transaction when the call was enlisted in it.
  On the wire the call's scope holds the provider's message alone and closes in a DONEPROC with no count — no DONEINPROC, no RETURNSTATUS (captured 2026-10-17 against SQL Server 2025).

The pooled session's batch ends as an attention would, so the wait ends at the engine's safe points (a lock wait, a `WAITFOR`, a row loop), and the session goes back to the pool, or closes when the batch left a transaction open in it.
`OPENQUERY` describes its query under `SET FMTONLY ON`, which runs nothing ([`session-options.md`](session-options.md#set-fmtonly-on)).

## Transactions

Real enlists a linked server in the session's transaction — promoting it to a distributed one — for a write inside a local transaction (an `IMPLICIT_TRANSACTIONS` one included), for a read inside a `BEGIN DISTRIBUTED TRANSACTION`, and for a remote call inside a transaction or feeding `INSERT … EXEC` while `remote proc transaction promotion` is on.
A read inside an ordinary transaction doesn't enlist.

**Out of the box no coordinator accepts it**, so none is modeled as committing: a remote server refuses with **Msg 7391** at the statement's line, after the coordinator's own refusal as Msg 7412 (`The partner transaction manager has disabled its support for remote/network transactions.`), and a loopback with **Msg 3910** (`Transaction context in use by another session.`) at line 1.
Both end the batch and roll the transaction back as under `XACT_ABORT`, and a `TRY` that catches either finds the transaction doomed.
Committing across two `Simulation`s would need a coordinator that real's defaults don't provide, so modeling the refusal is the faithful choice rather than a stopgap.
`SimulatedDbTransaction.IsDistributed` carries the `DISTRIBUTED` keyword.

**A loopback's remote call** — `EXEC … AT` or a procedure call — inside a transaction runs in the caller's transaction instead, its session enlisted in it as a bound session is (probed 2026-10-05 and 2026-10-07 against SQL Server 2025): `@@TRANCOUNT` reads 1 inside, nesting on a count of its own, the call reads the caller's uncommitted rows without waiting on their locks, and its writes commit or roll back with the caller's.
`sys.dm_tran_session_transactions` lists its session neither local nor bound, and its database lock is the caller's workspace's.
The call's session joins the caller's transaction for the call and leaves it as the call returns (`SimulatedDbTransaction.Attach` / `Detach`, from `RunRemoteCall`) — see [`locking.md`](locking.md#sessions-sharing-a-transaction) for the shared lock owner.
With `remote proc transaction promotion` off, every server's call runs outside the transaction.
Probed 2026-10-07 against SQL Server 2025, all modeled:

- **Every call of one transaction to a server runs in one session**, which keeps the temporary tables and `CONTEXT_INFO` an earlier call left in it; it closes as the transaction ends.
- **A call feeding an `INSERT … EXEC` outside a transaction** runs in the insert's own, unannounced to the client: it reads `@@TRANCOUNT` 1, and its writes commit with the insert or roll back when the insert fails (`BatchContext.InsertExecTransaction`).
- **An enlisted call can't end the caller's transaction.**
  Its `ROLLBACK`, or an error its own `XACT_ABORT` ends it on, takes the call out of the transaction (it reads `@@TRANCOUNT` 0 afterwards) and leaves the transaction doomed with its work in place, which the caller's batch then rolls back with Msg 3998; its outermost `COMMIT` is Msg 3981, ending the call and dooming the transaction the same way.
- **A read of the server after an enlisted call** — `OPENQUERY` or a four-part name — meets the call's session, enlisted in the transaction, and can't resume it: Msg 3971 at line 1, ending the batch and rolling the transaction back as under `XACT_ABORT`, or dooming it when a `TRY` catches it.
  A read ahead of the transaction's first call, or once it has ended, runs as any does.

**A loopback read doesn't enlist**, so an `OPENQUERY` or four-part read of a row the caller's open transaction holds waits on the caller's lock, which real sits out until the provider's query timeout and then ends with the provider's Msg 7412 (`Query timeout expired`), Msg 7399 and Msg 7320 quoting the query, ending the batch and rolling the transaction back as under `XACT_ABORT` (probed 2026-10-07 against SQL Server 2025).
The query here runs on the caller's own thread, where the wait could never end, so it raises the same errors at once, whatever the timeout.

**`OPENQUERY`'s query runs in a transaction of its own**, which the provider rolls back once the rows are read: it reads `@@TRANCOUNT` 1 and `XACT_STATE()` 1 inside or outside the caller's transaction, `sys.dm_tran_active_transactions` names it `user_transaction`, and a write the query makes doesn't last (probed 2026-10-07 against SQL Server 2025).

## What's modeled

- **Sprocs**: `sp_addlinkedserver` (activate), `sp_dropserver`, `sp_serveroption` (above), `sp_addlinkedsrvlogin` / `sp_droplinkedsrvlogin` / `sp_helplinkedsrvlogin` — see [Procedures](#procedures).
- **`sys.linked_logins`** lists each server's login mappings under its `server_id`; `sys.remote_logins` is empty.
- **`sysservers`** (`sys.sysservers`, `master.dbo.sysservers`, object id -212), the compatibility view over `sys.servers`: its options packed into `srvstatus` as `sp_serveroption`'s bits — rpc 1, pub 2, sub 4, dist 8, a linked server 32, rpc out 64, data access 128, collation compatible 256, system 512, use remote collation 1024, lazy schema validation 2048 — and repeated a column each, `srvnetname` the instance's own name as `char(30)`, `isremote` 1 for the instance alone, and a `SQLNCLI` provider named `SQLOLEDB` (probed 2026-10-06 against SQL Server 2025).
- **`sys.servers`**: local instance as row 0 (`is_linked = 0`, name `"SIMULATED"`), one row per active linked server carrying `sp_addlinkedserver`'s arguments and the three options — see [sys.servers shape](#sysservers-shape).
- **Provider name in messages**: every SQL Server provider name (`SQLNCLI`, `SQLNCLI11`, `MSOLEDBSQL`, `MSOLEDBSQL19`) reports as `MSOLEDBSQL19`, the driver SQL Server 2025 loads for it.

## Divergences

- **The replay isn't the statement real sends**: the simulator ships values it computed locally, where real ships a remotable single-table UPDATE's text for the server to evaluate — so a nondeterministic expression (`NEWID()`, `GETDATE()`) is evaluated by the local server, not the remote one.
- **A `vector` column a query names in anything but its output** is fetched, and a row holding a value is Msg 7346, where real remotes what it can and reads: `WHERE v IS NOT NULL`, `COUNT(v)`, `DATALENGTH(v)` and `CAST(v AS varchar(…))` (which answers the vector's text form) all run on the server there, and a query projecting `v` whose `WHERE` excludes every non-NULL row (`WHERE id = 2`) never fetches one (probed 2026-09-30 against SQL Server 2025).
  A column named only inside a derived table's `SELECT *` is fetched too, where real's optimizer drops it.
- **A `varbinary` value written into a remote `vector` column** is refused by the server's own conversion, which is Msg 206 here and Msg 13609 on real, whose provider sends it differently.
- **A conversion a four-part read's query applies** (`CAST(a AS int)`) fails locally at the statement's line, where real remotes it and relays the error at line 1 (probed 2026-10-06 against SQL Server 2025); which expressions real sends to the server is its optimizer's choice — not chased.
- **The system objects a schema rowset lists are the simulator's own**: real's `sp_tables_ex` lists 74 system tables and 628 system views in a user database, and `master`'s `spt_*` objects, which `sys.all_objects` here doesn't carry (see [`catalog-views.md`](catalog-views.md)).
- **Msg 3971's `Desc`** is real's opaque transaction handle; here it is the enlisted session's id and the transaction's, in hex.
- **The provider's timeout** of a read follows an empty result set's metadata here, where real sends none, and quotes the simulator's own query text for a four-part read, `UPDATE` or `DELETE`, where real's provider sends its own (`SELECT "Tbl1002"."a" "Col1004" FROM …`, `UPDATE … set "a" = (5)`); a lock on the rows of a four-part `UPDATE` or `DELETE` stops it in the read that loads its stand-in, so its Msg 7320 quotes that `SELECT`.

## Not modeled yet

- A write through a linked server to a target with no key and no comparable column to find its rows by raises `NotSupportedException`.
- **Predicate pushdown**: every four-part-name read pulls every remote row, and a write's stand-in the full table.
  The projection is pushed: a read's remote query names only the columns its query does (`Selection.UnfetchedRemoteColumns`), reading the others as NULL, so a `vector` column real's provider can't convert stops the read only when the query names it (probed 2026-09-30 against SQL Server 2025).
  A query whose reach the walk can't see all of — a subquery or an `APPLY` — fetches every column.
- **`@@SERVERNAME`** isn't routed — the local-server row in `sys.servers` uses the constant `"SIMULATED"` for `name` regardless of any host-configured value.
- **`EXEC … AT DATA_SOURCE`**.
  The ad hoc `OPENROWSET` over a provider rides this machinery with a transient server named `(null)` — see [`bulk-and-adhoc.md`](bulk-and-adhoc.md#ad-hoc-provider-rowsets).

## This server's own name

A four-part name whose server part is `@@SERVERNAME` is the three-part name behind it, read, written, called and named by a synonym as a local object is (`BatchContext.WithoutLocalServer`, probed 2026-12-27 against SQL Server 2025).
Its database and schema have to be written, but in a procedure's name, or it is Msg 7313 naming the provider `Local Server`; a function's stays a remote call, Msg 4122 or 344, and `OPENQUERY` over it Msg 7411, its data access being off.
Real lets `sp_serveroption` turn that on, which makes it a loopback; that isn't modeled yet.

## sys.servers shape

The view carries real's 26 columns (probed 2026-09-26 against SQL Server 2025); the ones with a rule of their own:

| Column | Notes |
|---|---|
| `server_id` | 0 = local, 1+ = monotonic over linked servers in name-sort order |
| `name` | `"SIMULATED"` for local; the registered name for linked |
| `product` | `"SQL Server"` for local; `@srvproduct` for linked |
| `provider` | `"SQLNCLI"` for local (probed 2026-09-25); `@provider` (defaults to `"SQLNCLI"`) for linked |
| `data_source` | the server name for local and for a `SQL Server` product (probed 2026-09-25); `@datasrc` or NULL otherwise |
| `location` / `provider_string` / `catalog` | `@location` / `@provstr` / `@catalog`, NULL for local |
| `is_remote_login_enabled` | 1 for local and for a `SQL Server` product, 0 for any other product, until `sp_serveroption … 'rpc'` sets it |
| `is_rpc_out_enabled` | as `is_remote_login_enabled` until `sp_serveroption` sets it |
| `is_data_access_enabled` | 1 for linked until `sp_serveroption` clears it, 0 for local |
| `is_remote_proc_transaction_promotion_enabled` | 1 until `sp_serveroption` clears it |
| `modify_date` | when `sp_addlinkedserver` ran; the simulation's seed date for local |

The rest are real's defaults for both kinds until `sp_serveroption` sets them: timeouts 0, `uses_remote_collation` 1, the other flags 0 and `collation_name` NULL.

Stable ordering across runs (name-sorted with the local row first).
Distinct from real SQL Server's `server_id` allocation, which is `sys.servers`-row-driven and persists across restarts.

## Errors enforced verbatim

| Msg | When |
|---|---|
| 15015 | `sp_dropserver 'X'` / `sp_serveroption 'X', …` where X isn't an active linked server: `"The server 'X' does not exist. Use sp_helpserver to show available servers."` |
| 201 / 8144 / 8145 | `sp_addlinkedserver` / `sp_dropserver` without `@server`, past their parameter lists, and (`sp_addlinkedserver`) with an unknown `@`-name — real's signatures, `@provstr` and the `bit` `@linkedstyle` included (probed 2026-09-25). |
| 15004 | `sp_addlinkedserver` with a NULL or empty `@server`, from `sys.sp_validname`; `sp_dropserver`'s NULL is Msg 15015 naming `(null)`. |
| 15426 / 15427 / 15428 / 15429 / 7222 / 15663 / 15028 / 15002 | `sp_addlinkedserver`'s product, provider, duplicate and transaction refusals — see [Procedures](#procedures). |
| 15190 / 15007 | `sp_dropserver` of a server still mapping a login; a login mapping naming a login that doesn't exist. |
| 7416 | Any access to a server that maps no login. |
| 7215 | An `EXEC … AT` the provider refused before sending. |
| 4122 | A four-part name called as a function. |
| 15600 | `sp_dropserver` with a `@droplogins` other than `'droplogins'`, naming `sys.sp_dropserver`; `sp_serveroption`'s unknown option or value, naming `sys.sp_serveroption`. |
| 7202 | A four-part name, `OPENQUERY`, `EXEC … AT` or remote procedure call naming a server `sys.servers` lacks. |
| 7314 / 7313 | A four-part name's missing table; a write target's omitted schema. |
| 7411 | `rpc out` or `data access` off for what needs it. |
| 7391 / 3910 | The distributed transaction a remote server's or a loopback's enlistment needs. |
