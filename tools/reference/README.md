# Following SQL Server's builds

The simulator answers as the newest cumulative update of SQL Server 2025 does, which [`ReferenceBuild`](../../src/SqlServerSimulator/ReferenceBuild.cs) names.
A build brings fixes, now and then a changed answer, and new rows in the server's catalogs of itself.
`build-diff.cs` compares those with a real server's, a row at a time:

```
export SLT_SERVER='Server=localhost;User ID=sa;Password=…;TrustServerCertificate=true'
dotnet run -c Release tools/reference/build-diff.cs                          # every catalog
dotnet run -c Release tools/reference/build-diff.cs -- views waits --show 40
dotnet run -c Release tools/reference/build-diff.cs -- --zones 1980 2072     # hour by hour, so some ninety times as long
dotnet run -c Release tools/reference/build-diff.cs -- --write-events
```

It works in a database `zz_fuzz_build_diff`, as [the fuzzers](../fuzz/README.md) do in theirs.
On 2026-12-31, against 17.0.5075.4, what differed was `messages` (`sys.messages` is empty here), `counters` (those of In-Memory OLTP, availability groups and the like), and the `views` and `procedures` not built.

## Moving to a new build

1. Keep the old server's answers at hand: the captures in [`tools/parity`](../parity/README.md), [`tools/concurrency`](../concurrency/README.md) and [`tools/sqllogictest`](../sqllogictest/README.md) are the old build's.
2. Upgrade the reference server. It converts its databases, so there is no way back but a copy made before.
3. Set `ReferenceBuild`, and the literals its summary says the tests pin.
4. Run `build-diff.cs`, with `--zones`, and bring over what is new:
   - `configurations`, `waits`, `counters`, `trace-*`, `audit-*` and `permissions` live in tables and `.tsv` files under `src/SqlServerSimulator`; look for a row's name.
   - The Extended Events catalog is written by `--write-events`.
   - A zone that differs is a line of [`WindowsTimeZones.tsv`](../../src/SqlServerSimulator/WindowsTimeZones.tsv), whose rules start at a year.
   - Collation weights have [a tool of their own](../collation-weights/README.md), and haven't moved in any update seen.
5. Capture `tools/parity` anew and read what `git diff` says: each changed answer is Microsoft's change.
   Match it, a mended bug above all, and take its mention out of the docs.
   From 17.0.4065.4 to 17.0.5075.4 only the `REGEXP_*` functions had changed among 21,000 batches.
6. Date what the docs say of real where it was asked again.
