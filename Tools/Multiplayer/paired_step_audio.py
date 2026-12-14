"""Isolated Windows development pair, exclusive port 17985. See paired_gait_audio.md."""
import argparse
import json
import math
import re
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid

from paired_gait_audio import FUTURE, identity, report, require, rows, seconds, uint, verify as verify_records
from rescue_pair import ROLES, cleanup, wait_for


def vector(row, key):
    point = row.get(key)
    require(isinstance(point, dict), f"Missing {key}")
    values = tuple(point.get(axis) for axis in "xyz")
    require(all(type(v) in (int, float) and math.isfinite(v) for v in values), f"Invalid {key}")
    return values


def check_hold(q, role):
    start = seconds(q, "hideStart")
    duration = seconds(q, "hideDuration")
    observed = seconds(q, "observedHide")
    # The guest can see the replicated flag ahead of its buffered clock.
    # Keep both observations raw and anchor expiry to the replicated start.
    earliest = start - FUTURE if role == "client" else start
    require(duration == 4 and q["start"] < start and q["start"] <= observed
            and earliest <= observed < start + duration <= q["end"],
            "Incomplete NW fog approach or hold")
    return start


def verify_transition(host, client):
    actor = host["actor"]
    events = {e["sequence"]: e for e in host["events"]}
    require(host.get("rested") is True, "Missing staged Rest")
    evidence = {}
    boundary = None
    for peer in (host, client):
        role = peer["role"]
        require(peer.get("transition") is True and uint(peer, "latencyMs") == 60
                and peer.get("resumed") is True and uint(peer, "quietFrames", 1), "Missing transition setup")
        changes = rows(peer, "changes")
        require(len(changes) == 3, "Expected active, quiet, active")
        for n, change in enumerate(changes):
            require(uint(change, "actor") == actor and uint(change, "previous") == n
                    and uint(change, "current") == n + 1 and uint(change, "after") == 0,
                    f"Wrong epoch or surviving voice on {role}")
        active, mute, resume = changes
        seq = uint(mute, "sequence", 1)
        require(seq in events and boundary in (None, seq), "Peers stopped different contacts")
        boundary = seq
        require(uint(active, "starts") == uint(active, "before") == uint(active, "sequence") == 0
                and uint(mute, "before", 1) and uint(resume, "before") == 0
                and uint(resume, "starts") == uint(mute, "starts", 1)
                and uint(resume, "sequence") == seq, "Restart during mute or no active stop")
        begin, stop, restart = (seconds(c, "realtime") for c in changes)
        require(begin <= stop and restart - stop >= .5, "Short quiet interval")
        deliveries = rows(peer, "echoes" if peer is host else "receipts")
        played = []
        old = 0
        for r in deliveries:
            event = events.get(uint(r, "sequence", 1))
            require(event and identity(r, peer) == identity(event, host), "Unmatched actor contact")
            epoch = uint(event, "epoch", 1)
            now = seconds(r, "realtime")
            require(now >= begin and uint(r, "localEpoch") == (1 if now < stop else 2 if now < restart else 3),
                    "Wrong local epoch")
            if now >= stop and r["sequence"] <= seq:
                old += 1
            if not uint(r, "plays"):
                require(peer is client, "Suppressed local echo")
                continue
            require(r["plays"] == 1 and epoch == r["localEpoch"] and r.get("active") is True
                    and r.get("decision") == "accepted" and (now < stop or now >= restart),
                    "Unexpected transition playback")
            expected = "TRex_" + ("walk_" if r["contact"] <= 2 else "run_") + str(1 if r["contact"] % 2 else 2)
            require(r.get("clip") == expected and seconds(r, "distance") < 30, "Wrong active trial voice")
            played.append(r)
        numbers = [r["sequence"] for r in played]
        require(numbers == sorted(set(numbers)) and len(numbers) == uint(peer, "plays")
                and (peer is client or numbers == list(events)), "Duplicate or missing transition starts")
        prior = [r for r in played if r["realtime"] < stop]
        require(len(prior) == mute["starts"] and prior[-1]["sequence"] == seq
                and any(r["sequence"] > seq and r["realtime"] >= restart for r in played),
                "Missing live entry or fresh playback")
        age = stop - prior[-1]["realtime"]
        require(0 <= age < .5, "Natural clip expiry cannot prove cancellation")
        evidence[role] = dict(stopAge=age, quietSeconds=restart-stop, oldReceiptsAfterMute=old)
    require(all(uint(e, "epoch") == (1 if n <= boundary else 3) for n, e in events.items()),
            "Wrong event epoch")
    return dict(sequence=boundary, latencyMs=60, **evidence)


EXCEPTION = re.compile(
    r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled [Ee]xception\s*:?\s*)?"
    r"(?:[\w.]*Exception\b|Assertion failed\b|MissingReferenceException\b)", re.IGNORECASE)


def check_logs(folder):
    # JSON completion precedes Unity teardown. Read both entire per-run logs
    # after process exit, including lines after the last successful assertion.
    failures = []
    for role in ROLES:
        path = folder / f"{role}.log"
        if not path.is_file() or not path.stat().st_size:
            failures.append(f"{role}.log missing or empty")
            continue
        with path.open(encoding="utf-8-sig", errors="replace") as stream:
            for number, line in enumerate(stream, 1):
                if EXCEPTION.match(line):
                    failures.append(f"{role}.log:{number} {line.strip()[:300]}")
    require(not failures, "Player log validation failed: " + " | ".join(failures))


def verify(folder, run=None, transition=False):
    folder = Path(folder)
    result = verify_records(folder, run)
    token = result["run"]
    host, ids = report(folder, token, "host")
    client, _ = report(folder, token, "client")
    enabled = host.get("transition", False)
    require(type(enabled) is bool and client.get("transition", False) is enabled and (enabled or not transition),
            "Transition opt-in mismatch")
    require(ids[3] == "TRex" and host.get("stagedGoal") is True, "Expected staged Rex goal")
    require(vector(host, "goal")[2] == 110, "Unexpected staged goal")
    # This isolated listen server counts local starts over the entire Rex trial.
    # Compare against all validated sends even when the remote loses a packet.
    starts = uint(host, "plays")
    require(starts == result["sent"],
            f"Host playback mismatch: {starts} starts for {result['sent']} sends")
    result["hostPlays"] = starts
    fog = None
    for peer in host, client:
        require(peer.get("scenario") == "fog-rex" and peer.get("despawned") is True
                and len(peer["silence"]) == 1, "Missing isolation evidence")
        q = peer["silence"][0]
        ident = uint(q, "actor", 1)
        require(q["id"] == "fog" and q.get("species") == "Iguanodon" and ident not in ids[:3]
                and q.get("fogHiding") is True and uint(q, "receipts") == 0
                and uint(q, "plays") == uint(q, "sends") == 0, "Wrong or audible fog actor")
        checks = ["isolated", f"fog-{ident}", "held", "removed", f"rex-{ids[2]}"]
        if enabled:
            checks.append(f"silent-{ids[2]}")
        require(peer.get("checks") == checks + ["complete"], "Missing lifecycle barrier")
        start = check_hold(q, peer["role"])
        require(abs(seconds(q, "startZ") - 100.5) < .05 and abs(seconds(q, "endZ") - 104) < .15,
                "Incomplete NW fog approach or hold")
        if fog is None:
            fog = ident, start
            require(q.get("hostSeen") is True and q.get("guestSeen") is False
                    and uint(q, "approachFrames", 1), "No verified host fog approach")
        else:
            require(fog == (ident, start), "Fog actors or replicated hide start disagree")
        z = vector(peer, "start")[2]
        require(abs(z - 100.5) < .05 and vector(peer, "finish")[2] > z, "No Rex advance")
    require(all(e["eventTime"] >= host["silence"][0]["end"] for e in host["events"]),
            "Rex send before fog completion")
    ranges = []
    for r in client["receipts"]:
        require(r["receivedAt"] >= client["silence"][0]["end"], "Early receipt")
        distance = seconds(r, "distance")
        actual = math.dist(vector(r, "listener"), vector(r, "position"))
        require(abs(distance - actual) < .0001 and max(distance, actual) < 30, "Listener outside range or mismatched")
        if r["plays"]:
            gait = "walk" if r["contact"] <= 2 else "run"
            clip = f"TRex_{gait}_{1 if r['contact'] % 2 else 2}"
            require(r.get("decision") == "accepted" and r["clip"] == clip, "Wrong Rex playback")
            ranges.append(distance)
        else:
            require(r.get("decision") in ("future", "stale", "repeat"), "Unexplained suppression")
    result.update(fogActor=fog[0], listenerMetres=[min(ranges), max(ranges)], stagedGoal=host["goal"])
    if enabled:
        result["transition"] = verify_transition(host, client)
    check_logs(folder)
    return result


def run_pair(build, transition=False):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    flags = ["-cs-paired-step-audio-check"] + (["-cs-step-transition"] if transition else [])
    assembly = dll.read_bytes() if dll.is_file() else b""
    if not exe.is_file() or any(flag.encode("utf-16le") not in assembly for flag in flags):
        raise RuntimeError("Development pair hook unavailable. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="paired-step-audio-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-dino-steps", *flags,
                "-cs-paired-step-audio-role", role, "-cs-paired-step-audio-dir", str(folder),
                "-cs-paired-step-audio-run", token, "-logFile", str(folder / f"{role}.log")], cwd=build)
            if role == "host":
                wait_for(players, folder, folder / f"{token}.ready.host", 45)
        wait_for(players, folder)
        return verify(folder, token, transition)
    except Exception as exc:
        details = [str(exc)]
        # Let a surviving peer finish its own bounded assertion and write its
        # evidence on a failed run. Never wait for unrelated processes.
        for child in players.values():
            if child.poll() is None:
                try:
                    child.wait(timeout=20)
                except subprocess.TimeoutExpired:
                    details.append("Peer did not exit during failure grace period")
        try:
            check_logs(folder)
        except (OSError, ValueError) as error:
            if str(error) != str(exc):
                details.append(str(error))
        for role in ROLES:
            path = folder / f"{role}.audio.json"
            if path.is_file():
                details.append(path.read_text(encoding="utf-8-sig", errors="replace"))
        (folder / "failure.txt").write_text("\n".join(details), encoding="utf-8")
        raise
    finally:
        cleanup(players)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--build", type=Path)
    mode.add_argument("--verify", type=Path)
    parser.add_argument("--transition", action="store_true", help="Require same-Rex stop and resume with 60 ms Mirror delay each way")
    args = parser.parse_args()
    try:
        result = verify(args.verify, transition=args.transition) if args.verify else run_pair(args.build, args.transition)
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS paired step audio", json.dumps(result, sort_keys=True))
    return 0


if __name__ == "__main__":
    sys.exit(main())
