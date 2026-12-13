"""Launch local development players. Countdown uses three and switch uses four."""
import argparse
import json
import math
from pathlib import Path
import re
import subprocess
import sys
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
    "host-loss": ("observer_view", "authority_clear", "spectator_clear", "lobby", "reconnected"),
}


def verify(folder, case, role):
    report = json.loads((folder / f"{role}.json").read_text(encoding="utf-8-sig"))
    if not isinstance(report, dict) or not isinstance(report.get("checks"), dict):
        raise ValueError(f"Malformed report for {case} {role}")
    required = list(CASES[case])
    if case == "host-loss" and role == "fresh":
        required = ["fresh_ship", "reconnected"]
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


def verify_disconnect_poses(folder):
    """Cross-check seated pilot samples independently of the legacy role JSON."""
    try:
        pilot = int((folder / "client.id").read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as error:
        raise ValueError("UNVERIFIED stable-350ms: missing or invalid client.id") from error
    reference = None
    for role, field in (("host", "sentQ"), ("client", "receivedQ")):
        try:
            lines = (folder / f"{role}.log").read_text(encoding="utf-8-sig", errors="replace").splitlines()
        except OSError as error:
            raise ValueError(f"UNVERIFIED stable-350ms: cannot read {role}.log") from error
        found = False
        for line in lines:
            # An earlier stable standing pose and the host's later seat reuse
            # are different observations. Never substitute either for the pilot.
            if not line.startswith(f"PodPose disconnect/{role} "):
                continue
            match = re.search(rf" stable-350ms {pilot} pos=\(([^)]+)\) chair=2 ", line)
            if not match:
                continue
            baseline = re.search(rf" {field}=\(([^)]+)\)", line)
            precision = re.search(r" step=(\S+)", line)
            if not baseline or not precision:
                raise ValueError(f"UNVERIFIED stable-350ms: {role} missing {field} or step")
            pos = tuple(map(float, match[1].split(",")))
            quantized = tuple(map(int, baseline[1].split()))
            step = float(precision[1])
            if (len(pos) != 3 or len(quantized) != 3 or not all(map(math.isfinite, pos))
                    or not math.isfinite(step) or step <= 0):
                raise ValueError(f"Invalid stable-350ms values in {role}.log")
            # World positions print to two decimals. Allow half a printed unit
            # plus half the quantization step and a small floating-point margin.
            if any(abs(x - q * step) > step / 2 + .005001 for x, q in zip(pos, quantized)):
                raise ValueError(f"stable-350ms {role} position {pos} disagrees with {field} {quantized}")
            if reference is None:
                reference = pos, quantized, step
            expected, sent, scale = reference
            if scale != step or sent != quantized or any(abs(a - b) > .010001 for a, b in zip(expected, pos)):
                raise ValueError(f"stable-350ms pilot {pilot} mismatch: host {reference}, "
                                 f"{role} {(pos, quantized, step)}")
            found = True
        if not found:
            raise ValueError(f"UNVERIFIED stable-350ms: {role} missing pilot {pilot} in chair 2")


def wait_marker(folder, marker, players, seconds=45):
    deadline = time.monotonic() + seconds
    while True:
        for role, child in players.items():
            code = child.poll()
            if code is not None:
                raise RuntimeError(f"{role} exited with {code} before {marker}")
        if (folder / marker).is_file():
            return
        if time.monotonic() >= deadline:
            raise TimeoutError(f"Missing {marker}")
        time.sleep(.2)


def lose_host(folder, players):
    # Never resolve a PID, process name or port to a target. Only use the Popen
    # handle created for this run, after both roles have confirmed the session.
    wait_marker(folder, "host-armed", players)
    wait_marker(folder, "client-armed", players)
    host = players["host"]
    host.terminate()
    code = host.wait(timeout=10)
    if code == 0:
        raise RuntimeError("Original host exited cleanly during loss test")
    del players["host"]
    (folder / "host-ended").write_text(f"launcher termination, exit {code}", encoding="utf-8")
    wait_marker(folder, "client-offline", players, 60)


def run(build, case, folder=None):
    exe = build / "ClawCanopyPrototype.exe"
    assembly = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    if "-cs-pod-check".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing -cs-pod-check hook. No players launched.")
    if case == "switch" and "-cs-pod-beta".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing switch fixture. No players launched.")
    if case == "host-loss" and "-cs-pod-fresh".encode("utf-16le") not in assembly.read_bytes():
        raise RuntimeError("Missing host-loss fixture. No players launched.")
    if folder is None:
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
        if case == "host-loss":
            roles.append(("fresh", "-cs-pod-fresh"))
        for role, flag in roles:
            if role == "fresh":
                lose_host(folder, players)
            players[role] = subprocess.Popen([
                str(exe), "-csdev", "-cs-pod-check", flag, "-cs-pod-case", case,
                # Inherit the user's display mode rather than persisting test dimensions.
                "-cs-pod-dir", str(folder),
                "-logFile", str(folder / f"{role}.log")
            ], cwd=build)
            if role not in ("client", "fresh"):
                marker = "outside.txt" if role == "host" and case == "countdown" else "ready.txt"
                if case == "switch":
                    marker = {"host": "alpha.txt", "alpha": "beta.txt", "beta": "ready.txt"}[role]
                wait_marker(folder, marker, players)
        deadline = time.monotonic() + 140
        pending = set(players)
        while pending:
            for role in list(pending):
                code = players[role].poll()
                if code is None:
                    continue
                if code:
                    log = folder / f"{role}.log"
                    reason = ""
                    if log.is_file():
                        for line in log.read_text(encoding="utf-8", errors="replace").splitlines():
                            if f"Pod {role} failed at " in line:
                                reason = f" - {line.strip()}"
                    raise RuntimeError(f"{role} exited with {code}{reason}")
                verify(folder, case, role)
                pending.remove(role)
            if pending and time.monotonic() >= deadline:
                raise TimeoutError(f"Waiting for {pending}")
            time.sleep(.2)
        if case == "disconnect":
            verify_disconnect_poses(folder)
        print("PASS", case)
    finally:
        for player in players.values():
            if player.poll() is None:
                player.terminate()
                player.wait(timeout=10)


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    selection = parser.add_mutually_exclusive_group(required=True)
    selection.add_argument("case", nargs="?", choices=CASES)
    selection.add_argument("--suite", action="store_true",
                           help="Run all cases sequentially, including abrupt loss of a test host.")
    parser.add_argument("--build", type=Path, default=BUILD)
    parser.add_argument("--summary", type=Path, help="Write per-case CI results to this JSON file.")
    args = parser.parse_args(argv)
    build = args.build.resolve()
    cases = list(CASES) if args.suite else [args.case]
    results = []
    for case in cases:
        folder = Path(tempfile.mkdtemp(prefix=f"pod-{case}-")).resolve()
        item = {"case": case, "evidence": str(folder), "pass": False}
        started = time.monotonic()
        try:
            run(build, case, folder)
            item["pass"] = True
        except (OSError, RuntimeError, ValueError, subprocess.SubprocessError) as error:
            item["error"] = str(error)
            print(f"FAIL {case}: {error} [{folder}]", file=sys.stderr, flush=True)
        item["seconds"] = round(time.monotonic() - started, 3)
        results.append(item)

    failed = [item for item in results if not item["pass"]]
    print(f"Pod regression: {len(results) - len(failed)}/{len(results)} passed", flush=True)
    for item in failed:
        print(f"  {item['case']}: {item['error']} [{item['evidence']}]", file=sys.stderr)
    if args.summary:
        args.summary.parent.mkdir(parents=True, exist_ok=True)
        report = {"build": str(build), "pass": not failed, "failed": len(failed), "results": results}
        args.summary.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8")
    return int(bool(failed))


if __name__ == "__main__":
    sys.exit(main())
