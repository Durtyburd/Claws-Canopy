"""Independent PCM and cursor review of the archived 2f105065 pair, read-only."""
from array import array
from collections import Counter
import csv
from hashlib import sha256
import json
from math import log10, sqrt
from pathlib import Path
import sys
import wave

RUN = "2f10506549244923b89d9a2d40ecdad4"
ROOT = Path(__file__).resolve().parents[3]/"Assets/Art/Audio/Resources"
RATE = 48000


def read(path, channels, rate):
    with wave.open(str(path)) as f:
        assert (f.getnchannels(), f.getframerate(), f.getsampwidth()) == (channels,rate,2)
        data = array("h",f.readframes(f.getnframes()))
    if sys.byteorder != "little":
        data.byteswap()
    return [data[i::channels] for i in range(channels)]


def dot(a,b):
    return sum(x*y for x,y in zip(a,b,strict=True))


def double(x):
    return [v for a,b in zip(x,x[1:]+array("h",[0])) for v in (a,(a+b)/2)]


def db(a,b):
    return 10*log10(a/b)


def audio(path):
    ears = read(path,2,RATE)
    bed = read(ROOT/"ForestNight/ancient_canopy_loop.wav",2,RATE//2)
    first = next(i for i,(a,b) in enumerate(zip(*ears)) if a or b)
    # Find a unique canopy sample fingerprint at 1 second, with no event log.
    offsets = [i-RATE//2 for i,x in enumerate(bed[0]) if abs(x-ears[0][RATE])<=3
               and all(abs(b[(i+k)%len(b)]-ear[RATE+2*k])<=4
                       for b,ear in zip(bed,ears) for k in (1,5,17,300))]
    offset, = offsets
    print("First nonzero frame",first,"canopy phase seconds",offset/(RATE//2))
    residual = []
    for ear,b in zip(ears,bed):
        # Retain the next canopy sample to interpolate the final odd frame.
        y = double(b[offset:offset+len(ear)//2+1])[:len(ear)]
        assert len(y)==len(ear)==530432
        ref = y[RATE:2*RATE]
        gain = dot(ear[RATE:2*RATE],ref)/dot(ref,ref)
        residual.append([x-gain*v for x,v in zip(ear,y)])
        print("Canopy gain",gain)
    mono = [(l+r)/2 for l,r in zip(*residual)]
    # Locate first strong non-canopy signal, then rank all takes independently
    # across integer onsets. Use 125 ms, longer than the primary 70 ms search.
    anchor = next(i for i in range(RATE,len(mono)) if abs(mono[i])>30)
    ranked = []
    for path in sorted((ROOT/"DinosaurSteps").glob("*.wav")):
        ref = double(read(path,1,RATE//2)[0])
        def score(i,step):
            a,b = mono[i:i+6000:step],ref[:6000:step]
            return dot(a,b)/sqrt(max(1,dot(a,a)*dot(b,b)))
        approx = max(range(anchor-1024,anchor+257,4),key=lambda i:score(i,24))
        onset = max(range(approx-8,approx+9),key=lambda i:score(i,1))
        ranked.append((score(onset,1),path.stem,onset,ref))
    ranked.sort(reverse=True)
    print("Top matches",[(round(s,7),k,i) for s,k,i,_ in ranked[:3]])
    fit,key,onset,ref = ranked[0]
    assert len(ranked)==24 and fit>.999 and fit-ranked[1][0]>.01
    assert key=="Iguanodon_walk_2"
    # Fit each ear over 125 ms. Compare the energy of the original remaining
    # take with the measured residual. Search for a cutoff without a mute stamp.
    delta = [0.]*len(ref)
    observed = [0.]*len(ref)
    expected = [0.]*len(ref)
    for ear in residual:
        x = ear[onset:onset+len(ref)]
        gain = dot(x[:6000],ref[:6000])/dot(ref[:6000],ref[:6000])
        print("Signed step gain",gain)
        for j,v in enumerate(x):
            s = gain*ref[j]
            delta[j] += s*s-2*v*s
            expected[j] += s*s
            observed[j] += v*v
    total = best = 0
    cut = 0
    for j,cost in enumerate(delta,1):
        total += cost
        if total<best:
            best,cut = total,j
    print("Onset, cutoff, duration ms",onset,onset+cut,1000*cut/RATE)
    print("After cutoff vs predicted and first 50 ms dB",
          db(sum(observed[cut:]),sum(expected[cut:])),db(sum(observed[cut:]),sum(observed[:2400])))
    for label,a,b in (("pre",first,onset),("post",onset+cut,len(mono))):
        peaks = [max(map(abs,x[a:b])) for x in residual]
        print(label,"max residual PCM16 counts",*peaks)
        assert max(peaks)<.51
    return onset,onset+cut


def main(folder):
    report = json.loads((folder/"report.json").read_text())
    assert report["run"]==RUN
    for name in ("client.listener.wav","client.frames.tsv","client.cover.json","host.cover.json"):
        assert sha256((folder/name).read_bytes()).hexdigest()==report["files"][name]
    onset,end = audio(folder/"client.listener.wav")
    guest,host = [json.loads((folder/(role+".cover.json")).read_text(encoding="utf-8-sig"))
                  for role in ("client","host")]
    with (folder/"client.frames.tsv").open(encoding="utf-8-sig") as f:
        rows = list(csv.DictReader(f,delimiter="\t"))
    receipt, = guest["receipts"]
    mute = guest["mute"]
    assert receipt["actor"]==guest["actor"]==host["actor"]==mute["actor"]==8
    assert receipt["clip"]=="Iguanodon_walk_2" and host["events"][0]["contact"]==2
    cursors = [int(r["cursor"]) for r in rows if int(r["cursor"])]
    print("History increments",Counter(b-a for a,b in zip(cursors,cursors[1:])))
    print("DSP increments",Counter(round((float(b["dsp"])-float(a["dsp"]))*RATE)
                                  for a,b in zip(rows,rows[1:])))
    i = next(j for j,r in enumerate(rows) if r["epoch"]=="2")
    before,after = rows[i-1:i+1]
    assert int(before["cursor"])==mute["cursorBefore"]==end==mute["cursorAfter"]==int(after["cursor"])
    assert float(before["realtime"])<=mute["realtime"]<=float(after["realtime"])
    assert before["active"]=="1" and all(r["active"]=="0" and r["plays"]=="1" for r in rows[i:])
    print("Mute frame interval ms",1000*(float(after["realtime"])-float(before["realtime"])))
    print("Guest elapsed ms",1000*(mute["realtime"]-receipt["realtime"]),
          "onset minus receipt cursor",onset-receipt["cursor"])
    print("Guest clear early ms",1000*(guest["hideStart"]+4-guest["flagLost"]),
          "quiet observed past expiry ms",1000*(guest["ended"]-guest["hideStart"]-4))


if __name__=="__main__":
    main(Path(sys.argv[1]))
