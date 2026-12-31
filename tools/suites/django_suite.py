#!/usr/bin/env python3
"""Django's own test suite over simulators, several at a time, and what fails compared with django.known.

django_suite.py <Django checkout> --python <a virtual environment's python> [--lanes 4] [--apps <app>[,<app>...]] [--out <directory>] [--accept]
django_suite.py <Django checkout> --python <...> --server <host,port> --user <login> --password-from <environment variable>     over a real server, one app at a time

The suite: git clone --depth 1 --branch 5.1.15 https://github.com/django/django
The environment: pip install django==5.1.15 mssql-django==1.7.4 pyodbc==5.3.0 and what tests/requirements/py3.txt names, with Microsoft's ODBC Driver 18.

--out holds a log for each app, and failing-sql.txt every statement that was refused with its error.
A run over a real server makes and drops the databases test_shakedown and test_shakedown_other there; never run two against one server.
"""
import argparse
import os
import pathlib
import re
import subprocess
import sys

import listeners

HERE = pathlib.Path(__file__).resolve().parent
# GIS's and PostgreSQL's have no SQL Server backend, the next two declare a foreign key onto a nullable unique column, which SQL Server refuses,
# and the last holds tests written to fail, for the runner's own.
LEFT_OUT = {"gis_tests", "postgres_tests", "many_to_one_null", "m2m_through_regress", "test_runner_apps"}

options = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
options.add_argument("checkout", type=pathlib.Path)
options.add_argument("--python", required=True)
options.add_argument("--lanes", type=int, default=max(1, min(8, (os.cpu_count() or 2) // 2)))
options.add_argument("--apps", default="")
options.add_argument("--out", type=pathlib.Path, default=pathlib.Path("TestResults/django"))
options.add_argument("--accept", action="store_true", help="write django.known anew from this run")
options.add_argument("--server")
options.add_argument("--user", default="sa")
options.add_argument("--password-from", default="SA_PASSWORD")
options = options.parse_args()
if options.accept and (options.apps or options.server):
    sys.exit("--accept writes the whole of django.known, so it takes a run of every app over the simulator.")
if options.server and options.password_from not in os.environ:
    sys.exit(f"Set {options.password_from} to the password of {options.user}.")
if not (options.checkout / "tests/runtests.py").exists():
    sys.exit(f"{options.checkout} isn't a checkout of Django.")

tests = options.checkout.resolve() / "tests"
out = options.out.resolve()
out.mkdir(parents=True, exist_ok=True)
for old in [*out.glob("*.log"), *out.glob("*.sql")]:
    old.unlink()
apps = [app for app in options.apps.split(",") if app] or sorted(
    path.name for path in tests.iterdir() if (path / "__init__.py").exists() and path.name not in LEFT_OUT and any(path.rglob("test*.py")))


def run(app, server, user, password):
    environment = dict(os.environ, PYTHONPATH=str(HERE / "django_settings"), SUITE_SERVER=server, SUITE_USER=user, SUITE_PASSWORD=password,
                       SUITE_REFUSED=str(out / f"{app}.sql"))
    with open(out / f"{app}.log", "w") as log:
        try:
            subprocess.run([options.python, "-u", "runtests.py", app, "--settings=suite_settings", "-v2", "--parallel=1", "--noinput"],
                           cwd=tests, env=environment, stdout=log, stderr=subprocess.STDOUT, timeout=1800)
        except subprocess.TimeoutExpired:
            log.write("\nTIMED OUT\n")


if options.server:
    for app in apps:
        run(app, options.server, options.user, os.environ[options.password_from])
else:
    listeners.build_host()
    listeners.deal(apps, options.lanes, out / "timings.json", lambda app, port: run(app, f"127.0.0.1,{port}", "suite", "suite"), login=True, logs=out)

ran, failed, unfinished = 0, set(), []
for app in apps:
    text = (out / f"{app}.log").read_text(errors="replace")
    if count := re.search(r"^Ran (\d+) tests?\b", text, re.M):
        ran += int(count[1])
    elif "No tests found" not in text:
        unfinished.append(app)
    failed |= {name.split("(")[1].split(")")[0] for name in re.findall(r"^(?:FAIL|ERROR): (.*\(.*\).*)$", text, re.M)}
(out / "failing-sql.txt").write_text("".join((out / f"{app}.sql").read_text() for app in apps if (out / f"{app}.sql").exists()))
print(f"{ran} tests of {len(apps)} apps")
if unfinished:
    print("no end to: " + ", ".join(unfinished))
known = HERE / "django.known"
if options.server or options.apps:
    print("\n".join(sorted(failed)) or "none failed")
    sys.exit(1 if failed or unfinished else 0)
if unfinished:
    sys.exit(1)
sys.exit(listeners.settle(failed, known, options.accept))
