# Performance

Whether a change made the simulator faster or slower: two builds of it run the same queries in turn, those EF Core sends most, and a line for each says how their time and allocation compare.

```
dotnet build -c Release
dotnet run -c Release --project tools/perf -- <the build before>/SqlServerSimulator.dll src/SqlServerSimulator/bin/Release/net10.0/SqlServerSimulator.dll
dotnet run -c Release --project tools/perf -- <one dll>                 # its own figures alone
dotnet run -c Release --project tools/perf -- <a> <b> --only '^(any|join)$' --workers 1,4,16 --seconds 2 --rounds 5
dotnet run -c Release --project tools/perf -- --list                    # what is timed
```

The build before is another worktree's, or a published one's: `lib/net10.0/SqlServerSimulator.dll` in the package from nuget.org.
Each build is loaded by its path in processes of its own, and the data is generated, the same every time, so nothing else is needed.

```
             workers      A µs      B µs    B/A     A KB     B KB    B/A   per statement of each worker
any                1      30.8       8.5   0.28     39.6     22.6   0.57
join               1      10.7      13.7   1.28     19.2     23.7   1.23
```

- **Read the ratios**, never one machine's microseconds against another's.
  The builds take turns and the best round of each counts, so that what else the machine is doing falls on both; run a build against itself to see how far apart two equal ones come out, a tenth being common on a busy machine.
- **The allocation hardly varies**, so a change of a few hundredths there is real, and it is often what the time follows.
- **More workers than one** show what sessions wait for each other over: where the ratio is worse at eight than at one, something is shared that wasn't.
- **A published version is worth comparing with before a release**: the correctness work since 2.2.0 had made everyday queries a fifth to a half slower without anybody seeing it, each change having been measured against the one before (2026-12-31).

Against SQL Server itself, [`tools/fuzz/access-paths.cs`](../fuzz/README.md) compares the pages and the time of everyday queries.

## Where the time goes

`perf record -g` with `DOTNET_PerfMapEnabled=1` where the machine allows it.
A container often doesn't, this repository's among them, and `dotnet-trace`'s own CPU samples are no profile: they say where a thread next stopped for the garbage collector, which is mostly in copying.
[`sampler/`](sampler/sampler.c) stops the process's main thread instead, on which the runner's first worker works:

```
gcc -O2 -o /tmp/sampler tools/perf/sampler/sampler.c
DOTNET_PerfMapEnabled=1 /tmp/sampler /tmp/a 5 8 500 -- tools/perf/bin/Release/net10.0/PerfRunner --child <a.dll> join 1 12
DOTNET_PerfMapEnabled=1 /tmp/sampler /tmp/b 5 8 500 -- tools/perf/bin/Release/net10.0/PerfRunner --child <b.dll> join 1 12
python3 tools/perf/sampler/resolve.py /tmp/b --under NarrowJoinSources
python3 tools/perf/sampler/resolve.py /tmp/a /tmp/b --micros 10.7 13.7
```

`--child <dll> <cases> <workers> <seconds>` is how the runner calls itself, a line of `case, workers, µs, KB` for each; the sampling begins past the warm-up, a second for each case, and ends before the process does.
The last command lists what each method gained from one build to the other, which is what says where a slower case became so.
It samples x64 Linux alone.

## Where the memory goes

```
dotnet tool install -g dotnet-trace
dotnet-trace collect --profile gc-verbose -o /tmp/a.nettrace -- tools/perf/bin/Release/net10.0/PerfRunner --child <a.dll> any 1 5
dotnet run tools/perf/traces.cs -- /tmp/a.nettrace --under Program.Run --top 40
dotnet run tools/perf/traces.cs -- /tmp/a.nettrace --stack 'String @ SimulatedDbCommand' --depth 12
```

It prints the types allocated and the simulator's method each was allocated in, by bytes; `--stack` the whole way to one of them.
A closure (`<>c__DisplayClass`) at the head of a method called for every row is the commonest find: C# makes it where the method begins, whichever branch the lambda is in, so the lambda goes to a method of its own.
With `--providers Microsoft-Windows-DotNETRuntime:0x4000:4` in the profile's place, the same command prints who waited for which lock and for how long.
