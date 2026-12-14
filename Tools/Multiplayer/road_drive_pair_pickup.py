"""Offline evidence for the optional loose Raptor prelude to the delivery drive."""
import math
from road_drive_pair import check, finite, vec


def wire(peer, rev):
    pick=peer["pick"]
    rows=pick["wire"]
    kinds=[r["kind"] for r in rows]
    check(kinds.count("hook")==pick["uses"]==1 and kinds.count("secure")==pick["secures"]==1 and
          kinds.count("reel")==pick["reels"]>=2 and "hold" in kinds,"pickup action counts")
    a,b=kinds.index("hook"),kinds.index("secure")
    first=kinds.index("reel")
    last=len(rows)-1-kinds[::-1].index("reel")
    check(kinds.index("hold")<a<first<last<b and "walk" in kinds[a+1:first] and
          "walk" in kinds[b+1:] and kinds[first:last+1]==["reel"]*(last-first+1) and
          kinds[last+1:b]==["neutral"]*pick["neutrals"] and pick["neutrals"]>0,"pickup order")
    for i,r in enumerate(rows):
        k=r["kind"]
        check(r["player"]==peer["guest"] and r["component"]==peer["packets"][0]["component"] and
              r["generation"]==peer["generation"] and r["use"] is (k=="hold") and r["brake"] is False and
              finite(*(r[f] for f in ("frame","time","scaled","range","yaw","pitch"))) and
              (not i or rows[i-1]["frame"]<=r["frame"]),"pickup sender or controls")
        if k=="hook":
            check(r["target"]==peer["body"] and int(r["revision"])==rev and
                  r["hit"] not in ("","none",None) and r["limb"] and 0<r["range"]<=4 and
                  abs(math.dist(vec(r["eye"]),vec(r["point"]))-r["range"])<.001,"pickup body ray")
        elif k=="secure":
            check(r["winch"]==peer["truck"] and int(r["revision"])==rev+1 and
                  0<r["range"]<=3.5,"pickup Secure")
        elif k in ("walk","reel"):
            check(i>a and int(r["revision"])==rev+(3 if i>b else 1),"pickup movement revision")
        else:
            check(k=="neutral" or (k=="hold" and i<first),"unexpected pickup input")
    # Ignore only idle padding across the two independent barrier polls.
    keys=("kind","player","generation","component","yaw","pitch","target","winch")
    end=len(rows)-kinds[::-1].index("walk")
    return [tuple(r[k] for k in keys) for r in rows[kinds.index("hold"):end]],rows[a]


def samples(peer,rev):
    pick=peer["pick"]
    rows=pick["samples"]
    fixed=[s for s in rows if s["tick"]]
    render=[s for s in rows if not s["tick"]]
    check(len(rows)<=12000 and list(dict.fromkeys(s["phase"] for s in render))==
          ["staging","hook","operate","reel","secure","approach"],"pickup stages")
    for s in rows:
        check(finite(*(s[k] for k in ("time","real","frame","range","reach","gap","startError","endError",
                                     "speed","clearance","age","refresh"))) and
              abs(math.dist(vec(s["mount"]),vec(s["center"]))-s["gap"])<.001 and
              abs(math.dist(vec(s["feet"]),vec(s["center"]))-s["reach"])<.001,"pickup geometry")
        state=3 if s["secured"] else 1 if s["hooked"] else 0
        check(not (s["secured"] and s["hooked"]) and int(s["revision"])==rev+state,"pickup claim")
    stages={s["phase"]:s for s in render}
    loose,hook,op,ready,bed,cab=stages.values()
    check(loose["range"]>5 and loose["reach"]<=4 and 3.5<loose["gap"]<=30 and
          hook["range"]>5 and hook["gap"]>3.5 and max(hook["startError"],hook["endError"])<=.0001 and
          op["range"]<5 and op["gap"]>3.5 and ready["gap"]<=3.5 and ready["neutrals"]>0 and
          ready["status"]=="Ready to secure" and cab["range"]<5,"pickup arrivals")
    for s in render:
        check(s["hooked"] is (s["phase"] in ("hook","operate","reel")) and
              s["cable"] is s["hooked"] and s["secured"] is (s["phase"] in ("secure","approach")),
              "pickup rendered cable or bed")
    if peer["role"]=="guest":
        check(not fixed and pick["cross"]==0,"guest physics")
        return {}
    check([s["tick"] for s in fixed]==list(range(1,len(fixed)+1)) and
          0<pick["cross"]<=len(fixed),"pickup fixed ticks")
    pre=[s for s in fixed if not s["secured"]]
    check(fixed[:len(pre)]==pre and all(s["clearance"]>0 and (not s["reels"] or
          s["hooked"] and s["range"]<5) for s in pre),"pickup cable clearance")
    cross=next((s for s in pre if s["gap"]<=3.5),None)
    check(cross and cross["tick"]==pick["cross"] and cross["held"] and cross["active"] and
          cross["age"]<.3 and cross["refresh"]<.5 and cross["reels"]>0 and not cross["neutrals"],
          "passive pickup crossing")
    check(any(s["tick"]>cross["tick"] and s["neutrals"] and not s["held"] for s in pre),
          "no authoritative Reel release")
    return dict(crossTick=cross["tick"],crossGap=cross["gap"],minClearance=min(s["clearance"] for s in pre),
                lastRefreshAge=pre[-1]["refresh"],startGap=loose["gap"],readyGap=ready["gap"])


def pickup_check(host,guest):
    rev=int(host["pick"]["initialRevision"])
    g=guest["pick"]
    check(all(g[k] is True for k in ("pinned","released","pressed","neutral")) and
          finite(g["held"]) and g["held"]>=.45 and
          len(set(guest["bindings"].split("|")+[g["reelKey"],g["secureKey"]]))==8,"pickup guest edges")
    result=dict(hold=g["held"],reels=g["reels"])
    streams=[]
    for p in (host,guest):
        x=p["pick"]
        check(p["pickup"] and x["phase"]=="cab" and x["placements"]==int(p is host) and
              x["body"]==p["body"]==host["body"] and int(x["initialRevision"])==rev and
              int(p["revision"])==rev+3 and all(x[k] is True for k in ("staged","walked","secured","approached")),
              "pickup setup or handoff")
        commands,hit=wire(p,rev)
        streams.append(commands)
        result[p["role"]+"Hit"]=[hit["hit"],hit["limb"],hit["range"]]
        result.update(samples(p,rev))
    check(streams[0]==streams[1],"pickup command mismatch")
    return result
