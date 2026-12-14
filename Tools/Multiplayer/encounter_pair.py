"""Paired Iguanodon warning regression. Exclusive port 17985, graphical Windows dev.
Use --build <directory> for a live run or --verify <folder> for saved evidence.
Counts observed alive-to-dead transitions, not unobservable damage attempts.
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


STEPS = ["ready", "turn", "rearmed", "miss", "spectating"]


def verify(folder, run=None):
    folder = Path(folder)
    starts = list(folder.glob("*.start"))
    if len(starts) != 1 or not starts[0].is_file():
        raise ValueError("Expected one run marker")
    token = starts[0].stem
    if uuid.UUID(hex=token).hex != token or (run is not None and token != run):
        raise ValueError("Wrong run marker")
    pair = None
    for role in ROLES:
        data = json.loads((folder / f"{role}.json").read_text(encoding="utf-8-sig"))
        if not isinstance(data, dict) or data.get("run") != token or data.get("role") != role:
            raise ValueError(f"{role} stale or mislabelled report")
        if data.get("passed") is not True or data.get("error") or data.get("checks") != STEPS:
            raise ValueError(f"{role} failed or incomplete: {data.get('phase')} {data.get('error')}")
        ids = tuple(data.get(k) for k in ("host", "client", "turnAnimal", "missAnimal"))
        if (any(type(i) is not int or i <= 0 for i in ids) or len(set(ids)) != 4 or
                (pair and pair != ids)):
            raise ValueError(f"{role} invalid or mismatched identities")
        pair = ids
        for key in ("turnWarning", "turnClear", "missWarning", "missClear", "downAt", "turnDegrees",
                    "initialHp", "turnHp", "finalHp"):
            if type(data.get(key)) not in (int, float) or not math.isfinite(data[key]):
                raise ValueError(f"{role} missing or invalid {key}")
        if not (0 < data["turnWarning"] < data["turnClear"] < data["missWarning"] < data["missClear"] < data["downAt"]):
            raise ValueError(f"{role} event order")
        if not (100 <= data["turnDegrees"] <= 180 and data["initialHp"] > 0 and
                data["initialHp"] == data["turnHp"] and data["finalHp"] == 0):
            raise ValueError(f"{role} wrong turn or health")
        if any(type(data.get(k)) is not int or data[k] != n for k, n in (("warnings", 2), ("downs", 1))):
            raise ValueError(f"{role} wrong event counts")
        if role == "client" and (type(data.get("deadFrame")) is not int or data["deadFrame"] <= 0 or
                                 type(data.get("cameraFrame")) is not int or data["cameraFrame"] != data["deadFrame"]):
            raise ValueError("Delayed or missing spectator view")
        if role == "host":
            if (data["turnClear"] >= data["turnWarning"] + 1.2 or
                    data["missClear"] < data["missWarning"] + 1.2 or
                    data["downAt"] < data["missClear"] + .57):
                raise ValueError("Invalid host warning or follow-through timing")
            if data["missWarning"] < data["turnClear"] + 6:
                raise ValueError("Rearmed too early")
            if data.get("turnSight") is not True or data.get("missSight") is not True:
                raise ValueError("Missing host sight evidence")
    return pair


def run_pair(build):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    if not exe.is_file() or "-cs-encounter-check".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing development executable or encounter hook. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="encounter-pair-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-encounter-check", "-cs-encounter-role", role,
                "-cs-encounter-run", token, "-cs-encounter-dir", str(folder),
                "-logFile", str(folder / f"{role}.log")], cwd=build)
            if role == "host":
                wait_for(players, folder, folder / f"{token}.ready.host", 45)
        wait_for(players, folder)
        return verify(folder, token)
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
    args = parser.parse_args()
    try:
        ids = verify(args.verify) if args.verify else run_pair(args.build)
    except (OSError, ValueError, RuntimeError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS Iguanodon", ids, "turn survived, one missed-turn down, immediate spectator camera")
    return 0


if __name__ == "__main__":
    sys.exit(main())
