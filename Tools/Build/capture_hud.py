"""Collect two verified local HUD runs in the preview. Review before promotion."""
from pathlib import Path
import sys
import subprocess
import time
from PIL import Image

build = "RecoveryPrototype" if "--playable" in sys.argv else "CrewPreview" if "--crew" in sys.argv else "WildlifePreview"
root = Path(__file__).resolve().parents[2] / "Builds" / build
checks = root / "HudChecks"


def capture(width, height):
    start = time.time_ns()
    player = subprocess.run([
        str(root / "ClawCanopyPrototype.exe"), "-csdev", "-cs-hud-check",
        "-screen-fullscreen", "0", "-screen-width", str(width), "-screen-height",
        str(height), "-logFile", str(root / f"Hud{height}.log")
    ], cwd=root, timeout=90)
    result = checks / "result.txt"
    report = result.read_text(encoding="utf-8-sig")
    print(report, flush=True)
    lines = report.splitlines()
    if (player.returncode or result.stat().st_mtime_ns < start or len(lines) != 5 or
            not lines[0].startswith(f"PASS {width}x{height} 4/4 ")):
        raise RuntimeError("Incomplete HUD run")
    sheet = Image.new("RGB", (1280, 720))
    for i, name in enumerate(lines[1:]):
        with Image.open(checks / name) as image:
            if image.size != (width, height):
                raise RuntimeError("Unexpected image dimensions")
            sheet.paste(image.resize((640, 360)), ((i % 2)*640, (i // 2)*360))
    sheet.save(checks / f"review-{height}.jpg", quality=93)
    (checks / f"result-{height}.txt").write_text(report, encoding="utf-8")


if __name__ == "__main__":
    capture(1280, 720)
    capture(1920, 1080)
