"""Paired rescue check. Use --build PATH to run, or --verify PATH offline.

Requires a graphical Windows development build and exclusive use of port 17985.
Staged host damage, frozen wildlife decisions, direct pad calls and pod placement.
Exercises real player commands and settlement. Does not validate physical input,
switch targeting, death animation quality or network latency.
--reel delays a captured pre-death generation until after revival. A neutral fence,
stale press, fresh press and release cross Mirror. The truck is empty and held
stationary for the probe. Only command state and Reel refresh are measured.
"""
import argparse
import json
import math
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time
import uuid


ROLES = ("host", "client")
ISOLATION = "rescue-loopback-slotless-v1"
HOOKS = ("-cs-rescue-check", "rescue purchase", ISOLATION)
REEL = "-cs-rescue-reel"
STEPS = ["deployed", "outside", "down1", "pickup", "carried", "held_excluded",
         "dropped", "clear", "revived", "down2", "ship", "purchase"]


def reel_evidence(data):
    original, revived, truck = (data.get(k) for k in ("original", "revived", "truck"))
    if (not all(type(n) is int and 0 <= n <= 0xffffffff for n in (original, revived, truck))
            or revived != (original + 1) % 2**32 or truck in (0, data["host"], data["client"])
            or data.get("restored") is not True):
        raise ValueError("Reel generation, truck or restoration")
    probes = data.get("probes")
    order = ["fence", "stale", "fresh", "neutral"] if data["role"] == "host" else []
    if not isinstance(probes, list) or len(probes) != len(order):
        raise ValueError("Missing Reel evidence")
    frame = 0
    for row, step in zip(probes, order):
        fresh = step == "fresh"
        if (not isinstance(row, dict) or row.get("step") != step or
                any(type(row.get(k)) is not int for k in ("generation", "frame", "bound")) or
                row["frame"] <= frame or row["generation"] != (original if step == "stale" else revived)
                or row["bound"] != (truck if step in ("fresh", "neutral") else 0)
                or row.get("reel") is not fresh or row.get("interact") is not fresh):
            raise ValueError("Wrong Reel dispatch " + step)
        frame = row["frame"]
        for key in ("inputBefore", "inputAfter", "refreshBefore", "refreshAfter", "fixedBefore", "fixedAfter", "range"):
            if type(row.get(key)) not in (int, float) or not math.isfinite(row[key]):
                raise ValueError("Missing Reel measurement " + key)
        if (not 0 <= row["range"] < 5 or row["fixedAfter"] <= row["fixedBefore"] or
                (row["refreshAfter"] <= row["refreshBefore"] if fresh else
                 row["refreshAfter"] != row["refreshBefore"]) or
                (step == "stale" and row["inputAfter"] != row["inputBefore"]) or
                (step in ("fresh", "neutral") and row["inputAfter"] <= row["inputBefore"])):
            raise ValueError("Reel effect mismatch " + step)
    return original, revived, truck


def verify(folder, run=None, *, require_isolation=False, reel=None):
    folder = Path(folder)
    starts = list(folder.glob("*.start"))
    if len(starts) != 1 or not starts[0].is_file():
        raise ValueError("Expected a unique run marker")
    token = starts[0].stem
    if uuid.UUID(hex=token).hex != token or (run is not None and token != run):
        raise ValueError("Wrong run marker")
    pair = None
    scopes = set()
    observed = None
    for role in ROLES:
        data = json.loads((folder / f"{role}.json").read_text(encoding="utf-8-sig"))
        if not isinstance(data, dict) or data.get("run") != token or data.get("role") != role:
            raise ValueError(f"{role} stale or mislabelled report")
        if data.get("passed") is not True or data.get("error") or data.get("checks") != STEPS:
            raise ValueError(f"{role} failed or incomplete: {data.get('phase')} {data.get('error')}")
        mode = data.get("reel", False)
        if type(mode) is not bool or (reel is not None and reel != mode):
            raise ValueError("Unexpected rescue mode")
        if require_isolation or mode or any(k in data for k in ("isolation", "scope", "endpoint", "slotless")):
            endpoint = data.get("endpoint")
            match = isinstance(endpoint, str) and re.fullmatch(r"127\.0\.0\.1:([1-9][0-9]{0,4})", endpoint)
            if not match or int(match[1]) > 65535 or (int(match[1]) == 17985) != (role == "host"):
                raise ValueError(f"{role} wrong loopback endpoint")
            scope = data.get("scope")
            if (data.get("isolation") != ISOLATION or data.get("slotless") is not True or
                    not isinstance(scope, str) or not re.fullmatch(r"crew-save-[0-9a-f]{32}", scope)
                    or scope in scopes):
                raise ValueError(f"{role} invalid rescue isolation")
            scopes.add(scope)
        for key in ("host", "client", "cash", "afterCash", "credit", "afterCredit",
                    "shipCash", "shipCredit", "paidCash", "paidCredit"):
            if type(data.get(key)) is not int:
                raise ValueError(f"{role} missing or invalid {key}")
        ids = data["host"], data["client"]
        if min(ids) <= 0 or ids[0] == ids[1]:
            raise ValueError(f"{role} invalid identities")
        evidence = reel_evidence(data) if mode else False
        if observed is not None and observed != evidence:
            raise ValueError("Reel roles disagree")
        observed = evidence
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
    if len(scopes) == 1:
        raise ValueError("Mixed legacy and isolated reports")
    print("IPv4 loopback and slotless checks verified" if scopes else
          "Historical report, isolation unverified")
    if observed:
        print("PASS stale rejection, fresh Reel refresh and neutral release", observed)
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


def run_pair(build, reel=False):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    payload = assembly.read_bytes() if exe.is_file() and assembly.is_file() else b""
    extra = [REEL] if reel else []
    if any(hook.encode("utf-16le") not in payload for hook in (*HOOKS, *extra)):
        raise RuntimeError("Missing development executable or rescue hook. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="rescue-pair-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-rescue-check", *extra, "-cs-rescue-role", role,
                "-cs-rescue-run", token, "-cs-rescue-dir", str(folder),
                "-logFile", str(folder / f"{role}.log")], cwd=build)
            if role == "host":
                wait_for(players, folder, folder / f"{token}.ready.host", 45)
        wait_for(players, folder)
        return verify(folder, token, require_isolation=True, reel=reel)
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
    parser.add_argument("--reel", action="store_true", help="Require revived guest Reel command evidence")
    args = parser.parse_args()
    try:
        result = verify(args.verify, reel=True if args.reel else None) if args.verify else run_pair(args.build, args.reel)
        ids, cash, credit, ship_cash, ship_credit = result
    except (OSError, ValueError, RuntimeError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS rescue", ids, "unchanged cash", cash, "quota credit", credit,
          "ship HP 1 -> 26, cash", ship_cash, "->", ship_cash - 40, "unchanged ship credit", ship_credit)
    return 0


if __name__ == "__main__":
    sys.exit(main())
