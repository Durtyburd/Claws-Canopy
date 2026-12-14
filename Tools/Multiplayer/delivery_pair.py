"""Windows development guest delivery. Default staged contract, --base skips selection.
Use --build <preview directory> or --verify <closed delivery-pair-UUID directory>.
Only the host captures the authoritative ledger. PNG text needs separate visual review.
"""
import argparse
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

from PIL import Image

ROLES = ("host", "guest")
SHOTS = ("before", "success", "cleared", "empty1")
PHASES = (*SHOTS, "rearmed", "empty2", "final")
ATTEMPTS = (0, 1, 1, 2, 2, 3, 3)
BARRIERS = ("aboard", "isolated", "live", "selected", "settled", "before", "arm1", "success",
            "cleared", "arm2", "empty1", "rearmed", "arm3", "empty2", "duplicate", "accounted", "clean", "done")
NOTICE_FORMAT = "delivery-singular-1"
ACCEPTED = "Launched 1 specimen"
LEGACY_ACCEPTED = "Launched 1 specimens"
EMPTY = "Place a loose carcass or fallen crewmate on the pad"
NOTICES = ("", ACCEPTED, "", EMPTY, "", EMPTY, EMPTY)
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(ok, message):
    if not ok:
        raise ValueError(message)


def hashes(root):
    return {p.name: hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir() if p.name != "report.json"}


def finite(*numbers):
    return all(type(n) in (int, float) and math.isfinite(n) for n in numbers)


def point(p):
    xyz = tuple(p[k] for k in "xyz")
    check(finite(*xyz), "non-finite coordinate")
    return xyz


def on_pad(p, pad):
    x,y,z = (a-b for a,b in zip(point(p),point(pad)))
    return abs(x) <= 5 and abs(z) <= 5 and -.5 <= y < 5


def setup(meta, peers):
    token = meta["run"]
    for role,p in peers.items():
        hosting = role == "host"
        match = re.fullmatch(r"127\.0\.0\.1:([1-9]\d{0,4})", p["endpoint"])
        check(match and int(match[1]) <= 65535 and (int(match[1]) == 17985) == hosting, "loopback")
        check(p["role"] == role and p["token"] == token and p["arm"] == meta["arm"] and
              p["pid"] == meta["pids"][role] > 0 and meta["exit"][role] == 0 and
              re.fullmatch("crew-save-[a-f0-9]{32}", p["scope"]), "peer or exit mismatch")
        check(not p["error"] and all(p[k] is True for k in ("slotless","cleaned","setup","complete","livingAtSelection"))
              and p["suspended"] is hosting and p["restored"] is hosting, "setup or cleanup")
        check(p["species"] == "Raptor" and p["offer"].startswith("Raptor|") and
              re.fullmatch("[0-9a-f]{32}",p["receipt"]) and on_pad(p["loose"],p["pad"]), "staged Raptor")
        ids = [p[k] for k in ("host","guest","body")]
        check(len(set(ids))==3 and all(type(n) is int and 0<n<=0xffffffff for n in ids), "identities")
    h,g = peers["host"],peers["guest"]
    check(h["pid"] != g["pid"] and h["scope"] != g["scope"] and g["binding"], "overlapping scopes or input")
    check(all(h[k]==g[k] for k in ("host","guest","body","day","cycle","receipt","offer","pad","cash",
                                  "credit","value","percent","payout")), "peer disagreement")


def account(peers, legacy=False):
    host = peers["host"]
    contract = host["arm"] == "contract"
    check(all(type(host[k]) is int and host[k] >= 0 for k in ("cash","credit","value","percent","day","cycle"))
          and host["value"] > 0 and host["percent"] <= 100 and host["day"] > 0 and host["cycle"] > 0,
          "invalid terms")
    bonus = host["value"]*host["percent"]//100 if contract else 0
    payout = host["value"] + bonus
    check(payout == host["payout"] and (not contract or bonus > 0), "bonus arithmetic")
    stamp = host["rows"][1]["stamp"]
    check(finite(stamp) and stamp > 0, "launch stamp")
    for role,p in peers.items():
        serving = role == "host"
        check(p["accounting"] is True and p["duplicateTested"] is serving and p["duplicateAccepted"] is False,
              "duplicate receipt")
        check(p["picks"] == int(contract and serving) and p["commands"] == (3 if serving else 0) and
              p["presses"] == (0 if serving else 3), "wrong action count")
        rows = p["rows"]
        check(tuple(r["phase"] for r in rows) == PHASES, "phase order")
        check(len(p["dispatch"]) == len(p["ranges"]) == p["commands"] and
              finite(*p["dispatch"],*p["ranges"]) and all(0<x<=4 for x in p["ranges"]), "command ray")
        if serving:
            a,b,c = p["dispatch"]
            check(0 <= stamp-a < .12 and b-stamp >= 4.05 and c-b >= 4 and
                  rows[2]["timeline"] <= b <= rows[3]["timeline"] and
                  rows[4]["timeline"] <= c <= rows[5]["timeline"], "dispatch timing")
        last = None
        for i,r in enumerate(rows):
            check(finite(*(r[k] for k in ("timeline","realtime","expires","frame","stamp","aim"))) and
                  0 < r["aim"] <= 4 and (last is None or all(r[k]>last[k] for k in ("frame","realtime","timeline"))),
                  "clock or aim")
            last = r
            expected_notice = LEGACY_ACCEPTED if legacy and i == 1 else NOTICES[i]
            check(r["attempts"] == ATTEMPTS[i] and r["notice"] == expected_notice and not r["hostNotice"] and
                  r["listeners"] == 1 and all(r[k] is True for k in ("alive","offPad","night")) and
                  not on_pad(r["feet"],p["pad"]) and math.dist(point(r["feet"]),(5.30,.35,-6)) < .55,
                  "crew, console or notice")
            check(r["selected"] == (0 if contract else -1) and r["paid"] is (contract and i>0) and
                  r["absent"] is (i>0) and r["stamp"] == (stamp if i else 0), "offer, despawn or relaunch")
            check(r["cash"] == p["cash"]+(payout if i else 0) and
                  r["credit"] == p["credit"]+(payout if i else 0), "cash or quota")
            check(r["receipts"] == ([p["receipt"]] if serving and i else []), "receipt history")
        check(rows[1]["timeline"]-stamp < 4 and rows[2]["timeline"]-stamp>=4.05 and
              rows[2]["realtime"]-rows[1]["realtime"] >= 4, "visible lock interval")
        if serving:
            for i,cmd in zip((1,3,5),p["dispatch"]):
                check(0 <= rows[i]["expires"]-(cmd+4) < .12 and rows[i]["expires"]>rows[i]["timeline"],
                      "notice expiry")
            check(rows[4]["timeline"]>=rows[3]["expires"], "stale empty notice")
    return payout,bonus


def render(root, peers):
    h,g = peers["host"],peers["guest"]
    check(not h["captures"] and not h["renderError"] and not g["renderError"] and tuple(g["captures"])==SHOTS,
          "capture records")
    files = {"guest."+s+".png" for s in SHOTS}
    check({p.name for p in root.glob("*.png")}==files, "guest PNG set")
    sizes = set()
    for name in files:
        with Image.open(root/name) as im:
            check(im.format=="PNG","image format")
            im.verify()
        with Image.open(root/name) as im:
            check(im.convert("RGB").getcolors(1) is None,"blank "+name)
            sizes.add(im.size)
    check(len(sizes)==1,"frame size change")
    return sizes.pop()


HELD_FLAG="-cs-delivery-held-drag"


def check_hold(peers):
    host,guest=peers["host"],peers["guest"]
    binding=guest.get("dragBinding")
    check(isinstance(binding,str) and binding.strip() and binding!=guest["binding"] and
          guest.get("keyboardRemoved") is True,"Drag binding or keyboard cleanup")
    for p in (host,guest):
        for row in p["rows"]:
            expected=row["phase"]=="success" or (p is guest and row["phase"]=="before")
            check(row.get("drag") is expected,"wrong Drag state at "+row["phase"])
    before,success,clear=guest["rows"][:3]
    frames=[guest.get("dragDownFrame"),before["frame"],guest.get("useDownFrame"),
            guest.get("useUpFrame"),success["frame"],guest.get("dragUpFrame"),clear["frame"]]
    packets=[host.get(k) for k in ("dragPacket","combinedPacket","actionPacket","neutralPacket","retryPacket")]
    for seq,name in ((frames,"guest frames"),(packets,"server packets")):
        check(all(type(i) is int and i>0 for i in seq) and all(a<b for a,b in zip(seq,seq[1:])),
              "missing or out-of-order Drag "+name)
    check(packets[2]==packets[1]+1,"combined input did not precede action")


def verify(root, arm=None, *, legacy=False, held_drag=False):
    meta=json.loads((root/"report.json").read_bytes())
    check(not held_drag or (arm=="base" and not legacy),"held Drag requires current explicit base")
    check(meta.get("heldDrag",False) is held_drag,"held Drag manifest mismatch")
    token=meta["run"]
    check(uuid.UUID(token).hex==token and uuid.UUID(token).version==4 and root.name=="delivery-pair-"+token
          and meta["arm"] in ("contract","base") and arm in (None,meta["arm"]), "folder or arm")
    signals={"run.txt","listening"} | {r+"."+s for r in ROLES for s in BARRIERS}
    required=signals | {r+"."+s for r in ROLES for s in ("json","log")}
    check(meta["files"]==hashes(root) and {k for k in meta["files"] if not k.endswith(".png")}==required,
          "manifest changed or incomplete")
    check(all((root/s).read_text()==token for s in signals),"stale marker")
    peers={}
    for role in ROLES:
        log=(root/(role+".log")).read_text(encoding="utf-8",errors="replace")
        check(log.strip() and not ERROR.search(log),"unclean "+role)
        peers[role]=json.loads((root/(role+".json")).read_bytes())
        check(peers[role].get("heldDrag",False) is held_drag,"held Drag mode mismatch "+role)
        if legacy:
            check("noticeFormat" not in peers[role], "legacy replay requires historical evidence")
        else:
            check(peers[role].get("noticeFormat")==NOTICE_FORMAT,
                  "missing singular notice format (use --legacy only for historical replay)")
    setup(meta,peers)
    try:
        payout,bonus=account(peers,legacy)
    except Exception as e:
        raise ValueError("setup PASS, accounting FAIL "+str(e)) from e
    label="LEGACY replay (singular notice unverified)" if legacy else "singular notice"
    if held_drag:
        check_hold(peers)
        guest=peers["guest"]
        label+=f", held Drag {guest['dragBinding']} + Use {guest['binding']} and release PASS"
    result=f"{label}, setup PASS, accounting PASS {meta['arm']} +${payout} and +{payout} quota (bonus ${bonus})"
    try:
        size=render(root,peers)
    except Exception as e:
        raise ValueError(result+", capture FAIL "+str(e)) from e
    return result+f", four guest PNGs {size}, visual review pending"


def launch(build, arm, *, held_drag=False):
    check(not held_drag or arm=="base","held Drag requires base")
    check(sys.platform=="win32","Windows preview required")
    build=build.resolve()
    exe=build/"ClawCanopyPrototype.exe"
    dll=build/"ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    binary=dll.read_bytes()
    check(exe.is_file() and all(s.encode("utf-16le") in binary for s in ("-cs-delivery-pair",NOTICE_FORMAT)),
          "missing delivery fixture with singular notice")
    check(not held_drag or HELD_FLAG.encode("utf-16le") in binary,"missing held Drag fixture")
    extra=[HELD_FLAG] if held_drag else []
    token=uuid.uuid4().hex
    root=Path(tempfile.gettempdir())/("delivery-pair-"+token)
    root.mkdir()
    (root/"run.txt").write_text(token,encoding="ascii")
    print(root,flush=True)
    players={}

    def wait(done,limit):
        end=time.monotonic()+limit
        while not done():
            for role,child in players.items():
                if (root/(role+".failure")).exists():
                    p=json.loads((root/(role+".json")).read_bytes())
                    raise RuntimeError(f"{role} setup={p['setup']} accounting={p['accounting']} "
                                       f"captures={p['captures']} {p['error']}")
                check(child.poll() is None or (child.returncode==0 and (root/(role+".done")).exists()),
                      role+" early exit")
            check(time.monotonic()<end,"delivery timeout")
            time.sleep(.1)

    try:
        for role in ROLES:
            players[role]=subprocess.Popen([str(exe),"-csdev","-cs-delivery-pair","-cs-delivery-role",role,
                "-cs-delivery-run",token,"-cs-delivery-arm",arm,*extra,"-logFile",str(root/(role+".log"))],cwd=build)
            if role=="host":
                wait(lambda:(root/"listening").exists(),60)
                check((root/"listening").read_text()==token and players[role].poll() is None,"host lost")
        wait(lambda:all(c.poll() is not None for c in players.values()),165)
        with (root/"report.json").open("x",encoding="ascii") as report:
            json.dump(dict(run=token, arm=arm, files=hashes(root), pids={r:p.pid for r,p in players.items()},
                           exit={r:p.returncode for r,p in players.items()},
                           **({"heldDrag":True} if held_drag else {})),report)
        return verify(root,arm,held_drag=held_drag)
    finally:
        if any(c.poll() is None for c in players.values()):
            (root/"abort").write_text(token,encoding="ascii")
            for child in players.values():
                try:
                    child.wait(timeout=6)
                except subprocess.TimeoutExpired:
                    if child.poll() is None:
                        child.terminate()
                        child.wait(timeout=6)


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    source=parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--build",type=Path)
    source.add_argument("--verify",type=Path)
    parser.add_argument("--base",action="store_true",help="no contract selection")
    parser.add_argument("--held-drag",action="store_true",help="hold unclaimed Drag over first base delivery")
    parser.add_argument("--legacy",action="store_true",help="verify historical plural notices only")
    parser.add_argument("--contention",action="store_true",help="one ungated two-guest contract attempt")
    args=parser.parse_args()
    if args.held_drag and (not args.base or args.legacy or args.contention):
        parser.error("--held-drag requires --base without --legacy or --contention")
    if args.contention and (args.base or args.legacy):
        parser.error("--contention requires a current contract trial")
    if args.legacy and not args.verify:
        parser.error("--legacy is for --verify only")
    try:
        if args.contention:
            import delivery_pair_contention as race
            same,message=race.verify(args.verify) if args.verify else race.launch(args.build)
            print(message)
            sys.exit(0 if same else 2)
        arm="base" if args.base else "contract"
        print(verify(args.verify,arm,legacy=args.legacy,held_drag=args.held_drag) if args.verify
              else launch(args.build,arm,held_drag=args.held_drag))
    except Exception as e:
        sys.exit("FAIL "+str(e))
