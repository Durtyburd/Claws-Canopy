"""Windows dev campaign recovery. Reserve loopback UDP 17985 for the entire run.

--build opens three players in sequence (original + guest, then fresh + same guest).
--verify reads a completed campaign-pair-<uuid> evidence folder without launching.
Only the armed original child is terminated. Failure cancellation is cooperative.
"""
import argparse
import base64
import hashlib
import json
import math
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile
import time
import uuid

HOOK = "-cs-campaign-pair-check"
ROLES = ("host", "client", "fresh")
EXPECTED = {"joined": (100, 100, 100), "paid": (60, 125, 100),
            "both": (20, 125, 125), "armed": (20, 125, 125), "restored": (20, 125, 100)}
EXCEPTION = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b",
                       re.M | re.I)


def require(ok, detail):
    if not ok:
        raise ValueError(detail)


def create_run():
    token = uuid.uuid4().hex
    folder = Path(tempfile.gettempdir()) / ("campaign-pair-" + token)
    folder.mkdir()
    for sub in ("slots", "guest"):
        (folder / sub).mkdir()
    (folder / "token.start").write_text(token, encoding="ascii")
    return folder, token


def marker(folder, name, token):
    require((folder / name).read_text(encoding="ascii") == token, "stale " + name)


def signal(folder, name, token):
    pending = folder / (name + ".tmp")
    pending.write_text(token, encoding="ascii")
    pending.rename(folder / name)


def clean(folder, token):
    require(uuid.UUID(hex=token).hex == token and uuid.UUID(hex=token).version == 4 and
            folder.name == "campaign-pair-" + token, "invalid run identity")
    marker(folder, "token.start", token)
    slots = folder / "slots"
    require(not any((folder / "guest").iterdir()), "guest wrote a save")
    require({p.name for p in slots.iterdir()} ==
            {"camp-1.json", "camp-1.json.bak", "camp-1.json.lock"}, "unexpected slot contents")
    for path in [folder, *folder.iterdir(), *slots.iterdir()]:
        require(not path.is_symlink() and not (getattr(path.lstat(), "st_file_attributes", 0)
                & stat.FILE_ATTRIBUTE_REPARSE_POINT), "redirected path")
        require(path.suffix not in (".tmp", ".failure") and path.name != "abort",
                "incomplete or failed " + path.name)


def checkpoint(folder):
    hashes = {}
    previous = set()
    fixed = None
    for index, name in enumerate(("initial", "host-paid", "guest-paid")):
        raw = (folder / (name + ".camp")).read_bytes()
        hashes[name] = hashlib.sha256(raw).hexdigest()
        envelope = json.loads(raw)
        data = envelope["json"].encode("utf-8")
        require(base64.b64encode(hashlib.sha256(data).digest()).decode() == envelope["digest"],
                name + " checksum")
        camp = json.loads(data)
        require((camp["slot"], camp["version"], camp["hostHealth"]) ==
                (1, 1, 125 if index else 100), name + " host state")
        q = camp["economy"]
        purchases = q.pop("PurchaseReceipts")
        require(isinstance(purchases, list) and len(purchases) == index and
                len(set(purchases)) == index and previous <= set(purchases) and
                all(uuid.UUID(hex=x).hex == x for x in purchases), name + " receipt continuity")
        previous = set(purchases)
        require(q.pop("Cash") == 100 - 40 * index and q["DeliveryReceipts"] == [] and
                q["RunFailed"] is False and q["Day"] == q["Cycle"] == 1 and
                q["QuotaCredit"] == 0 and q["InitialQuota"] == q["QuotaTarget"] == 500 and
                q["StarterCash"] == 100 and q["DaysPerQuota"] == 3, name + " ledger")
        if index:
            require(q == fixed, name + " other ledger state changed")
            path = folder / "slots" / ("camp-1.json.bak" if index == 1 else "camp-1.json")
            require(path.read_bytes() == raw, name + " bytes changed")
        fixed = q
    return hashes


def log_hashes(folder):
    return {role: hashlib.sha256((folder / (role + ".log")).read_bytes()).hexdigest()
            for role in ROLES}


def evidence(folder, token, pids, restored=False):
    clean(folder, token)
    hashes = checkpoint(folder)
    ids = {}
    for phase, expected in EXPECTED.items():
        recovery = phase == "restored"
        if recovery and not restored:
            continue
        for role in ("fresh" if recovery else "host", "client"):
            marker(folder, role + ".started", token)
            path = folder / f"{role}-{phase}.json"
            s = json.loads(path.read_bytes())
            require((s["token"], s["phase"], s["role"], s["pid"]) ==
                    (token, phase, role, pids[role]) and pids[role] > 0, path.name + " identity")
            pair = s["hostId"], s["guestId"]
            require(all(type(v) is int and 0 < v <= 0xffffffff for v in pair)
                    and pair[0] != pair[1] and pair == ids.setdefault(recovery, pair), path.name + " actors")
            address, port = s["endpoint"].split(":")
            require(address == "127.0.0.1" and 0 < int(port) <= 65535 and
                    (int(port) == 17985) == (role != "client"), path.name + " endpoint")
            require((s["cash"], s["hostHp"], s["guestHp"]) == expected and
                    (s["day"], s["cycle"], s["credit"], s["target"]) == (1, 1, 0, 500),
                    path.name + " replicated state")
            require(s["offline"] is (recovery and role == "client") and
                    s["hunt"] is (phase == "armed") and math.isfinite(s["seconds"]) and
                    (s["seconds"] > 0 if s["hunt"] else s["seconds"] == 0), path.name + " lifecycle")
    return hashes


def lose_original(folder, token, original, guest):
    # No PID lookup, process enumeration, cleanup kill or fallback termination.
    require(folder.parent == Path(tempfile.gettempdir()) and original is not guest and
            original.pid != guest.pid, "invalid child scope")
    hashes = evidence(folder, token, {"host": original.pid, "client": guest.pid})
    for name in ("host-ready", "client-ready", "buy", "client-paid"):
        marker(folder, name, token)
    require(not any((folder / x).exists() for x in (
        "host-ended", "client-offline", "fresh.started", "fresh-ready", "fresh-done",
        "client-done", "fresh.log", "fresh-restored.json", "client-restored.json", "processes.json"))
            and original.poll() is None and guest.poll() is None, "not live before loss")
    original.terminate()
    code = original.wait(timeout=10)
    require(type(code) is int and code != 0, "unexpected normal host exit")
    clean(folder, token)
    require(checkpoint(folder) == hashes, "checkpoint changed during host exit")
    signal(folder, "host-ended", token)
    return code, hashes


def verify(folder):
    report = json.loads((folder / "processes.json").read_bytes())
    token = report["token"]
    pids, exits = report["pids"], report["exits"]
    require(set(pids) == set(exits) == set(ROLES) and
            all(type(n) is int for n in exits.values()) and
            all(type(n) is int and n > 0 for n in pids.values()) and pids["client"] not in (pids["host"], pids["fresh"]) and
            exits["host"] != 0 and exits["fresh"] == exits["client"] == 0, "process lifecycle")
    require(evidence(folder, token, pids, True) == report.get("checkpoints"),
            "missing or mismatched pre-loss checkpoint hashes")
    require(log_hashes(folder) == report.get("logs"), "missing or mismatched final log hashes")
    for name in ("host-ready", "client-ready", "buy", "client-paid", "host-ended",
                 "client-offline", "fresh-ready", "fresh-done", "client-done"):
        marker(folder, name, token)
    for role in ROLES:
        log = (folder / (role + ".log")).read_text(encoding="utf-8", errors="replace")
        require(log and not EXCEPTION.search(log), role + " empty log or exception")
    return "PASS  $100 -> $60 -> $20, 2 receipts, recovered host 125 HP, guest 100 HP, slots 2/3 empty"


def launch(build):
    require(sys.platform == "win32", "Windows development player required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    dll = build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    require(exe.is_file() and HOOK.encode("utf-16le") in dll.read_bytes(), "fixture unavailable")
    folder, token = create_run()
    print(folder, flush=True)
    players = {}

    def start(role):
        players[role] = subprocess.Popen([str(exe), "-csdev", HOOK, "-cs-campaign-role", role,
            "-cs-campaign-run", token, "-logFile", str(folder / (role + ".log"))], cwd=build)

    def wait(names, roles, timeout):
        deadline = time.monotonic() + timeout
        while not all((folder / name).is_file() for name in names):
            require(all(players[r].poll() is None for r in roles) and not any(folder.glob("*.failure")),
                    "early exit before " + str(names))
            require(time.monotonic() < deadline, "timeout awaiting " + str(names))
            time.sleep(.1)

    try:
        start("host")
        wait(["host-ready"], ["host"], 90)
        marker(folder, "host-ready", token)
        start("client")
        wait(["host-armed.json", "client-armed.json"], ["host", "client"], 100)
        host_exit, hashes = lose_original(folder, token, players["host"], players["client"])
        exits = {"host": host_exit}
        wait(["client-offline"], ["client"], 60)
        marker(folder, "client-offline", token)
        clean(folder, token)
        require(checkpoint(folder) == hashes, "checkpoint changed before replacement")
        start("fresh")
        for role in ("fresh", "client"):
            exits[role] = players[role].wait(timeout=115)
            require(exits[role] == 0, role + " failed")
        report = dict(token=token, pids={r: p.pid for r, p in players.items()}, exits=exits,
                      checkpoints=hashes, logs=log_hashes(folder))
        with (folder / "processes.json").open("x", encoding="ascii") as output:
            json.dump(report, output)
        return verify(folder)
    except BaseException:
        signal(folder, "abort", token)
        raise


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--build", type=Path)
    mode.add_argument("--verify", type=Path)
    args = parser.parse_args()
    try:
        print(launch(args.build) if args.build else verify(args.verify))
    except Exception as exc:
        sys.exit("FAIL " + str(exc))
