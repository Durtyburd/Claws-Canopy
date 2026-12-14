"""Offline DriverPairCheck diagnostics. Coordinates are in metres, angles in degrees.
The input report and sidecar hashes are checked by driver_pair.verify first.
"""
import bisect
import json
import math
from statistics import fmean


def require(ok, message):
    if not ok:
        raise ValueError("driver pose: " + message)


def finite(*values):
    require(all(type(v) in (float, int) and math.isfinite(v) for v in values), "invalid number")


def vec(v, keys="xyz"):
    out = tuple(v[k] for k in keys)
    finite(*out)
    return out


def quat(q):
    values = vec(q, "xyzw")
    length = math.hypot(*values)
    require(length > 0, "zero quaternion")
    return tuple(x / length for x in values)


def delta(a, b):
    return tuple(x-y for x, y in zip(a, b))


def angle(a, b):
    dot = abs(sum(x*y for x, y in zip(quat(a), quat(b))))
    return math.degrees(2 * math.acos(min(1, dot)))


def cross(a, b):
    x, y, z = a
    u, v, w = b
    return y*w-z*v, z*u-x*w, x*v-y*u


def rotated(q, v):
    x, y, z, w = quat(q)
    first = cross((x, y, z), v)
    second = cross((x, y, z), first)
    return tuple(a + 2*(w*b+c) for a, b, c in zip(v, first, second))


def signed(host, guest):
    """All signed differences guest minus host. No fitted compensation."""
    h = rotated(host["rbRotation"], vec(host["localCom"]))
    g = rotated(guest["rbRotation"], vec(guest["localCom"]))
    diff = {k: delta(vec(guest[k]), vec(host[k])) for k in ("worldCom", "root", "rb", "localCom", "bed")}
    diff["rotatedLocal"] = delta(g, h)
    diff["predictedIfGuestZero"] = delta(diff["rb"], h)
    diff["zeroResidual"] = delta(diff["worldCom"], diff["predictedIfGuestZero"])
    diff["fullResidual"] = delta(diff["zeroResidual"], g)
    if "recoveryCenter" in guest:
        diff["recoveryCenter"] = delta(vec(guest["recoveryCenter"]), vec(host["recoveryCenter"]))
        diff["guestRecoveryVsHostCom"] = delta(vec(guest["recoveryCenter"]), vec(host["worldCom"]))
    return diff


def inventory(row):
    result = []
    for c in row["colliders"]:
        require(type(c["owner"]) is int and -1 <= c["owner"] <= 14 and c["path"] and
                c["kind"] in ("CharacterController", "CapsuleCollider", "SphereCollider", "BoxCollider") and
                all(type(c[k]) is bool for k in ("active", "enabled", "trigger")), "collider schema")
        for k in ("local", "world", "boundsCenter", "extents"):
            vec(c[k])
        result.append((c["path"], c["kind"]))
    require(sum(k == "CharacterController" for _, k in result) == 1, "missing controller")
    return result


def recovery_error(row, host):
    roots = [c for c in row["colliders"] if c["owner"] == 0 and c["active"] and
             c["enabled"] and not c["trigger"] and c["kind"] != "CharacterController"]
    require(len(roots) == 1 and roots[0]["kind"] == "CapsuleCollider", "expected single active root capsule")
    expected = row["worldCom"] if host else roots[0]["world"]
    return math.dist(vec(row["recoveryCenter"]), vec(expected))


def validate(t, p):
    host = p["role"] == "host"
    load = p["loads"][0]
    require(t["format"] in ("driver-pose-1", "driver-pose-2") and
            t["format"] == p.get("poseFormat", "driver-pose-1") and t["complete"] is True and
            all(t[k] == p[k] for k in ("pid", "arm", "run", "role", "truck")) and
            all(t[k] == load[k] for k in ("body", "receipt", "revision")), "sidecar identity")
    rows = t["rows"]
    require(type(t["count"]) is int and p["poseRows"] == t["count"] == len(rows) and
            4 <= len(rows) <= 160 and len(rows) % 2 == 0, "truncated or unbounded pairs")
    require(len(set(t["bones"])) == len(t["bones"]) == 14 and t["mesh"].startswith("Fallen ") and
            t["shapes"] >= 15, "binding inventory")
    shape_ids = inventory(rows[0])
    for i, r in enumerate(rows):
        require(r["phase"] == ("fixed", "render")[i % 2] and r["pair"] == i//2 and
                all(type(r[k]) is int for k in ("frame", "pair", "body", "truck", "generation", "interpolation"))
                and all(r[k] == t[k] for k in ("body", "truck", "revision")) and
                r["generation"] == rows[0]["generation"] > 0, "row identity or order")
        require(load["frame"] <= r["frame"] <= p["loads"][1]["frame"] and
                r["kinematic"] is load["frozen"] and type(r["autoCom"]) is bool and
                r["rendererEnabled"] is True, "capture outside loaded state")
        for k in ("root", "rb", "scale", "localCom", "worldCom", "bed", "truckPosition"):
            vec(r[k])
        for k in ("rotation", "rbRotation", "truckRotation"):
            quat(r[k])
        for k in ("source", "rigid", "render"):
            require(len(r[k]) == 14, "missing pivot")
            for v in r[k]:
                vec(v)
        require(len(r["colliders"]) == t["shapes"] and inventory(r) == shape_ids, "shape change")
        require(("recoveryCenter" in r) == (t["format"] == "driver-pose-2"), "recovery schema mismatch")
        if "recoveryCenter" in r:
            error = recovery_error(r, host)
            require(error <= .0001, f"{p['role']} {r['phase']} pair {r['pair']} recovery error {error} m")
        finite(*(r[k] for k in ("local", "timeline", "fixedTime", "realtime", "buffer", "lastBatch",
                                 "adjustment", "offset", "playback")), *r["boneTimes"])
        require(host or r["boneTimes"], "missing guest bone timestamps")
        require(all(a < b for a, b in zip(r["boneTimes"], r["boneTimes"][1:])), "bone timestamp order")
        if host:
            require(r["local"] == r["timeline"], "host clock")
        for snap in r["snapshots"]:
            finite(snap["adjusted"], snap["arrival"], snap["inferredSource"])
            vec(snap["position"])
            quat(snap["rotation"])
        if i >= 2:
            prev = rows[i-2]
            require(r["frame"] > prev["frame"] and r["realtime"] > prev["realtime"] and
                    r["fixedTime"] > prev["fixedTime"] and
                    (r["timeline"] > prev["timeline"] if host else r["timeline"] >= prev["timeline"]),
                    "non-advancing clock")
        if i % 2:
            require(r["realtime"] >= rows[i-1]["realtime"] and r["frame"] >= rows[i-1]["frame"],
                    "render before physics")
    return shape_ids


def local_summary(rows):
    first = rows[0]
    def drift(k):
        return max(math.dist(vec(r[k]), vec(first[k])) for r in rows)
    def relative(a, b):
        return max(math.dist(vec(r[a]), vec(r[b])) for r in rows)
    def pivots(a, b):
        return max(math.dist(vec(u), vec(v)) for r in rows for u, v in zip(r[a], r[b]))
    return dict(rows=len(rows), interval=[first["timeline"], rows[-1]["timeline"]],
                maxSpacing=max(b["timeline"]-a["timeline"] for a, b in zip(rows, rows[1:])),
                rootDrift=drift("root"), rbDrift=drift("rb"), comDrift=drift("worldCom"),
                localDrift=drift("localCom"), localMagnitude=math.hypot(*vec(first["localCom"])),
                localCom=vec(first["localCom"]), rootVsRB=relative("root", "rb"),
                rootVsRBDeg=max(angle(r["rotation"], r["rbRotation"]) for r in rows),
                comVsRB=relative("worldCom", "rb"), comVsBed=relative("worldCom", "bed"),
                comReconstruction=max(math.dist(delta(vec(r["worldCom"]),vec(r["rb"])),
                                                rotated(r["rbRotation"],vec(r["localCom"]))) for r in rows),
                sourceVsRender=pivots("source","render"), sourceVsRigid=pivots("source","rigid"),
                controllers=sorted(set((c["owner"],c["enabled"],c["active"]) for r in rows
                                       for c in r["colliders"] if c["kind"]=="CharacterController")))


def bracket(host, guest, adjusted):
    times = [r["timeline"] for r in host]
    for g in guest:
        at = g["timeline"] - (g["adjustment"] + g["offset"] if adjusted else 0)
        if not times[0] <= at <= times[-1]:
            continue
        j = max(1, bisect.bisect_left(times, at))
        # Select a real capture within a measured bracket, never interpolate a synthetic pose.
        k = min((j-1, j), key=lambda idx: abs(times[idx]-at))
        yield host[k], g, times[j]-times[j-1], times[k]-at


def paired(host, guest, adjusted):
    matches = list(bracket(host, guest, adjusted))
    if not matches:
        return dict(matched=0, missing=len(guest))
    diffs = [signed(h, g) for h, g, _, _ in matches]
    result = dict(matched=len(matches), missing=len(guest)-len(matches),
                  maxBracket=max(m[2] for m in matches), maxAbsSkew=max(abs(m[3]) for m in matches),
                  meanSigned={k: tuple(map(fmean, zip(*(d[k] for d in diffs)))) for k in diffs[0]},
                  maxNorm={k: max(math.hypot(*d[k]) for d in diffs) for k in diffs[0]})
    for k in ("rotation", "rbRotation"):
        result[k+"Degrees"] = max(angle(h[k],g[k]) for h,g,_,_ in matches)
    for k in ("source", "render", "rigid"):
        result[k+"Max"] = max(math.dist(vec(a),vec(b)) for h,g,_,_ in matches for a,b in zip(h[k],g[k]))
    colliders = [(a,b) for h,g,_,_ in matches for a,b in zip(h["colliders"],g["colliders"])]
    result["shapeFlagDifferences"] = sum(any(a[k] != b[k] for k in ("enabled","active","trigger","owner"))
                                         for a,b in colliders)
    for k in ("world","boundsCenter","extents"):
        result[k+"Max"] = max((math.dist(vec(a[k]),vec(b[k])) for a,b in colliders
                              if a["enabled"] and b["enabled"] and a["active"] and b["active"]), default=None)
    return result


def compare(root, peers):
    h, g = [json.loads((root / (role + ".pose.json")).read_bytes()) for role in ("host","guest")]
    require(h["format"] == g["format"] and validate(h, peers["host"]) == validate(g, peers["guest"]) and h["bones"] == g["bones"] and
            h["mesh"] == g["mesh"] and h["rows"][0]["generation"] == g["rows"][0]["generation"],
            "peer binding or generation mismatch")
    observed = h["format"] == "driver-pose-2"
    result = dict(format=h["format"], recoveryCenterVerified=observed)
    for i, phase in enumerate(("fixed","render")):
        host, guest = h["rows"][i::2], g["rows"][i::2]
        require(host[0]["timeline"] <= guest[0]["timeline"] and host[-1]["timeline"] >= guest[-1]["timeline"]
                and guest[-1]["timeline"]-guest[0]["timeline"] >= 1.25, "incomplete shared interval")
        result[phase] = dict(host=local_summary(host), guest=local_summary(guest),
                             measured=paired(host, guest, False), nominalRoot=paired(host, guest, True),
                             heldBoneSamples=sum(r["playback"] > r["boneTimes"][-1] for r in guest),
                             rootSnapshotCounts=sorted(set(len(r["snapshots"]) for r in guest)))
        if observed:
            result[phase]["host"]["maxRecoveryVsWorldCom"] = max(recovery_error(r, True) for r in host)
            result[phase]["guest"]["maxRecoveryVsCapsule"] = max(recovery_error(r, False) for r in guest)
    return result
