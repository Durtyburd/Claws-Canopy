"""Independent signed PCM cross-check of the two archived lateral runs and center."""
from array import array
from math import dist, log10, sqrt
from pathlib import Path
import sys
import wave

ROOT = Path(__file__).resolve().parents[3]
AUDIO = ROOT/"Assets/Art/Audio/Resources"
PREVIEW = ROOT/"Builds/CrewPreview"


def read(path, channels, hz):
    with wave.open(str(path)) as f:
        assert (f.getnchannels(),f.getframerate(),f.getsampwidth()) == (channels,hz,2)
        x = array("h",f.readframes(f.getnframes()))
        if sys.byteorder != "little":
            x.byteswap()
    return [x[i::channels] for i in range(channels)]


def upsample(x):
    return [v for a,b in zip(x,x[1:]+array("h",[0])) for v in (a,(a+b)/2)]


def dot(x,y):
    return sum(a*b for a,b in zip(x,y,strict=True))


def db(ratio):
    return 10*log10(ratio)


def audit(folder,offset,ear=None):
    # Fixed offsets from the archived canopy locks, in 48 kHz frames.
    # Fit bed gains only over the first still second, then freeze for all contacts.
    x = read(folder/"listener.wav",2,48000)
    bed = read(AUDIO/"ForestNight/ancient_canopy_loop.wav",2,24000)
    clean = []
    for channel,b in zip(x,bed):
        y = upsample(b[offset//2:offset//2+192000])
        assert len(channel)==len(y)==384000
        ref = y[:48000]
        gain = dot(channel[:48000],ref)/dot(ref,ref)
        residual = [a-gain*v for a,v in zip(channel,y)]
        assert db(dot(residual[:48000],residual[:48000])/dot(ref,ref)) < -50
        clean.append(residual)
    rows = (folder/"steps.tsv").read_text(encoding="utf-8-sig").splitlines()
    assert len(rows)==3
    if ear is not None:
        poses = (folder/"poses.tsv").read_text(encoding="utf-8-sig").splitlines()
        assert len(poses)==3
    result = []
    for i,row in enumerate(rows):
        frame,key,_,seq,z,distance,contact = row.split("\t")
        assert key=="TRex_walk_"+("2","1","2")[i] and int(seq)==i+1
        if ear is not None:
            v = list(map(float,poses[i].split()))
            eye,source,right = v[2:5],v[5:8],v[11:14]
            d = dist(eye,source)
            projection = dot([a-b for a,b in zip(source,eye)],right)/d
            assert abs(d-float(distance))<.001 and abs(projection-v[14])<.0001
            assert (2*ear-1)*projection>.9
        first = int(frame)
        stem = upsample(read(AUDIO/"DinosaurSteps"/(key+".wav"),1,24000)[0])
        assert len(stem)==24000
        values = []
        for n in (7200,24000):
            ref = stem[:n]
            ss = dot(ref,ref)
            gains,raw,fit = [],[],[]
            for channel,residual in zip(x,clean):
                y = residual[first:first+n]
                a = dot(y,ref)/ss  # signed, no clipping at zero
                gains.append(a)
                fit.append(a*sqrt(ss/dot(y,y)))
                mix = channel[first:first+n]
                raw.append(dot(mix,mix))
            assert min(gains)>0 and min(fit)>.99
            values.append((gains,raw,min(fit)))
        full = values[1][0]
        result.append(full)
        if ear is not None:
            def side_ratio(e):
                return db(e[ear]/e[1-ear])
            def contact(g):
                return 2*side_ratio(g)
            short,raw,_ = values[0]
            print(folder.parent.name,seq,"raw150/step150/step500 dB",
                  *(round(d,3) for d in (side_ratio(raw),contact(short),contact(full))),
                  "full signed gains",*[round(a,6) for a in full],
                  "min correlation",round(values[1][2],6))
    return result


if __name__=="__main__":
    center = audit(PREVIEW/"DinosaurMixChecks/20261214-061539-108-UTC",29696)
    for ear,run,offset in [(0,"DinosaurMixLeft/20261214-075137-538-UTC",29696),
                           (1,"DinosaurMixRight/20261214-075152-183-UTC",30720)]:
        lateral = audit(PREVIEW/run,offset,ear)
        for i,(a,b) in enumerate(zip(lateral,center),1):
            print(i,"vs center stereo and mono dB",round(db(dot(a,a)/dot(b,b)),3),
                  round(2*db(sum(a)/sum(b)),3))
