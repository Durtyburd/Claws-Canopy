"""Offline checks for driver_pair --haul. All distances in metres."""
import json
import math

from driver_pair_hook import check, finite, frames, image_size, vec


def ticks(h):
    rows = h["ticks"]
    check(3 <= len(rows) <= 1500, "fixed history")
    last, positive, neutral = -math.inf, 0, 0
    crossing = None
    refresh, expired = [], []
    for i,t in enumerate(rows):
        finite(*(t[k] for k in ("time","gap","radius","clearance","speed","refreshAge")))
        check(t["time"] > last and t["generation"] == h["generation"] and
              type(t["positive"]) is int and type(t["neutral"]) is int and
              positive <= t["positive"] <= h["reelPackets"] and neutral <= t["neutral"] <= h["neutralPackets"]
              and (not neutral or positive == t["positive"]), "fixed input history")
        last, positive, neutral = t["time"], t["positive"], t["neutral"]
        a, b, p = map(vec, (t["center"], t["mount"], t["operatorCenter"]))
        dx,dz = b[0]-a[0], b[2]-a[2]
        u = min(1,max(0,((p[0]-a[0])*dx+(p[2]-a[2])*dz)/max(1e-8,dx*dx+dz*dz)))
        clearance = math.hypot(p[0]-a[0]-u*dx,p[2]-a[2]-u*dz)-t["radius"]
        check(t["radius"] > 0 and clearance > 0 and abs(clearance-t["clearance"]) < 1e-5 and
              abs(math.dist(a,b)-t["gap"]) < 1e-5, "operator or gap geometry")
        if not positive:
            check(not t["active"] and not t["held"] and not neutral, "unexpected early Reel")
        if t["active"]:
            check(t["refreshAge"] < .5, "expired refresh marked active")
        if t["gap"] <= 3.5 and crossing is None:
            check(i > 0 and positive > 0 and not neutral and t["active"] and t["held"] and
                  any(r["active"] and r["held"] and r["status"] == "Reeling" for r in rows[:i]),
                  "passive crossing")
            crossing = t
        if neutral:
            check(crossing and positive >= 2 and not t["held"], "premature or ineffective neutral")
            (refresh if t["active"] else expired).append(t)
    check(rows[0]["positive"] == 0 and crossing and expired and positive == h["reelPackets"] and
          rows[-1]["refreshAge"] >= .5 and not rows[-1]["active"] and rows[-1]["gap"] <= 3.5,
          "incomplete crossing or neutral history")
    return dict(firstGap=rows[0]["gap"], crossing=crossing["time"], crossingGap=crossing["gap"],
                minClearance=min(t["clearance"] for t in rows), positive=positive, neutral=neutral,
                neutralWithRefresh=len(refresh), expiredTicks=len(expired),
                maxSpeedAfterExpiry=max(t["speed"] for t in expired))


def compare(root, peers, shots):
    plan = json.loads((root/"hook.json").read_bytes())
    host, guest = peers["host"], peers["guest"]
    h,g = host["hook"], guest["hook"]
    check(plan["run"] == host["run"] and plan["limb"] and int(plan["revision"]) > 0, "haul plan")
    vec(plan["point"])
    for p in peers.values():
        load = p["loads"][0]
        check(all(load[k] == plan[k] for k in ("receipt","body")) and
              int(load["revision"]) == int(plan["revision"])+3 and
              all(load[k] == p["hook"][k] for k in ("cash","credit")) and
              p["hook"]["releaseEdge"] is False and p["hook"]["releases"] == 0, "haul to bed identity")
    check(h["uses"] == h["securePackets"] == 1 and h["expected"] == plan["body"] and
          h["commandLimb"] == plan["limb"] and 0 < h["commandRange"] <= 4 and
          h["secureTruck"] == host["truck"] and h["secureRevision"] == str(int(plan["revision"])+1)
          and h["generation"] == g["generation"] and h["reelPackets"] >= 2 and h["neutralPackets"] >= 1,
          "haul commands")
    keys = {k:g[k] for k in ("use","reel","secure","drag")}
    finite(g["duration"],g["progress"])
    check(all(g[k] is True for k in ("useEdge","reelEdge","reelUp","secureEdge")) and
          .45 <= g["duration"] < 3 and g["holdFrames"] >= 2 and 0 < g["progress"] <= 1 and
          all(keys.values()) and len(set(keys.values())) == len(keys), "haul edges")
    phases = ("loose","hooked","pull","ready","bed")
    a,b = (frames(p, phases, plan, haul=True) for p in (host,guest))
    result = dict(body=plan["body"], limb=plan["limb"], keys=keys, fixed=ticks(h))
    for phase in shots:
        hr,gr = a[phase],b[phase]
        check(hr[0]["timeline"] <= gr[0]["timeline"] <= gr[-1]["timeline"] <= hr[-1]["timeline"],
              "haul bracket " + phase)
        result[phase] = dict(png=image_size(root/("guest."+phase+".png")), frame=gr[-1]["frame"],
                             corrected=gr[-1]["gap"], raw=gr[-1]["rawGap"], status=gr[-1]["status"])
    result["straddle"] = all(r["rawGap"] <= 3.5 < r["gap"] for r in b["hooked"])
    for role,groups in (("host",a),("guest",b)):
        pull = groups["pull"]
        check(pull[-1]["gap"] <= 3.5 and any(r["gap"] > 3.5 for r in pull), "missing rendered pull")
        result[role] = dict(maxBedGap=max(math.dist(vec(r["anchor"]),vec(r["bed"])) for r in groups["bed"]),
                            maxMovingEndError=max(r["cableError"] for r in pull),
                            maxMovingStartError=max(r["startError"] for r in pull),
                            maxLateShift=max(r["lateShift"] for r in pull))
    return result
