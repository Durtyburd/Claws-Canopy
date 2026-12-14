"""Two Windows development players, one parked truck on IPv4 loopback on UDP 17985.
Use --build <preview folder> or --verify <closed driver-pair-UUID folder>.
--cargo small|large adds one secured load and host takeover after guest departure.
--pose additionally requires matched fixed/render cargo diagnostics.
--hook adds guest mapped Use/Release, cable and PNG evidence before the empty route.
--haul uses guest mapped Use/Reel/Secure for the small load after walking.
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
LOAD_PHASES = ("loaded", "cab2", "denied2", "steering")
HOST_PHASES = ("departed", "takeover", "hostFoot", "released", "stable")
CARGO_FLAG = "-cs-driver-cargo"
POSE_FLAG = "-cs-driver-pose"
HOOK_FLAG = "-cs-driver-hook"
HAUL_FLAG = "-cs-driver-haul"
HAUL_SHOTS = ("loose", "hooked", "ready", "bed")
HAUL_SIGNALS = ("hookPlan", "crossed", "expired", *(s+"Start" for s in HAUL_SHOTS))
HAUL_BARRIERS = ("sharedDeck", "reelArmed", "secureReady", "haulClean",
                 *HAUL_SHOTS, *(s+"Ready" for s in HAUL_SHOTS))
HOOK_PHASES = ("loose", "hooked", "unhooked")
HOOK_SIGNALS = ("hookPlan", *(s+"Start" for s in HOOK_PHASES))
HOOK_BARRIERS = ("sharedDeck", "releaseReady", "hookEnd", "hookClean",
                 *HOOK_PHASES, *(s+"Ready" for s in HOOK_PHASES))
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


def cargo_evidence(peer, arm):
    check(peer.get("arm", "") == arm, "wrong cargo arm")
    if not arm:
        check(not peer.get("loads") and not peer.get("releaseRequests"), "unexpected cargo")
        return None
    host = peer["role"] == "host"
    large = arm == "large"
    rows = peer["loads"]
    check(peer["cargoStage"] == ("released" if host else "offline") and
          type(peer["releaseRequests"]) is int and peer["releaseRequests"] == int(host), "release requests")
    check(tuple(r["phase"] for r in rows) == LOAD_PHASES + (HOST_PHASES if host else ()), "cargo phases")
    samples = {r["phase"]: r for r in peer["samples"]}
    old = rows[0]
    check(re.fullmatch("[0-9a-f]{32}", old["receipt"]) and type(old["body"]) is int and
          0 < old["body"] <= 0xffffffff and old["body"] not in (peer["host"], peer["guest"], peer["truck"]),
          "cargo identity")
    check(re.fullmatch("[1-9][0-9]*", old["revision"]) and int(old["revision"]) < 2**64-1, "revision")
    frame = samples["walk"]["frame"]
    for r in rows:
        phase = r["phase"]
        released = phase in ("released", "stable")
        driver = peer["guest"] if phase in LOAD_PHASES[1:] else peer["host"] if phase == "takeover" else 0
        check(all(type(r[k]) is int for k in ("truck", "winch", "body", "frame", "driver", "count", "cash",
              "credit", "parts", "pairs", "ignored")), "cargo integer fields")
        check(r["frame"] > frame and (phase not in samples or r["frame"] == samples[phase]["frame"]),
              "cargo timing " + phase)
        frame = r["frame"]
        check(r["driver"] == driver and r["driven"] is bool(driver) and
              r["winch"] == r["truck"] == peer["truck"], "takeover " + phase)
        check(r["receipt"] == old["receipt"] and r["body"] == old["body"] and
              r["species"] == ("TRex" if large else "Raptor") and r["large"] is large, "load changed " + phase)
        check(r["cash"] == old["cash"] and r["credit"] == old["credit"] and
              r["delivered"] is False, "credit or delivery " + phase)
        check(r["revision"] == str(int(old["revision"]) + int(released)) and
              all(r[k] is (not released) for k in ("claimed", "attached", "secured")) and
              r["count"] == int(not released) and r["hook"] is False and
              r["smallFits"] is (released or not large) and r["largeFits"] is released, "operation " + phase)
        point(r["center"])
        check(r["parts"] == old["parts"] > 1 and r["frozen"] is (not host or (not released and not large)),
              "rig " + phase)
        if host:
            check(r["pairs"] == old["pairs"] > 0 and r["ignored"] == (0 if released else r["pairs"]) and
                  number(r["bedGap"]) and 0 <= r["bedGap"] < .01, "cargo physics " + phase)
    return tuple(old[k] for k in ("body", "receipt", "revision", "cash", "credit", "parts"))


def verify(root, required_arm=None, require_pose=False, require_hook=False, require_haul=False):
    meta = json.loads((root / "report.json").read_bytes())
    arm = meta.get("arm", "")
    check(arm in ("", "small", "large") and required_arm in (None, arm), "cargo arm mismatch")
    signals = SIGNALS + (("loaded",) if arm else ())
    barriers = BARRIERS + (("empty", "loaded", "departed") if arm else ())
    pose = meta.get("pose", False)
    hook = meta.get("hook", False)
    haul = meta.get("haul", False)
    check(type(haul) is bool and (not require_haul or haul) and
          (not haul or (arm == "small" and not hook and not pose and required_arm is None)), "haul mode")
    if haul:
        signals += HAUL_SIGNALS
        barriers += HAUL_BARRIERS
    check(type(hook) is bool and (not require_hook or hook) and not (hook and (arm or pose)), "hook mode")
    if hook:
        signals += HOOK_SIGNALS
        barriers += HOOK_BARRIERS
    check(type(pose) is bool and (not require_pose or pose) and (not pose or arm), "pose option mismatch")
    if pose:
        signals += ("poseStart", "poseEnd")
        barriers += ("poseReady", "poseSaved")
    token = meta["run"]
    check(uuid.UUID(token).hex == token and uuid.UUID(token).version == 4 and
          root.name == "driver-pair-" + token, "wrong folder")
    expected = set(signals)
    if hook or haul:
        expected.add("hook.json")
        expected.update("guest."+s+".png" for s in (HAUL_SHOTS if haul else HOOK_PHASES))
    for role in ROLES:
        expected.update(role + "." + key for key in (*barriers, "log", "json"))
        if pose:
            expected.add(role + ".pose.json")
    check(set(meta["files"]) == expected and meta["files"] == hashes(root), "changed or incomplete evidence")
    check(meta["pids"]["host"] != meta["pids"]["guest"], "duplicate pid")
    refs, scopes = [], set()
    peers = {}
    for role in ROLES:
        log = (root / (role + ".log")).read_text(encoding="utf-8", errors="replace")
        check(log.strip() and not ERROR.search(log) and meta["exit"][role] == 0 and
              meta["pids"][role] > 0, "unclean " + role)
        peer = json.loads((root / (role + ".json")).read_bytes())
        check(peer.get("hookMode", False) is hook, "hook option mismatch")
        check(peer.get("haulMode", False) is haul, "haul option mismatch")
        check(pose or not peer.get("poseRows"), "pose sidecar missing")
        peers[role] = peer
        refs.append((*validate(peer, token, role, meta["pids"][role]), cargo_evidence(peer, arm)))
        scopes.add(peer["scope"])
        check(all((root / (role + "." + key)).read_text() == token for key in barriers), "stale barrier")
    check(all((root / key).read_text() == token for key in signals), "stale marker")
    check(refs[0] == refs[1] and len(scopes) == 2, "peer mismatch")
    extra = f", {arm} body {refs[0][2][0]}, host takeover and one release" if arm else ""
    if haul:
        from driver_pair_haul import compare
        extra += ", haul state verified, PNG text pending visual review\n" + json.dumps(
            compare(root, peers, HAUL_SHOTS), indent=2, allow_nan=False)
    if hook:
        from driver_pair_hook import compare
        extra += ", hook state verified, PNG text pending visual review\n" + json.dumps(
            compare(root, peers, HOOK_PHASES), indent=2, allow_nan=False)
    if pose:
        from driver_pair_pose import compare
        extra += "\n" + json.dumps(compare(root, peers), indent=2, allow_nan=False)
    return f"PASS driver pair, host/guest/truck {refs[0][0]}, two guest-only denials, walk and seated disconnect{extra}"


def launch(build, arm=None, pose=False, hook=False, haul=False):
    check(sys.platform == "win32", "Windows development player required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    binary = dll.read_bytes()
    check(exe.is_file() and "-cs-driver-pair".encode("utf-16le") in binary, "missing fixture")
    check(arm in (None, "small", "large") and (not arm or CARGO_FLAG.encode("utf-16le") in binary),
          "missing driver cargo fixture")
    flags = [CARGO_FLAG, arm] if arm else []
    if haul:
        check(not arm and not pose and not hook and HAUL_FLAG.encode("utf-16le") in binary,
              "haul requires matching fixture and no cargo/pose/hook")
        from PIL import Image
        flags.append(HAUL_FLAG)
    if hook:
        check(not arm and not pose and HOOK_FLAG.encode("utf-16le") in binary,
              "hook requires matching fixture and no cargo/pose")
        from PIL import Image  # Verify PNG dependency before opening either player.
        flags.append(HOOK_FLAG)
    if pose:
        check(arm and POSE_FLAG.encode("utf-16le") in binary, "pose requires cargo and matching fixture")
        check("driver-pose-2".encode("utf-16le") in binary, "missing RecoveryCenter pose fixture")
        flags.append(POSE_FLAG)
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
                                             role, "-cs-driver-run", token, *flags, "-logFile",
                                             str(root / (role + ".log"))], cwd=build)
            if role == "host":
                wait(lambda: (root / "listening").exists(), 60)
                check((root / "listening").read_text() == token and players[role].poll() is None, "host lost")
        wait(lambda: all(p.poll() is not None for p in players.values()), 165)
        with (root / "report.json").open("x", encoding="ascii") as report:
            json.dump(dict(run=token, arm="small" if haul else arm or "", pose=pose,
                           **({"hook": True} if hook else {"haul": True} if haul else {}),
                           files=hashes(root), pids={r: p.pid for r, p in players.items()},
                           exit={r: p.returncode for r, p in players.items()}), report)
        return verify(root, arm, pose, hook, haul)
    finally:
        if any(p.poll() is None for p in players.values()):
            (root / "abort").write_text(token, encoding="ascii")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--build", type=Path)
    mode.add_argument("--verify", type=Path)
    parser.add_argument("--cargo", choices=("small", "large"))
    parser.add_argument("--pose", action="store_true")
    parser.add_argument("--hook", action="store_true")
    parser.add_argument("--haul", action="store_true")
    args = parser.parse_args()
    try:
        print(verify(args.verify, args.cargo, args.pose, args.hook, args.haul) if args.verify else
              launch(args.build, args.cargo, args.pose, args.hook, args.haul))
    except Exception as error:
        sys.exit("FAIL " + str(error))
