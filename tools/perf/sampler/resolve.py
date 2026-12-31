#!/usr/bin/env python3
"""Names what sampler.c sampled: how much of the time each method had to itself,
and how much with what it called.

  resolve.py <out> [--top 40] [--under <text>] [--callers <text>]
  resolve.py <out> <another> --micros <a> <b>    what each method gained, in microseconds

With --under, of the samples passing through a method of that name alone; with
--callers, who called it. With two, each run's microseconds a statement, as the
runner printed them, turn their shares into time.
"""
import argparse, bisect, collections, os, re


class Names:
    def __init__(self, path):
        self.compiled, self.modules, self.known = [], [], {}
        for line in open(path + ".map", errors="replace"):
            start, size, name = line.rstrip("\n").split(" ", 2)
            self.compiled.append((int(start, 16), int(size, 16), self.shorten(name)))
        self.compiled.sort()
        self.starts = [start for start, _, _ in self.compiled]
        for line in open(path + ".maps"):
            part = line.split()
            if len(part) >= 6 and "x" in part[1]:
                low, high = (int(end, 16) for end in part[0].split("-"))
                self.modules.append((low, high, os.path.basename(part[5])))

    @staticmethod
    def shorten(name):
        # Without its tier, arguments, namespace and the compiler's numbers,
        # which differ between two builds.
        name = re.sub(r"\[[^\]]*(?:Tier|Optimized|Jitted|PreJIT)[^\]]*\]", "", name)
        name = re.sub(r"\(.*", "", name).replace("SqlServerSimulator.", "").strip()
        name = (re.search(r"(\S+::\S+)$", name) or [None, name])[1]
        return re.sub(r"(?<=d__|__\w)\d+(_\d+)*|(?<=DisplayClass)\d+_\d+|\|\d+_\d+", "", name)

    def __call__(self, address):
        if address not in self.known:
            at = bisect.bisect_right(self.starts, address) - 1
            within = at >= 0 and address < self.compiled[at][0] + self.compiled[at][1]
            self.known[address] = self.compiled[at][2] if within else next((module for low, high, module in self.modules if low <= address < high), "?")
        return self.known[address]


def read(path, under=None, callers=None):
    name, alone, inside, above, total = Names(path), collections.Counter(), collections.Counter(), collections.Counter(), 0
    for line in open(path):
        frames = [name(int(address, 16)) for address in line.split()]
        if not frames or under and not any(under in frame for frame in frames):
            continue
        total += 1
        alone[frames[0]] += 1
        inside.update(set(frames))
        for at, frame in enumerate(frames[:-1]):
            if callers and callers in frame:
                above[frames[at + 1]] += 1
                break
    share = lambda counted: {key: count / max(total, 1) for key, count in counted.items()}
    return total, share(alone), share(inside), share(above)


arguments = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
arguments.add_argument("samples", nargs="+")
arguments.add_argument("--top", type=int, default=40)
arguments.add_argument("--under")
arguments.add_argument("--callers")
arguments.add_argument("--micros", type=float, nargs=2)
given = arguments.parse_args()

if len(given.samples) == 2:
    if not given.micros:
        arguments.error("two runs are compared by --micros <a> <b>")
    runs = [read(path, given.under) for path in given.samples]
    for title, part in (("with what it calls", 2), ("by itself", 1)):
        a, b = ({key: share * micros for key, share in run[part].items()} for run, micros in zip(runs, given.micros))
        print(f"\nmicroseconds a method gained, {title}")
        for key in sorted(a.keys() | b.keys(), key=lambda key: a.get(key, 0) - b.get(key, 0))[: given.top]:
            print(f"{b.get(key, 0) - a.get(key, 0):8.2f}   {a.get(key, 0):7.2f} to {b.get(key, 0):7.2f}   {key}")
else:
    total, alone, inside, above = read(given.samples[0], given.under, given.callers)
    print(f"{total} samples")
    for title, shares in (("by itself", alone), ("with what it calls", inside), (f"callers of {given.callers}", above)):
        if shares:
            print(f"\n{title}")
            for key, share in sorted(shares.items(), key=lambda pair: -pair[1])[: given.top]:
                print(f"{share:7.1%}  {key}")
