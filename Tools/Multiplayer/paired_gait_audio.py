"""Verify paired dinosaur gait audio JSON offline. See paired_gait_audio.md."""
import argparse
import json
import math
from pathlib import Path
import sys
import uuid

MAX_AGE = .250
FUTURE = .100
BLOCKERS = "hide stalk ambush attack meal leap dead discontinuity".split()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def unique(pairs):
    result = {}
    for key, value in pairs:
        require(key not in result, f"Duplicate JSON key {key}")
        result[key] = value
    return result


def reject(value):
    raise ValueError(f"Invalid number {value}")


def uint(row, key, minimum=0):
    n = row.get(key)
    require(type(n) is int and minimum <= n <= 0xffffffff, f"Invalid uint {key}")
    return n


def seconds(row, key):
    n = row.get(key)
    require(type(n) in (int, float) and 0 <= n < sys.float_info.max and math.isfinite(n),
            f"Invalid seconds {key}")
    return n


def label(row, key):
    s = row.get(key)
    require(isinstance(s, str) and s and s.strip() == s, f"Invalid {key}")
    return s


def rows(report, key):
    items = report.get(key)
    require(isinstance(items, list) and all(isinstance(r, dict) for r in items), f"Invalid {key}")
    return items


def report(folder, token, role):
    data = json.loads((folder / f"{role}.audio.json").read_text(encoding="utf-8-sig"),
                      object_pairs_hook=unique, parse_constant=reject)
    require(isinstance(data, dict) and data.get("schema") == "gait-audio-v1" and
            data.get("run") == token and data.get("role") == role, f"{role} stale or wrong report")
    require(data.get("complete") is True and not data.get("error"), f"{role} incomplete or failed")
    ids = tuple(uint(data, k, 1) for k in ("host", "client", "actor"))
    require(len(set(ids)) == 3, f"{role} reused ID")
    require(seconds(data, "started") < seconds(data, "ended"), f"{role} invalid recording interval")
    return data, (*ids, label(data, "species"))


def windows(data, count_key):
    spans = {}
    last = data["started"]
    for w in rows(data, "silence"):
        name = label(w, "id")
        begin, end = seconds(w, "start"), seconds(w, "end")
        require(name not in spans and last <= begin < end <= data["ended"], f"Invalid silence {name}")
        require(uint(w, count_key) == 0, f"{count_key} during silence {name}")
        spans[name] = (begin, end)
        last = end
    require(spans, "No observed silence window")
    return spans


def outside(spans, t, action):
    for name, (begin, end) in spans.items():
        require(not begin <= t < end, f"{action} inside silence {name}")


def identity(row, data):
    require(uint(row, "actor", 1) == data["actor"] and label(row, "species") == data["species"],
            "Wrong actor or species")
    seq = uint(row, "sequence")
    sent = seconds(row, "eventTime")
    contact = uint(row, "contact", 1)
    require(contact <= 4, f"Invalid contact at sequence {seq}")
    return seq, sent, contact


def emissions(host, spans):
    events = {}
    last_time = host["started"]
    last_seq = -1
    for row in rows(host, "events"):
        seq, sent, contact = identity(row, host)
        require(last_seq < seq and last_time <= sent <= host["ended"], f"Invalid host order {seq}")
        require(row.get("mode") == "Ecology" and row.get("gait") == ("walk" if contact <= 2 else "run")
                and all(row.get(k) is True for k in ("ordinary", "grounded", "phaseCrossing"))
                and all(row.get(k) is False for k in BLOCKERS), f"Ineligible send {seq}")
        outside(spans, sent, "Send")
        events[seq] = sent, contact
        last_time, last_seq = sent, seq
    require(uint(host, "sends") == len(events), "Host send count mismatch")
    return events


def verify(folder, run=None):
    folder = Path(folder)
    markers = list(folder.glob("*.start"))
    require(len(markers) == 1 and markers[0].is_file(), "Expected one run marker")
    token = markers[0].stem
    require(uuid.UUID(hex=token).hex == token and (run is None or run == token), "Wrong run marker")
    host, ids = report(folder, token, "host")
    client, peer = report(folder, token, "client")
    require(ids == peer, "Peer identities disagree")
    quiet = windows(host, "sends")
    muted = windows(client, "plays")
    require(quiet.keys() == muted.keys(), "Silence witnesses disagree")
    for name, (begin, end) in quiet.items():
        a, b = muted[name]
        require(max(begin, a) < min(end, b), f"No common silence {name}")
    events = emissions(host, quiet)
    receipts = rows(client, "receipts")
    require(uint(client, "received") == len(receipts), "Client receipt count mismatch")
    seen = set()
    # The real RPC advances its per-actor high-water mark before age checks.
    last_sequence = 0
    last_receive = last_play = client["started"]
    ages, delays = [], []
    suppressed = {"stale": 0, "future": 0, "repeat": 0}
    for row in receipts:
        seq, sent, contact = identity(row, client)
        require(events.get(seq) == (sent, contact), f"Unmatched event {seq}")
        received = seconds(row, "receivedAt")
        require(last_receive <= received <= client["ended"], f"Invalid receipt time {seq}")
        last_receive = received
        count = uint(row, "plays")
        seen.add(seq)
        ages.append(received - sent)
        reason = None
        if seq <= last_sequence:
            reason = "repeat"
        elif received > sent + MAX_AGE:
            reason = "stale"
        elif received < sent - FUTURE:
            reason = "future"
        last_sequence = max(last_sequence, seq)
        if client.get("scenario") == "fog-rex":
            require(row.get("decision") == (reason or "accepted"), f"Wrong receiver branch {seq}")
        if reason:
            require(count == 0 and row.get("active") is False and row.get("clip") == ""
                    and seconds(row, "playedAt") == 0, f"Playback on {reason} event {seq}")
            suppressed[reason] += 1
            continue
        played = seconds(row, "playedAt")
        require(count == 1 and row.get("active") is True, f"Missing or duplicate playback {seq}")
        label(row, "clip")
        require(max(received, last_play) <= played <= min(client["ended"], sent + MAX_AGE),
                f"Late or invalid playback time {seq}")
        outside(muted, played, "Playback")
        last_play = played
        delays.append(played - received)
    require(uint(client, "plays") == len(delays), "Total plays disagree")
    require(len(delays) >= 2, "Need two distinct eligible received and played contacts")
    return dict(run=token, actor=ids[2], species=ids[3], sent=len(events),
                received=len(receipts), missing=sorted(events.keys() - seen), plays=len(delays),
                suppressed=suppressed, silence=list(quiet), minAge=min(ages),
                maxAge=max(ages), maxPlaybackDelay=max(delays))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verify", type=Path, required=True)
    parser.add_argument("--run", help="Expected lowercase UUID hex token")
    args = parser.parse_args()
    try:
        result = verify(args.verify, args.run)
    except (ValueError, OSError) as exc:
        print("FAIL", exc, file=sys.stderr)
        return 1
    print("PASS paired audio records", json.dumps(result, sort_keys=True))
    return 0


if __name__ == "__main__":
    sys.exit(main())
