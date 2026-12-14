"""Paired rescue check. Use --build PATH to run, or --verify PATH offline.

Requires a graphical Windows development build and exclusive use of port 17985.
Staged host damage, frozen wildlife decisions, direct pad calls and pod placement.
Exercises real player commands and settlement. Does not validate physical input,
switch targeting, death animation quality or network latency.
"""
import argparse
import json
from pathlib import Path
import subprocess
import sys
import tempfile
import time
import uuid


ROLES = ("host", "client")
STEPS = ["deployed", "outside", "down1", "pickup", "carried", "held_excluded",
         "dropped", "clear", "revived", "down2", "ship", "purchase"]


def verify(folder, run=None):
    folder = Path(folder)
    starts = list(folder.glob("*.start"))
    if len(starts) != 1 or not starts[0].is_file():
        raise ValueError("Expected a unique run marker")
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
        for key in ("host", "client", "cash", "afterCash", "credit", "afterCredit",
                    "shipCash", "shipCredit", "paidCash", "paidCredit"):
            if type(data.get(key)) is not int:
                raise ValueError(f"{role} missing or invalid {key}")
        ids = data["host"], data["client"]
        if min(ids) <= 0 or ids[0] == ids[1]:
            raise ValueError(f"{role} invalid identities")
        if data["cash"] != data["afterCash"] or data["credit"] != data["afterCredit"]:
            raise ValueError(f"{role} rescue changed balance")
        if (data["shipCash"] < 40 or data["paidCash"] != data["shipCash"] - 40 or
                data["shipCredit"] != data["paidCredit"]):
            raise ValueError(f"{role} wrong health purchase balance")
        for key, expected in (("podHp", 1), ("shipHp", 1), ("paidHp", 26)):
            if type(data.get(key)) not in (int, float) or data[key] != expected:
                raise ValueError(f"{role} wrong {key}")
        frames = data.get("deathFrames")
        if role == "client" and (not isinstance(frames, list) or len(frames) != 2 or
                                 any(type(f) is not int for f in frames) or not 0 < frames[0] < frames[1]):
            raise ValueError("Missing distinct first dead frames")
        state = ids, data["cash"], data["credit"], data["shipCash"], data["shipCredit"]
        if pair is not None and pair != state:
            raise ValueError("Host and client disagree on identities or balances")
        pair = state
    return pair


def wait_for(players, folder, marker=None, seconds=140):
    deadline = time.monotonic() + seconds
    while True:
        pending = []
        for role, child in players.items():
            code = child.poll()
            if code is None:
                pending.append(role)
            elif code != 0 or marker:
                report = folder / f"{role}.json"
                detail = report.read_text(encoding="utf-8-sig") if report.is_file() else "See player log"
                raise RuntimeError(f"{role} exited {code}: {detail}")
        if (marker is not None and marker.is_file()) or (marker is None and not pending):
            return
        if time.monotonic() >= deadline:
            raise TimeoutError(f"Waiting for {marker or pending}")
        time.sleep(.2)


def cleanup(players):
    # No name, port or PID lookups. These are only the direct Popen handles.
    for role, child in players.items():
        try:
            if child.poll() is None:
                child.terminate()
                try:
                    child.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    child.kill()
                    child.wait(timeout=5)
        except (OSError, subprocess.TimeoutExpired) as exc:
            print(f"Cleanup failed for {role}: {exc}", file=sys.stderr)


def run_pair(build):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    payload = assembly.read_bytes() if exe.is_file() and assembly.is_file() else b""
    if any(hook.encode("utf-16le") not in payload for hook in ("-cs-rescue-check", "rescue purchase")):
        raise RuntimeError("Missing development executable or rescue hook. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="rescue-pair-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-rescue-check", "-cs-rescue-role", role,
                "-cs-rescue-run", token, "-cs-rescue-dir", str(folder),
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
    mode.add_argument("--build", type=Path, help="Launch both players using this build directory")
    mode.add_argument("--verify", type=Path, help="Offline verification of existing evidence only")
    args = parser.parse_args()
    try:
        ids, cash, credit, ship_cash, ship_credit = verify(args.verify) if args.verify else run_pair(args.build)
    except (OSError, ValueError, RuntimeError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS rescue", ids, "unchanged cash", cash, "quota credit", credit,
          "ship HP 1 -> 26, cash", ship_cash, "->", ship_cash - 40, "unchanged ship credit", ship_credit)
    return 0


if __name__ == "__main__":
    sys.exit(main())
