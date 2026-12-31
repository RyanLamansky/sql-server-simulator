# Fuzz

Programs that make up statements at random, ask a real SQL Server and the simulator, and show where the two answer differently.
Each is one file, run by itself, and the seed it prints asks the same again.

```
export SLT_SERVER='Server=localhost;User ID=sa;Password=…;TrustServerCertificate=true'
dotnet run -c Release tools/fuzz/keyed-joins.cs -- 1 20000 5          # first seed, how many, how many to show
```

Each works in a database of its own, `zz_fuzz_keyed_joins` for this one, made where it is missing and left for a look at a finding; drop them when done.
So two programs may run at once, and two runs of one may not.
All need a SQL Server 2025 but `subquery-where` and `alterations`, which compare the simulator with itself.
CI doesn't build them: `for f in tools/fuzz/*.cs; do dotnet build -c Release "$f"; done` says whether they still do.

A fuzzer earns its place by what no captured answer can give, a question nobody has asked before.
What it finds goes into [`tools/parity`](../parity/README.md) or a test, where it is asked from then on without a server.
Run the ones a change touches before pushing it, some twenty thousand questions each from a first seed never used.

| Program | Arguments | What it asks | How it stands |
| --- | --- | --- | --- |
| `shapes` | first seeds [only] [seconds] | queries of every clause over small tables, 60 a seed; each finding cut to its shortest form | 2 in 2,400 differ |
| `keyed-joins` | first count show | grouped, `DISTINCT`, windowed and computed bodies over joins that pin and equate keys, nested three deep; `TYPED=1`, `SUBS=1`, `WRITES=1`, `INDEXES=1`, `BIG=1` widen it | 1 in 12,000 |
| `guarded-joins` | first count show | joins on converted text and quotients guarded elsewhere, so which side raises | rows never differ; one side alone raises in a tenth |
| `unread-joins` | first count show | outer joins, applies, views and derived tables few of whose columns are read; `TYPES=1` | 0 in 6,000 |
| `correlated` | first count [show] | subqueries fed by the outer row's columns in every form and clause, over 5, 40 and 400 rows | only Msg 8153 |
| `subquery-where` | first databases | `WHERE` trees over a keyed table and an unindexed copy of it | 0 |
| `windows` | first count show | every window function by partition, order and frame over ties and NULLs | 1 in 20,000, a last digit |
| `functions` | first count show | nested built-in calls over a row of every type: values, result types, errors; `CTX=1` puts them in every clause | last digits of `TAN` and its kin, some nullability |
| `value-pairs` | `compare` \| `unify` \| `arith` \| `convert` \| `functions` \| `aggregates` [show] | every type with every other: compared, unified, computed, converted | which error comes first for some pairs |
| `modules` | first seeds show | views over views, functions of each kind and procedures, and queries through them; `WIDE=1`, `ONLY=<n>`, `PRINT=1` | row order without an `ORDER BY` |
| `scripts` | first seeds [only] [seconds] | scripts of transactions, `TRY`, `XACT_ABORT`, loops, procedures and errors, message for message | 0 in 1,000 |
| `scripts-wide` | first seeds [only] [seconds] | the same with cascades, views, sequences, positioned writes and parameters | 13 in 1,200, known or a matter of wording |
| `writes` | `m` \| `d` \| `x` first count [show] | `MERGE` (`m`), `UPDATE` and `DELETE` (`d`), either through views, triggers and CTEs (`x`) | 0 for `m` and `d` |
| `view-writes` | first count | writes through views, CTEs and derived tables joined to others | Msg 8134 |
| `declarations` | first count show | `CREATE` and `ALTER TABLE` declarations: refusals and the catalog; `ROWS=1` writes between them, `CAT=1` reads what tools read | 0 |
| `alterations` | `SEED=`, `SECS=` | column changes, some rolled back, against a model of the table | 0 in 200,000 |
| `mixed-columns` | first count show | rows of every column kind moved by every kind of write | 0 |
| `temporal` | first count show | writes, transactions and `FOR SYSTEM_TIME` reads of a versioned table | 0 |
| `openjson` | first count show | documents, some malformed, under `OPENJSON` and the JSON functions; `NATIVE=1` | which error comes first over a malformed one, an unpadded `nchar` or `binary` column |
| `for-clauses` | first count show | `FOR JSON` and `FOR XML` over three joined tables | the wording of some refusals |
| `client` | `par` \| `get` \| `schema` \| `seq` \| `tvp` \| `bulk` first count show | the ADO.NET classes beside SqlClient's: parameters, getters, schema tables, call sequences, tables as parameters; `WIRE=1` asks SqlClient over the endpoint instead, which `bulk` needs, and `MARS=1` | SqlClient's own faults |
| `access-paths` | [`all`] [`time`] | the 164 everyday queries of `access-paths.sql`, no random ones: pages read and time taken beside real's, for a scan where real seeks | 29, most of them a table read whole where an index of real's covers the query |
| `shrink` | setup-file query-file [seconds] | nothing: it cuts a query down while the two still differ | |

The figures are of December 2026, against 17.0.4065.4 or 17.0.5075.4.

## Writing one

- Keep the tables few and small, a NULL and a tie in each, and the generator free to nest: what it finds comes of a combination, not of size.
- Then ask the same over some hundreds of rows. Strategies change at sixteen rows, at 256 and by the ratio of two tables, and a fault past such a line shows nowhere below it.
- Compare rows as a set unless the statement orders them all: the order of ties is the plan's.
- Send a server nothing it doesn't survive ([the list](../parity/README.md#capturing)), and stay in a database of your own.
