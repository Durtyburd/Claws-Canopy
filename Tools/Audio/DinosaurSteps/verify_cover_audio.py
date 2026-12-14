"""Compare recorded Iguanodon tails. No playback, device recording or file writes."""
import csv
import math
from pathlib import Path
import sys
import wave

from verify_dino_mix import ROOT, dot, identify, interpolate, pcm, require, stereo


def timeline(rows, control):
    require(rows and len({r["actor"] for r in rows})==1 and int(rows[0]["actor"])>0,"Actor mismatch")
    marks = [r["mark"] for r in rows if r["mark"]!="-"]
    expected = ["release","start","off","start"] if control else ["release","start","white","mute","hide"]
    require(marks==expected, f"Unexpected observations {marks}")
    starts = []
    mute = hide = None
    previous = None
    for r in rows:
        if previous:
            require(int(r["frame"])==int(previous["frame"])+1 and int(r["cursor"])>=int(previous["cursor"])
                    and float(r["realtime"])>=float(previous["realtime"]), "Discontinuous trace")
        if r["mark"]=="start":
            require(r["grounded"]=="True" and r["mode"]=="Ecology" and r["state"]=="Roam"
                    and r["active"]=="1" and r["epoch"]=="1" and r["sight"]=="False"
                    and r["clip"] in ("Iguanodon_walk_1","Iguanodon_walk_2"),"Nonordinary start")
            starts.append(r)
        require(int(r["starts"])==len(starts)==int(r["sends"]), "Unreported contact")
        if control:
            require(r["white"]==r["sight"]==r["goal"]=="False","Control exposed")
        elif r["mark"]=="white":
            require(r["white"]==r["sight"]=="True" and r["active"]=="1","Invalid sight trigger")
        elif r["mark"]=="mute":
            require(previous["active"]=="1" and previous["epoch"]=="1" and r["epoch"]=="2"
                    and r["goal"]=="True" and r["mode"]=="TreeApproach","No active-to-tree edge")
            mute = previous,r
        elif r["mark"]=="hide":
            require(r["mode"]=="TreeHide" and r["hiding"]==r["concealed"]=="True","Missing real hide")
            hide = r
        if mute:
            require(r["active"]=="0" and r["clip"]=="-","Voice or restart after mute")
            if r is not rows[-1]:
                require(r["epoch"]=="2" and r["goal"]=="True","Cover abandoned")
                if hide:
                    require(r["hiding"]=="True","Short hide")
        previous = r
    if hide:
        require(float(rows[-1]["network"])-float(hide["hideStart"])>=4,"Truncated hide")
    return starts,mute,hide


def tail(ears,rate,clock,event):
    # Freeze gain from the first 50 ms. Fit the best single cutoff of the
    # unmodified take against the canopy-subtracted mix, including weak decay.
    phase,speed,master = clock
    onset,key = event[:2]
    bed,hz = stereo(ROOT/"ForestNight/ancient_canopy_loop.wav")
    source,sr = pcm(ROOT/"DinosaurSteps"/(key+".wav"))
    first = round(onset*rate)
    size = round(.5*rate)
    require(first+size<=len(ears[0]),"Truncated reference window")
    samples = range(first,first+size)
    stem = [interpolate(source,max(0,min(len(source)-1,(i/rate-onset)*sr*speed))) for i in samples]
    n = round(rate*.05)
    delta = [0.]*size
    residual = [0.]*size
    model = [0.]*size
    for ear,channel in zip(ears,bed):
        x = [ear[i]-master*interpolate(channel,(phase+i*speed/rate)*hz) for i in samples]
        gain = dot(x[:n],stem[:n])/dot(stem[:n],stem[:n])
        require(gain>0,"No positive centered step fit")
        for j,(a,b) in enumerate(zip(x,stem)):
            pred = gain*b
            model[j] += pred*pred
            residual[j] += a*a
            delta[j] += pred*pred-2*a*pred
    best = total = 0.
    cutoff = 0
    for i,d in enumerate(delta,1):
        total += d
        if total<best:
            best,cutoff = total,i
    require(cutoff>=n,"Insufficient onset to estimate tail")
    return first,cutoff,model,residual


def ratio(x,y):
    return 10*math.log10(max(x,1)/max(y,1))


def analyze(folder,control):
    with (folder/"trace.tsv").open(encoding="utf-8-sig") as f:
        rows = list(csv.DictReader(f,delimiter="\t"))
    starts,mute,hide = timeline(rows,control)
    ears,rate = stereo(folder/"listener.wav")
    require(len(ears[0])==int(rows[-1]["cursor"]),"Trace and PCM length differ")
    clock,events = identify(ears,rate,interrupted=True)
    require(len(events)==len(starts),f"{len(events)} waveform matches for {len(starts)} starts")
    for event,r in zip(events,starts):
        require(event[1]==r["clip"] and abs(event[0]-int(r["cursor"])/rate)<=.2,"Wrong clip or onset")
        print(folder.name,event[1],f"PCM {event[0]:.6f}s cursor {int(r['cursor'])/rate:.6f}s",
              f"distance {float(r['distance']):.3f}m fit {event[2]:.4f}")
    first,cut,model,residual = tail(ears,rate,clock,events[0])
    return starts[0],mute,hide,rate,first,cut,model,residual


def verify(control,cover):
    a,b = analyze(control,True),analyze(cover,False)
    p,q = a[0],b[0]
    xyz = lambda r: tuple(float(r[k]) for k in "xyz")
    require(p["clip"]==q["clip"] and a[3]==b[3] and math.dist(xyz(p),xyz(q))<=.5
            and abs(float(p["distance"])-float(q["distance"]))<=.5,"Unmatched first contact")
    _,(prior,mute),hide,rate,start,cut,model,residual = b
    lo,hi = (int(r["cursor"])-start for r in (prior,mute))
    require(0<hi<len(model),"Mute cursor outside first source duration")
    print(f"Observed mute {1000*(float(mute['realtime'])-float(q['realtime'])):.2f} ms after start observation")
    print(f"Cursor bracket vs PCM onset [{1000*lo/rate:.2f}, {1000*hi/rate:.2f}] ms, "
          f"hide cursor {(int(hide['cursor'])-start)/rate:.4f} s after onset")
    print(f"Best cutoff {1000*cut/rate:.2f} ms, control {1000*a[5]/rate:.2f} ms, "
          f"relative to mute cursor {1000*(cut-hi)/rate:+.2f} ms")
    for label,window in (("control",a),("cover",b)):
        predicted,actual = window[6:]
        print(label,f"post-mute window vs first 50ms {ratio(sum(actual[hi:]),sum(actual[:round(.05*rate)])):+.2f} dB",
              f"vs predicted remaining step {ratio(sum(actual[hi:]),sum(predicted[hi:])):+.2f} dB")
    require(a[5]>.4*rate and cut+.05*rate<a[5],"Insufficient separation from natural decay")
    print("PASS ordinary onset, interrupted voice and no further matched contacts through tree hide")


if __name__=="__main__":
    if len(sys.argv)!=3:
        sys.exit("Usage: python -B verify_cover_audio.py <control-folder> <cover-folder>")
    try:
        verify(Path(sys.argv[1]),Path(sys.argv[2]))
    except (ValueError,OSError,wave.Error,EOFError) as error:
        sys.exit(f"FAIL {error}")
