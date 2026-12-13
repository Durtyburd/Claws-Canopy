"""Summarize one fixed-roster WildlifeCheck recording without importing Unity."""
import argparse
import csv
import json
import math
from collections import Counter, defaultdict
from pathlib import Path

FIELDS = "seed seconds species id alive predation hunger thirst state walkingStuckSeconds".split()
MAX_GAP = 1.5  # One-second sampling plus frame scheduling tolerance.


def analyze(stream, duration=1200):
    """Return observed outcomes. The CSV has no expiry marker, so duration is a coverage check."""
    rows = csv.DictReader(stream)
    if rows.fieldnames != FIELDS:
        raise ValueError("Expected WildlifeCheck night.csv header")
    if not math.isfinite(duration) or duration <= 0:
        raise ValueError("Expected positive night length")
    issues = Counter()
    roster, frames = {}, defaultdict(dict)
    seed = None
    for row in rows:
        try:
            key = int(row["id"])
            current = int(row["seed"])
            t, h, d, stall = (float(row[k]) for k in
                              ("seconds", "hunger", "thirst", "walkingStuckSeconds"))
            alive, killed = ({"True": True, "False": False}[row[k]] for k in ("alive", "predation"))
            species = row["species"]
            if (not species or not row["state"] or None in row or key <= 0 or
                    not all(math.isfinite(n) and n >= 0 for n in (t, h, d, stall)) or
                    max(h, d) > 1 or (alive and killed)):
                raise ValueError()
        except (TypeError, ValueError, KeyError):
            issues["invalid rows"] += 1
            continue
        if seed is not None and seed != current:
            raise ValueError("Multiple night seeds in one file")
        seed = current
        if roster.setdefault(key, species) != species:
            raise ValueError(f"Species changed for ID {key}")
        sample = (alive, killed, h, d, stall)
        if frames[t].setdefault(key, sample) != sample:
            issues["conflicting samples"] += 1
    if not frames:
        raise ValueError("No usable samples")

    times = sorted(frames)
    if times[0] != 0:
        issues["missing start"] += 1
    if not duration - MAX_GAP <= times[-1] <= duration + MAX_GAP:
        issues["duration mismatch"] += 1
    victims, dead = set(), set()
    previous_stall, streaks, longest = {}, Counter(), {}
    previous = None
    snapshot = None
    for t in times:
        frame = frames[t]
        if previous is not None and t - previous > MAX_GAP:
            issues["time gaps"] += 1
            previous_stall.clear()
        previous = t
        if len(frame) == len(roster):
            snapshot = t
        else:
            issues["missing actor rows"] += len(roster) - len(frame)
        for key in previous_stall.keys() - frame.keys():
            del previous_stall[key]
        for key, (alive, killed, _, _, stall) in frame.items():
            if killed:
                victims.add(key)
            if not alive:
                dead.add(key)
            elif key in dead:
                issues["alive after death"] += 1
            if alive and stall >= 5:
                if key not in previous_stall or stall < previous_stall[key]:
                    streaks[key] += 1
                previous_stall[key] = stall
                longest[key] = max(stall, longest.get(key, 0))
            else:
                previous_stall.pop(key, None)

    # Never count an omitted final row as a death. Use one coherent pre-cleanup frame.
    result = {}
    for species in sorted(set(roster.values())):
        ids = {key for key in roster if roster[key] == species}
        alive = hungry = thirsty = None
        if snapshot is not None:
            last = frames[snapshot]
            living = [last[k] for k in ids if last[k][0]]
            alive = len(living)
            hungry = sum(s[2] >= .67 for s in living)
            thirsty = sum(s[3] >= .72 for s in living)
        result[species] = dict(observed=len(ids), survivors=alive, hungry=hungry, thirsty=thirsty,
                               predation_victims=sorted(ids & victims),
                               stall_episodes=sum(streaks[k] for k in ids),
                               longest_stall_seconds=max(longest.get(k, 0) for k in ids))
    return dict(seed=seed, coverage="incomplete" if issues else "expected duration covered",
                issues=dict(issues), last_sample=times[-1], survivor_snapshot=snapshot,
                unique_predation_deaths=len(victims), species=result)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file", type=Path)
    parser.add_argument("--seconds", type=float, default=1200, help="Expected night length in seconds")
    args = parser.parse_args()
    try:
        with args.file.open(encoding="utf-8-sig", newline="") as stream:
            report = analyze(stream, args.seconds)
    except (OSError, ValueError, csv.Error) as exc:
        parser.error(str(exc))
    print(json.dumps(report, indent=2))
    return 1 if report["issues"] else 0


if __name__ == "__main__":
    raise SystemExit(main())
