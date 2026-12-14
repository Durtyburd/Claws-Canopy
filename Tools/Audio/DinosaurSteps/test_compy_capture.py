"""Read-only replay of 072517-063. Every destructive control uses a private copy."""
from array import array
from hashlib import sha256
from pathlib import Path

from verify_dino_mix import ROOT, compare, identify, interpolate, require, stereo


RUN = (Path(__file__).resolve().parents[3] / "Builds/CrewPreview/CompyMixChecks"
       / "20261214-072517-063-UTC")


def rejected(label, events, rows, rate, reason):
    try:
        compare(events, rows, rate, compy=True)
    except ValueError as error:
        require(reason in str(error), f"{label} failed for unrelated reason: {error}")
        print(f"PASS rejected {label}: {error}")
        return
    raise AssertionError(f"False acceptance: {label}")


def main():
    wav, log = RUN/"listener.wav", RUN/"steps.tsv"
    require(sha256(wav.read_bytes()).hexdigest() ==
            "4e7bc26a9703c862c9437cad9f7ec0f68f640cc7be0251db78338d1d4bc5789c", "Changed PCM fixture")
    require(sha256(log.read_bytes()).hexdigest() ==
            "ba205490bda5132228e9da5a41607ea02920c2b076d96d3abef9e8aa907867a6", "Changed event fixture")
    rows = [line.split("\t") for line in log.read_text(encoding="utf-8-sig").splitlines()]
    ears, rate = stereo(wav)
    require(rate == 48000 and len(ears[0]) == 8*rate, "Unexpected recording format")
    (phase, speed, gain), events = identify(ears, rate, compy=True)
    compare(events, rows, rate, compy=True)
    require([r[2] for r in rows] == ["19"]*3 and [r[6] for r in rows] == ["4","3","4"],
            "Unexpected actor or contacts")
    print("PASS actual capture", [(e[1], round(e[4], 2)) for e in events])

    def copy_rows():
        return [r.copy() for r in rows]

    bad = copy_rows()
    bad[1][7] = "walk"
    rejected("gait label", events, bad, rate, "disagrees")
    bad[1][1] = "Compsognathus_walk_1"
    bad[1][6] = "1"
    rejected("internally consistent wrong gait", events, bad, rate, "matched Compsognathus_run_1")
    bad = copy_rows()
    bad[1][2] = "20"
    rejected("different actor", events, bad, rate, "Actor or send sequence")
    bad = copy_rows()
    bad[0], bad[2] = bad[2], bad[0]  # Same take, wrong order.
    rejected("reversed sends", events, bad, rate, "Actor or send sequence")
    bad = copy_rows()
    del bad[1]
    rejected("missing log entry", events, bad, rate, "three logged starts")

    # Preserve recorded PCM outside the edited windows. Replace audio inside
    # with the original canopy at the fitted listener clock, phase and gain.
    bed, hz = stereo(ROOT/"ForestNight/ancient_canopy_loop.wav")
    for label, start, end, expected in [
            ("missing middle onset", events[1][0]-.01, events[2][0]-.01, [events[0][1], events[2][1]]),
            ("canopy only", 0, 8, [])]:
        edited = [ear[:] for ear in ears]
        lo, hi = round(start*rate), round(end*rate)
        for ear, channel in zip(edited, bed):
            ear[lo:hi] = array("h", (round(gain*interpolate(channel, (phase+i*speed/rate)*hz))
                                     for i in range(lo, hi)))
        _, hits = identify(edited, rate, compy=True)
        require([hit[1] for hit in hits] == expected, f"Unexpected PCM detections for {label}")
        rejected(label, hits, rows, rate, f"{len(expected)} matches for 3 starts")


if __name__ == "__main__":
    main()
