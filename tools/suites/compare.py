#!/usr/bin/env python3
"""compare.py <a.trx> <b.trx>: the tests two runs of a suite ended differently for, one on a real server and one on the simulator, with what each said.

A result file may come from a suite this repository has nothing to do with: run it with python3 -I.
"""
import collections
import sys
import xml.etree.ElementTree as tree

NAMES = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def results(path):
    found = {}
    for test in tree.parse(path).getroot().iterfind(".//t:UnitTestResult", NAMES):
        message = test.find(".//t:Message", NAMES)
        found[test.get("testName")] = (test.get("outcome"), (message.text or "") if message is not None else "")
    return found


a, b = results(sys.argv[1]), results(sys.argv[2])
for path, run in zip(sys.argv[1:], (a, b)):
    print(path, dict(collections.Counter(outcome for outcome, _ in run.values())))
absent = ("absent", "")
differing = 0
for name in sorted(a.keys() | b.keys()):
    x, y = a.get(name, absent), b.get(name, absent)
    if x[0] != y[0]:
        differing += 1
        print(f"{name}: {x[0]}, {y[0]}\n    {x[1][:300]!r}\n    {y[1][:300]!r}")
print(differing, "end differently")
sys.exit(1 if differing else 0)
