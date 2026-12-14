"""Synthetic listener signals only, held in memory. No audio device interaction."""
from array import array
from verify_dino_mix import ROOT, compare, identify, pcm, stereo


def mix(levels):
    bed,hz = stereo(ROOT/"ForestNight/ancient_canopy_loop.wav")
    assert hz==24000
    ears = []
    for channel in bed:
        x = array("h")
        for a,b in zip(channel[-hz:]+channel[:7*hz],channel[-hz+1:]+channel[:7*hz+1]):
            x.extend((round(.7*a),round(.35*(a+b))))
        ears.append(x)
    rows = []
    for n,(left,right) in enumerate(levels):
        start = 100003+n*66673
        contact = str(1+n%2)
        key = "TRex_walk_"+contact
        samples,_ = pcm(ROOT/"DinosaurSteps"/(key+".wav"))
        for ear,gain in zip(ears,(left,right)):
            for j,(a,b) in enumerate(zip(samples,samples[1:])):
                ear[start+2*j] += round(gain*a)
                ear[start+2*j+1] += round(gain*(a+b)/2)
        rows.append([str(start-1024),key,"42",str(n+1),str(102+n),str(8+n),contact])
    return ears,rows


def main():
    levels = [(.44,.36),(.12,.39),(.22,0)]
    ears,rows = mix(levels)
    fit,events = identify(ears,48000)
    compare(events,rows,48000)
    for n,(t,key,corr,gains,db) in enumerate(events):
        print(key,t,corr,gains,db)
        assert abs(t*48000-(100003+n*66673))<2
        assert max(abs(a-b) for a,b in zip(gains,levels[n]))<.01
    for field,value in enumerate(("1","TRex_walk_2","99","8","90","31","2")):
        bad = [r.copy() for r in rows]
        bad[0][field] = value
        try:
            compare(events,bad,48000)
        except ValueError:
            continue
        raise AssertionError(field)
    for samples in ([],[(.4,.2),(.3,.3)]):
        control,_ = mix(samples)
        _,hits = identify(control,48000)
        assert len(hits)==len(samples)
        try:
            compare(hits,rows,48000)
        except ValueError:
            continue
        raise AssertionError("missing contacts passed")
    print("PASS stereo spatial fits, timing, identities and negative controls")


if __name__=="__main__":
    main()
