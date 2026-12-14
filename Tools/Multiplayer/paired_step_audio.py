"""Isolated Windows development pair, exclusive port 17985. See paired_gait_audio.md."""
import argparse
import json
import math
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid

from paired_gait_audio import FUTURE, report, require, seconds, uint, verify as verify_records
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


def verify(folder, run=None):
    folder = Path(folder)
    result = verify_records(folder, run)
    token = result["run"]
    host, ids = report(folder, token, "host")
    client, _ = report(folder, token, "client")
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
        require(peer.get("checks") == ["isolated", f"fog-{ident}", "held", "removed",
                                      f"rex-{ids[2]}", "complete"], "Missing lifecycle barrier")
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
    return result


def run_pair(build):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    if not exe.is_file() or not dll.is_file() or "-cs-paired-step-audio-check".encode("utf-16le") not in dll.read_bytes():
        raise RuntimeError("Development pair hook unavailable. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="paired-step-audio-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-dino-steps", "-cs-paired-step-audio-check",
                "-cs-paired-step-audio-role", role, "-cs-paired-step-audio-dir", str(folder),
                "-cs-paired-step-audio-run", token, "-logFile", str(folder / f"{role}.log")], cwd=build)
            if role == "host":
                wait_for(players, folder, folder / f"{token}.ready.host", 45)
        wait_for(players, folder)
        return verify(folder, token)
    except Exception as exc:
        details = [str(exc)]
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
    args = parser.parse_args()
    try:
        result = verify(args.verify) if args.verify else run_pair(args.build)
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS paired step audio", json.dumps(result, sort_keys=True))
    return 0


if __name__ == "__main__":
    sys.exit(main())
