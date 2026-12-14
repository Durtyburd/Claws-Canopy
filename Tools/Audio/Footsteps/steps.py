"""Original offline boot contacts. Render mono stems and a stereo listening sequence."""

import math
from pathlib import Path
from random import Random
import sys

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from forest import RATE, TAU, encode, level, silence

OUT = Path(__file__).resolve().parent / "audition"
SURFACES = ("leaves", "timber")
# Audition values only: peak dBFS, heel-to-toe delay, toe strength, step interval.
GAITS = {"walk": (-12, .084, .61, .48),
         "sprint": (-8, .052, .75, .32),
         "crouch": (-20, .133, .86, .71)}


def rustle(x, rng, start, length, strength, low, high, attack):
    """A soft-edged burst of filtered noise, used for sole friction and leaf folds."""
    a = b = 0
    k = 1 - math.exp(-TAU * low / RATE)
    h = 1 - math.exp(-TAU * high / RATE)
    offset = round(start * RATE)
    for i in range(round(length * RATE)):
        t = i / RATE
        n = rng.uniform(-1, 1)
        a += k * (n - a)
        b += h * (n - b)
        x[offset+i] += strength * (b-a) * min(1, t/attack) * (1-t/length)**2


def impact(x, rng, start, strength, pitch, timber, soft):
    """Falling sole pressure plus short damped board modes excited by each contact."""
    offset = round(start * RATE)
    rise = .014 if soft else .0028
    rustle(x, rng, start, .135, strength * 2.4, 58, 480, rise)
    modes = [(89, .041, .75), (152, .022, .36)]
    if timber:
        modes += [(128, .065, .57), (303, .042, .41), (537, .026, .26), (938, .016, .14)]
        rustle(x, rng, start, .055, strength * .55, 530, 3800, rise)
    for hz, decay, gain in modes:
        freq = hz * pitch * rng.uniform(.97, 1.03)
        phase = rng.uniform(-1, 1)
        for i in range(round(.31 * RATE)):
            t = i / RATE
            bend = .0022 * (1 - math.exp(-t/.012)) if hz < 120 else 0
            wave = math.sin(TAU * freq * (t + bend) + phase)
            x[offset+i] += strength * gain * wave * min(1, t/rise) * math.exp(-t/decay) * (1-t/.31)


def step(surface, gait, variant):
    rng = Random(5100 + SURFACES.index(surface)*100 + list(GAITS).index(gait)*10 + variant)
    peak, roll, toe, _ = GAITS[gait]
    x = silence(.55)
    soft = gait == "crouch"
    board = surface == "timber"
    pitch = rng.uniform(.89, 1.10) * (.91 if gait == "sprint" else 1)
    roll *= rng.uniform(.83, 1.13)
    for start, weight in ((.012, 1), (.012 + roll, toe * rng.uniform(.84, 1.12))):
        impact(x, rng, start, weight, pitch, board, soft)
        if board:
            rustle(x, rng, start+.014, .121, .31*weight, 750, 2800, .016)
        else:
            # Dry fragments fold in little clusters under the heel and forefoot.
            rustle(x, rng, start-.009, .22, .73*weight, 620, 5450, .021)
            for _ in range(rng.randint(23, 39)):
                onset = start + rng.random()**1.7 * .144
                strength = weight * rng.uniform(.14, .85) * (.68 if soft else 1)
                rustle(x, rng, onset, rng.uniform(.006, .049), strength,
                       rng.uniform(820, 2600), rng.uniform(3900, 9000), .0011)
    # Remove any DC left by very short pressure transients without hard edges.
    total = sum(x)
    for i in range(len(x)):
        x[i] -= total * (1-math.cos(TAU*i/(len(x)-1))) / (len(x)-1)
    return level([x], peak + rng.uniform(-.7, .5))


def render():
    clips = {}
    mix = [silence(24), silence(24)]
    for surface_index, surface in enumerate(SURFACES):
        for gait_index, (gait, (_, _, _, interval)) in enumerate(GAITS.items()):
            start = surface_index*12 + gait_index*4 + .18
            for v in range(4):
                name = f"{surface}_{gait}_{v+1:02}"
                clips[name] = step(surface, gait, v)
            for j,v in enumerate((1, 2, 3, 4, 2, 1) if gait == "sprint" else (1, 2, 3, 4)):
                offset = round((start + j*interval) * RATE)
                stem = clips[f"{surface}_{gait}_{v:02}"][0]
                for side, channel in enumerate(mix):
                    gain = .95 if side == j % 2 else .78
                    for i, value in enumerate(stem):
                        channel[offset+i] += gain * value
    clips["footstep_comparison"] = mix
    return clips


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    for name, channels in render().items():
        (OUT / (name + ".wav")).write_bytes(encode(channels))
