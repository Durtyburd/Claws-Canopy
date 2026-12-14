"""Original offline ground impacts for ordinary dinosaur locomotion only."""

from math import exp, sin, sqrt, tanh
from pathlib import Path
from random import Random
import sys

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE.parent))
from forest import RATE, TAU, encode, level, silence

OUT = HERE / "audition"
# Frozen study inputs: summed gameplay mass, body metres, walk/run cycle seconds,
# then artistic resonance multiplier, claw presence and delayed pressure lobe.
SPECIES = {
    "Compsognathus": (55, 1, .807, .417, 1.12, .90, .018),
    "Raptor": (55, 3, .861, .546, 1.06, 1., .031),
    "Pachycephalosaurus": (55, 3, 1.851, .366, .82, .32, .046),
    "Iguanodon": (300, 10, 2.972, 1.543, 1.03, .21, .075),
    "Parasaurolophus": (300, 9, 2.556, 1.340, 1.16, .39, .052),
    "TRex": (300, 12, 2.778, 2.392, .92, .61, .093),
}


def grit(x, rng, start, duration, strength, edge):
    """Short filtered debris strikes with an uneven leading edge."""
    slow = fast = 0
    n = round(duration*RATE)
    for j in range(n):
        noise = rng.uniform(-1, 1)
        slow += .045*(noise-slow)
        fast += edge*(noise-fast)
        x[round(start*RATE)+j] += strength*(fast-slow)*min(1,j/38)*(1-j/n)**3


def impact(species, run, take):
    mass, length, _, _, tuning, claw, delay = SPECIES[species]
    rng = Random(12014+list(SPECIES).index(species)*100+10*run+take)
    x = silence(.5)
    size = sqrt(length/12)
    base = 106*(55/mass)**.27*tuning/(1+.54*size)*rng.uniform(.96,1.04)
    decay = (.041+.078*size)*(1.07 if run else 1)*rng.uniform(.92,1.06)
    # A loading pulse, yielding soil and an irregular secondary ground resonance.
    # Short higher modes retain an attack on speakers with limited bass extension.
    for start, gain, ratio, life in (
        (.009,1.,1.,1.), (.011,.38,2.17,.54), (.008,.24,3.36,.24),
        (.009+delay*(.78 if run else 1),.29+.18*size,.83,.63)):
        phase = 0
        rumble = 0
        for j in range(round(start*RATE),len(x)):
            t = j/RATE-start
            rumble += .026*(rng.uniform(-1,1)-rumble)
            phase += TAU*base*ratio*(1+.35*exp(-t/.018)+.23*rumble)/RATE
            attack = min(1,max(0,t)/(.003 if run else .006))
            pressure = tanh(1.27*sin(phase)+.85*rumble)
            x[j] += gain*attack*pressure*exp(-t/(decay*life))*(1-j/len(x))**2
    grit(x,rng,.005,.14+.12*size,1.1 if run else .75,.14)
    for k in range(3):
        grit(x,rng,.003+.011*k+rng.uniform(0,.006),rng.uniform(.016,.047),
             claw*(.94 if run else .64),.55)
    for _ in range(7):
        grit(x,rng,rng.uniform(.06,.17),rng.uniform(.01,.06),.26*size,.32)
    # Smooth DC removal with silent endpoints.
    offset = 2*sum(x)/(len(x)-1)
    for i in range(len(x)):
        x[i] -= offset*sin(.5*TAU*i/(len(x)-1))**2
    target = -17 + 6*size + (3 if run else 0) - .45*take
    return level([x],target)[0]


def render():
    clips = {}
    mix = [silence(30),silence(30)]
    for group,(species,params) in enumerate(SPECIES.items()):
        for run,gait in enumerate(("walk","run")):
            pair = []
            for take in range(2):
                sample = impact(species,run,take)
                clips[f"{species}_{gait}_{take+1}"] = [sample]
                pair.append(sample)
            # A/B blocks have 2.5 seconds each. Keep all tails inside the block.
            interval = params[2+run]/2
            for k in range(20):
                t = .09+k*interval
                if t+.5>2.5:
                    break
                start = round((group*5+run*2.5+t)*RATE)
                for side,channel in enumerate(mix):
                    gain = .93 if side==k%2 else .81
                    for i,v in enumerate(pair[k%2]):
                        channel[start+i] += v*gain
    clips["dinosaur_comparison"] = mix
    return clips


if __name__=="__main__":
    OUT.mkdir(exist_ok=True)
    for name,channels in render().items():
        (OUT/(name+".wav")).write_bytes(encode(channels))
