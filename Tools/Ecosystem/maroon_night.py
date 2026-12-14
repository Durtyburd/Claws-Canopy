"""Offline trace superposition, not a Unity night replay or a prediction of recoveries."""
import argparse
import csv
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PERF = ROOT / "Builds/CrewPreview/MaroonPerf/20261214-060336-588-UTC.csv"
NIGHTS = ROOT / "prototype-validation/nights"
HZ, SECONDS, WIDTH, PAIRS = 50, 1200, 130, 20


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        yield from csv.DictReader(stream)


def traces(path):
    samples = [[[] for _ in range(PAIRS)] for _ in range(2)]
    for row in rows(path):
        if row["warmup"] == "True":
            continue
        pair, arm = int(row["pair"])-2, int(row["arm"])
        if not (0 <= pair < PAIRS and arm in (0, 1) and
                int(row["order"]) == (pair+arm)%2 and row["warmup"] == "False"):
            raise ValueError("Unexpected pair or arm order")
        ticks = samples[arm][pair]
        if int(row["tick"]) != len(ticks) or (len(ticks)==WIDTH-1 and int(row["steps"]) != arm*27):
            raise ValueError("Unexpected tick sequence or outcome")
        ticks.append(round(float(row["elapsedUs"])*1000))
    if any(len(t) != WIDTH for group in samples for t in group):
        raise ValueError("Missing measured ticks")
    return samples


def workload(folder):
    if not (folder / "result.txt").read_text(encoding="utf-8-sig").startswith("PASS"):
        raise ValueError(f"{folder.name} missing completion")
    frames = {}
    for r in rows(folder / "night.csv"):
        frame = frames.setdefault(float(r["seconds"]), {})
        if r["species"] != "Compsognathus":
            continue
        actor = int(r["id"])
        if actor in frame or r["seed"] != folder.name:
            raise ValueError("Duplicate actor or unexpected seed")
        frame[actor] = float(r["walkingStuckSeconds"]) if r["alive"]=="True" else 0
    roster = sorted(frames[0.0])
    if not roster or len(roster)>PAIRS or not SECONDS-2 <= max(frames) < SECONDS:
        raise ValueError("Unexpected roster or time coverage")
    events, previous, busy = [], {}, {}
    last = 0
    for seconds, frame in sorted(frames.items()):
        if sorted(frame) != roster or seconds-last >= 2:
            raise ValueError("Incomplete sampling")
        last = seconds
        tick = int(seconds*HZ+.5)
        for position, actor in enumerate(roster):
            duration = frame[actor]
            if duration > 0 and (not previous.get(actor) or duration < previous[actor]):
                if tick < busy.get(actor, 0):
                    raise ValueError("Overlapping windows for one actor")
                events.append((tick,position))
                busy[actor] = tick+WIDTH
        previous = frame
    return len(roster), events


def overlay(events, samples):
    # Pick a different paired trace per animal, rotate assignments together.
    # Only model active windows. Truncate the last one at night expiry.
    active = {}
    for start, actor in events:
        for i in range(start, min(start+WIDTH, HZ*SECONDS)):
            active[i] = active.get(i,0)+1
    peaks = []
    for group in samples:
        maximum = 0
        for offset in range(PAIRS):
            costs = {}
            for start, actor in events:
                for i, ns in enumerate(group[(actor+offset)%PAIRS]):
                    if start+i >= HZ*SECONDS:
                        break
                    costs[start+i] = costs.get(start+i,0)+ns
            maximum = max(maximum,max(costs.values(),default=0))
        peaks.append(maximum/1e6)
    return len(active), max(active.values(),default=0), *peaks


if __name__=="__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--perf", type=Path, default=PERF)
    parser.add_argument("--nights", type=Path, default=NIGHTS)
    args = parser.parse_args()
    samples = traces(args.perf)
    files = sorted(args.nights.glob("*/night.csv"))
    if not files:
        parser.error("No archives")
    print("SIMULATED window costs only, measured timings from one shelf")
    print("seed actors events activeTicks maxConcurrent baselinePeakMs extendedPeakMs")
    for path in files:
        actors, events = workload(path.parent)
        print(path.parent.name, actors, len(events), *overlay(events,samples))
    print("Synthetic synchronized five:",overlay([(0,i) for i in range(5)],samples))
