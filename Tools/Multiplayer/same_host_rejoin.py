"""Two Windows development players, one continuing IPv4 loopback hunt on UDP 17985.
Use --build <preview folder> or --verify <closed same-host-rejoin-UUID folder>.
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
PHASES = ("deployed", "offline1", "ready1", "follow1", "blocked1", "offline2", "ready2",
          "follow2", "blocked2", "seated", "shop", "active", "walk")
BARRIERS = ("aboard", *(p for p in PHASES if not p.startswith("ready")))
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(ok, reason):
    if not ok:
        raise ValueError(reason)


def hashes(root):
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir() if p.name != "report.json"}


def point(row, who):
    xyz = tuple(row[who + "Feet"][key] for key in "xyz")
    check(all(type(x) in (int, float) and math.isfinite(x) for x in xyz), "invalid pose")
    return xyz


def hatch(pos):
    x, y, z = pos
    return abs(x + 7.5) < 2.6 and abs(y) < .4 and abs(z + 8.95) < .25


def validate(peer, token, role, pid):
    host = role == "host"
    check(peer["run"] == token and peer["role"] == role and peer["pid"] == pid and
          peer["complete"] is True and peer["slotless"] is True and not peer["error"] and
          re.fullmatch(r"crew-save-[a-f0-9]{32}", peer["scope"]), "wrong run, role, scope or exit")
    check(peer["restored"] is (not host) and .35 <= peer["stableSeconds"] < 150, "handoff or restoration")
    check(all(type(peer.get(k)) is int for k in ("blocked", "neutral", "forward")) and
          peer["blocked"] == (2 if host else 0) and peer["neutral"] == int(host) and
          (peer["forward"] > 0 if host else peer["forward"] == 0), "command evidence")
    rows = peer["samples"]
    check([r["phase"] for r in rows] == list(PHASES), "missing or reordered phase")
    samples = {r["phase"]: r for r in rows}
    owner = rows[0]["host"]
    guests = [samples[p]["guest"] for p in ("deployed", "ready1", "ready2")]
    check(len(set([owner, *guests])) == 4 and all(type(i) is int and 0 < i <= 0xffffffff
          for i in [owner, *guests]), "reused identity")
    day = rows[0]["day"]
    check(day > 0, "invalid expedition")
    last_frame = last_clock = -1
    endpoint = None
    index = 0
    for row in rows:
        phase = row["phase"]
        if phase.startswith("ready"):
            index += 1
        guest = guests[index]
        check(row["host"] == owner and row["guest"] == guest, "identity changed " + phase)
        check(row["frame"] >= last_frame and last_clock <= row["realtime"] < math.inf, "time order")
        last_frame, last_clock = row["frame"], row["realtime"]
        offline = phase.startswith("offline")
        if offline:
            check(all(row.get(k) is False for k in ("waiting", "alive", "controller", "rig")) and
                  row["target"] == row["seat"] == 0, "retained guest state " + phase)
        if offline and not host:
            check(row["endpoint"] == "" and row["owner"] == row["roster"] == 0 and
                  row.get("view") is False and row.get("listener") is False, "retained guest session")
            endpoint = None
            continue
        match = re.fullmatch(r"127\.0\.0\.1:([1-9][0-9]{0,4})", row["endpoint"])
        check(match and int(match[1]) <= 65535 and (int(match[1]) == 17985) == host and
              endpoint in (None, row["endpoint"]), "endpoint changed " + phase)
        endpoint = row["endpoint"]
        check(row["owner"] == (owner if host else guest) and row["roster"] == (1 if offline else 2)
              and row["view"] is True and row["listener"] is True, "roster or view " + phase)
        check(row["day"] == day + int(phase in ("shop", "active", "walk")) and
              row["night"] is (phase != "shop") and math.isfinite(row["remaining"]) and
              (row["remaining"] > 0 if row["night"] else row["remaining"] == 0), "hunt changed " + phase)
        if offline:
            continue
        waiting = phase not in ("deployed", "active", "walk")
        check(row["waiting"] is waiting and row["alive"] is (not waiting) and row["rig"] is (not waiting)
              and row["controller"] is (host and not waiting), "activation " + phase)
        check(row["seat"] == int(phase == "seated"), "seat " + phase)
        if host or phase == "shop" or not waiting:
            check(row["target"] == 0, "retained follow target " + phase)
        elif phase.startswith("ready"):
            check(row["target"] in (0, owner), "stale subject " + phase)
        else:
            check(row["target"] == owner, "wrong subject " + phase)
        if phase in ("deployed", "active", "walk"):
            h, g = point(row, "host"), point(row, "guest")
            check(hatch(h) and abs(h[0] - g[0]) > 1, "host hatch or lane " + phase)
            if phase == "walk":
                active = samples["active"]
                check(row["frame"] > active["frame"] and row["realtime"] > active["realtime"] and
                      g[2] >= -6.5 and math.dist(h, point(active, "host")) < .2,
                      "walk or host drift")
            else:
                check(hatch(g), "guest hatch " + phase)
    return owner, guests, day


def verify(root):
    meta = json.loads((root / "report.json").read_bytes())
    token = meta["run"]
    check(uuid.UUID(token).hex == token and uuid.UUID(token).version == 4 and
          root.name == "same-host-rejoin-" + token, "wrong folder")
    check(meta["files"] == hashes(root) and not any(n.endswith((".tmp", ".failure")) or n == "abort"
          for n in meta["files"]), "incomplete or changed evidence")
    check(meta["pids"]["host"] != meta["pids"]["guest"], "reused pid")
    signals = ["run.txt", "listening", "leave1", "leave2", "rejected1", "rejected2", "neutral"]
    refs = []
    scopes = set()
    for role in ROLES:
        signals.extend(role + "." + phase for phase in (*BARRIERS, "done"))
        log = (root / (role + ".log")).read_text(encoding="utf-8", errors="replace")
        check(log.strip() and not ERROR.search(log) and meta["exit"][role] == 0 and
              meta["pids"][role] > 0, "unclean " + role)
        peer = json.loads((root / (role + ".json")).read_bytes())
        refs.append(validate(peer, token, role, meta["pids"][role]))
        scopes.add(peer["scope"])
    check(all((root / name).read_text() == token for name in signals), "stale marker")
    check(refs[0] == refs[1] and len(scopes) == 2, "guest and host disagree or share scope")
    return f"PASS same-host rejoin, host {refs[0][0]}, guest IDs {refs[0][1]}, starting day {refs[0][2]}"


def launch(build):
    check(sys.platform == "win32", "Windows development player required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    check(exe.is_file() and "-cs-same-host-rejoin".encode("utf-16le") in dll.read_bytes(), "missing fixture")
    token = uuid.uuid4().hex
    root = Path(tempfile.gettempdir()) / ("same-host-rejoin-" + token)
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
            check(time.monotonic() < deadline, "rejoin timeout")
            time.sleep(.1)

    try:
        for role in ROLES:
            players[role] = subprocess.Popen([str(exe), "-csdev", "-cs-same-host-rejoin", "-cs-rejoin-role",
                                             role, "-cs-rejoin-run", token, "-logFile",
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
