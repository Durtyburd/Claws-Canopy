"""Offline source evidence for one live solo delivery. Never grades the route."""
import argparse
import csv
import json
import math
from collections import Counter
from pathlib import Path


def samples(path, gaps):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        for row in csv.DictReader(stream):
            if row["event"] != "sample":
                yield row
                return
            if None in row or None in row.values():
                gaps["incomplete row"] += 1
                break
            for key in "frame tick actor driver played ear bed cursor samples hz block buffers outputHz".split():
                row[key] = int(row[key])
            for key in "real dsp sim x z master".split():
                row[key] = float(row[key])
                if not math.isfinite(row[key]):
                    raise ValueError(key)
            for key in "local alive exposed ship jump night playing view paused running".split():
                row[key] = {"True": True, "False": False}[row[key]]
            yield row


def verify(root):
    root = Path(root)
    gaps, flags, starts, clips = Counter(), Counter(), Counter(), Counter()
    legs = []
    report = dict(outcome="unknown", frames=0, terminal=None, gaps=gaps, review=flags,
                  starts=starts, clips=clips, walks=legs, windows=0, advancing=0,
                  phases=Counter(), seated=0, exits=[])
    wild = root / "wildlife.txt"
    if wild.exists():
        meta = dict(line.split("=", 1) for line in wild.read_text(encoding="utf-8-sig").splitlines() if "=" in line)
        report["outcome"] = meta.get("outcome") or "unknown"
        if meta.get("error"):
            gaps["fixture error"] += 1
    else:
        gaps["missing wildlife summary"] += 1
    prev = window = first = leg = None
    mapped = 0
    contacts = 0
    try:
        for r in samples(root / "audio.csv", gaps):
            if r["event"] != "sample":
                report["terminal"] = r["event"]
                if prev and int(r["frame"]) - prev["frame"] not in (0, 1):
                    gaps["terminal frame gap"] += 1
                break
            report["frames"] += 1
            phase = r["phase"]
            report["phases"][phase] += 1
            report["seated"] += int(bool(r["driver"]))
            active = phase != "setup"
            if first is None:
                first = r
            contiguous = prev and r["frame"] == prev["frame"] + 1
            if prev and not contiguous:
                gaps["frame discontinuity"] += 1
            if prev and any(r[k] < prev[k] for k in ("real", "sim", "dsp", "tick")):
                gaps["clock or tick regression"] += 1
                contiguous = False
            if not r["local"] or not r["actor"] or r["actor"] != first["actor"]:
                gaps["operator identity"] += 1
                contiguous = False
            if active and (not r["view"] or not r["ear"]):
                gaps["local listener unavailable"] += 1
            if active and (r["paused"] or r["master"] <= 0):
                gaps["paused or muted"] += 1
            if active and not r["night"]:
                gaps["outside active night"] += 1
            changed = active and prev and prev["phase"] != "setup" and any(
                    r[k] != prev[k] for k in ("bed", "ear", "hz", "samples", "outputHz"))
            if changed:
                gaps["source, listener or format changed"] += 1

            # Compare accumulated DSP time against the loop phase. The rendering
            # clock can advance many frames between two mixer blocks.
            valid = (r["bed"] and r["running"] and 0 <= r["cursor"] < r["samples"]
                     and min(r["hz"], r["outputHz"], r["block"], r["buffers"]) > 0)
            if active and r["night"] and not valid:
                gaps["canopy unavailable"] += 1
            if changed or not contiguous or not active or not r["night"] or r["paused"] or not valid:
                window = None
            if active and r["night"] and valid and not r["paused"]:
                window = window or r
                elapsed = r["dsp"] - window["dsp"]
                tolerance = max(.05, (r["buffers"] + 2) * r["block"] / r["outputHz"])
                span = max(.25, 3 * tolerance)
                if elapsed >= span:
                    report["windows"] += 1
                    advance = (r["cursor"] - window["cursor"]) % r["samples"]
                    expected = elapsed * r["hz"]
                    if expected >= r["samples"] - tolerance * r["hz"]:
                        gaps["ambiguous full loop"] += 1
                    elif abs(advance - expected) > tolerance * r["hz"]:
                        flags["canopy cursor mismatch"] += 1
                    else:
                        report["advancing"] += 1
                    window = r
                elif r["real"] - window["real"] > 2 * span:
                    gaps["DSP clock lag or stall"] += 1
                    window = r

            eligible = (r["alive"] and r["exposed"] and not r["driver"] and not r["jump"]
                        and not r["ship"] and r["night"] and not r["paused"])
            distance = math.hypot(r["x"] - prev["x"], r["z"] - prev["z"]) if contiguous else 0
            if contiguous and prev["driver"] and not r["driver"]:
                report["exits"].append(dict(frame=r["frame"], tick=r["tick"], metres=round(distance, 3)))
            count = 0
            if r["played"] < 0:
                gaps["missing step source"] += 1
            elif contiguous and prev["played"] >= 0:
                delta = r["played"] - prev["played"]
                if delta not in (0, 1):
                    gaps["step counter discontinuity"] += 1
                elif active and delta:
                    count = 1
                    starts[phase] += 1
                    clips[r["clip"]] += 1
                    if not eligible or prev["driver"] or distance >= 1.4:
                        flags["start while gated or relocated"] += 1
                    if phase in ("reel", "secure", "unload", "loose", "launch", "wait", "retry", "confirm"):
                        flags["start in expected idle phase"] += 1
                    if not r["playing"]:
                        gaps["request without observed active source"] += 1
                    if r["surface"] == "Unknown" or not r["clip"].startswith(r["surface"].lower() + "_"):
                        flags["clip and support differ"] += 1

            if phase == "walk" and leg is None:
                leg = dict(frame=r["frame"], metres=0., starts=0, surfaces=Counter())
                legs.append(leg)
            if phase not in ("walk", "pause", "arrive"):
                leg = None
            if leg is not None:
                leg["starts"] += count
                leg["surfaces"][r["surface"]] += 1
                if eligible and contiguous and distance < 1.4:
                    leg["metres"] += distance
            if leg is None or not eligible or not contiguous or distance >= 1.4 or r["surface"] == "Unknown":
                mapped = contacts = 0
            else:
                mapped += distance
                contacts += count
                if mapped >= 4 and not contacts:
                    flags["four mapped metres without start"] += 1
                if mapped >= 4:
                    mapped = contacts = 0
            prev = r
    except (OSError, ValueError, KeyError, TypeError, csv.Error) as exc:
        gaps["unreadable observation"] += 1
        report["detail"] = str(exc)
    if report["terminal"] != "end":
        gaps["no clean observer end"] += 1
    if not report["windows"]:
        gaps["no usable canopy interval"] += 1
    if not legs:
        gaps["no walking interval"] += 1
    elif not any(leg["starts"] for leg in legs):
        gaps["no positive walking evidence"] += 1
    if prev:
        report["last"] = [prev["frame"], prev["tick"], prev["phase"]]
        report["seconds"] = {k: round(prev[k] - first[k], 4) for k in ("real", "sim", "dsp")}
    for walk in legs:
        walk["metres"] = round(walk["metres"], 3)
    return report


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder", type=Path)
    print(json.dumps(verify(parser.parse_args().folder), indent=2))
