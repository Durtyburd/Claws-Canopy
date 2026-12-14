"""Windows dev-only Mirror pair on exclusive port 17985. --build PATH or --verify PATH.
Staged observers, real NW fog approach. Compare by common route distance, not clip phase.
Measures weighted supplied rig joints, not rendered pixel visibility or all species.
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




def verify(folder, run=None):
    folder = Path(folder)
    starts = list(folder.glob("*.start"))
    if len(starts) != 1 or not starts[0].is_file():
        raise ValueError("Expected one run marker")
    token = starts[0].stem
    if uuid.UUID(hex=token).hex != token or (run is not None and token != run):
        raise ValueError("Wrong run marker")
    pair = None
    groups = []
    for role in ROLES:
        data = json.loads((folder / f"{role}.json").read_text(encoding="utf-8-sig"))
        if not isinstance(data, dict) or data.get("run") != token or data.get("role") != role:
            raise ValueError(f"{role} stale or mislabelled report")
        if data.get("passed") is not True or data.get("error"):
            raise ValueError(f"{role} failed or incomplete: {data.get('phase')} {data.get('error')}")
        ids = tuple(data.get(k) for k in ("host", "client", "actor"))
        if (any(type(v) is not int or v <= 0 for v in ids) or len(set(ids)) != 3 or
                (pair and pair != ids) or data.get("checks") != ["isolated", f"bound-{ids[2]}", "planted"]):
            raise ValueError(f"{role} identities or barriers disagree")
        pair = ids
        numbers(data, "guestZ hostZ startZ endZ started ended maxStep maxGap maxLegDegrees maxAdvance longest")
        if not (data.get("planted") is True and data.get("alwaysAnimate") is True
                and data.get("skin") == "SuppliedIguanodonSkin" and data.get("legs") == "Knee_L,Knee_R"
                and abs(data["guestZ"] - 88) < .1 and abs(data["hostZ"] - 94) < .1
                and abs(data["startZ"] - 100.5) < .05 and abs(data["endZ"] - 104) < .15
                and 0 < data["started"] < data["ended"] and 0 < data["maxStep"] <= .24
                and data["maxGap"] > 0 and data["maxLegDegrees"] > .5
                and data["maxAdvance"] > 0 and data["longest"] >= .5):
            raise ValueError(f"{role} invalid route, continuity or rig")
        if role == "host":
            numbers(data, "guestRangeMargin goalZ")
            if not (data.get("hostSeen") is True and data.get("guestSeen") is False
                    and data["guestRangeMargin"] > 0 and abs(data["goalZ"] - 104) < .05):
                raise ValueError("Observer competition or wrong shelter")
        groups.append(measure(data, role))
    matches = []
    for host in groups[0]:
        for client in groups[1]:
            lo = max(host[0]["z"], client[0]["z"])
            hi = min(host[-1]["z"], client[-1]["z"])
            if hi - lo >= .5 and all(motion(g, lo, hi) for g in (host, client)):
                matches.append((hi-lo, lo, hi))
    if not matches:
        raise ValueError("No common 0.5 m of continuous advancing walk with repeated weighted knee motion")
    distance, lo, hi = max(matches)
    return {"ids": pair, "commonZ": (lo, hi), "metres": distance}


def numbers(row, keys):
    for key in keys.split():
        if not isinstance(row, dict) or type(row.get(key)) not in (int, float) or not math.isfinite(row[key]):
            raise ValueError(f"Missing or invalid {key}")


def angle(a, b):
    vectors = []
    for q in (a, b):
        numbers(q, "x y z w")
        v = [q[k] for k in "xyzw"]
        norm = math.hypot(*v)
        if not .999 < norm < 1.001:
            raise ValueError("Invalid knee rotation")
        vectors.append([n / norm for n in v])
    dot = abs(sum(x*y for x, y in zip(*vectors)))
    return math.degrees(2 * math.acos(min(1, dot)))


def motion(group, lo, hi):
    rows = [r for r in group if lo <= r["z"] <= hi]
    return sum(max(angle(a.get(k), b.get(k)) for k in ("left", "right")) > .5
               for a, b in zip(rows, rows[1:])) >= 2


def measure(data, role):
    rows = data.get("samples")
    if not isinstance(rows, list) or not rows:
        raise ValueError(f"{role} missing samples")
    groups = []
    last = None
    for row in rows:
        numbers(row, "frame group time x y z yaw normalized playback")
        g = row["group"]
        if (type(g) is not int or g < 0 or abs(row["x"] + 109) >= .1 or
                not data["started"] <= row["time"] <= data["ended"]):
            raise ValueError(f"{role} invalid route sample")
        if last:
            dt = row["time"] - last["time"]
            dz = row["z"] - last["z"]
            if dt <= 0 or row["frame"] <= last["frame"] or dz < -.015 or dz > 2.4*dt + .05:
                raise ValueError(f"{role} discontinuous route")
        if g:
            if not (101.5 <= row["z"] <= 103 and row.get("clip") == "Iguanodon_Walk"
                    and row.get("transition") is False and row["playback"] > 0
                    and abs(math.remainder(row["yaw"], 360)) < 5
                    and row.get("mode") == ("FogApproach" if role == "host" else "replica")):
                raise ValueError(f"{role} non-walk counted")
            if last and last["group"] == g:
                if dt > .2 or dz <= 0 or row["normalized"] <= last["normalized"]:
                    raise ValueError(f"{role} gap or stalled clip")
            else:
                if g != len(groups) + 1:
                    raise ValueError(f"{role} reused segment")
                groups.append([])
            groups[-1].append(row)
        last = row
    if abs(rows[0]["z"] - data["startZ"]) > .05 or abs(rows[-1]["z"] - data["endZ"]) > .05:
        raise ValueError(f"{role} missing route endpoints")
    return groups


def run_pair(build):
    build = Path(build).resolve()
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    if not exe.is_file() or "-cs-paired-gait-check".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing development executable or paired-gait hook. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix="paired-gait-")).resolve()
    token = uuid.uuid4().hex
    (folder / f"{token}.start").touch(exist_ok=False)
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role in ROLES:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-paired-gait-check", "-cs-paired-gait-role", role,
                "-cs-paired-gait-run", token, "-cs-paired-gait-dir", str(folder),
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
    print("PASS paired gait", ids)
    return 0


if __name__ == "__main__":
    sys.exit(main())
