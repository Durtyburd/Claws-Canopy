"""Read-only comparison of WestDragChecks trial traces. PASS is capture only."""
import csv
import math
import sys
from pathlib import Path
from collections import Counter,defaultdict


def require(condition,reason):
    if not condition:
        raise ValueError(reason)


def read(folder,name):
    with (folder/(name+".csv")).open(encoding="utf-8-sig",newline="") as f:
        for row in csv.DictReader(f):
            require(None not in row and None not in row.values(),name+" row width")
            yield row


def vec(row,prefix):
    result=tuple(float(row[prefix+k]) for k in "xyz")
    require(all(map(math.isfinite,result)),prefix+" vector")
    return result


def key(row):
    return row["trial"],row["phase"],int(row["tick"])


def angle(a,b):
    x=[float(a["q"+k]) for k in "xyzw"]
    y=[float(b["q"+k]) for k in "xyzw"]
    return math.degrees(2*math.acos(min(1,abs(sum(i*j for i,j in zip(x,y)))/(math.hypot(*x)*math.hypot(*y)))))


def review(folder):
    labels={f"{lane}_{yaw}" for lane in ("open","west") for yaw in (0,90,-90)}
    setup=(folder/"setup.txt").read_text()
    require(setup.count("restored both gate colliders and verified road")==3,"Gate cleanup")
    outcomes={r["trial"]:r for r in read(folder,"outcomes")}
    require(set(outcomes)==labels,"Six outcomes")
    parts=defaultdict(dict)
    for r in read(folder,"parts"):
        group=parts[r["trial"],r["phase"]]
        require(r["body"] not in group,"Duplicate part")
        group[r["body"]]=r
    ref=parts["reference","sleep"]
    require(len(ref)==15 and all(r["sleep"]=="True" for r in ref.values()),"Reference sleep")
    ticks=defaultdict(list)
    callbacks={}
    for r in read(folder,"ticks"):
        group=ticks[r["trial"],r["phase"]]
        require(int(r["tick"])==len(group)+1,"Tick sequence")
        if group:
            require(abs(float(r["fixed_time"])-float(group[-1]["fixed_time"])-.02)<.0001,"Physics cadence")
        group.append(r)
        require(abs(math.dist(vec(r,"com_"),vec(r,"player_"))-float(r["separation"]))<.0001,"Lag")
        callbacks[key(r)]=int(r["callbacks"])
    counts=Counter()
    events=defaultdict(Counter)
    forces=defaultdict(Counter)
    point_counts=Counter()
    for r in read(folder,"contacts"):
        k=key(r)
        require(k in callbacks and r["limb"] in ref,"Unexpected collision")
        if int(r["point"])>0:
            continue
        counts[k]+=1
        point_counts[k]+=math.hypot(*vec(r,"callback_i"))
        if k[1]!="pull" or r["kind"]=="exit":continue
        obj=r["other"].split("/")[-1]
        require(not (k[0].startswith("open") and "Foot gate " in obj),"Control hit a gate")
        label=(r["limb"],obj)
        events[k[0]][label]+=1
        forces[k[0]][label]+=math.hypot(*vec(r,"callback_i"))
    require(all(counts[k]==n for k,n in callbacks.items()),"Contact event count")
    for rows in ticks.values():
        for r in rows:
            require(math.isclose(point_counts[key(r)],float(r["sum_magnitudes"]),abs_tol=.0001,rel_tol=.00001),"Impulse total")
    for yaw in (0,90,-90):
        pair=[f"{lane}_{yaw}" for lane in ("open","west")]
        print("Yaw",yaw)
        for phase in ("placed","ready","stop"):
            a,b=[parts[n,phase] for n in pair]
            require(set(a)==set(b)==set(ref),"Part identity")
            diff=max(math.dist(vec(a[k],""),vec(b[k],"")) for k in ref)
            turn=max(angle(a[k],b[k]) for k in ref)
            com=math.dist(vec(next(iter(a.values())),"com_"),vec(next(iter(b.values())),"com_"))
            if phase=="placed":
                require(diff<.002 and turn<.2,"Mismatched placement")
                for group in (a,b):
                    center=vec(next(iter(group.values())),"com_")
                    require(math.dist(center,(-58,.72,38))<.001,"Start COM")
                    head,tail=[vec(group[k],"") for k in ("Head_M","Tail5_M")]
                    actual=math.degrees(math.atan2(tail[2]-head[2],head[0]-tail[0]))
                    require(abs(actual-yaw)<.1,"Yaw")
            print(phase,"pair COM mm, max body mm, deg",round(com*1000,3),round(diff*1000,3),round(turn,3))
        for n in pair:
            r=outcomes[n]
            rows=ticks[n,"pull"]
            require(len(ticks[n,"settle"])==23 and len(ticks[n,"release"])==1,"Settle or release")
            require(len(rows)==int(r["drag_ticks"])<=350,"Pull budget")
            require((float(r["final_x"])>=-53 and r["acquired"]=="True")== (r["goal"]=="True"),"Goal")
            require(len(ticks[n,"stale"])==(18 if r["reacquire"]=="True" else 0),"Stale duration")
            require(sum(x["status"].startswith("Blocked") for x in rows)==int(r["blocked"]),"Blocked ticks")
            print(n, "goal",r["goal"],"ticks",len(rows),"lag",r["peak_lag"],"blocked",r["blocked"],
                  "status",r["status"],"release/reacquire/timeout",r["release"],r["reacquire"],r["timeout"])
            for label,value in forces[n].most_common(5):
                print(" ",label,"events",events[n][label],"sum impulse magnitudes",round(value,3))


if __name__=="__main__":
    review(Path(sys.argv[1]))
