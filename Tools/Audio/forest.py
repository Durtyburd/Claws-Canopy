"""Offline atmospheric studies. Run with Python 3.10+ to write audition WAVs beside this script."""

import io
import math
import random
import sys
import wave
from array import array
from pathlib import Path

RATE = 24000
OUT = Path(__file__).resolve().parent / "audition"
TAU = math.tau


def silence(seconds):
    return array("d", [0]) * round(seconds * RATE)


def envelope(t, length, rise, fall):
    return math.sin(math.pi / 2 * min(1, t / rise, (length - t) / fall)) ** 2


def wind(seed, seconds):
    """Difference of two smoothed noise bands with slowly moving cavity resonances."""
    rng = random.Random(seed)
    samples = silence(seconds)
    low = mid = high = slow = fast = 0
    for i in range(len(samples)):
        t = i / RATE
        n = rng.uniform(-1, 1)
        low += .018 * (n - low)
        mid += .075 * (n - mid)
        high += .47 * (n - high)
        slow += .00012 * (n - slow)
        fast += .0007 * (n - fast)
        hollow = slow * math.sin(TAU * 93 * t + 2 * math.sin(.53 * t))
        hollow += .28 * fast * math.sin(TAU * 247 * t + 3 * math.sin(.87 * t))
        samples[i] = ((mid - low) * (.48 + .13 * math.sin(.76 * t + seed))
                      + (high - mid) * (.018 + .012 * math.sin(1.54 * t))
                      + 4 * hollow)
    return samples


def canopy():
    # Fold the extra two seconds over the start, preserving continuous noise at wrap.
    length = 20 * RATE
    overlap = 2 * RATE
    common = wind(127, 22)
    channels = []
    for seed in (237, 359):
        x = wind(seed, 22)
        for i in range(len(x)):
            x[i] = common[i] + .76 * x[i]
        for i in range(overlap):
            a = i * math.pi / (2 * overlap)
            x[i] = x[length + i] * math.cos(a) + x[i] * math.sin(a)
        channels.append(x[:length])
    return channels


def reflections(x):
    """Diffuse the decay with staggered, darkening echoes. Leave the onset dry."""
    for delay, gain in ((.113, .28), (.181, .31), (.307, .24), (.463, .19)):
        lag = round(delay * RATE)
        tone = 0
        for i in range(lag, len(x)):
            tone += .22 * (x[i - lag] - tone)
            x[i] += tone * gain
    for i in range(RATE):
        x[-1-i] *= math.sin(i * math.pi / (2 * RATE)) ** 2
    return [x]


def call(answer):
    """A shared two-part contour voiced as stressed wood or a distant breath."""
    x = silence(9)
    rng = random.Random(403 if answer else 401)
    for start, duration, base in ((.08, 3.05, 72), (3.41, 1.69, 61)):
        phase = jitter = breath = 0
        for i in range(round(duration * RATE)):
            t = i / RATE
            u = t / duration
            jitter += .003 * (rng.uniform(-1, 1) - jitter)
            breath += .17 * (rng.uniform(-1, 1) - breath)
            bend = 1 + .27 * math.sin(math.pi * u) - .24 * u
            phase += TAU / RATE * base * (3.39 if answer else 1) * (
                bend + .009 * math.sin(29 * t) + jitter * .39)
            if answer:
                y = math.sin(phase + .51 * math.sin(phase * 1.51))
                y += .36 * math.sin(phase * 1.018 + 2 * u) + .16 * math.sin(phase * 2.71)
                y *= .67 + .33 * math.sin(11 * t + 7 * u * u) + .23 * breath
            else:
                strain = (.5 + .5 * math.sin(phase * .17 + 3 * math.sin(7 * t))) ** 6
                y = math.sin(phase) + .51 * math.sin(phase * 2.014)
                y += (.23 + strain) * (math.sin(phase * 3.17) + .53 * breath)
            x[round(start * RATE) + i] += y * envelope(t, duration, .55, .85)
    return reflections(x)


def clicks():
    x = silence(6)
    rng = random.Random(907)
    for start in (.12, .41, .62, .77, 1.68, 1.94, 2.09):
        pitch = rng.uniform(651, 971)
        level = rng.uniform(.4, 1)
        for i in range(RATE // 3):
            t = i / RATE
            p = TAU * pitch * t
            shell = math.sin(p) + .48 * math.sin(2.43 * p) + .26 * math.sin(4.18 * p)
            y = shell * math.exp(-54*t) + rng.uniform(-1, 1) * math.exp(-235*t)
            x[round(start * RATE) + i] += level * y * min(1, t * 1400)
    return reflections(x)


def level(channels, db):
    peak = max(max(map(abs, c)) for c in channels)
    gain = 10 ** (db / 20) / peak
    for c in channels:
        for i in range(len(c)):
            c[i] *= gain
    return channels


def render():
    bed = level(canopy(), -16)
    wood = level(call(False), -9)
    reply = level(call(True), -11)
    ticks = level(clicks(), -14)
    mix = [c * 2 for c in bed]
    for start, pan, sound in ((3, -.6, wood), (17, .73, reply), (31, -.36, ticks)):
        for c, side in zip(mix, (-1, 1)):
            gain = math.sqrt((1 + side * pan) / 2)
            for i, value in enumerate(sound[0]):
                c[start * RATE + i] += gain * value
    for c in mix:
        for i in range(len(c)):
            c[i] *= envelope(i / RATE, 40, 2, 3)
    return {"ancient_canopy_loop": bed, "timber_groan": wood, "far_answer": reply,
            "hollow_clicks": ticks, "night_audition": mix}


def encode(channels):
    pcm = array("h", (round(v * 32767) for frame in zip(*channels) for v in frame))
    if sys.byteorder != "little":
        pcm.byteswap()
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as wav:
        wav.setparams((len(channels), 2, RATE, 0, "NONE", ""))
        wav.writeframes(pcm.tobytes())
    return buffer.getvalue()


if __name__ == "__main__":
    OUT.mkdir(exist_ok=True)
    for name, channels in render().items():
        (OUT / (name + ".wav")).write_bytes(encode(channels))
