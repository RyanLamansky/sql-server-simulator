# The full gate

What a commit passes before it is pushed: both configurations' builds and test suites, what a real SQL Server answered to some 42,000 batches, four million sentences and the sqllogictest records, a long run of the race tests, and the concurrency runner.

```
bash tools/gate/gate.sh                       # the checkout as it stands, uncommitted and untracked files included
bash tools/gate/gate.sh <commit>
bash tools/gate/gate.sh --only races,stress   # some of the parts
```

It builds and runs in worktrees of its own under `$TMPDIR`, removed at the end, so nothing left from earlier builds takes part and the checkout can be edited meanwhile.
The logs are in the checkout's `TestResults/gate/<time>/`, which git ignores; `gate.log` there is what was printed.

The last line says how it ended, then how long it took and where the logs are:

| Last line | Exit status | Meaning |
| --- | --- | --- |
| `GATE COMPLETE: <commit>` | 0 | Every part ran and passed. |
| `GATE PARTS PASSED: <parts>` | 0 | The parts `--only` named ran and passed. |
| `GATE PASSED BUT FOR <parts>, skipped` | 2 | Nothing failed, but the replay's data isn't there. To leave the replay out on purpose, name the other parts with `--only`. |
| `GATE FAILED: <parts>` | 1 | These failed. After a failed build nothing else runs. |

## The parts

| Part | What runs | What only it catches |
| --- | --- | --- |
| the builds | The solution, in each configuration the other parts need | Analyzer and style violations, and in Release trim warnings. |
| `debug` | Every test project | What `#if DEBUG` checks at run time, and the race tests over the seeds they always take. |
| `release` | Every test project | The code the package ships. |
| `transcripts` | The [parity](../parity/README.md) scripts, against real's captured answers, and each of their reads again on its connection | A changed answer, type or message number in the features one at a time, where a test pins what its author thought of, and a plan kept that answers for another moment or setting. |
| `grammar` | Every sentence of the parity vocabularies, accepted or refused as real did | A form the parser stopped taking, or began to. |
| `replay` | The [sqllogictest](../sqllogictest/README.md) `random/` and `evidence/` slices, against real's captured answers | A wrong answer or refusal in a shape no test has: `NULLIF` broken on purpose for one value passed every test and failed 315 records (2026-12-28). |
| `races` | Each test of [`RaceTests`](../../tests/SqlServerSimulator.Tests.Internal/RaceTests.cs) over hundreds or thousands of seeds, different ones each time | A rare interleaving that goes wrong, with the seed that finds it again. |
| `scenarios` | The [concurrency runner](../concurrency/README.md)'s scripted sessions, against real's captured answers | Who waits for whom, and what a read returns meanwhile, differing from real. |
| `stress` | The same runner's random sessions for 30 seconds | What takes threads that really run at once, where `races` runs one at a time: a hang, a row missed. |

CI runs the builds and the test projects in both configurations on every push, on four cores; the other parts run nowhere else.

## What a machine needs

- Linux or WSL, with bash 4.4, git, coreutils and procps (`pgrep`).
- The .NET 10 SDK, and nuget.org or a filled package cache.
- 8 GB of memory, more beside many cores (below), and 1.5 GB of disk under `$TMPDIR`.
- For `replay`, the `test/` and `refs/` directories of a [sqllogictest data directory](../sqllogictest/README.md#setting-up-on-a-new-machine), in `$SLT_DATA` or the checkout's `.vs/sqllogictest`.
  Capturing the references takes a SQL Server 2025 once; from then on both directories can be copied to any machine.
  Without them everything else runs, and the last line says what didn't.

What the parts take beside one another, the `release` part being 1, the packages already in their cache (2026-12-31, but for the row of 4 cores, of 2026-12-28):

| Machine | Builds | `debug` | `release` | `transcripts` | `grammar` | `replay` | `races` | `scenarios` | All | Memory it took at most |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| A desktop of 10 cores, 20 threads | 1.4 | 2.2 | 1 | 0.2 | 0.9 | 0.6 | 2.6 | 1.9 | 11 | 6.3 GB |
| The same, held to 4 cores and 8 GB | 1.8 | 2.4 | 1 | | | 1 | 5.4 | 0.9 | | 4.1 GB |

`grammar`, `replay` and `races` use every core there is.
`scenarios` mostly waits, and `stress` runs for the 30 seconds it is given, so those take about as long anywhere.

## Reading a failure

The first lines of each failure are printed where it happens; the whole of it is in the part's own log.

- **A test**: `<configuration>-<project>.log`.
  Run it alone from a built checkout with `dotnet test tests/<project>/bin/<configuration>/net10.0/<project>.dll --filter "FullyQualifiedName~<test>"`.
- **A race**: the line starts with its seed, which gives the same order, and so the same failure, every time in a Debug build:

  ```
  RACE_SEED=1234 dotnet test tests/SqlServerSimulator.Tests.Internal/bin/Debug/net10.0/SqlServerSimulator.Tests.Internal.dll --filter "FullyQualifiedName~RaceTests.Increments_AllLand"
  ```

- **`replay`**: each line of `replay-<slice>/findings.jsonl` is one record, with its [class](../sqllogictest/README.md#outcome-classes), script, line, SQL and both answers.
  They stop at six for a script and class; `summary.txt` beside them has the counts.
- **`scenarios`**: `scenarios.log` shows the two transcripts line by line, and the runner's `--only` plays one again.
- **`stress`**: `stress.log` names the rule and the statement.
  The seed doesn't fix how the sessions interleave, so [narrow it down](../concurrency/README.md#stress-seconds-seed-random-checked-against-rules) instead.

`GATE_SEED=<seed>`, from the first line of the output, runs the same races and the same stress statements again, and `--keep` leaves the built worktrees to run things in.

## What it leaves out

- **Asking a real SQL Server anything**: the gate shows that the simulator still agrees with what real answered when it was captured, not that the capture was right or that real hasn't moved.
  Those are sqllogictest's differential mode and the scenarios' `--capture`.
- **The `index/` slice of sqllogictest**, which costs more than the two slices here: [when to run it](../sqllogictest/README.md#setting-up-on-a-new-machine).
- **Other projects' suites**, which aren't in the repository: [what they are, and which to run when](../suites/README.md).
  EF Core's own belongs before every push that changes the planner, subqueries or how names bind; the `debug` and `release` parts run this repository's `Tests.EFCore`, a few hundred tests, where EF Core has 51,000.
- **New questions**: [the fuzzers](../fuzz/README.md) ask a real server and the simulator what no captured answer holds.

## Everything else a release passes

On a machine with a SQL Server 2025, or beside one:

1. The gate, on the commit.
2. [EF Core's and Django's suites](../suites/README.md), and those of the others that lean on what changed.
3. [The SMO sweep](../smo-sweep/README.md), after a change to the catalog.
4. [The fuzzers](../fuzz/README.md), each from a seed never used, some twenty thousand questions of the quick ones.
5. A long run of the race tests: `RACE_RUNS=3000` over the Debug build of `SqlServerSimulator.Tests.Internal`, three to four times what the gate's `races` takes.
6. The captures taken anew where the server has a newer build than theirs: [parity](../parity/README.md#capturing), [the scenarios](../concurrency/README.md), [sqllogictest](../sqllogictest/README.md).

## Running a part by hand

The script sees to these itself:

- `RaceTests` is compiled in Debug only; a Release run of it finds no test and still exits 0.
- `replay.sh` exits 0 with findings too, and when its rebuild fails it leaves an earlier run's `findings.jsonl` where a clean one would be.
- Some tests of `SqlServerSimulator.Tests` have time limits, which they can miss with every other suite running at once.
- A build beside another long-lived `dotnet` process wants `MSBUILDDISABLENODEREUSE=1` ([why](../../AGENTS.md#build--test)).
- A checkout may hold the scripts without their execute bit, so call them through `bash`.
- Stop a run by its process id or Ctrl-C, which ends what it started, never by `pkill -f`: the pattern matches the shell that asks, and any other run.
