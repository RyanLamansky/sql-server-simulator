#!/usr/bin/env python3
"""EF Core's own SQL Server suite over simulators, several at a time, and what fails compared with efcore.known.

efcore.py <EF Core checkout, its suite built> [--lanes 8] [--batches 12] [--out <directory>] [--only <text in a class's name>] [--accept]

The suite: git clone --depth 1 --branch v10.0.2 https://github.com/dotnet/efcore
           dotnet build test/EFCore.SqlServer.FunctionalTests -c Release        (in it)

Each batch is a run of whole classes against a simulator of its own. The results are left in --out, one .trx a batch.
"""
import argparse
import collections
import os
import pathlib
import re
import subprocess
import sys
import xml.etree.ElementTree as tree

import listeners

HERE = pathlib.Path(__file__).resolve().parent
NAMES = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}

options = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
options.add_argument("checkout", type=pathlib.Path)
options.add_argument("--lanes", type=int, default=max(1, min(8, (os.cpu_count() or 2) // 2)))
options.add_argument("--batches", type=int, default=12)
options.add_argument("--out", type=pathlib.Path, default=pathlib.Path("TestResults/efcore"))
options.add_argument("--only", default="")
options.add_argument("--accept", action="store_true", help="write efcore.known anew from this run")
options = options.parse_args()
if options.accept and options.only:
    sys.exit("--accept writes the whole of efcore.known, so it takes a run of the whole suite.")

found = list(options.checkout.resolve().glob("artifacts/bin/EFCore.SqlServer.FunctionalTests/Release/*/Microsoft.EntityFrameworkCore.SqlServer.FunctionalTests.dll"))
if not found:
    sys.exit("No built suite in that checkout: dotnet build test/EFCore.SqlServer.FunctionalTests -c Release")
suite = found[0]
out = options.out.resolve()
out.mkdir(parents=True, exist_ok=True)
for old in out.glob("*.trx"):
    old.unlink()

# A class is the unit: its tests share a database, and a filter names it.
listed = out / "tests.txt"
if not listed.exists() or listed.stat().st_mtime < suite.stat().st_mtime:
    listing = subprocess.run(["dotnet", "test", str(suite), "--list-tests"], capture_output=True, text=True,
                             env=dict(os.environ, Test__SqlServer__DefaultConnection="Data Source=localhost,1;User ID=sa;Password=none;Connect Timeout=1"))
    names = [line.strip() for line in listing.stdout.splitlines() if line.startswith("    ")]
    if len(names) < 1000:
        sys.exit(f"The suite lists {len(names)} tests: {listing.stdout[-500:]}")
    listed.write_text("\n".join(names))
classes = collections.Counter()
for name in listed.read_text().splitlines():
    classes[re.split(r"[(<]", name, maxsplit=1)[0].rpartition(".")[0]] += 1
classes = {name: count for name, count in classes.items() if options.only in name}
if not classes:
    sys.exit("No class has that in its name.")
packs = [[0, []] for _ in range(min(options.batches, len(classes)))]
for name, count in sorted(classes.items(), key=lambda item: (-item[1], item[0])):
    lightest = min(packs, key=lambda pack: pack[0])
    lightest[0] += count
    lightest[1].append(name)
batches = {f"{number:02}": names for number, (_, names) in enumerate(packs)}

listeners.build_host()


def run(batch, port):
    # localhost, not an address: some tests read the server's name out of their connection string.
    environment = dict(os.environ, Test__SqlServer__DefaultConnection=f"Data Source=localhost,{port};Database=master;User ID=sa;Password=any;"
                       "TrustServerCertificate=True;Connect Timeout=60;ConnectRetryCount=0")
    with open(out / f"{batch}.log", "w") as log:
        subprocess.run(["dotnet", "test", str(suite), "--filter", "|".join(f"FullyQualifiedName~{name}." for name in batches[batch]),
                        "--logger", f"trx;LogFileName={out / batch}.trx", "--blame-hang-timeout", "5m", "--blame-hang-dump-type", "none"],
                       cwd=suite.parent, stdout=log, stderr=subprocess.STDOUT, env=environment)


listeners.deal(batches, options.lanes, out / ("timings.json" if not options.only else "timings-only.json"), run, logs=out)

outcomes = collections.Counter()
failed = set()
broken = []
for batch, names in batches.items():
    results = out / f"{batch}.trx"
    if not results.exists():
        broken.append(f"Batch {batch} left no results: {out / batch}.log")
        continue
    root = tree.parse(results).getroot()
    # A test host that dies leaves the results it had, in a file that says so or, by class, doesn't.
    if (ended := root.find("t:ResultSummary", NAMES).get("outcome")) not in ("Completed", "Failed"):
        broken.append(f"Batch {batch} ended {ended}: {out / batch}.log")
    elif "aborted" in (out / f"{batch}.log").read_text(errors="replace").lower():
        broken.append(f"Batch {batch} was cut short: {out / batch}.log")
    ran = collections.Counter()
    for test in root.iterfind(".//t:UnitTestResult", NAMES):
        outcomes[test.get("outcome")] += 1
        ran[test.get("testName").split("(")[0].rpartition(".")[0]] += 1
        if test.get("outcome") == "Failed":
            failed.add(test.get("testName"))
    # A class skipped whole, such as Azure's, leaves no result either, but those are few.
    unrun = [name for name in names if not ran[name]]
    if 20 * sum(classes[name] for name in unrun) > sum(classes[name] for name in names):
        broken.append(f"Batch {batch} ran nothing of {', '.join(unrun)}: {out / batch}.log")
print(", ".join(f"{count} {outcome}" for outcome, count in outcomes.most_common()))
if broken:
    sys.exit("\n".join(broken))
known = HERE / "efcore.known"
if options.only:
    print("\n".join(sorted(failed)) or "none failed")
    sys.exit(1 if failed else 0)
sys.exit(listeners.settle(failed, known, options.accept))
