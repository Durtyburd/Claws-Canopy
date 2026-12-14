"""Read-only comparison of WestDragChecks trial traces. PASS is capture only."""
import csv
import math
import re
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


def clearance(folder,setup,labels,ref,yaws,expected):
    require(setup.count("clear_start travel_m=3.90 goal_x=-53 offset_m=1.70")==1,"Clear distance")
    players=re.findall(r"^(\S+) player_start=(\S+)$",setup,re.M)
    require(len(players)==len(labels) and {n for n,_ in players}==labels,"Player records")
    for _,position in players:
        require(math.dist(tuple(map(float,position.split(","))),(-55.2,.2,38))<.001,"Player start")
    probes=Counter()
    hits=Counter()
    events=Counter()
    for r in read(folder,"clearance"):
        n,phase,t=key(r)
        subject,kind,obj=r["subject"],r["kind"],r["object"]
        require(n in labels and (subject in ref or subject=="player"),"Probe identity")
        require((phase=="placed" and t==0) or (phase=="settle" and 1<=t<=23),"Probe time")
        if kind in ("probe","overlap"):
            require(t==0 or subject=="player","Unexpected overlap probe")
            if kind=="probe":
                probes[n,subject,t]+=1
                continue
        else:
            require(t>0 and subject in ref and kind in ("enter","stay","exit"),"Callback identity")
            events[n,t,subject,kind,obj]+=1
        require(obj,"Unnamed contamination")
        hits[n]+=1
    require(events==expected,"Unmatched non-road contacts")
    for n in labels:
        require(all(probes[n,b,0]==1 for b in ref) and
                all(probes[n,"player",t]==1 for t in range(24)),"Incomplete probes")
    print("Clear-start mode, nominal travel 3.90 m")
    for yaw in yaws:
        total=hits[f"open_{yaw}"]+hits[f"west_{yaw}"]
        line=f"pair {yaw} {'CONTAMINATED' if total else 'CLEAR'} events={total}"
        require(setup.splitlines().count(line)==1,"Pair classification")
        print(line,"exclude both arms" if total else "eligible")


def review(folder):
    setup=(folder/"setup.txt").read_text()
    attack="reference attack=" in setup
    clear="clear_start " in setup
    start_x=-56.9 if clear else -58
    yaws=(0,90,-90,45,-45) if attack else (0,90,-90)
    labels={f"{lane}_{yaw}" for lane in ("open","west") for yaw in yaws}
    poses=re.findall(r"^(\S+) (attack|idle)=(\S+) fall_ticks=(\d+) sleeping=(\d+)$",setup,re.M)
    require(len(poses)==len(labels)+1 and {r[0] for r in poses}==labels|{"reference"},"Missing death samples")
    for name,mode,phase,steps,asleep in poses:
        require(mode==("attack" if attack else "idle"),"Mixed death modes")
        require(abs(float(phase)-(.1152 if attack else .06))<(.0001 if attack else .001),"Wrong clip phase")
        require((asleep=="15" and 1<=int(steps)<=600) if name=="reference" else steps=="1","Fall timing")
    for yaw in yaws:
        require(setup.count(f"open_{yaw} restored both gate colliders and verified road")==1,"Gate cleanup")
    results=list(read(folder,"outcomes"))
    outcomes={r["trial"]:r for r in results}
    require(len(results)==len(labels) and set(outcomes)==labels,"Incomplete outcomes")
    print("Attack" if attack else "Idle","reference and",len(labels),"deaths verified")
    for r in results:
        failed=[name for name in ("acquired","goal","release","reacquire","timeout") if r[name]!="True"]
        if failed:
            print("First outcome failure",r["trial"],failed[0],r["status"],
                  "remaining m",round(max(0,-53-float(r["final_x"])),4))
            break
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
    expected=Counter()
    for r in read(folder,"contacts"):
        k=key(r)
        require(k in callbacks and r["limb"] in ref,"Unexpected collision")
        if int(r["point"])>0:
            continue
        counts[k]+=1
        point_counts[k]+=math.hypot(*vec(r,"callback_i"))
        if clear and k[1]=="settle":
            obj=r["other"]
            if not (obj=="Forest environment - existing project assets/Dirt route - Logging hunt spur" or
                    obj.split("/")[0]=="SmallTarget(Clone)" or
                    (r["kind"]=="exit" and obj==("West drag attack reference pad" if attack else "West drag idle reference pad"))):
                expected[k[0],k[2],r["limb"],r["kind"],obj or "unknown"]+=1
        if k[1]!="pull" or r["kind"]=="exit":continue
        obj=r["other"].split("/")[-1]
        require(not (k[0].startswith("open") and "Foot gate " in obj),"Control hit a gate")
        label=(r["limb"],obj)
        events[k[0]][label]+=1
        forces[k[0]][label]+=math.hypot(*vec(r,"callback_i"))
    require(all(counts[k]==n for k,n in callbacks.items()),"Contact event count")
    if clear:
        clearance(folder,setup,labels,ref,yaws,expected)
    for rows in ticks.values():
        for r in rows:
            require(math.isclose(point_counts[key(r)],float(r["sum_magnitudes"]),abs_tol=.0001,rel_tol=.00001),"Impulse total")
    for yaw in yaws:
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
                    require(math.dist(center,(start_x,.72,38))<.001,"Start COM")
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
                  "status",r["status"],"release/reacquire/timeout",r["release"],r["reacquire"],r["timeout"],
                  "remaining m",round(max(0,-53-float(r["final_x"])),4))
            for label,value in forces[n].items():
                if "Foot gate " in label[1]:
                    print(" gate",label,"events",events[n][label],"sum impulse magnitudes",round(value,3))
            for label,value in forces[n].most_common(5):
                print(" ",label,"events",events[n][label],"sum impulse magnitudes",round(value,3))


if __name__=="__main__":
    review(Path(sys.argv[1]))
