"""Guest listener transition, Windows development pair on exclusive loopback UDP 17985.
Use --build <player directory> or --verify <closed guest-cover-UUID folder>.
"""
import argparse
import csv
import hashlib
import json
import math
from pathlib import Path
import re
import subprocess
import sys
import tempfile
import time
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "Audio" / "DinosaurSteps"))
from verify_guest_cover import verify as verify_audio
from guest_cover_pcm import live_age
from paired_gait_audio import unique, reject, require

ROLES = ("host", "client")
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def close(a, b):
    return math.isclose(a, b, abs_tol=1e-6, rel_tol=1e-12)


def vector(row, prefix):
    return tuple(float(row[prefix + axis]) for axis in "XYZ")


def host_echo(peer):
    # Sound matches the guest receipt to the send. Also bind the local echo.
    sent, = peer["events"]
    echo, = peer["receipts"]
    require(all(echo[k] == sent[k] for k in ("actor", "species", "sequence", "eventTime", "contact"))
            and echo["clip"] == "Iguanodon_walk_" + str(sent["contact"])
            and echo["playedAt"] == echo["receivedAt"], "unmatched listen-server echo")
    live_age(echo, peer["mute"])


def trace(peer, frames):
    role = peer["role"]
    host = role == "host"
    mute = peer["mute"]
    started = lost = None
    quiet = 0
    require(len(frames) > peer["quietFrames"] > 0, "missing frame history")
    require(peer["plays"] == peer["received"] == len(peer["receipts"]) == 1 and
            peer["sends"] == len(peer["events"]) == int(host) and
            mute["actor"] == peer["actor"] == peer["receipts"][0]["actor"] and
            mute["sequence"] == peer["receipts"][0]["sequence"] and
            (mute["previous"], mute["current"], mute["before"], mute["after"], mute["starts"]) ==
            (1, 2, 1, 0, 1), "wrong stop or owner")
    first = frames[0]
    previous = None
    for row in frames:
        now, net = float(row["realtime"]), float(row["network"])
        require(all(math.isfinite(n) for n in (now, net, float(row["dsp"]))) and
                int(row["actor"]) == peer["actor"], "clock or owner drift")
        if previous:
            require(int(row["frame"]) == int(previous["frame"]) + 1 and now > float(previous["realtime"])
                    and float(row["dsp"]) >= float(previous["dsp"]) and
                    int(row["cursor"]) >= int(previous["cursor"]), "frame or sample discontinuity")
        require(int(row["groundedGuest"]) == (1 if host else -1) and int(row["steps"]) == 0 and
                math.dist(vector(row, "guest"), vector(first, "guest")) < .05, "guest moved or left ground")
        if not host:
            require(math.dist(vector(row, "ear"), vector(first, "ear")) < .05 and
                    math.dist(vector(row, "forward"), vector(first, "forward")) < .035,
                    "listener drift")
        plays = int(row["plays"])
        # The local echo can be dispatched after the server's send frame.
        sends = int(row["sends"])
        require(plays in (0, 1) and plays == int(row["receipts"]) and
                (plays <= sends <= 1 if host else sends == 0) and
                (not previous or (plays >= int(previous["plays"]) and sends >= int(previous["sends"]))),
                "extra send, receipt or playback")
        if now >= mute["realtime"]:
            quiet += 1
            require(plays == 1 and int(row["active"]) == 0, "voice after stop")
            epoch = int(row["epoch"])
            require(epoch in (2, 3) and (not previous or epoch >= int(previous["epoch"])),
                    "invalid quiet epoch")
            if net < peer["hideStart"] + 4:
                cleared_guest = (not host and started and row["hiding"] == "False" and
                                 net >= peer["hideStart"] + 3.9 and int(row["epoch"]) == 3)
                require(int(row["epoch"]) == 2 or cleared_guest, "premature epoch reactivation")
                if host:
                    require(row["goal"] == "True" and row["mode"] in ("TreeApproach", "TreeHide"),
                            "broken host approach")
        require(row["hiding"] in ("True", "False"), "invalid hide flag")
        if row["hiding"] == "True":
            require(not lost and quiet and close(float(row["hideStart"]), peer["hideStart"]),
                    "hide restarted or identity changed")
            if not started:
                started = row
        elif started and not lost:
            lost = row
            require(net >= peer["hideStart"] + (4 if host else 3.9), "early hide loss")
        previous = row
    require(quiet == peer["quietFrames"] and started and
            close(float(started["network"]), peer["observedHide"]) and
            close(float(started["realtime"]), peer["hideRealtime"]) and
            int(started["cursor"]) == peer["hideCursor"], "incomplete quiet or hide evidence")
    require(close(float(lost["network"]) if lost else 0, peer["flagLost"]) and
            close(float(lost["realtime"]) if lost else 0, peer["flagLostRealtime"]), "flag marker mismatch")
    require(float(previous["network"]) >= peer["hideStart"] + 4 and
            close(float(previous["network"]), peer["ended"]) and
            close(float(previous["realtime"]), peer["endRealtime"]) and
            int(previous["cursor"]) == peer["endCursor"] and peer["ended"] >= peer["hideStart"] + 4,
            "incomplete hold")


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=unique, parse_constant=reject)


def hashes(root):
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir() if p.name != "report.json"}


def verify(root):
    meta = read(root / "report.json")
    token = meta["run"]
    require(uuid.UUID(token).version == 4 and uuid.UUID(token).hex == token and
            root.name == "guest-cover-" + token and meta["files"] == hashes(root), "stale or changed run")
    require(not any(n == "abort" or n.endswith((".failure", ".tmp")) for n in meta["files"]),
            "incomplete evidence")
    for name in ("run.txt", "listening", "aboard", "placed", "lead",
                 "host.captured", "client.captured", "host.done", "client.done"):
        require((root / name).read_text() == token, "marker " + name)
    require(meta["pids"]["host"] != meta["pids"]["client"], "reused process identity")
    for role in ROLES:
        peer = read(root / (role + ".cover.json"))
        log = (root / (role + ".log")).read_text(encoding="utf-8", errors="replace")
        require(log.strip() and not ERROR.search(log) and meta["exit"][role] == 0, "unclean " + role)
        ip, port = peer["endpoint"].split(":")
        require(ip == "127.0.0.1" and 0 < int(port) <= 65535 and (int(port) == 17985) == (role == "host")
                and peer["run"] == token and peer["role"] == role and peer["phase"] == "complete"
                and peer["pid"] == meta["pids"][role] > 0 and peer["cover"] == "Tree", "wrong peer")
        with (root / (role + ".frames.tsv")).open(encoding="utf-8-sig", newline="") as stream:
            trace(peer, list(csv.DictReader(stream, delimiter="\t")))
        if role == "host":
            host_echo(peer)
    return verify_audio(root)


def launch(build):
    require(sys.platform == "win32", "Windows development build required")
    build = build.resolve()
    exe = build / "ClawCanopyPrototype.exe"
    assembly = (build / "ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll").read_bytes()
    require(exe.is_file() and "-cs-guest-cover".encode("utf-16le") in assembly, "missing guest cover gate")
    token = uuid.uuid4().hex
    root = Path(tempfile.gettempdir()) / ("guest-cover-" + token)
    root.mkdir()
    (root / "run.txt").write_text(token, encoding="ascii")
    print(root, flush=True)
    players = {}

    def start(role):
        players[role] = subprocess.Popen([str(exe), "-csdev", "-cs-dino-steps", "-cs-guest-cover",
                                          "-cs-cover-run", token, "-cs-cover-role", role, "-logFile",
                                          str(root / (role + ".log"))], cwd=build)

    def wait(done, seconds):
        deadline = time.monotonic() + seconds
        while not done():
            for role, child in players.items():
                if (root / (role + ".failure")).exists():
                    raise RuntimeError(read(root / (role + ".cover.json"))["error"])
                require(child.poll() is None or (child.returncode == 0 and (root / (role + ".done")).exists()),
                        role + " early exit")
            require(time.monotonic() < deadline, "guest cover timeout")
            time.sleep(.1)

    try:
        start("host")
        wait(lambda: (root / "listening").exists(), 60)
        require((root / "listening").read_text() == token and players["host"].poll() is None, "host lost")
        start("client")
        wait(lambda: all(p.poll() is not None for p in players.values()), 145)
        with (root / "report.json").open("x", encoding="ascii") as out:
            json.dump(dict(run=token, files=hashes(root), pids={r: p.pid for r, p in players.items()},
                           exit={r: p.returncode for r, p in players.items()}), out)
        return verify(root)
    finally:
        if any(p.poll() is None for p in players.values()):
            (root / "abort").write_text(token, encoding="ascii")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    group = parser.add_mutually_exclusive_group(required=True)
    group.add_argument("--verify", type=Path)
    group.add_argument("--build", type=Path)
    args = parser.parse_args()
    try:
        print(json.dumps(verify(args.verify) if args.verify else launch(args.build), indent=2, allow_nan=False))
    except Exception as error:
        sys.exit("FAIL " + str(error))
