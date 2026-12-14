"""Graphical Windows loopback pair, exclusive port 17985. Run --build PATH or --verify PATH.
Add --driver to either command for the parked truck round trip instead of the jump.
Measures actual guest playback via PlayOneShot counters and AudioSource.isPlaying.
No hardware audibility, latency, physical input or exact cadence claims.
"""
import argparse
import json
import math
from pathlib import Path
import subprocess
import sys
import tempfile
import uuid

from rescue_pair import ROLES, cleanup, wait_for

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Audio" / "Footsteps"))
from verify_driver_steps import verify_driver, verify_isolation


STEPS = ["idle", "walk", "air", "resumed", "stop"]


def verify(folder, run=None, driver=False, live=False):
    folder = Path(folder)
    starts = list(folder.glob("*.start"))
    if len(starts) != 1 or not starts[0].is_file():
        raise ValueError("Expected one run marker")
    token = starts[0].stem
    if uuid.UUID(hex=token).hex != token or (run is not None and token != run):
        raise ValueError("Wrong run marker")
    if driver:
        return verify_driver(folder, token)
    # Legacy jump captures predate the loopback guard. Never accept them as new runs.
    if live or (folder / "isolated").exists():
        verify_isolation(folder, token, False)
    pair = None
    for role in ROLES:
        data = json.loads((folder / f"{role}.json").read_text(encoding="utf-8-sig"))
        if not isinstance(data, dict) or data.get("run") != token or data.get("role") != role:
            raise ValueError(f"{role} stale or mislabelled report")
        if data.get("passed") is not True or data.get("error") or data.get("checks") != STEPS:
            raise ValueError(f"{role} failed or incomplete: {data.get('phase')} {data.get('error')}")
        ids = data.get("host"), data.get("client")
        if (any(type(v) is not int or v <= 0 for v in ids) or ids[0] == ids[1]
                or (pair and pair != ids)):
            raise ValueError(f"{role} invalid pair")
        pair = ids
        if data.get("motorEnabled") is not (role == "host") or data.get("remoteSilent") is not True:
            raise ValueError(f"{role} wrong guest controller or remote audio")
        for key in ("idlePlays", "airPlays", "stopPlays", "hostPlays"):
            if type(data.get(key)) is not int or data[key] != 0:
                raise ValueError(f"{role} unexpected or missing {key}")
        for key in ("airFrames", "unsupportedFrames", "jumpingFrames"):
            if type(data.get(key)) is not int or data[key] < (2 if key == "airFrames" else 1):
                raise ValueError(f"{role} missing {key}")
        numbers(data, "startZ takeoffZ landZ endZ peakHeight idleSeconds stopSeconds "
                      "requestedAt airborneAt landedAt stoppedAt")
        if not (abs(data["startZ"] - 96) < .1 and data["takeoffZ"] > data["startZ"] + 3
                and data["takeoffZ"] < data["landZ"] < data["endZ"] - 3
                and data["peakHeight"] > .3 and min(data["idleSeconds"], data["stopSeconds"]) >= .75
                and 0 < data["airborneAt"] < data["landedAt"] < data["stoppedAt"]):
            raise ValueError(f"{role} invalid movement or controls")
        contacts = data.get("contacts")
        if not isinstance(contacts, list) or (role == "host" and contacts):
            raise ValueError(f"{role} missing trace or host playback")
        if role == "host":
            continue
        if not 0 < data["requestedAt"] < data["airborneAt"]:
            raise ValueError("Missing distinct guest jump request")
        walked = resumed = False
        last = 0
        for c in contacts:
            numbers(c, "time z frameSpeed frameSeconds windowSpeed windowSeconds")
            phase, clip, t = c.get("phase"), c.get("clip"), c["time"]
            if not (last < t <= data["stoppedAt"] and isinstance(clip, str)
                    and clip.startswith("leaves_") and c.get("support") == "North shaped forest terrain"
                    and type(c.get("playing")) is bool and c["frameSeconds"] > 0 and c["windowSeconds"] > 0):
                raise ValueError(f"Invalid guest contact {c}")
            last = t
            if phase in ("startup", "walk") and t <= data["requestedAt"]:
                walked |= (phase == "walk" and c["playing"] and clip.startswith("leaves_walk_")
                           and c["z"] >= data["startZ"] + 1)
            elif phase == "request" and data["requestedAt"] <= t < data["airborneAt"]:
                continue
            elif phase == "resumed" and t >= data["landedAt"]:
                resumed |= c["playing"] and c["z"] > data["landZ"]
            else:
                raise ValueError(f"Out-of-phase guest contact {c}")
        if not walked or not resumed:
            raise ValueError("Missing settled walk or renewed playback")
    return pair


def numbers(row, keys):
    for key in keys.split():
        if not isinstance(row, dict) or type(row.get(key)) not in (int, float) or not math.isfinite(row[key]):
            raise ValueError(f"Missing or invalid {key}")


def run_pair(build, driver=False):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    binary = assembly.read_bytes()
    if not exe.is_file() or any(s.encode("utf-16le") not in binary for s in
                              ("-cs-guest-step-check", "-cs-guest-step-driver", "Guest step isolation lost")):
        raise RuntimeError("Missing loopback-only guest-step fixture. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="guest-step-pair-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    (folder / "isolated").write_text(token, encoding="ascii")
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-guest-step-check", "-cs-guest-step-role", role,
                *(["-cs-guest-step-driver"] if driver else []),
                "-cs-guest-step-run", token, "-cs-guest-step-dir", str(folder),
                "-logFile", str(folder / f"{role}.log")], cwd=build)
            if role == "host":
                wait_for(players, folder, folder / f"{token}.ready.host", 45)
        wait_for(players, folder)
        return verify(folder, token, driver, live=True)
    except Exception as exc:
        (folder / "failure.txt").write_text(str(exc), encoding="utf-8")
        raise
    finally:
        cleanup(players)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--build", type=Path)
    mode.add_argument("--verify", type=Path)
    parser.add_argument("--driver", action="store_true", help="Check walking before and after a truck exit")
    args = parser.parse_args()
    try:
        ids = verify(args.verify, driver=args.driver) if args.verify else run_pair(args.build, args.driver)
    except (OSError, ValueError, RuntimeError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS guest footsteps", ids, "north walk, parked cab, exit, return walk" if args.driver
          else "idle, forest walk, airborne, resumed playback, stop")
    return 0


if __name__ == "__main__":
    sys.exit(main())
