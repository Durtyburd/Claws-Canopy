"""Read-only identification of spatial dinosaur contacts in an isolated listener mix."""
from math import log10, sqrt
from pathlib import Path
import sys
import wave

sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"Footsteps"))
from pcm_match import ROOT, HZ, N, Search, align, interpolate, pcm, reduce_rate
from verify_step_mix import require, stereo


def dot(a,b):
    return sum(x*y for x,y in zip(a,b))


def identify(ears, rate, compy=False, *, reference_channels=None, energies=None, interrupted=False):
    """Search all 24 takes before consulting the event log. Keep the ears independent
    when fitting amplitude so ordinary left/right panning does not invalidate the test."""
    mono = [(a+b)/2 for a,b in zip(*ears)]
    fit = align(reduce_rate(mono,rate),mono,rate)
    require(fit is not None,"No continuous canopy lock. Inconclusive listener mix.")
    phase,speed,gain,residual = fit
    require(gain>0 and abs(speed-1)<.001,"Unexpected listener gain or clock drift")
    bed,hz = stereo(ROOT/"ForestNight/ancient_canopy_loop.wav")
    # Direction controls transform both the recording and its canopy reference.
    # Their channel average is preserved, so the original mono clock still applies.
    if reference_channels is not None:
        bed = reference_channels(bed)
    stems = {p.stem:pcm(p)[0] for p in sorted((ROOT/"DinosaurSteps").glob("*.wav"))}
    require(len(stems)==24,"Expected all 24 original dinosaur contacts")
    search = Search(residual)
    peaks = []
    for key,stem in stems.items():
        # Interrupted cover trials may cancel during the ordinary 120 ms signature.
        signature = reduce_rate(stem[:3000],hz,speed,round(.07*HZ) if interrupted else N)
        peaks.extend((score,i,key) for score,i in search.hits(signature,.68))
    # Merge correlated offsets of the same impulse. A second species or take
    # must not fit equally well, even when both have similar bass frequencies.
    events = []
    while peaks:
        score,index,key = max(peaks)
        # Compy contacts can be only 209 ms apart. Keep separate 150 ms fits.
        span = (.15 if compy else .30)*HZ
        group = [p for p in peaks if abs(p[1]-index)<span]
        peaks = [p for p in peaks if abs(p[1]-index)>=span]
        rival = max((s for s,_,k in group if k!=key),default=0)
        if score<.80:
            continue
        if not interrupted:
            require(score-rival>.025,f"Ambiguous spatial identity at {index/HZ:.3f}s: {key} vs rival {rival:.3f}")
        first = round(index*rate/HZ)
        count = round((.07 if interrupted else .15)*rate)
        require(first+count<=len(mono),"Truncated contact tail")
        positions = range(first,first+count)
        # Resolve fractional onset at the native rate before separating the channels.
        signal = [mono[i]-gain*(interpolate(bed[0],(phase+i*speed/rate)*hz)+
                  interpolate(bed[1],(phase+i*speed/rate)*hz))/2 for i in positions]
        def signature_at(shift):
            return [interpolate(stems[key],j*hz*speed/rate-shift) for j in range(count)]
        def quality(shift):
            y = signature_at(shift)
            return dot(signal,y)/sqrt(max(1,dot(y,y)*dot(signal,signal)))
        shift = max((i*.5 for i in range(-10,11)),key=quality)
        if interrupted:
            # A short prefix shares bass with the other take. Require a near-exact
            # native waveform match and an order of magnitude less unexplained
            # energy than any other take at its best coarse offset.
            native = quality(shift)
            rivals = {}
            for s,j,k in group:
                if k!=key and (k not in rivals or s>rivals[k][0]):
                    rivals[k]=(s,j)
            other = 0
            for k,(_,j) in rivals.items():
                offset = (j/HZ-first/rate)*hz*speed
                for half in range(-10,11):
                    y = [interpolate(stems[k],i*hz*speed/rate-offset-half*.5) for i in range(count)]
                    other = max(other,dot(signal,y)/sqrt(max(1,dot(y,y)*dot(signal,signal))))
            require(native>.995 and 10*(1-native*native)<1-other*other,
                    f"Ambiguous interrupted onset {key} fit={native:.6f} rival={other:.6f}")
        template = signature_at(shift)
        ss = dot(template,template)
        foreground = background = remaining = 0
        levels = []
        energy = []
        for ear,channel in zip(ears,bed):
            x = ear[first:first+count]
            y = [interpolate(channel,(phase+i*speed/rate)*hz) for i in positions]
            bb,bs = dot(y,y),dot(y,template)
            xs,xb = dot(x,template),dot(x,y)
            det = ss*bb-bs*bs
            require(det>0,"Degenerate reference window")
            a = max(0,(xs*bb-xb*bs)/det)
            b = (xb-a*bs)/bb
            require(b>0,"Lost canopy during contact")
            levels.append(a)
            if energies is not None:
                energy.append((dot(x,x),a*a*ss))
            foreground += a*a*ss
            background += b*b*bb
            remaining += sum((v-a*s-b*c)**2 for v,s,c in zip(x,template,y))
        corr = sqrt(foreground/max(1,foreground+remaining))
        require(corr>=.75 and max(levels)>.001,
                f"Spatial waveform inconclusive at {first/rate:.3f}s: {key}, fit {corr:.3f}")
        onset = (first+shift*rate/(hz*speed))/rate
        if energies is not None:
            energies[onset] = energy
        events.append((onset,key,corr,levels,10*log10(foreground/background)))
    return fit[:3],sorted(events)


def compare(events, rows, rate, compy=False):
    require(len(rows)==3,"Expected three logged starts")
    require(len(events)==len(rows),f"Spatial attribution failed: {len(events)} matches for {len(rows)} starts")
    previous,actor = 100.5,rows[0][2]
    for n, (event,row) in enumerate(zip(events,rows),1):
        t,name,_,_,_ = event
        require(len(row)==(8 if compy else 7),"Invalid event record for chosen species")
        frame,clip,identity,sequence,z,distance,contact = row[:7]
        require(int(actor)>0 and identity==actor and int(sequence)==n,"Actor or send sequence mismatch")
        require(previous<float(z) and 0<float(distance)<30,"No advancing in-range travel")
        if compy:
            gait = row[7]
            require(contact in ("1","2","3","4") and gait==("walk" if int(contact)<=2 else "run"),
                    "Contact disagrees with recorded Compy gait")
            take = 1+(int(contact)-1)%2
            require(name==clip==f"Compsognathus_{gait}_{take}",f"Requested {clip}, matched {name}")
        else:
            require(name==clip==f"TRex_walk_{contact}" and contact in ("1","2"),f"Requested {clip}, matched {name}")
        require(1<t<7.5 and abs(t-int(frame)/rate)<=.20,f"Unexpected onset {t:.4f}s for {clip}")
        previous = float(z)


def verify(folder, compy=False):
    ears,rate = stereo(folder/"listener.wav")
    require(rate in (24000,44100,48000) and len(ears[0])==rate*8,"Expected 8 s stereo listener PCM")
    rows = [line.split("\t") for line in (folder/"steps.tsv").read_text(encoding="utf-8-sig").splitlines()]
    require(all(len(row)==(8 if compy else 7) for row in rows),"Invalid event record")
    require(len(rows)==3,"Insufficient gait: expected three logged starts")
    fit,events = identify(ears,rate,compy)
    print("Canopy phase %.4f s, rate %.6f, gain %.4f" % fit)
    compare(events,rows,rate,compy)
    for (t,key,corr,(left,right),db),row in zip(events,rows):
        print(f"sequence={row[3]} contact={row[6]} onset={t:.5f}s {key} distance={row[5]}m "
              f"fit={corr:.3f} L/R={left:.3f}/{right:.3f} step vs canopy={db:+.2f} dB")
    if compy:
        walks = sum(row[7]=="walk" for row in rows)
        print(f"PASS three spatial Compy contacts matched to one moving actor. Walk={walks} run={3-walks}")
        if not walks:
            print("No walk evidence. All measured contacts used the run gait.")
    else:
        print("PASS three spatial T. rex contacts matched to one moving actor")


if __name__=="__main__":
    compy = len(sys.argv)==3 and sys.argv[1]=="--compy"
    if not compy and len(sys.argv)!=2:
        sys.exit("Usage: python -B verify_dino_mix.py [--compy] <run-folder>")
    try:
        verify(Path(sys.argv[-1]),compy)
    except (OSError,ValueError,EOFError,wave.Error) as error:
        sys.exit(f"FAIL {error}")
