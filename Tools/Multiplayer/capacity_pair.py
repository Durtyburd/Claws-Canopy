"""Windows development capacity-only pair. Reserve loopback UDP 17985.
Host scaled time pauses after startup. Guest observes Mirror state without input.
--build takes the folder containing ClawCanopyPrototype.exe. --verify reads a closed run.
--motion adds synthetic host velocity and reflected production FixedUpdate during pause.
--revision adds paused guest command probes. The fixture expires the host-side guest
cooldown before each send, checks the incoming payload and requires the timer to advance.
No driving physics or rendered HUD input is tested.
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
MOTION_FLAG = "-cs-capacity-motion"
REVISION_FLAG = "-cs-capacity-revision"
# Operate on Raptor B twice, then replace its bed slot with Raptor A.
# Each tuple contains the secured mask and whether B is on the hook.
REVISION_CASES = {
    "detach": (2, ((0, True), (0, True), (0, True), (0, False))),
    "secure": (1, ((0, True), (0, True), (0, True), (4, False))),
    "unload": (3, ((4, False), (1, False), (1, False), (0, False))),
}
STEPS = ("observed", "replaced", "stale", "retry")
PROBES = {case + "-" + step: (intent, index, mask, hooked)
          for case, (intent, states) in REVISION_CASES.items()
          for index, (step, (mask, hooked)) in enumerate(zip(STEPS, states))}
VELOCITIES = {"joined": (2, 0), "stopped": (0, 0), "hook": (0, 0), "fast": (1.01, 0),
              "limit": (-1, 0), "edge": (1, .0004), "idle": (0, 0)}
BLOCKED = {"joined", "fast", "edge"}
HOOKED = {"hook", "fast", "limit", "edge", "idle"}
ROLES = ("host", "guest")
MASKS = dict(joined=1, large=2, small=1, hook=1, unhook=1, two=5, full=13, pop=5, last=1, empty=0)
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(ok, why):
    if not ok:
        raise ValueError(why)


def file_hashes(root):
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir()
            if p.name != "report.json"}


def phases(motion):
    for name, mask in MASKS.items():
        yield name, mask
        if motion and name == "joined":
            yield "stopped", mask
        if motion and name == "hook":
            for extra in ("fast", "limit", "edge", "idle"):
                yield extra, mask


def verify_motion(s, role, phase, name):
    blocked = phase in BLOCKED
    manual = role == "host" and phase in VELOCITIES
    check(s["motion"] is True and s["motionBlocked"] is blocked and s["reflectedTick"] is manual,
          name + " motion gate or tick")
    if phase in HOOKED:
        check(s["status"] == ("Stop truck to operate winch" if blocked else "Ready to secure"),
              name + " winch status")
    if role == "host":
        x, y = VELOCITIES.get(phase, (0, 0))
        check(math.isclose(s["velocityX"], x, abs_tol=1e-7) and
              math.isclose(s["velocityY"], y, abs_tol=1e-9) and s["velocityZ"] == 0 and
              math.isclose(s["squared"], x*x + y*y, abs_tol=2e-7) and
              (s["squared"] > 1) == blocked, name + " staged velocity")


def verify(root, require_motion=False, require_revision=False):
    complete = json.loads((root / "report.json").read_bytes())
    motion = complete.get("motion", False)
    check(type(motion) is bool and (motion or not require_motion), "motion evidence required")
    plan = dict(phases(motion))
    revision = complete.get("revision", False)
    check(type(revision) is bool and not (revision and motion) and (revision or not require_revision),
          "revision evidence required or conflicting modes")
    if revision:
        plan.update({phase: probe[2] for phase, probe in PROBES.items()})
    paired = {}
    guest = None
    token = complete["run"]
    check(uuid.UUID(token).hex == token and uuid.UUID(token).version == 4 and
          root.name == "capacity-pair-" + token, "run folder")
    check(complete["files"] == file_hashes(root), "evidence changed")
    pids = complete["pids"]
    check(set(pids) == set(ROLES) and pids["host"] != pids["guest"] and
          all(type(pid) is int and pid > 0 for pid in pids.values()), "child identities")
    signals = ["run.txt", "verified"]
    if revision:
        signals.extend("armed-" + phase for phase, probe in PROBES.items() if probe[1] >= 2)
    for phase in plan:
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
        received = last_revision = 0
        for phase, mask in plan.items():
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
            hooked = phase in HOOKED
            if phase in PROBES:
                intent, index, _, hooked = PROBES[phase]
                check(type(s["guest"]) is int and 0 < s["guest"] <= 0xffffffff and
                      s["guest"] not in [s["truck"], *ids] and guest in (None, s["guest"]) and
                      0 <= s["distance"] < 5 and s["intent"] == intent, name + " actor or intent")
                guest = s["guest"]
                current, sent = int(s["revision"]), int(s["sent"])
                check(str(current) == s["revision"] and str(sent) == s["sent"] and
                      0 < current < 2**64, name + " revision format")
                if index == 0:
                    observed = current
                    check(current == last_revision if intent == 3 else current > last_revision,
                          name + " initial revision")
                elif index == 1:
                    replaced = current
                    check(replaced > observed, name + " replacement revision")
                elif index == 2:
                    check(current == replaced, name + " stale mutation")
                else:
                    check(current > replaced, name + " retry failed")
                last_revision = current
                check(sent == (0 if index < 2 else observed if index == 2 else replaced),
                      name + " captured revision")
                check(paired.setdefault(phase, (current, sent)) == (current, sent), name + " peer mismatch")
                if role == "host" and index >= 2:
                    received += 1
                    check(math.isclose(s["before"], s["scaled"], rel_tol=1e-6) and
                          math.isclose(s["after"] - s["before"], .12, abs_tol=.0001),
                          name + " cooldown processing")
                else:
                    check(s["before"] == s["after"] == 0, name + " unexpected timer")
                check(s["received"] == received, name + " command count")
            count = bin(mask).count("1")
            check(s["mask"] == mask and s["count"] == count and s["hook"] == (ids[2] if hooked else 0)
                  and s["smallFits"] is (mask != 2 and count < 3) and s["largeFits"] is (count == 0),
                  name + " cargo or capacity")
            if motion:
                verify_motion(s, role, phase, name)
            else:
                check(s.get("motion", False) is False, name + " unexpected motion mode")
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
    label = "capacity + staged motion (paused reflected FixedUpdate)" if motion else "capacity only"
    if revision:
        label = "capacity + 6 guest commands (paused fixture cooldown resets)"
    return f"PASS {label}, {len(plan)} paired phases, guest remote span {last_remote-first_remote:.3f}s"


def launch(build, motion=False, revision=False):
    check(not (motion and revision), "choose one capacity extension")
    check(sys.platform == "win32", "Windows development build required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    flags = [FLAG, MOTION_FLAG] if motion else [FLAG]
    if revision:
        flags.append(REVISION_FLAG)
    assembly = dll.read_bytes()
    check(exe.is_file() and all(f.encode("utf-16le") in assembly for f in flags), "development hook unavailable")
    token = uuid.uuid4().hex
    root = Path(tempfile.gettempdir()) / ("capacity-pair-" + token)
    root.mkdir()
    (root / "run.txt").write_text(token, encoding="ascii")
    print(root, flush=True)
    players = {}

    def start(role):
        players[role] = subprocess.Popen([str(exe), "-csdev", *flags, "-cs-capacity-run", token,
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
        report = dict(run=token, motion=motion, revision=revision, files=file_hashes(root), pids={r: p.pid for r, p in players.items()},
                      exit={r: p.returncode for r, p in players.items()})
        path = root / "report.json"
        with path.open("x", encoding="ascii") as stream:
            json.dump(report, stream)
        return verify(root, motion, revision)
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
    extension = parser.add_mutually_exclusive_group()
    extension.add_argument("--revision", action="store_true", help="Require guest stale commands and fresh retries")
    extension.add_argument("--motion", action="store_true", help="Require the paused, staged velocity sweep")
    args = parser.parse_args()
    try:
        print(launch(args.build, args.motion, args.revision) if args.build else verify(args.verify, args.motion, args.revision))
    except Exception as error:
        sys.exit("FAIL " + str(error))
