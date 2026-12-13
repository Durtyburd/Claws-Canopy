"""Opt-in Windows development wildlife pair. Run only after installing the documented hooks."""
import argparse
import json
import math
from pathlib import Path
import os
import subprocess
import sys
import tempfile
import time
import uuid


BUILD = Path(__file__).resolve().parents[2] / "Builds" / "WildlifePreview"
PHASES = ("live", "death", "feed", "release", "refeed", "interrupted", "finalfeed", "fatal")
CHECKS = {"host": "WildlifeChecks", "observer": "ObserverChecks"}
FLAG = "-cs-wildlife-evidence"


def new_run():
    token = uuid.uuid4().hex
    root = Path(tempfile.gettempdir()).resolve() / ("wildlife-pair-" + token)
    root.mkdir(exist_ok=False)
    (root / "run.txt").write_text(token, encoding="ascii")
    return root, token


def require(condition, message):
    if not condition:
        raise ValueError(message)


def verify(root, token):
    """Validate independently written samples. Only the host sees the actual AI target."""
    require(root.name == "wildlife-pair-" + token and
            (root / "run.txt").read_text(encoding="ascii") == token, "Wrong run ticket")
    pair = None
    initial = None
    for i, phase in enumerate(PHASES):
        for role in CHECKS:
            key = f"{role}-{phase}"
            row = json.loads((root / f"{key}.json").read_text(encoding="utf-8-sig"))
            require(isinstance(row, dict) and row.get("run") == token and
                    row.get("role") == role and row.get("phase") == phase, f"{key}: stale or wrong phase")
            predator, prey, cargo = (row.get(k) for k in ("predator", "prey", "cargo"))
            require(all(type(n) is int and n > 0 for n in (predator, prey)) and predator != prey
                    and isinstance(cargo, str) and cargo.strip(), f"{key}: invalid identity")
            health = row.get("health")
            require(type(health) in (int, float) and math.isfinite(health), f"{key}: invalid health")
            if pair is None:
                pair, initial = (predator, prey, cargo), health
                require(initial > 1, "Predator cannot survive the nonlethal interruption")
            require(pair == (predator, prey, cargo), f"{key}: changed predator, prey or cargo")
            require(row.get("preyDead") is (i > 0) and row.get("predatorDead") is (phase == "fatal")
                    and health == (0 if phase == "fatal" else initial - int(i >= 5)), f"{key}: death or damage")
            require(row.get("value") == (90 if not i else 68 if i <= 2 else 54), f"{key}: salvage")
            meal = row.get("meal")
            expected = "Feed" if phase in ("feed", "refeed", "finalfeed") else "Rest"
            require(meal == expected or (phase == "death" and meal == "Feed"), f"{key}: meal state")
            require(row.get("target") == (prey if role == "host" and meal == "Feed" else 0),
                    f"{key}: incorrect feeding target")
    for role, checks in CHECKS.items():
        report = (root / checks / "result.txt").read_text(encoding="utf-8-sig")
        require(report.startswith("PASS "), f"{role} failed: {report[:400]}")
    return pair


def wait_for(players, folder, ready, seconds):
    end = time.monotonic() + seconds
    while True:
        for role, child in players.items():
            code = child.poll()
            if code is not None and (code != 0 or ready):
                raise RuntimeError(f"{role} exited with {code}. See {folder / (role + '.log')}")
        if ready and (folder / "WildlifeChecks" / "ready.txt").is_file():
            return
        if not ready and all(child.poll() is not None for child in players.values()):
            for role, child in players.items():
                require(child.returncode == 0, f"{role} failed with {child.returncode}")
            return
        if time.monotonic() >= end:
            remaining = [role for role, child in players.items() if child.poll() is None]
            missing = next((f"{role}-{phase}" for phase in PHASES for role in CHECKS
                            if not (folder / f"{role}-{phase}.json").is_file()), "fixture completion")
            raise TimeoutError(f"Timeout awaiting {'host readiness' if ready else missing}, "
                               f"running={remaining}, logs={folder}")
        time.sleep(.2)


def run(build):
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    require(FLAG.encode("utf-16le") in dll.read_bytes(), "Missing evidence helper. No players launched.")
    folder, token = new_run()
    print("Evidence", folder, flush=True)
    players = {}
    try:
        for role, flag in (("host", "-cs-paired"), ("observer", "-cs-observe")):
            players[role] = subprocess.Popen([
                str(build / "ClawCanopyPrototype.exe"), "-csdev", "-cs-wildlife-check",
                flag, FLAG, token, "-screen-fullscreen", "0", "-screen-width", "960",
                "-screen-height", "540", "-logFile", str(folder / f"{role}.log")
            ], cwd=build, env=dict(os.environ, TMP=str(folder.parent), TEMP=str(folder.parent)))
            if role == "host":
                wait_for(players, folder, True, 45)
        wait_for(players, folder, False, 140)
        predator, prey, cargo = verify(folder, token)
        print(f"PASS staged pair predator={predator} prey={prey} cargo={cargo}")
    finally:
        # Only handles from this invocation are eligible for teardown.
        for child in players.values():
            if child.poll() is None:
                child.terminate()
        for child in players.values():
            try:
                child.wait(timeout=10)
            except subprocess.TimeoutExpired:
                child.kill()
                child.wait(timeout=5)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--build", type=Path, default=BUILD)
    args = parser.parse_args()
    try:
        run(args.build.resolve())
    except (OSError, RuntimeError, ValueError, subprocess.SubprocessError) as error:
        print("FAIL", error, file=sys.stderr)
        sys.exit(1)
