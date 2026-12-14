"""Read-only checks for the held-Reel disconnect branch of road_drive_pair."""
import math
import re
from road_drive_pair import check, finite, vec


def departure(p,rev):
    x=p["pick"]
    wire=x["wire"]
    kinds=[r["kind"] for r in wire]
    check(x["body"]==p["body"] and x["placements"]==int(p["role"]=="host") and
          x["staged"] and x["walked"] and not x["secured"] and int(x["initialRevision"])==rev and
          x["uses"]==kinds.count("hook")==1 and x["neutrals"]==x["secures"]==0 and
          x["cross"]==0 and x["reels"]==kinds.count("reel")>=2,"disconnect setup or counts")
    i=kinds.index("hook")
    j=kinds.index("reel")
    check("hold" in kinds[:i] and "walk" in kinds[i+1:j] and
          all(k=="reel" for k in kinds[j:]),"disconnect while holding")
    for n,r in enumerate(wire):
        k=r["kind"]
        check(r["player"]==p["guest"] and r["component"]==wire[0]["component"] and
              r["generation"]==p["generation"] and not r["brake"] and r["use"]==(k=="hold") and
              k in ("hold","hook","walk","neutral","reel") and
              finite(r["yaw"],r["pitch"],r["time"]) and (not n or wire[n-1]["frame"]<=r["frame"]),
              "guest command identity or order")
        if k=="hook":
            check(r["target"]==p["body"] and int(r["revision"])==rev and
                  r["hit"] not in ("","none",None) and r["limb"] and 0<r["range"]<=4 and
                  abs(math.dist(vec(r["eye"]),vec(r["point"]))-r["range"])<.001,"disconnect hook ray")
        if k in ("walk","reel"):
            check(n>i and int(r["revision"])==rev+1,"wrong active hook revision")
    samples=x["samples"]
    render=[s for s in samples if not s["tick"]]
    check([s["phase"] for s in render[:2]]==["staging","hook"] and not render[0]["cable"] and
          not render[0]["hooked"] and render[0]["range"]>5 and render[0]["reach"]<=4 and
          max(render[1]["startError"],render[1]["endError"])<=.0001 and
          all(s["hooked"] and s["cable"] for s in render[1:]) and
          any(s["phase"]=="operate" and s["range"]<5 for s in render),"disconnect cable or operator")
    for s in samples:
        check(not s["secured"] and 3.5<s["gap"]<=30 and int(s["revision"])==rev+int(s["hooked"]) and
              abs(math.dist(vec(s["center"]),vec(s["mount"]))-s["gap"])<.001,"pre-loss geometry")
    return [tuple(r[k] for k in ("kind","component","yaw","pitch","target"))
            for r in wire[kinds.index("hold"):]]


def survivor_wire(h,rev):
    loss=h["loss"]
    wire=loss["wire"]
    kinds=[p["kind"] for p in wire]
    check(kinds.count("reel")==loss["reels"]>=2 and kinds.count("secure")==loss["secures"]==1 and
          kinds.count("unload")==loss["releases"]==1 and loss["neutrals"]>0,"survivor action counts")
    start=kinds.index("reel")
    secure=kinds.index("secure")
    end=start+loss["reels"]
    check(kinds[:start]==["neutral"]*start and kinds[start:end]==["reel"]*loss["reels"] and
          kinds[end:secure]==["neutral"]*loss["neutrals"] and secure<kinds.index("unload") and
          all(k in ("neutral","unload") for k in kinds[secure+1:]),"survivor action order")
    for i,r in enumerate(wire):
        check(r["player"]==h["host"] and r["component"]==wire[0]["component"] and
              r["generation"]==loss["generation"] and finite(r["time"],r["range"]) and
              r["range"]<5 and not r["use"] and (not i or r["frame"]>=wire[i-1]["frame"]),
              "survivor command identity")
        if r["kind"]=="reel":
            check(not r["brake"] and int(r["revision"])==rev+1,"survivor Reel revision")
        if r["kind"] in ("secure","unload"):
            check(r["winch"]==h["truck"] and int(r["revision"])==rev+(1 if i==secure else 3),
                  "survivor winch action revision")


def disconnect_check(h,g):
    check(h["role"]=="host" and g["role"]=="guest" and h["owner"]>0 and
          len({h[k] for k in ("truck","guest","host","body")})==4 and
          min(h[k] for k in ("truck","guest","host","body"))>0 and
          re.fullmatch("[a-f0-9]{32}",h["receipt"]) and
          all(h[k]==g[k] for k in ("guest","truck","host","generation","body","day","credit","cash",
                                    "receipt","revision")) and
          all(p["parts"]>1 and not p["destroys"] and not p["finish"] and not p["packets"] for p in (h,g)),
          "disconnect identity or unexpected delivery")
    rev=int(h["pick"]["initialRevision"])
    check(rev>0 and int(h["revision"])==rev+3,"wrong expected secure revision")
    a,b=departure(h,rev),departure(g,rev)
    # StopClient may discard final unsent positive samples. No differing dispatched commands.
    check(a==b[:len(a)] and all(x[0]=="reel" for x in b[len(a):]),"guest wire mismatch")
    x=g["pick"]
    loss=h["loss"]
    check(all(x[k] for k in ("pinned","released","pressed")) and not x["neutral"] and
          x["held"]>=.45 and finite(x["held"]) and g["loss"]["held"] and g["loss"]["offline"] and
          not g["loss"]["ticks"] and not g["loss"]["wire"] and
          len(set(g["bindings"].split("|")+[x["reelKey"]]))==4,"guest held shutdown")
    check(loss["placements"]==1 and loss["emptyReceipts"]==0 and
          len(set(loss["keys"].split("|")))==3 and h["pick"]["phase"]=="unloaded" and
          all(loss[k] for k in ("held","focused","neutral","secured","unloaded")),"survivor completion")
    fixed=[s for s in h["pick"]["samples"] if s["tick"]]
    check([s["tick"] for s in fixed]==list(range(1,loss["signal"]+1)) and
          all(s["clearance"]>0 for s in fixed),"departure tick continuity")
    s=fixed[-1]
    check(s["active"] and s["held"] and s["hooked"] and s["age"]<.3 and s["reels"]>=2 and
          s["range"]<5 and s["speed"]>0 and 3.5<s["gap"]<loss["armGap"],"inactive departure")
    survivor_wire(h,rev)
    rows=loss["ticks"]
    for i,r in enumerate(rows):
        check(r["index"]==i+1 and finite(*(r[k] for k in ("at","last","gap","speed","bed","range"))) and
              r["range"]<5 and (not i or (rows[i-1]["at"]<r["at"] and rows[i-1]["reels"]<=r["reels"])) and
              sum(r[k] for k in ("hooked","secured","loose"))==1 and
              r["target"]==(h["body"] if r["hooked"] else 0) and
              int(r["revision"])==rev+(1 if r["hooked"] else 3 if r["secured"] else 4),
              "lost claim, target or tick continuity")
    states=[next(k for k in ("hooked","secured","loose") if r[k]) for r in rows]
    check(list(dict.fromkeys(states))==["hooked","secured","loose"] and
          states==sorted(states,key=("hooked","secured","loose").index) and
          states.count("loose")>=10 and all(r["bed"]<=.01 for r in rows[states.index("loose")-3:states.index("loose")])
          and states.count("secured")>=3,"bed or unload sequence")
    removed=next((i for i,r in enumerate(rows) if r["removed"]),None)
    check(removed is not None and all(r["removed"] for r in rows[removed:]) and
          rows[removed]["active"] and rows[removed]["at"]-rows[removed]["last"]<.50001,"inactive removal")
    last=rows[removed]["last"]
    first=next((i for i,r in enumerate(rows) if r["reels"]),None)
    check(first is not None and first>removed and all(not r["held"] for r in rows[:first]) and
          all(r["last"]==last and r["hooked"] for r in rows[removed:first]),"unrequested refresh")
    expired=[r for r in rows[removed:first] if not r["active"] and r["at"]-last>=.49999]
    check(len(expired)>=5 and not any(r["active"] for r in rows[expired[0]["index"]:first]),
          "missing idle expiry")
    fresh=[r for r in rows[first:] if r["held"] and r["active"] and r["hooked"] and r["last"]>last]
    inside=loss["startGap"]<=3.5
    check(finite(loss["startGap"],loss["finishGap"]) and loss["alreadyInside"] is inside and
          loss["finishGap"]<=3.5 and any(r["gap"]<=3.5 for r in fresh) and
          (inside or loss["closing"] and any(r["gap"]<loss["startGap"] for r in fresh)),
          "missing survivor activation or closing")
    return dict(result="already in range" if inside else "survivor closed into range",
                receipt=h["receipt"],guestSent=x["reels"],guestReceived=h["pick"]["reels"],
                signalGap=s["gap"],removalGap=rows[removed]["gap"],expiryGap=expired[0]["gap"],
                expiryAge=expired[0]["at"]-last,hostStart=loss["startGap"],hostFinish=loss["finishGap"],
                survivorReels=loss["reels"],looseTicks=states.count("loose"),earnings=0)
