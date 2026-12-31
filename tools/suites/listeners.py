"""What the runners here share: simulators listening on ports of their own, and work dealt out to them longest first."""
import json
import os
import pathlib
import subprocess
import threading
import time

ROOT = pathlib.Path(__file__).resolve().parents[2]
HOST = ROOT / "tools/suites/host/bin/Release/net10.0/SuiteHost.dll"
FIRST_PORT = 14350


def build_host():
    environment = dict(os.environ, MSBUILDDISABLENODEREUSE="1")
    built = subprocess.run(["dotnet", "build", "-c", "Release", "-v", "q", "--nologo", str(ROOT / "tools/suites/host")],
                           capture_output=True, text=True, env=environment)
    if built.returncode != 0:
        raise SystemExit(built.stdout[-2000:])


class Listener:
    """A simulator in a process of its own; --login makes suite / suite its only login besides sa's."""

    def __init__(self, port, log, login=False):
        self.port = port
        environment = dict(os.environ)
        environment.setdefault("DOTNET_GCHeapHardLimit", "0x80000000")
        with open(log, "w") as said:
            self.process = subprocess.Popen(["dotnet", str(HOST), str(port)] + (["--login"] if login else []),
                                            stdout=said, stderr=subprocess.STDOUT, env=environment)
        for _ in range(120):
            time.sleep(0.25)
            if "Listening" in pathlib.Path(log).read_text():
                return
            if self.process.poll() is not None:
                break
        self.stop()
        raise RuntimeError(f"no listener on port {port}: {pathlib.Path(log).read_text()[-300:]}")

    def stop(self):
        self.process.terminate()
        self.process.wait(20)


def deal(work, lanes, timings, run, login=False, logs="."):
    """Gives every item of work to run(item, port), each on a simulator started for it, the longest of the last run first.

    timings is the file that remembers how long each took. An item whose run raises is reported at the end.
    """
    timings = pathlib.Path(timings)
    took = json.loads(timings.read_text()) if timings.exists() else {}
    queue = sorted(work, key=lambda item: -took.get(item, 60.0))
    gate = threading.Lock()
    troubles = []

    def lane(number):
        while True:
            with gate:
                if not queue or troubles:
                    return
                item = queue.pop(0)
            began = time.time()
            try:
                listener = Listener(FIRST_PORT + number, f"{logs}/listener-{number}.log", login)
                try:
                    run(item, listener.port)
                finally:
                    listener.stop()
            except Exception as trouble:
                troubles.append(f"{item}: {trouble}")
            with gate:
                took[item] = round(time.time() - began, 1)

    threads = [threading.Thread(target=lane, args=(number,)) for number in range(lanes)]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()
    timings.write_text(json.dumps(took, indent=1, sort_keys=True))
    if troubles:
        raise SystemExit("\n".join(troubles))


def settle(failed, known, accept):
    """Compares the tests that failed with those a file lists as failing; returns the exit status."""
    known = pathlib.Path(known)
    expected = {line for line in known.read_text().splitlines() if line and not line.startswith("#")} if known.exists() else set()
    if accept:
        head = [line for line in known.read_text().splitlines() if line.startswith("#")] if known.exists() else []
        known.write_text("\n".join(head + sorted(failed)) + "\n")
        print(f"{known.name}: {len(failed)} written")
        return 0
    for name in sorted(failed - expected):
        print(f"FAILS   {name}")
    for name in sorted(expected - failed):
        print(f"PASSES  {name}")
    print(f"{len(failed)} failed, {len(failed - expected)} of them unexpected; {len(expected - failed)} pass that failed before")
    return 1 if failed != expected else 0
