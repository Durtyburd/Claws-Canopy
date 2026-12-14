"""Read-only PCM comparison. Run with python -B listener_mix.py. No playback or exports."""

from array import array
from math import cos, log10, pi, sin, sqrt
from pathlib import Path
from statistics import median
import sys
import wave

ROOT = Path(__file__).resolve().parents[3] / "Assets/Art/Audio/Resources"
RATE = 24000
HOP = RATE // 20
WINDOW = 3 * HOP
GAITS = {"crouch": 1.42 / 2, "walk": 1.92 / 4, "sprint": 1.92 / 6}


def read(path, channels, frames):
    with wave.open(str(path), "rb") as f:
        if f.getparams()[:4] != (channels, 2, RATE, frames):
            raise ValueError(f"Recheck format and timing for {path}")
        pcm = array("h", f.readframes(frames))
    if sys.byteorder != "little":
        pcm.byteswap()
    return [pcm[i::channels] for i in range(channels)]


def highpass(samples):
    """Second-order 1.5 kHz Butterworth high-pass to examine the sharper contact detail."""
    w = 2*pi*1500/RATE
    a = sin(w)/sqrt(2)
    b = (1+cos(w))/(2*(1+a))
    c, d = 2*cos(w)/(1+a), (1-a)/(1+a)
    x1 = x2 = y1 = y2 = 0
    for x in samples:
        y = b*(x-2*x1+x2)+c*y1-d*y2
        yield y
        x2, x1, y2, y1 = x1, x, y1, y


def energy(samples):
    return sum(v*v for v in samples)


def windows(bed, high):
    # Stereo mean square preserves independent channel energy, including at the seam.
    sums = [0.] * (len(bed[0])//HOP)
    for channel in bed:
        if high:
            channel = array("d", highpass(channel[-HOP:] + channel))[HOP:]
        for i in range(len(sums)):
            sums[i] += energy(channel[i*HOP:(i+1)*HOP])/2
    return [sums[i-2]+sums[i-1]+sums[i] for i in range(len(sums))]


def margins(stems, background, high=False):
    values = []
    for stem in stems:
        onset = stem[:WINDOW]
        power = energy(highpass(onset) if high else onset)
        values.extend(10*log10(power/e) for e in background)
    return sorted(values)


def peak(bed, stems, interval):
    # Illustrative full-level mono duplication, fixed four-take order, one loop.
    # Include overlapping tails at walking and sprint cadence.
    layer = array("i", [0])*len(bed[0])
    for j, start in enumerate(range(0, len(layer), round(interval*RATE))):
        for i, value in enumerate(stems[j % 4][:len(layer)-start]):
            layer[start+i] += value
    return 20*log10(max(abs(a+b) for ch in bed for a,b in zip(ch,layer))/32768)


def main():
    bed = read(ROOT/"ForestNight/ancient_canopy_loop.wav", 2, RATE*20)
    full, bright = windows(bed, False), windows(bed, True)
    print("Loop 150 ms median RMS dBFS", round(10*log10(median(full)/WINDOW/32768**2), 2))
    print("Surface gait | full p05/median dB | below bed % (0/-3 dB) | high median dB | mix peak dBFS")
    for surface in ("leaves", "dirt", "timber"):
        for gait, interval in GAITS.items():
            stems = [read(ROOT/f"ForestSteps/{surface}_{gait}_{i:02}.wav", 1, 13200)[0]
                     for i in range(1, 5)]
            ratios = margins(stems, full)
            detail = margins(stems, bright, True)
            below = [100*sum(v < loss for v in ratios)/len(ratios) for loss in (0,3)]
            print(f"{surface} {gait} | {ratios[len(ratios)//20]:+.1f}/{median(ratios):+.1f} | "
                  f"{below[0]:.1f}/{below[1]:.1f} | {median(detail):+.1f} | {peak(bed,stems,interval):.1f}")


if __name__ == "__main__":
    main()
