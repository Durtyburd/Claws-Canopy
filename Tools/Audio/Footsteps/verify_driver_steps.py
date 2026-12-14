"""Read closed guest_step reports. Counts establish source requests, not output PCM."""
import json
import math
import re


PHASES = ("idle", "approach", "parked", "cab", "exited", "return", "stop")
FOREST = "North shaped forest terrain"


def check(condition, label):
    if not condition:
        raise ValueError(label)


def finite(value):
    return type(value) in (int, float) and math.isfinite(value)


def verify_isolation(folder, token, driver):
    check((folder / "isolated").read_text(encoding="ascii") == token, "wrong isolation marker")
    reports = []
    scopes = set()
    for role in ("host", "client"):
        r = json.loads((folder / (role + ".json")).read_bytes())
        check(isinstance(r, dict) and r.get("role") == role and r.get("run") == token and
              r.get("passed") is True and not r.get("error") and r.get("driver") is driver and
              r.get("slotless") is True, "wrong mode, failed run or open slot " + role)
        scope = r.get("scope")
        check(isinstance(scope, str) and re.fullmatch("crew-save-[a-f0-9]{32}", scope)
              and scope not in scopes, "invalid or shared save root")
        scopes.add(scope)
        ep = r.get("endpoint")
        check(isinstance(ep, str) and re.fullmatch(r"127\.0\.0\.1:[1-9][0-9]{0,4}", ep)
              and int(ep.split(":")[1]) <= 65535 and
              (ep == "127.0.0.1:17985") == (role == "host"), "wrong local endpoint")
        reports.append(r)
    return reports


def verify_driver(folder, token):
    reports = verify_isolation(folder, token, True)
    pair = None
    for r in reports:
        host = r["role"] == "host"
        ids = tuple(r.get(k) for k in ("host", "client", "truck"))
        check(all(type(i) is int and i > 0 for i in ids) and len(set(ids)) == 3 and
              (pair is None or ids == pair), "identity mismatch")
        pair = ids
        check(r.get("motorEnabled") is host and r.get("remoteSilent") is True and
              r.get("checks") == ["idle", "parked", "exited", "stop"] and
              all(r.get(k) == 0 for k in ("idlePlays", "stopPlays", "hostPlays", "airPlays")),
              "ownership or quiet checks")
        rows = r.get("points")
        check(isinstance(rows, list) and len(rows) == len(PHASES), "missing checkpoints")
        p = dict(zip(PHASES, rows))
        frame = -1
        for phase, row in p.items():
            cab = phase == "cab"
            check(isinstance(row, dict) and row.get("phase") == phase and
                  all(finite(row.get(k)) for k in ("x", "z", "ray", "viewError")) and
                  type(row.get("frame")) is int and row["frame"] >= frame and
                  type(row.get("played")) is int and row["played"] >= 0 and
                  row.get("listeners") == 1 and 0 <= row["viewError"] < .02 and
                  row.get("driven") is cab and row.get("vehicle") == (ids[2] if cab else 0),
                  "invalid checkpoint " + phase)
            frame = row["frame"]
            if not cab:
                check(row.get("support") == FOREST and abs(row["x"] + 105) < .3, "wrong lane")
        check(abs(p["idle"]["z"] - 96) < .1 and abs(p["exited"]["z"] - 101) < .1 and
              0 < p["parked"]["ray"] <= 4, "wrong start, exit or entry ray")
        contacts = r.get("contacts")
        check(isinstance(contacts, list) and all(isinstance(c, dict) for c in contacts), "contacts")
        index = 0
        last = -1
        count = p["idle"]["played"]
        for phase, row in p.items():
            if phase in ("approach", "return"):
                sign = 1 if phase == "approach" else -1
                start = p["idle" if sign == 1 else "exited"]["z"]
                length = sign * (row["z"] - start)
                check(4.9 <= length < 6.5, "short or excessive travel " + phase)
                n = row["played"] - count
                check(n == 0 if host else 2 <= n <= 3, "unexpected step count " + phase)
                leg = contacts[index:index+n]
                check(len(leg) == n and (host or any(c.get("playing") is True for c in leg)),
                      "no active source " + phase)
                progress = 0
                for c in leg:
                    check(c.get("phase") == phase and c.get("support") == FOREST and
                          isinstance(c.get("clip"), str) and re.fullmatch("leaves_walk_0[1-4]", c["clip"])
                          and finite(c.get("time")) and c["time"] > last and finite(c.get("z")) and
                          type(c.get("playing")) is bool, "invalid walk contact")
                    distance = sign * (c["z"] - start)
                    check(progress < distance <= length + .1, "non-advancing contact")
                    progress, last = distance, c["time"]
                count, index = row["played"], index + n
            check(row["played"] == count, "unexpected contact " + phase)
        check(index == len(contacts), "unaccounted contacts")
    return pair
