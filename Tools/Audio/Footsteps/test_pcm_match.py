"""Synthetic fixtures only. Mix original PCM in memory with independent linear interpolation."""
from array import array
from io import BytesIO
from random import Random
import wave
from pcm_match import ROOT, analyze, pcm, templates


def fixture(names, hz, speed, volume, relative, phase, call=False, stereo=False):
    rng = Random(901)
    bed, rate = pcm(ROOT/"ForestNight/ancient_canopy_loop.wav")
    duration = max(2.5, 1.2+.421*len(names))
    signal = [0.] * round(duration*hz)

    def add(data, start, gain, offset=0, loop=False):
        for i in range(start,len(signal)):
            p = offset*rate+(i-start)*speed*rate/hz
            j = int(p)
            if not loop and j+1>=len(data):
                break
            f = p-j
            signal[i] += gain*((1-f)*data[j%len(data)] + f*data[(j+1)%len(data)])

    add(bed,0,volume,phase,True)
    if call:
        for k,clip in enumerate(("hollow_clicks","timber_groan","far_answer")):
            add(pcm(ROOT/"ForestNight"/(clip+".wav"))[0],round((.3+k*.45)*hz),.35*volume)
    stems = {name:s for name,s,_ in templates()}
    expected = []
    for k,name in enumerate(names):
        t = round((.41+k*.421+rng.uniform(-.016,.016))*hz)
        add(stems[name],t,volume*relative)
        expected.append((name,t/hz))
    # Pass synthetic PCM through the same WAV reader without creating a file.
    raw = array("h")
    for v in signal:
        diff = rng.uniform(-30,30) if stereo else 0
        raw.append(round(v+diff+rng.uniform(-2,2)))
        if stereo:
            raw.append(round(v-diff+rng.uniform(-2,2)))
    buf = BytesIO()
    with wave.open(buf,"wb") as f:
        f.setparams((2 if stereo else 1,2,hz,0,"NONE",""))
        f.writeframes(raw.tobytes())
    buf.seek(0)
    return pcm(buf)[0], expected


def main():
    names = [name for name,_,_ in templates()]
    assert len(names)==36
    for i,(hz,rate,gain,relative,phase) in enumerate([
        (24000,1,.8,1,19.8307), (44100,.997,.21,.707,7.37491),
        (48000,1.003,.6,.707,14.11137), (48000,1.005,.12,.5,18.41273),
        (44100,.995,.40,.57,19.17331), (48000,1.0017,.29,.84,2.92301)]):
        subset = names[i::4] if i<4 else Random(i).sample(names,9)
        x,truth = fixture(subset,hz,rate,gain,relative,phase,stereo=i%2==1)
        fit,hits = analyze(x,hz)
        assert fit and abs(fit[0]-phase)<.001 and abs(fit[1]-rate)<.0003, fit
        assert len(hits)==len(truth), (fit,truth,hits)
        errors = [abs(t-u) for (name,t),(_,u,key) in zip(truth,hits) if name==key]
        assert len(errors)==len(truth) and max(errors)<.002, (truth,hits)
        print(hz,rate,len(hits),"max ms",round(max(errors)*1000,4),"min NCC",round(min(s for s,_,_ in hits),4))
    for call in (False,True):
        for speed,phase in [(1.003,19.5342),(.995,3.9131)]:
            x,_ = fixture([],44100,speed,.65,1,phase,call,True)
            fit,hits = analyze(x,44100)
            assert fit and not hits, (fit,hits)
    rng = Random(90)
    for x in ([0]*48000,[rng.randrange(-3000,3001) for _ in range(48000)]):
        assert analyze(x,24000)==(None,[])
    # Additional seed and drift selected after the thresholds were fixed.
    for group in (Random(692).sample(names,7),[]):
        x,truth = fixture(group,48000,.9984,.46,.72,19.533721,call=not group,stereo=True)
        fit,hits = analyze(x,48000)
        assert fit and len(truth)==len(hits)
        for (n,t),(_,u,m) in zip(truth,hits):
            assert n==m and abs(t-u)<.002
    print("PASS 61 positive events, five locked negative clips and two inconclusive inputs")


if __name__ == "__main__":
    main()
