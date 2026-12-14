"""Windows development capacity-only pair. Reserve loopback UDP 17985.
Host scaled time pauses after startup. Guest observes Mirror state without input.
--build takes the folder containing ClawCanopyPrototype.exe. --verify reads a closed run.
"""
import argparse
import hashlib
import json
import math
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time
import uuid

FLAG = "-cs-capacity-pair-check"
ROLES = ("host", "guest")
MASKS = dict(joined=1, large=2, small=1, hook=1, unhook=1, two=5, full=13, pop=5, last=1, empty=0)
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(ok, why):
    if not ok:
        raise ValueError(why)


def file_hashes(root):
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir()
            if p.name != "report.json"}


def verify(root):
    complete = json.loads((root / "report.json").read_bytes())
    token = complete["run"]
    check(uuid.UUID(token).hex == token and uuid.UUID(token).version == 4 and
          root.name == "capacity-pair-" + token, "run folder")
    check(complete["files"] == file_hashes(root), "evidence changed")
    pids = complete["pids"]
    check(set(pids) == set(ROLES) and pids["host"] != pids["guest"] and
          all(type(pid) is int and pid > 0 for pid in pids.values()), "child identities")
    signals = ["run.txt", "verified"]
    for phase in MASKS:
        signals.extend((f"host-{phase}.ready", f"guest-{phase}.ok"))
    for role in ROLES:
        signals.extend((role + ".started", role + ".done"))
        code = complete["exit"][role]
        check(type(code) is int and code == 0, "bad exit " + role)
        log = (root / (role + ".log")).read_text(encoding="utf-8", errors="replace")
        check(log.strip() and not ERROR.search(log), role + " empty log or exception")
    for name in signals:
        check((root / name).read_text(encoding="ascii") == token, "wrong marker " + name)
    check(not any(n == "abort" or n.endswith((".tmp", ".failure")) for n in complete["files"]),
          "incomplete run")

    roster = frozen = None
    for role in ROLES:
        previous_frame = previous_clock = first_remote = last_remote = None
        endpoint = None
        for phase, mask in MASKS.items():
            name = f"{role}-{phase}.json"
            s = json.loads((root / name).read_bytes())
            check((s["run"], s["role"], s["pid"], s["phase"]) == (token, role, pids[role], phase),
                  name + " identity")
            ip, port = s["endpoint"].split(":")
            check(ip == "127.0.0.1" and 0 < int(port) <= 65535 and
                  (int(port) == 17985) == (role == "host") and endpoint in (None, s["endpoint"]),
                  name + " loopback")
            endpoint = s["endpoint"]
            ids, cargo = s["ids"], s["cargo"]
            identity = (s["truck"], ids, cargo)
            check(len(ids) == 4 and len(set([s["truck"], *ids])) == 5 and
                  all(type(v) is int and 0 < v <= 0xffffffff for v in [s["truck"], *ids]) and
                  len(cargo) == len(set(cargo)) == 4 and all(uuid.UUID(x).hex == x for x in cargo) and
                  roster in (None, identity), name + " roster")
            roster = identity
            count = bin(mask).count("1")
            check(s["mask"] == mask and s["count"] == count and s["hook"] == (ids[2] if phase == "hook" else 0)
                  and s["smallFits"] is (mask != 2 and count < 3) and s["largeFits"] is (count == 0),
                  name + " cargo or capacity")
            check(all(math.isfinite(s[key]) for key in ("clock", "scaled", "scale", "remote")) and
                  0 < s["beginFrame"] <= s["frame"] and (previous_frame is None or
                  (previous_frame < s["frame"] and previous_clock < s["clock"])), name + " clock or frame")
            previous_frame, previous_clock = s["frame"], s["clock"]
            if role == "host":
                check(s["frame"] == s["beginFrame"] and s["scale"] == 0 and frozen in (None, s["scaled"]),
                      name + " not one paused frame")
                frozen = s["scaled"]
            else:
                check(s["scale"] > 0 and s["remote"] > 0, name + " remote dispatch")
                if first_remote is None:
                    first_remote = s["remote"]
                last_remote = s["remote"]
        if role == "guest":
            check(last_remote > first_remote, "guest remote timestamp did not advance")
    return f"PASS capacity only, {len(MASKS)} paired phases, guest remote span {last_remote-first_remote:.3f}s"


def launch(build):
    check(sys.platform == "win32", "Windows development build required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    check(exe.is_file() and FLAG.encode("utf-16le") in dll.read_bytes(), "development hook unavailable")
    token = uuid.uuid4().hex
    root = Path(tempfile.gettempdir()) / ("capacity-pair-" + token)
    root.mkdir()
    (root / "run.txt").write_text(token, encoding="ascii")
    print(root, flush=True)
    players = {}

    def start(role):
        players[role] = subprocess.Popen([str(exe), "-csdev", FLAG, "-cs-capacity-run", token,
                                          "-cs-capacity-role", role, "-logFile", str(root / (role + ".log"))],
                                         cwd=build)

    def wait(condition, timeout):
        deadline = time.monotonic() + timeout
        while not condition():
            for role, child in players.items():
                failure = root / (role + ".failure")
                if failure.exists():
                    raise RuntimeError(role + " " + failure.read_text(encoding="utf-8", errors="replace")[:800])
                if child.poll() is not None:
                    check(child.returncode == 0 and (root / (role + ".done")).exists(), role + " early exit")
            check(time.monotonic() < deadline, "capacity pair timeout")
            time.sleep(.1)

    try:
        start("host")
        ready = root / "host-joined.ready"
        wait(ready.is_file, 85)
        check(ready.read_text(encoding="ascii") == token and players["host"].poll() is None, "host not ready")
        start("guest")
        wait(lambda: all(p.poll() is not None for p in players.values()), 145)
        for role, child in players.items():
            check(child.returncode == 0 and (root / (role + ".done")).is_file(), role + " failed, see log")
        report = dict(run=token, files=file_hashes(root), pids={r: p.pid for r, p in players.items()},
                      exit={r: p.returncode for r, p in players.items()})
        path = root / "report.json"
        with path.open("x", encoding="ascii") as stream:
            json.dump(report, stream)
        return verify(root)
    except BaseException:
        # No process enumeration or forced exits. Each player also owns its own real-time deadline.
        if any(p.poll() is None for p in players.values()):
            pending = root / "abort.tmp"
            pending.write_text(token, encoding="ascii")
            pending.rename(root / "abort")
        raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--build", type=Path)
    mode.add_argument("--verify", type=Path)
    args = parser.parse_args()
    try:
        print(launch(args.build) if args.build else verify(args.verify))
    except Exception as error:
        sys.exit("FAIL " + str(error))
