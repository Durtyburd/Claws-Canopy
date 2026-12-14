"""Two Windows development players, one parked truck on IPv4 loopback on UDP 17985.
Use --build <preview folder> or --verify <closed driver-pair-UUID folder>.
No user slot selection, host replacement or physical key injection.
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

ROLES = ("host", "guest")
PHASES = ("park", "cab1", "denied1", "foot", "walk", "cab2", "denied2", "steering")
BARRIERS = ("aboard", "deployed", *PHASES, "block1", "clear", "block2", "clean", "done")
SIGNALS = ("run.txt", "listening", "notice1", "notice2", "neutral", "steering", "leave")
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def hashes(root):
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir() if p.name != "report.json"}


def number(x):
    return type(x) in (int, float) and math.isfinite(x)


def point(v):
    xyz = tuple(v[k] for k in "xyz")
    check(all(number(n) for n in xyz), "invalid pose")
    return xyz


def validate(peer, token, role, pid):
    host = role == "host"
    check(peer["run"] == token and peer["role"] == role and peer["pid"] == pid and
          peer["complete"] is True and peer["slotless"] is True and peer["cleaned"] is True and
          peer["error"] == "" and re.fullmatch(r"crew-save-[a-f0-9]{32}", peer["scope"]), "run or cleanup")
    match = re.fullmatch(r"127\.0\.0\.1:([1-9][0-9]{0,4})", peer["endpoint"])
    check(match and int(match[1]) <= 65535 and (int(match[1]) == 17985) == host, "loopback endpoint")
    ids = tuple(peer[k] for k in ("host", "guest", "truck"))
    check(len(set(ids)) == 3 and all(type(n) is int and 0 < n <= 0xffffffff for n in ids) and
          type(peer["day"]) is int and peer["day"] > 0, "identity or day")
    check(all(type(peer[k]) is int for k in ("forward", "neutral", "steering", "denials")) and
          peer["neutral"] == int(host) and peer["denials"] == (0 if host else 2) and
          all(peer[k] > 0 if host else peer[k] == 0 for k in ("steering", "forward")), "traffic")
    check(peer["oldViewGone"] is (not host) and type(peer["finalListeners"]) is int and
          (peer["finalListeners"] == 1 if host else peer["finalListeners"] in (0, 1)), "listener cleanup")
    if host:
        check(peer["finalBrake"] is True and all(number(peer[k]) and peer[k] == 0 for k in
              ("finalSteer", "finalThrottle", "finalWheel")), "control cleanup")
    foot = peer["footFov"]
    check(number(foot) and 0 < foot < 180, "foot FOV")
    exit_at = point(peer["exit"])
    rows = peer["samples"]
    check([r["phase"] for r in rows] == list(PHASES), "phase order")
    samples = dict(zip(PHASES, rows))
    frame = clock = -1
    for phase, row in samples.items():
        cab = phase not in ("park", "foot", "walk")
        notice = not host and phase in ("denied1", "denied2", "steering")
        count = 0 if host or phase in ("park", "cab1") else 2 if phase in ("denied2", "steering") else 1
        check(type(row["frame"]) is int and row["frame"] > frame and number(row["time"]) and
              row["time"] > clock, "sample order")
        frame, clock = row["frame"], row["time"]
        check(type(row["vehicle"]) is int and row["vehicle"] == (ids[2] if cab else 0) and
              row["driven"] is cab and row["controller"] is (host and not cab), "seat " + phase)
        check(type(row["denials"]) is int and row["denials"] == count and row["notice"] is notice and
              number(row["expiry"]) and (row["expiry"] > clock if notice else row["expiry"] == 0),
              "owner denial " + phase)
        check(type(row["listeners"]) is int and row["listeners"] == 1 and number(row["viewError"]) and
              0 <= row["viewError"] < .02 and number(row["fov"]) and
              abs(row["fov"] - (70 if cab and not host else foot)) < .01, "local view " + phase)
        feet, truck = point(row["feet"]), point(row["truck"])
        check(abs(truck[1] - 150) < 3, "truck off deck")
        if not cab:
            check(abs(feet[1] - 150) < .25, "crew off deck")
        if phase == "foot":
            check(math.dist(exit_at, feet) < .3 and (host or clock < samples["denied1"]["expiry"]),
                  "foot exit or notice timeout")
        if phase == "walk":
            check(feet[2] <= exit_at[2] - 1 and feet[2] < samples["foot"]["feet"]["z"], "walk")
        if host and phase == "steering":
            check(row["steer"] == .625 and row["throttle"] == .375 and row["brake"] is True,
                  "marked driver input")
    return ids, peer["day"]


def verify(root):
    meta = json.loads((root / "report.json").read_bytes())
    token = meta["run"]
    check(uuid.UUID(token).hex == token and uuid.UUID(token).version == 4 and
          root.name == "driver-pair-" + token, "wrong folder")
    expected = set(SIGNALS)
    for role in ROLES:
        expected.update(role + "." + key for key in (*BARRIERS, "log", "json"))
    check(set(meta["files"]) == expected and meta["files"] == hashes(root), "changed or incomplete evidence")
    check(meta["pids"]["host"] != meta["pids"]["guest"], "duplicate pid")
    refs, scopes = [], set()
    for role in ROLES:
        log = (root / (role + ".log")).read_text(encoding="utf-8", errors="replace")
        check(log.strip() and not ERROR.search(log) and meta["exit"][role] == 0 and
              meta["pids"][role] > 0, "unclean " + role)
        peer = json.loads((root / (role + ".json")).read_bytes())
        refs.append(validate(peer, token, role, meta["pids"][role]))
        scopes.add(peer["scope"])
        check(all((root / (role + "." + key)).read_text() == token for key in BARRIERS), "stale barrier")
    check(all((root / key).read_text() == token for key in SIGNALS), "stale marker")
    check(refs[0] == refs[1] and len(scopes) == 2, "peer mismatch")
    return f"PASS driver pair, host/guest/truck {refs[0][0]}, two guest-only denials, walk and seated disconnect"


def launch(build):
    check(sys.platform == "win32", "Windows development player required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    check(exe.is_file() and "-cs-driver-pair".encode("utf-16le") in dll.read_bytes(), "missing fixture")
    token = uuid.uuid4().hex
    root = Path(tempfile.gettempdir()) / ("driver-pair-" + token)
    root.mkdir()
    (root / "run.txt").write_text(token, encoding="ascii")
    print(root, flush=True)
    players = {}

    def wait(done, seconds):
        deadline = time.monotonic() + seconds
        while not done():
            for role, child in players.items():
                if (root / (role + ".failure")).exists():
                    raise RuntimeError(json.loads((root / (role + ".json")).read_bytes())["error"])
                check(child.poll() is None or (child.returncode == 0 and (root / (role + ".done")).exists()),
                      role + " early exit")
            check(time.monotonic() < deadline, "driver timeout")
            time.sleep(.1)

    try:
        for role in ROLES:
            players[role] = subprocess.Popen([str(exe), "-csdev", "-cs-driver-pair", "-cs-driver-role",
                                             role, "-cs-driver-run", token, "-logFile",
                                             str(root / (role + ".log"))], cwd=build)
            if role == "host":
                wait(lambda: (root / "listening").exists(), 60)
                check((root / "listening").read_text() == token and players[role].poll() is None, "host lost")
        wait(lambda: all(p.poll() is not None for p in players.values()), 165)
        with (root / "report.json").open("x", encoding="ascii") as report:
            json.dump(dict(run=token, files=hashes(root), pids={r: p.pid for r, p in players.items()},
                           exit={r: p.returncode for r, p in players.items()}), report)
        return verify(root)
    finally:
        if any(p.poll() is None for p in players.values()):
            (root / "abort").write_text(token, encoding="ascii")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--build", type=Path)
    mode.add_argument("--verify", type=Path)
    args = parser.parse_args()
    try:
        print(verify(args.verify) if args.verify else launch(args.build))
    except Exception as error:
        sys.exit("FAIL " + str(error))
