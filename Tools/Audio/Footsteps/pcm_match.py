"""Development-only WAV analysis. No device access, playback, recording or file writes."""

from array import array
from functools import lru_cache
from itertools import accumulate
from math import floor, sqrt
from pathlib import Path
from statistics import median
import sys
import wave

ROOT = Path(__file__).resolve().parents[3] / "Assets/Art/Audio/Resources"
HZ = 4000
LOOP = 20 * HZ
N = 480  # 120 ms step signature


def pcm(path):
    with wave.open(str(path) if isinstance(path,Path) else path, "rb") as f:
        channels, width, rate, frames = f.getparams()[:4]
        if channels not in (1, 2) or width != 2 or rate not in (24000, 44100, 48000):
            raise ValueError("Expected 24, 44.1 or 48 kHz PCM16 mono or stereo WAV")
        if frames > 30*rate:
            raise ValueError("Use excerpts of at most 30 seconds")
        raw = array("h", f.readframes(frames))
    if len(raw) != channels*frames:
        raise ValueError("Truncated PCM")
    if sys.byteorder != "little":
        raw.byteswap()
    mono = raw if channels == 1 else [(l+r)/2 for l,r in zip(raw[::2],raw[1::2])]
    return mono, rate


def reduce_rate(samples, rate, speed=1., count=None):
    """Average fractional sample intervals to place every input on the same time grid."""
    width = rate*speed/HZ
    sums = list(accumulate(samples, initial=0.))
    out = []
    prior = 0
    for i in range(1, (count or int(len(samples)/width))+1):
        pos = i*width
        j = int(pos)
        current = sums[j] + ((pos-j)*samples[j] if j < len(samples) else 0)
        out.append((current-prior)/width)
        prior = current
    return out


def quantize(x):
    scale = 1023/max(1, max(map(abs,x)))
    return [round(v*scale)+1024 for v in x]


def pack(x):
    return int.from_bytes(array("I", x).tobytes(), "little")


class Search:
    """Normalized sliding correlation using integer multiplication as convolution.
    Each 32-bit limb holds one dot product. 480 * 2047**2 fits without carry.
    Remove unsigned bias and local DC using rolling moments.
    """
    def __init__(self, signal):
        if sys.byteorder != "little" or array("I").itemsize != 4:
            raise RuntimeError("Requires little-endian uint32")
        x = quantize(signal)
        self.data = pack(x)
        self.size = len(x)
        self.sums = list(accumulate(x, initial=0))
        self.squares = list(accumulate((a*a for a in x), initial=0))

    def hits(self, clip, threshold):
        y = quantize(clip)
        n = len(y)
        assert 0 < n <= N
        sy = sum(y)
        vy = n*sum(v*v for v in y)-sy*sy
        product = self.data*pack(y[::-1])
        dots = memoryview(product.to_bytes(4*(self.size+n), "little")).cast("I")
        for i in range(self.size-n+1):
            sx = self.sums[i+n]-self.sums[i]
            cross = n*dots[i+n-1]-sx*sy
            if cross <= 0:
                continue
            vx = n*(self.squares[i+n]-self.squares[i])-sx*sx
            if vx and vy and cross*cross >= threshold**2*vx*vy:
                yield cross/sqrt(vx*vy), i


@lru_cache(None)
def canopy():
    bed = reduce_rate(*pcm(ROOT/"ForestNight/ancient_canopy_loop.wav"))
    assert len(bed) == LOOP
    return bed


def align(x,samples,rate):
    """Acquire a circular reference, then estimate drift from independent anchors."""
    bed = canopy()
    n = 320
    ref = Search(bed+bed[:n-1])
    start = None
    for t in range(0, min(len(x)-n+1, HZ*2), HZ//5):
        score, pos = max(ref.hits(x[t:t+n], .54), default=(0,0))
        if score:
            start = pos-t
            break
    if start is None:
        return None
    anchors = []
    for t in range(0, len(x)-n+1, HZ//4):
        pad = 12 + int(.009*t)
        lo = start+t-pad
        local = Search([bed[j%LOOP] for j in range(lo, lo+2*pad+n)])
        score, shift = max(local.hits(x[t:t+n], .55), default=(0,0))
        if score:
            anchors.append((t+n/2, lo+shift-t))
    if len(anchors) < 3:
        return None
    drift = median((b-a)/(u-t) for t,a in anchors for u,b in anchors if u>t)
    offset = median(a-drift*t for t,a in anchors)
    if abs(drift) > .009:
        return None
    # Refine sub-grid phase before subtraction. A half-bin error can bury a dirt crouch.
    native,hz = pcm(ROOT/"ForestNight/ancient_canopy_loop.wav")
    probes = [(samples[i],(offset/HZ+i*(1+drift)/rate)*hz)
              for i in range(0,len(samples),max(1,len(samples)//5000))]
    def match(delta):
        y = [interpolate(native,p+delta) for _,p in probes]
        return sum(a*b for (a,_),b in zip(probes,y))/sqrt(sum(v*v for v in y))
    offset += max((j/4 for j in range(-20,21)),key=match)*HZ/hz
    reference = reduce_rate([interpolate(native,(offset/HZ+i*(1+drift)/rate)*hz)
                             for i in range(len(samples))], rate)
    gains = []
    for i in range(0, len(x)-199, 200):
        y = reference[i:i+200]
        gains.append(sum(a*b for a,b in zip(y,x[i:i+200]))/sum(a*a for a in y))
    gain = median(gains)
    return offset%LOOP/HZ, 1+drift, gain, [a-gain*b for a,b in zip(x,reference)]


@lru_cache(None)
def templates():
    return [(p.stem, *pcm(p)) for p in sorted((ROOT/"ForestSteps").glob("*.wav"))]


def interpolate(data, p):
    j = floor(p)
    return data[j%len(data)]*(1-(p-j)) + data[(j+1)%len(data)]*(p-j)


def confirm(samples, rate, fit, hits):
    """Refit the local bed, then require the higher-frequency detail of an authored take."""
    phase, speed, gain = fit
    bed,hz = pcm(ROOT/"ForestNight/ancient_canopy_loop.wav")
    stems = {name:s for name,s,_ in templates()}
    events = []
    for _,t,name in hits:
        start = round(t*rate)
        idx = range(start,min(len(samples),start+round(.12*rate)),max(1,rate//12000))
        # Refit fractional phase using adjacent data to limit bias from the onset.
        around = range(max(0,start-round(.12*rate)),min(len(samples),start+round(.24*rate)),17)
        points = [(samples[i],(phase+i*speed/rate)*hz) for i in around]
        def error(delta):
            return sum((s-gain*interpolate(bed,p+delta))**2 for s,p in points)
        shift = min((j/2 for j in range(-12,13)),key=error)
        x = [samples[i]-gain*interpolate(bed,(phase+i*speed/rate)*hz+shift) for i in idx]
        power = sum(a*a for a in x)
        if not power:
            continue
        best = (0.,0.,name)
        # Dirt was filtered from leaves. Always compare both at the same fine phase.
        options = [name]
        if not name.startswith("timber"):
            options.append(("leaves" if name.startswith("dirt") else "dirt")+"_"+name.split("_",1)[1])
        for key in options:
            stem = stems[key]
            for factor in (speed,1.) if abs(speed-1)>.001 else (speed,):
                positions = [(i-start)*factor*hz/rate for i in idx]
                for j in range(-9,10):
                    y = [interpolate(stem,p-j/2) for p in positions]
                    score = sum(a*b for a,b in zip(x,y))/sqrt(power*sum(v*v for v in y))
                    best = max(best,(score,t+j/(2*hz*factor),key))
        if best[0]>=.75:
            events.append(best)
    return events


def analyze(samples, rate):
    x = reduce_rate(samples,rate)
    if len(x)<HZ:
        raise ValueError("Need at least one second")
    fit = align(x,samples,rate)
    if fit is None:
        return None, []
    phase, speed, gain, residual = fit
    search = Search(residual)
    candidates = []
    for name, stem, hz in templates():
        for factor in (speed, 1.) if abs(speed-1) > .001 else (speed,):
            signature = reduce_rate(stem[:3000], hz, factor, N)
            candidates.extend((score, i/HZ, name) for score,i in search.hits(signature,.48))
    events = []
    for hit in sorted(candidates,reverse=True):
        if all(abs(hit[1]-prior[1])>.25 for prior in events):
            events.append(hit)
    params = phase,speed,gain
    return params, confirm(samples,rate,params,sorted(events,key=lambda event:event[1]))


if __name__ == "__main__":
    fit, events = analyze(*pcm(sys.argv[1]))
    if fit is None:
        print("Inconclusive: canopy reference not locked")
    else:
        print("Canopy phase %.4f s, rate %.6f, gain %.3f" % fit)
        for score,t,name in events:
            print(f"{t:.5f} s  {name}  correlation {score:.3f}")
        print(len(events), "matched onsets")
