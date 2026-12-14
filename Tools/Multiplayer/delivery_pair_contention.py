"""Single ungated switch attempt by two independent local guest owners."""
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

ROLES = ("host","a","b")
BARRIERS = ("aboard","roster","isolated","live","selected","aimed","armed","both","clear","clearConsumed","clean","done")
# The first closed split-frame control predates the acknowledgement. Never eligible for PASS.
PRE_ACK_SPLIT = "2db1164eb030f3936ad05b789b936cbfe8f9c8b07163165d160868f1f308bfc0"
ACCEPT = "Launched 1 specimen"
BUSY = "Launch in progress"
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:A crash has been intercepted by the crash handler|Overflow in memory allocator|Crash(?=!!!)|Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(value, message):
    if not value:
        raise ValueError("contention: "+message)


def hashes(root):
    return {p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir() if p.name!="report.json"}


def finite(*numbers):
    return all(type(n) in (int,float) and math.isfinite(n) for n in numbers)


def vec(v):
    xyz=tuple(v[k] for k in "xyz")
    check(finite(*xyz),"non-finite aim")
    return xyz


def account(peers):
    host=peers["host"]
    ids=[host[k] for k in (*ROLES,"body")]
    check(all(type(i) is int and 0<i<=0xffffffff for i in ids) and len(set(ids))==4,"identity collision")
    check(re.fullmatch("[a-f0-9]{32}",host["receipt"]) and host["offer"].startswith("Raptor|") and
          all(type(host[k]) is int and host[k]>=0 for k in ("value","percent","day","cash","credit")) and
          host["day"]>0 and host["value"]>0 and 0<host["percent"]<=100,"contract setup")
    payout=host["value"]+host["value"]*host["percent"]//100
    check(payout>host["value"],"missing bonus")
    check(len(host["attempts"])==2,"host dispatch count")
    first,second=host["attempts"]
    check({first["player"],second["player"]}=={host["a"],host["b"]} and host["winner"]==first["player"],
          "arrival order")
    owners=[r["owner"] for r in host["attempts"]]
    check(all(type(n) is int and n!=0 for n in owners) and len(set(owners))==2,"distinct remote owners")
    stamp=first["time"]
    check(first["previousStamp"]==0 and second["previousStamp"]==stamp and
          0<stamp<=second["time"]<stamp+4 and first["frame"]<=second["frame"],"overlap and launch stamp")
    order=["a" if r["player"]==host["a"] else "b" for r in host["attempts"]]
    for role,p in peers.items():
        serving=role=="host"
        check(all(p[k]==host[k] for k in (*ROLES,"winner","body","receipt","offer","value","percent","day",
                                         "cash","credit")) and p["local"]==host[role],"role or target disagreement")
        check(p["selectedAlive"] is True and p["suspended"] is serving and p["restored"] is serving,
              "staged live selection")
        check(p["destroys"]==1 and p["recipients"]==(3 if serving else 1),"despawn evidence")
        check(len(p["attempts"])==(2 if serving else 1),"one command per owner")
        for r in p["attempts"]:
            check(r["fresh"] is True and r["reliable"] is True and finite(r["time"],r["range"]) and
                  type(r["frame"]) is int and r["frame"]>0 and 0<r["range"]<=4 and
                  type(r["generation"]) is int and r["generation"]>=0 and type(r["component"]) is int and
                  0<=r["component"]<=255 and abs(math.hypot(*vec(r["direction"]))-1)<1e-4,"command gates")
            if not serving:
                received=host["attempts"][order.index(role)]
                check(r["player"]==p["local"] and r["owner"]==0 and
                      all(r[k]==received[k] for k in ("player","component","generation"))
                      and vec(r["direction"])==vec(received["direction"]) and
                      math.dist(vec(r["eye"]),vec(received["eye"]))<.05 and
                      abs(r["range"]-received["range"])<.05,"outbound command differs")
        phases=(("before","firstEntry","secondEntry","both","clear") if serving else ("before","both","clear"))
        check(tuple(r["phase"] for r in p["states"])==phases,"sample sequence")
        last=-math.inf
        for r in p["states"]:
            phase=r["phase"]
            check(finite(r["stamp"],r["timeline"],r["aExpiry"],r["bExpiry"]) and
                  r["timeline"]>=last and type(r["frame"]) is int and r["frame"]>0,"sample time")
            last=r["timeline"]
            check(r["listeners"]==1 and r["outside"] is True and r["living"] is True and
                  r["hostNotice"]=="","observer, listener or pad occupancy")
            paid=phase in ("secondEntry","both","clear")
            check(r["absent"] is paid and r["paid"] is paid and r["stamp"]==(stamp if paid else 0) and
                  r["cash"]==p["cash"]+(payout if paid else 0) and
                  r["credit"]==p["credit"]+(payout if paid else 0) and
                  r["receipts"]==([host["receipt"]] if paid and serving else []),"receipt or balance")
            if phase in ("firstEntry","secondEntry"):
                cmd=first if phase=="firstEntry" else second
                check((r["frame"],r["timeline"])==(cmd["frame"],cmd["time"]),"entry mismatch")
            for index,owner in enumerate(order):
                visible=(phase=="both" or (phase=="secondEntry" and index==0))
                notice=(ACCEPT if index==0 else BUSY) if visible else ""
                check(r[owner+"Notice"]==notice,"incorrect notice or winner")
                if visible and serving:
                    check(r[owner+"Expiry"]==host["attempts"][index]["time"]+4,"notice expiry")
            if phase=="both":
                check(r["timeline"]<stamp+4,"late convergence")
            if phase=="clear":
                check(r["timeline"]>=stamp+4.05 and (not serving or r["timeline"]>=second["time"]+4),
                      "early clearance")
    return order,payout


def verify(root):
    raw=(root/"report.json").read_bytes()
    historical=hashlib.sha256(raw).hexdigest()==PRE_ACK_SPLIT
    meta=json.loads(raw)
    token=meta["run"]
    check(uuid.UUID(token).hex==token and uuid.UUID(token).version==4 and
          root.name=="delivery-contention-"+token and meta["mode"]=="contention","run identity")
    signals={"listening","go","run.txt"} | {r+"."+s for r in ROLES for s in BARRIERS}
    if historical:
        signals.difference_update(r+".clearConsumed" for r in ROLES)
    expected=signals | {r+"."+s for r in ROLES for s in ("id","json","log")}
    check(set(meta["files"])==expected and meta["files"]==hashes(root),"missing or modified evidence")
    check(all((root/s).read_text()==token for s in signals),"stale barrier")
    peers={}
    for role in ROLES:
        log=(root/(role+".log")).read_text(encoding="utf-8",errors="replace")
        check(log.strip() and not ERROR.search(log),"unclean "+role)
        p=peers[role]=json.loads((root/(role+".json")).read_bytes())
        check(p["role"]==role and p["token"]==token and p["pid"]==meta["pids"][role]>0 and
              meta["exit"][role]==0 and p["error"]=="" and p["phase"]=="clean" and
              all(p[k] is True for k in ("complete","slotless","cleaned")) and
              (root/(role+".id")).read_text()==token+"|"+str(p["local"]),"role or cleanup")
        ep=re.fullmatch(r"127\.0\.0\.1:([1-9][0-9]{0,4})",p["endpoint"])
        check(ep and int(ep[1])<=65535 and (int(ep[1])==17985)==(role=="host") and
              re.fullmatch("crew-save-[a-f0-9]{32}",p["scope"]),"endpoint or scope")
    check(all(len({p[k] for p in peers.values()})==3 for k in ("scope","endpoint","pid")),"shared peer")
    order,payout=account(peers)
    first,second=peers["host"]["attempts"]
    same=(first["frame"],first["time"])==(second["frame"],second["time"])
    status="PASS same server frame/time" if same else "INCONCLUSIVE split server frame/time"
    if historical:
        check(not same,"pre-ack evidence cannot pass")
        status+=" (historical, teardown acknowledgement unverified)"
    details=" then ".join(f"{role} player {r['player']} frame {r['frame']} at {r['time']:.9f}"
                         for role,r in zip(order,(first,second)))
    return same,f"{status}, {details}, first accepted, second busy, one receipt +${payout} and +{payout} quota"


def process_summary(root, role, pid, status):
    """Read only this trial's retained markers, even when JSON was never produced."""
    stages = ("isolated","id","roster","aboard","live","selected","aimed","armed","both",
              "clear","clearConsumed","clean","done","failure")
    paths = [root/(role+"."+stage) for stage in stages]
    last = max((path for path in paths if path.is_file()), default=None,
               key=lambda path:path.stat().st_mtime_ns)
    result = f"{role} pid={pid} exit={status} last={last.suffix[1:] if last else 'none'}"
    path = root/(role+".log")
    if path.is_file():
        with path.open(encoding="utf-8", errors="replace") as source:
            for number,line in enumerate(source,1):
                if ERROR.search(line):
                    result += f" log line {number} {line.strip()[:160]}"
                    break
    return result


def launch(build):
    check(sys.platform=="win32","Windows preview required")
    build=build.resolve()
    exe=build/"ClawCanopyPrototype.exe"
    dll=build/"ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    binary=dll.read_bytes()
    check(exe.is_file() and all(s.encode("utf-16le") in binary for s in
          ("-cs-delivery-contention","clearConsumed")),"missing contention teardown barrier")
    token=uuid.uuid4().hex
    root=Path(tempfile.gettempdir())/("delivery-contention-"+token)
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
                    raise RuntimeError(f"{role} {p['error']} arrivals {p['attempts']}")
                check(child.poll() is None or (child.returncode==0 and (root/(role+".done")).exists()),
                      role+" early exit")
            check(time.monotonic()<end,"contention timeout")
            time.sleep(.1)

    try:
        for role in ROLES:
            players[role]=subprocess.Popen([str(exe),"-csdev","-cs-delivery-contention","-cs-contender",role,
                "-cs-contention-run",token,"-logFile",str(root/(role+".log"))],cwd=build)
            if role=="host":
                wait(lambda:(root/"listening").exists(),60)
                check((root/"listening").read_text()==token and players[role].poll() is None,"host lost")
        wait(lambda:all(p.poll() is not None for p in players.values()),165)
        with (root/"report.json").open("x",encoding="ascii") as report:
            json.dump(dict(run=token,mode="contention",files=hashes(root),pids={r:p.pid for r,p in players.items()},
                           exit={r:p.returncode for r,p in players.items()}),report)
        return verify(root)
    finally:
        failed = sys.exc_info()[0] is not None
        if any(c.poll() is None for c in players.values()):
            (root/"abort").write_text(token,encoding="ascii")
            for child in players.values():
                try:
                    child.wait(timeout=6)
                except subprocess.TimeoutExpired:
                    if child.poll() is None:
                        child.terminate()
                        child.wait(timeout=6)
        if failed:
            for role, child in players.items():
                try:
                    print(process_summary(root, role, child.pid, child.poll()), file=sys.stderr)
                except OSError as error:
                    print(f"{role} diagnostics unavailable {error}", file=sys.stderr)
