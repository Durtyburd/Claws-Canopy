"""Preserve a completed host night before its preview directory is reused."""
import argparse
import csv
import json
from pathlib import Path
from shutil import copy2

from analyze_night import analyze

ROOT = Path(__file__).resolve().parents[2]


def archive(build, seed, contacts=False, moves=False):
    source = build / "WildlifeChecks"
    result = source / "result.txt"
    if not result.read_text(encoding="utf-8-sig").startswith("PASS "):
        raise ValueError("Night has not passed")
    files = [build / "BUILD_INFO.txt", result, source / "night.csv"]
    with files[-1].open(encoding="utf-8-sig", newline="") as stream:
        report = analyze(stream, 1200)
    if report["issues"] or str(report["seed"]) != str(seed):
        raise ValueError("Incomplete night or unexpected seed")
    if contacts or moves:
        names = ["night-contacts.csv", "night-contacts-summary.csv"]
        if moves:
            names.append("night-moves.csv")
        for name in names:
            path = source / name
            with path.open(encoding="utf-8-sig", newline="") as stream:
                if {row["seed"] for row in csv.DictReader(stream)} != {str(seed)}:
                    raise ValueError(f"Missing or mismatched seed in {name}")
            files.append(path)
    destination = ROOT / "prototype-validation" / "nights" / str(seed)
    # Never replace a prior recording, even when the game reuses a seed.
    destination.mkdir(parents=True, exist_ok=False)
    for path in files:
        copy2(path, destination / path.name)
    (destination / "summary.json").write_text(json.dumps(report, indent=2), encoding="utf8")
    return destination


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("build", choices=["WildlifePreview", "CrewPreview"])
    parser.add_argument("seed", type=int)
    parser.add_argument("--contacts", action="store_true")
    parser.add_argument("--moves", action="store_true", help="Require both contact and movement traces")
    args = parser.parse_args()
    print(archive(ROOT / "Builds" / args.build, args.seed, args.contacts, args.moves))
