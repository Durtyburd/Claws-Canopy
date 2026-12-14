"""Compare explicit baseline and cohort observation directories, never auto-pair stale runs."""
import argparse
import csv
import math
from collections import Counter
from pathlib import Path


def rows(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        yield from csv.DictReader(stream)


def require(ok, message):
    if not ok:
        raise ValueError(message)


def stats(times):
    if not times:
        return "unexposed"
    values=sorted(times)
    return f"n={len(values)} p95={values[(95*len(values)-1)//100]:.1f} max={values[-1]:.1f} us"


def read(folder, trial, turn=False):
    meta=dict(pair.split("=") for pair in (folder/"expiry.txt").read_text(encoding="utf-8-sig").split())
    print(folder, meta)
    count=int(meta["observedFrames"])
    require(meta["extended"]==str(trial) and meta["seed"]=="180158199","wrong arm or seed")
    require(count>0 and int(meta["expiryFrame"])==count+1 and float(meta["interval"])==.02 and
            math.isfinite(float(meta["seconds"])) and float(meta["seconds"])>0,"expiry or interval mismatch")
    roster={}
    for row in rows(folder/"roster.csv"):
        require(row["id"] not in roster,"duplicate roster id")
        roster[row["id"]]=row
    ids={k for k,v in roster.items() if v["species"]=="Compsognathus"}
    require(len(ids)==int(meta["compys"])>=2,"invalid Compy roster")
    stream=rows(folder/"compys.csv")
    walls, costs, searches, extras=[],[],[],[]
    intervals=[]
    totals=Counter()
    concurrent=Counter()
    by_actor=Counter()
    stopped=Counter()
    stationary=Counter()
    previous={}
    longest=Counter()
    active=Counter()
    queries=Counter()
    for i,frame in enumerate(rows(folder/"frames.csv"),1):
        dt=float(frame["dt"])
        # Match CohortSeries.Collect's tolerance for Unity's captured delta.
        require(int(frame["frame"])==i and math.isfinite(dt) and abs(dt-.02)<.00001,
                f"frame timing mismatch {i}")
        intervals.append(dt)
        wall=float(frame["wallUs"])
        require(math.isfinite(wall) and wall>=0,f"invalid wall time {i}")
        walls.append(wall)
        seen=set()
        cost=0
        attempts=longs=0
        for _ in ids:
            r=next(stream,None)
            require(r and int(r["frame"])==i and r["id"] in ids-seen,f"bad actor frame {i}")
            seen.add(r["id"])
            actor=r["id"]
            tested=int(r.get("turnChecks",0))
            rejected=int(r.get("turnStops",0))
            require(0<=rejected<=tested<=int(r["moves"]) and (turn or tested==0),
                    f"unexpected turn check at {i}")
            totals["turnChecks"]+=tested
            totals["turnStops"]+=rejected
            if rejected:
                stopped[actor]+=rejected
            if "alive" in r:
                pos=(float(r["x"]),float(r["z"]))
                if r["alive"]=="True":
                    active[actor]+=1
                    queries[actor]+=int(r["shortSearch"])
                    stationary[actor]=stationary[actor]+1 if pos==previous.get(actor) else 0
                    longest[actor]=max(longest[actor],stationary[actor])
                previous[actor]=pos
            elapsed=float(r["moveUs"])
            require(math.isfinite(elapsed) and elapsed>=0,f"invalid move time {i}")
            cost+=elapsed
            n=int(r["shortSearch"])
            m=int(r["longSearch"])
            require(m==(n-int(r["shortAccepted"]) if trial else 0),f"bad fallback order {i}")
            attempts+=n
            longs+=m
            if m:
                by_actor[r["id"]]+=m
            for key in ("rays","overlaps","shortSearch","shortAccepted","longSearch","longAccepted","steps","releases","cancels"):
                totals[key]+=int(r[key])
        costs.append(cost)
        if attempts:
            searches.append(cost)
        if longs:
            extras.append(cost)
            concurrent[longs]+=1
    require(len(walls)==count and next(stream,None) is None,"incomplete telemetry")
    print("Recorded frame intervals",dict(Counter(intervals)))
    print("Wall interval",stats(walls),"summed Compy Move",stats(costs))
    print("Frames with short search",stats(searches),"with extended search",stats(extras))
    print("Totals",dict(totals),"extended searches by actor",dict(by_actor),"concurrency histogram",dict(concurrent))
    if turn:
        require(totals["turnChecks"]>0,"guard never evaluated")
    if active:
        for actor in sorted(ids):
            print(actor, "alive frames", active[actor], "longest unchanged XZ s",
                  round(.02*longest[actor],2), "short searches", queries[actor], "turn stops",stopped[actor])
    return meta,roster,intervals


def compare(baseline,trial,turn=False):
    a,first,dt_a=read(baseline,False)
    b,second,dt_b=read(trial,not turn,turn)
    differences={key:(first.get(key),second.get(key)) for key in first.keys()|second.keys()
                 if first.get(key)!=second.get(key)}
    timing={key:(a[key],b[key]) for key in ("seconds","expiryFrame","observedFrames") if a[key]!=b[key]}
    for i,(x,y) in enumerate(zip(dt_a,dt_b),1):
        if x!=y:
            timing[f"first dt mismatch at frame {i}"]=(x,y)
            break
    print("Roster differences",differences or "none")
    print("Timing differences",timing or "none")
    require(not differences and not timing,"Unmatched pair, review before attributing costs")
    print("Elapsed from engine clock",a["seconds"],"s. Frame count times interval",
          round(.02*int(a["expiryFrame"]),2),"s. Configured night 1200 s.")


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument("baseline",type=Path)
    parser.add_argument("trial",type=Path)
    parser.add_argument("--turn",action="store_true",help="Check a forward-step guard trial instead of longer descent")
    args=parser.parse_args()
    compare(args.baseline,args.trial,args.turn)
