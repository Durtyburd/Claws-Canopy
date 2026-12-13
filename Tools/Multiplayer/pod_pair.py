"""Launch local development players. Countdown uses three and switch uses four."""
import argparse
import json
from pathlib import Path
import subprocess
import tempfile
import time


BUILD = Path(__file__).resolve().parents[2] / "Builds" / "RecoveryPrototype"
CASES = {
    "exit": ("deploy", "seat_exclusive", "stand", "walk"),
    "occupied": ("blocked_lane", "alternate_lane", "walk"),
    "disconnect": ("pilot_seated", "countdown", "disconnect"),
    "late": ("active_night", "spectate", "settlement", "next_deploy"),
    "countdown": ("countdown", "spectate", "settlement", "next_deploy"),
    "switch": ("roster", "removed", "settlement", "next_deploy"),
}


def verify(folder, case, role):
    report = json.loads((folder / f"{role}.json").read_text(encoding="utf-8-sig"))
    required = list(CASES[case])
    if case == "switch":
        if role in ("alpha", "beta"):
            required = ["roster", "disconnect"]
        elif role == "client":
            required.extend(["observer_view", "left", "right", "wrap", "held",
                             "menu", "unviewed", "fallback", "restored"])
    if role == "outside":
        required = ["countdown", "spectate", "disconnect"]
    if role == "client" and case in ("late", "countdown"):
        required.append("observer_view")
    if case == "disconnect" and role == "host":
        required.extend(["removed", "timer_cancelled", "seat_reused"])
    if report.get("case") != case or report.get("role") != role:
        raise ValueError(f"Wrong report for {case} {role}")
    if report.get("pass") is not True:
        raise ValueError(f"{role} failed: {report}")
    for check in required:
        if report.get("checks", {}).get(check) is not True:
            raise ValueError(f"{role} missing or failed {check}")


def run(build, case):
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    if "-cs-pod-check".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing -cs-pod-check hook. No players launched.")
    if case == "switch" and "-cs-pod-beta".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing switch fixture. No players launched.")
    folder = Path(tempfile.mkdtemp(prefix=f"pod-{case}-")).resolve()
    print("Evidence", folder, flush=True)
    players = {}
    try:
        roles = [("host", "-cs-paired")]
        if case == "countdown":
            roles.append(("outside", "-cs-outside"))
        if case == "switch":
            roles.extend([("alpha", "-cs-pod-alpha"), ("beta", "-cs-pod-beta")])
        roles.append(("client", "-cs-observe"))
        for role, flag in roles:
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-pod-check", flag, "-cs-pod-case", case,
                "-cs-pod-dir", str(folder), "-screen-fullscreen", "0",
                "-screen-width", "960", "-screen-height", "540",
                "-logFile", str(folder / f"{role}.log")
            ], cwd=build)
            if role != "client":
                marker = "outside.txt" if role == "host" and case == "countdown" else "ready.txt"
                if case == "switch":
                    marker = {"host": "alpha.txt", "alpha": "beta.txt", "beta": "ready.txt"}[role]
                deadline = time.monotonic() + 45
                while not (folder / marker).is_file():
                    if any(p.poll() is not None for p in players.values()) or time.monotonic() >= deadline:
                        raise RuntimeError(f"Missing {marker} after starting {role}")
                    time.sleep(.2)
        deadline = time.monotonic() + 140
        pending = set(players)
        while pending:
            for role in list(pending):
                code = players[role].poll()
                if code is None:
                    continue
                if code:
                    raise RuntimeError(f"{role} exited with {code}")
                verify(folder, case, role)
                pending.remove(role)
            if pending and time.monotonic() >= deadline:
                raise TimeoutError(f"Waiting for {pending}")
            time.sleep(.2)
        print("PASS", case)
    finally:
        for player in players.values():
            if player.poll() is None:
                player.terminate()
                player.wait(timeout=10)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case", choices=CASES)
    parser.add_argument("--build", type=Path, default=BUILD)
    args = parser.parse_args()
    run(args.build.resolve(), args.case)
