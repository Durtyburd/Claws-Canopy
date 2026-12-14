"""Closed driver --hook records. Image content still needs human review."""
import json
import math
import re

from PIL import Image

EPS = .0001


def check(ok, reason):
    if not ok:
        raise ValueError("driver hook: " + reason)


def finite(*args):
    check(all(type(v) in (int, float) and math.isfinite(v) for v in args), "invalid number")


def vec(p):
    v = tuple(p[k] for k in "xyz")
    finite(*v)
    return v


def image_size(path):
    with Image.open(path) as im:
        check(im.format == "PNG", "wrong capture format")
        im.verify()
    with Image.open(path) as im:
        check(im.convert("RGB").getcolors(maxcolors=1) is None, "blank capture")
        return im.size


def frames(peer, phases, plan, haul=False):
    h = peer["hook"]
    host = peer["role"] == "host"
    check(h["plan"] == plan and h["species"] == "Raptor" and h["removed"] is (not haul), "identity or cleanup")
    rows = h["frames"]
    check(9 <= len(rows) <= (5400 if haul else 1800), "sample count")
    frame = peer["samples"][4 if haul else 0]["frame"]
    end = peer["loads"][0]["frame"] if haul else peer["samples"][1]["frame"]
    timeline = -math.inf
    groups = {}
    for i, phase in enumerate(phases):
        hooked = i == 1 or (haul and phase in ("pull","ready"))
        bed = haul and phase == "bed"
        aim = not haul or phase in ("loose","hooked")
        moving = haul and phase == "pull"
        revision = (3 if bed else int(hooked)) if haul else i
        group = groups[phase] = [r for r in rows if r["phase"] == phase]
        check((1 <= len(group) < 3000 if moving else 3 <= len(group) <= 600), "phase count " + phase)
        last = None
        stable = 0
        for r in group:
            finite(*(r[k] for k in ("timeline", "range", "reach", "operatorRange", "gap", "rawGap",
                                    "lateShift", "motion", "startError", "cableError")))
            check(type(r["frame"]) is int and frame < r["frame"] < end and
                  timeline <= r["timeline"], "stale sample")
            frame, timeline = r["frame"], r["timeline"]
            check(all(r[k] == plan[k] for k in ("body", "receipt")) and (not aim or r["limb"] == plan["limb"]) and
                  r["revision"] == str(int(plan["revision"])+revision) and
                  r["target"] == (plan["body"] if hooked else 0) and
                  r["enabled"] is hooked and all(r[k] is (hooked or bed) for k in ("claimed", "attached")) and
                  r["dragging"] is False and r["delivered"] is False and r["secured"] is bed and r["count"] == int(bed) and
                  all(r[k] == h[k] for k in ("cash", "credit")), "claim, cable, revision or payout")
            check((not aim or (0 < r["range"] <= 4 and 0 <= r["reach"] <= 4)) and 0 <= r["operatorRange"] < 5 and
                  0 < r["gap"] <= 30 and r["motion"] >= 0, "operator geometry")
            anchor = vec(r["anchor"])
            raw, capsule, mount = map(vec, (r["raw"], r["capsule"], r["mount"]))
            check(math.dist(anchor, raw if host else capsule) <= EPS, "local anchor")
            if haul:
                check(r["frozen"] is (bed or not host), "host dynamics")
                if aim:
                    check(r["gap"] > 3.5, "already within secure range")
                if phase == "ready":
                    check(r["gap"] <= 3.5 and r["status"] == "Ready to secure", "secure readiness")
                if bed:
                    check(math.dist(anchor, vec(r["bed"])) < (.01 if host else .05), "bed offset")
            metrics = dict(gap=math.dist(anchor, mount), rawGap=math.dist(raw, mount),
                           startError=math.dist(vec(r["start"]), mount), cableError=math.dist(vec(r["end"]), anchor),
                           lateShift=math.dist(vec(r["before"]), anchor))
            if last is not None:
                metrics["motion"] = math.dist(anchor, last)
            last = anchor
            check(all(math.isclose(r[k], v, rel_tol=1e-6, abs_tol=1e-6) for k,v in metrics.items()),
                  "inconsistent distances")
            if max(r["lateShift"], r["motion"]) <= EPS:
                if hooked:
                    check(max(metrics["startError"], metrics["cableError"]) <= EPS, "settled endpoints")
                stable += 1
            else:
                stable = 0
        check(moving or stable >= 3, "missing settled tail")
        if not host and aim:
            prompt = group[-1]["prompt"]
            check(prompt == "" if hooked else ("grip" in prompt.lower() and "hook" in prompt.lower() and
                  h["use"] in prompt), "guest aimed prompt")
    check(rows == [r for group in groups.values() for r in group], "phase order")
    return groups


def compare(root, peers, phases):
    plan = json.loads((root/"hook.json").read_bytes())
    host, guest = peers["host"], peers["guest"]
    h, g = host["hook"], guest["hook"]
    check(plan["run"] == host["run"] and type(plan["body"]) is int and plan["body"] > 0 and
          plan["body"] not in (host["host"], host["guest"], host["truck"]) and
          re.fullmatch("[0-9a-f]{32}", plan["receipt"]) and plan["limb"] and
          0 <= int(plan["revision"]) < 2**64-2, "bad plan")
    vec(plan["point"])
    check(h["uses"] == h["releases"] == 1 and h["expected"] == plan["body"] and
          h["commandLimb"] == plan["limb"] and 0 < h["commandRange"] <= 4 and
          h["releaseTruck"] == host["truck"] and h["releaseRevision"] == str(int(plan["revision"])+1)
          and all(h[k] == g[k] for k in ("cash","credit")), "commands or credits")
    finite(g["duration"], g["progress"])
    keys = {k:g[k] for k in ("use", "release", "secure", "reel", "drag")}
    check(g["useEdge"] is True and g["releaseEdge"] is True and g["holdFrames"] >= 2 and
          .45 <= g["duration"] < 3 and 0 < g["progress"] <= 1 and all(keys.values()) and
          keys["use"] != keys["release"], "mapped input")
    a, b = frames(host, phases, plan), frames(guest, phases, plan)
    result = dict(body=plan["body"], limb=plan["limb"], keys=keys, held=g["duration"])
    for phase in phases:
        hr, gr = a[phase], b[phase]
        check(hr[0]["timeline"] <= gr[0]["timeline"] and gr[-1]["timeline"] <= hr[-1]["timeline"],
              "missing host time bracket")
        pairs = [(min(hr, key=lambda r:abs(r["timeline"]-row["timeline"])),row) for row in gr]
        final = gr[-1]
        result[phase] = dict(png=image_size(root/("guest."+phase+".png")), frame=final["frame"],
            aimed=final["prompt"], status=final["status"], gap=final["gap"], rawGap=final["rawGap"],
            expected659=("secure" if final["gap"] <= 3.5 else "reel") if final["enabled"] else None,
            maxSkew=max(abs(x["timeline"]-y["timeline"]) for x,y in pairs),
            maxCenterGap=max(math.dist(vec(x["anchor"]), vec(y["anchor"])) for x,y in pairs),
            maxMotion=max(r["motion"] for r in hr+gr), maxLateShift=max(r["lateShift"] for r in hr+gr),
            maxCableError=max(r["cableError"] for r in hr+gr) if final["enabled"] else None)
    return result
