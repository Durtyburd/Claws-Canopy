"""Run two local development players against the isolated forest preview."""
from pathlib import Path
import subprocess
import time
import sys

BUILD = "RecoveryPrototype" if "--playable" in sys.argv else "WildlifePreview"
ROOT = Path(__file__).resolve().parents[2] / "Builds" / BUILD


def run():
    started = time.time_ns()
    players = {}
    try:
        for role, flag in (("Wildlife", "-cs-paired"), ("Observer", "-cs-observe")):
            players[role] = subprocess.Popen([
                str(ROOT / "ClawCanopyPrototype.exe"), "-csdev", "-cs-wildlife-check", flag,
                "-screen-fullscreen", "0", "-screen-width", "960", "-screen-height", "540",
                "-logFile", str(ROOT / (role + ".log"))
            ], cwd=ROOT)
            if role == "Wildlife":
                ready = ROOT / "WildlifeChecks" / "ready.txt"
                deadline = time.monotonic() + 45
                while not ready.exists() or ready.stat().st_mtime_ns < started:
                    if players[role].poll() is not None or time.monotonic() >= deadline:
                        raise RuntimeError("Host failed to start. See Wildlife.log")
                    time.sleep(.2)
        for role, player in players.items():
            code = player.wait(timeout=140)
            result = ROOT / (role + "Checks") / "result.txt"
            report = result.read_text(encoding="utf-8-sig")
            print(role, report, flush=True)
            if code or result.stat().st_mtime_ns < started or not report.startswith("PASS"):
                raise RuntimeError(role + " check failed")
    finally:
        for player in players.values():
            if player.poll() is None:
                player.terminate()
                player.wait(timeout=10)


if __name__ == "__main__":
    run()
