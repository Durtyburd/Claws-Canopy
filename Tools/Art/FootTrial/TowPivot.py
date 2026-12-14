"""Read closed driver-pose-2 traces. No scene, network, or evidence writes."""
import hashlib
import json
import math
import os
from pathlib import Path
import statistics
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[2]/"Multiplayer"))
import driver_pair_pose as pose

RUNS = ["61e5fa2086294a3d82bc5989dab2ba4c","909f23bc56804aee812cc7b4e6b411e4"]


def gap(a,b):
    return math.dist(pose.vec(a),pose.vec(b))*1000


def metrics(h,g,i):
    return [gap(h[k][i],g[k][i]) for k in ("source","rigid","render")] + [
        gap(r["source"][i],r["render"][i]) for r in (h,g)] + [
        gap(h[k],g[k]) for k in ("root","recoveryCenter")]


def describe(label,h,g,idx,names,skew):
    print(label, names[idx], idx, "host/guest pair",h["pair"],g["pair"],"frames",h["frame"],g["frame"],
          "skew ms",round(skew*1000,4),"mm source rigid render host-local guest-local root recovery",
          *(round(x,4) for x in metrics(h,g,idx)))


def review(folder):
    peers = {}
    traces = []
    for role in ("host","guest"):
        peers[role] = json.loads((folder/(role+".json")).read_bytes())
        raw = (folder/(role+".pose.json")).read_bytes()
        print(role,hashlib.sha256(raw).hexdigest())
        traces.append(json.loads(raw))
    summary = pose.compare(folder,peers)
    host,guest = traces
    pose.require(summary["format"]=="driver-pose-2" and host["run"]==guest["run"] and
                 host["receipt"]==guest["receipt"],"peer/run mismatch")
    names = [p.split("/")[-1].split("[")[0] for p in host["bones"]]
    head = names.index("Head_M")
    print(host["run"],host["arm"])
    for j,phase in enumerate(("fixed","render")):
        H,G = host["rows"][j::2],guest["rows"][j::2]
        for mode in ("measured","nominalRoot","boneTime"):
            if mode=="boneTime":
                if j==0:
                    continue
                # Use the actual playback time, bounded to the available packet window.
                # Only a sensitivity comparison. Root playback follows another clock.
                pairs = []
                for g in G:
                    t = max(g["boneTimes"][0],min(g["playback"],g["boneTimes"][-1]))
                    if H[0]["timeline"]<=t<=H[-1]["timeline"]:
                        h = min(H,key=lambda x:abs(x["timeline"]-t))
                        pairs.append((h,g,None,h["timeline"]-t))
            else:
                pairs = list(pose.bracket(H,G,mode=="nominalRoot"))
            if not pairs:
                continue
            _,i,h,g,s = max(((gap(h["render"][i],g["render"][i]),i,h,g,s)
                             for h,g,_,s in pairs for i in range(14)),key=lambda p:p[0])
            describe(phase+" "+mode,h,g,i,names,s)
            if j==0:
                continue
            values = [metrics(a,b,head) for a,b,_,_ in pairs]
            print(" Head_M",len(values),"rows, median/max source and render mm",
                  *[(round(statistics.median(c),3),round(max(c),3)) for c in zip(*values)][:3:2])
            if mode=="measured":
                print(" head render minus source XYZ mm",*(tuple(round((y-x)*1000,3) for x,y in
                      zip(pose.vec(r["source"][head]),pose.vec(r["render"][head]))) for r in (h,g)))
                print(" head within-peer offsets mm",*metrics(h,g,head)[3:5],"buffer s",g["buffer"])
                print(" guest playback/latest/timeline",g["playback"],g["boneTimes"][-1],g["timeline"],
                      "held rows",summary[phase]["heldBoneSamples"])
                print(" guest minus host XYZ mm",*(tuple(round((y-x)*1000,3) for x,y in
                      zip(pose.vec(h[k][i]),pose.vec(g[k][i]))) for k in ("source","render")))
                for ref in H:
                    if abs(ref["timeline"]-g["timeline"])<.10:
                        describe(" same guest",ref,g,i,names,ref["timeline"]-g["timeline"])
            if mode=="boneTime":
                first = pairs[0]
                describe(" first guest by bone time",first[0],first[1],head,names,first[3])
                print(" max skew ms",max(abs(s) for _,_,_,s in pairs)*1000)


if __name__=="__main__":
    for run in RUNS:
        review(Path(os.environ["TEMP"])/("driver-pair-"+run))
