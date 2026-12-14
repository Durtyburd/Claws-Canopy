"""One mapped two-peer Return road drive. Only --build starts the Windows players."""
import argparse
import bisect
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

ROLES = ("host","guest")
BARRIERS = ("aboard","deployed","ready","start","cab","stop","foot","clear","clearConsumed","clean","done")
STABLE = ("start","cab","stop","foot")
ERROR = re.compile(r"^\s*(?:\[[^\]]+\]\s*)*(?:A crash has been intercepted by the crash handler|Overflow in memory allocator|Crash(?=!!!)|Unhandled Exception|[\w.]*Exception|Assertion failed)\b", re.I | re.M)


def check(value, message):
    if not value:
        raise ValueError("road drive: "+message)


def hashes(root):
    return {p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in root.iterdir() if p.name!="report.json"}


def finite(*numbers):
    return all(type(n) in (int,float) and math.isfinite(n) for n in numbers)


def vec(v):
    xyz=tuple(v[k] for k in "xyz")
    check(finite(*xyz),"non-finite pose")
    return xyz


def commands(peer):
    packets=peer["packets"]
    actions=[]
    for i,p in enumerate(packets):
        check(p["player"]==peer["guest"] and p["generation"]==peer["generation"] and
              p["component"]==packets[0]["component"] and 0<=p["component"]<=255 and
              finite(*(p[k] for k in ("time","scaled","frame","yaw","pitch","range"))) and
              (not i or p["frame"]>=packets[i-1]["frame"]),"command identity or time")
        if p["kind"] in ("enter","exit"):
            check(i and packets[i-1]["use"] is True and packets[i-1]["frame"]==p["frame"] and
                  packets[i-1]["brake"] is (p["kind"]=="exit"),"missing Use edge")
            actions.append(i)
        else:
            check(p["kind"] in ("neutral","forward","brake") and p["brake"] is (p["kind"]=="brake"),
                  "field packet")
    check([packets[i]["kind"] for i in actions]==["enter","exit"],"two actions required")
    a,b=actions
    check(0<packets[a]["range"]<=4 and packets[b]["scaled"]-packets[a]["scaled"]>=.12 and
          all(p["kind"]=="neutral" for p in packets[:a]) and
          all(p["kind"]!="forward" for p in packets[b+1:]),"entry, cooldown or extra throttle")
    active=packets[a+1:b]
    check(re.fullmatch("n*f{2,}b{2,}", "".join(p["kind"][0] for p in active)) and
          all(p["scaled"]-q["scaled"]<.3 for q,p in zip(active,active[1:])),"drive or brake refresh")
    # Initial and final idle packets may fall on different sides of the monitoring barriers.
    return [tuple(p[k] for k in ("kind","player","component","generation","yaw","pitch","use","brake"))
            for p in packets[a-1:b+1]]


def trajectory(peer):
    host=peer["role"]=="host"
    rows=peer["rows"]
    check(rows and all(r["valid"] is True and finite(r["time"],r["real"],r["yaw"],r["gap"]) and
          10<vec(r["pos"])[0] and abs(r["pos"]["z"]-40)<=.5 and
          abs(r["gap"]-math.dist(vec(r["center"]),vec(r["bed"])))<1e-4 for r in rows),
          "lost load, route or measured gap")
    rendered=[r for r in rows if r["tick"]==0]
    check(all(a["frame"]<b["frame"] and a["real"]<=b["real"] for a,b in zip(rendered,rendered[1:]))
          and all(0<=r["viewGap"]<.02 for r in rendered),"render sequence or view")
    motion=[r for r in rendered if r["phase"]=="motion"]
    check([r["phase"] for r in rendered]==["start"]*3+["cab"]*3+["motion"]*len(motion)+["stop"]*3+["foot"]*3
          and all(r["driven"] is (r["phase"] not in ("start","foot")) for r in rendered),"seat sequence")
    stable={k:[r for r in rendered if r["phase"]==k] for k in STABLE}
    start=stable["start"][0]["pos"]["x"]
    distance=start-max(r["pos"]["x"] for r in stable["stop"]+stable["foot"])
    gap=max(r["gap"] for k in STABLE for r in stable[k])
    check(abs(start-20)<.25 and distance>=5 and gap<(.01 if host else .05),"start, travel or settled bed")
    check(any(15<r["pos"]["x"]<19 for r in motion) and any(r["pos"]["x"]<=15 for r in motion),
          "missing intermediate travel or braking point")
    fixed=[r for r in rows if r["tick"]]
    check([r["tick"] for r in fixed]==list(range(1,len(fixed)+1)) and bool(fixed)==host,"fixed trace")
    metrics=dict(distance=distance,lateral=max(abs(r["pos"]["z"]-40) for r in rows),
                 settledBed=gap,movingBed=max(r["gap"] for r in motion),
                 camera=max(r["viewGap"] for r in rendered))
    if host:
        check(all(r["ground"] is True and finite(*(r[k] for k in
              ("inputAge","truckAge","speed","move","gas"))) for r in fixed),"ungrounded or nonfinite")
        active=[r for r in fixed if r["phase"] in ("motion","stop") and r["driven"]]
        power=[r for r in active if r["gas"]==1 and not r["brake"]]
        check(len(power)>=2 and power[-1]["pos"]["x"]<power[0]["pos"]["x"] and
              any(r["speed"]>0 for r in power),"no applied throttle")
        check(all(r["inputAge"]<.3 and r["truckAge"]<.5 and r["move"]==r["gas"] and
                  r["playerBrake"] is r["brake"] for r in active),"expired or unapplied input")
        check(len(active)>=15 and all(r["gas"]==0 and r["brake"] and r["speed"]<.15
              for r in active[-15:]),"no sustained fresh stop")
        check(len(fixed)>=10 and all(r["supported"] and not r["driven"] and r["brake"] and r["gas"]==0 and
              math.hypot(r["feet"]["x"]-peer["exit"]["x"],r["feet"]["z"]-peer["exit"]["z"])<.25 and
              abs(r["feet"]["y"]-peer["exit"]["y"])<.25 for r in fixed[-10:]),"unsupported exit")
        metrics.update(inputAge=max(r["inputAge"] for r in active),truckAge=max(r["truckAge"] for r in active),
                       peakSpeed=max(r["speed"] for r in fixed),poweredTicks=len(power))
    return stable,motion,metrics


def compare(h,g):
    ids=[h[k] for k in ("host","guest","truck","body")]
    check(len(set(ids))==4 and all(type(i) is int and i>0 for i in ids) and h["owner"]!=0 and
          h["retained"] is True and h["parts"]>1 and g["parts"]>1 and int(h["revision"])>0 and
          re.fullmatch("[0-9a-f]{32}",h["receipt"]) and len(set(g["bindings"].split("|")))==3 and
          all(g[k]==h[k] for k in ("host","guest","truck","body","generation","receipt","revision",
              "day","cash","credit")),"load, owner or balance disagreement")
    check(commands(h)==commands(g),"wire commands diverged")
    hs,hm,hstats=trajectory(h)
    gs,gm,gstats=trajectory(g)
    gap=max(math.dist(vec(a["pos"]),vec(b["pos"])) for k in STABLE for a,b in zip(hs[k],gs[k]))
    check(gap<=.05,f"settled peer gap {gap}")
    # Host render timeline versus guest playback timeline. Never extrapolate.
    source=hs["cab"]+hm+hs["stop"]
    times=[r["time"] for r in source]
    check(times==sorted(times),"host render time reversed")
    delta=[]
    for r in gm:
        i=bisect.bisect_right(times,r["time"])
        if 0<i<len(times):
            t=(r["time"]-times[i-1])/(times[i]-times[i-1])
            pos=[a+t*(b-a) for a,b in zip(vec(source[i-1]["pos"]),vec(source[i]["pos"]))]
            delta.append(math.dist(pos,vec(r["pos"])))
    check(delta,"no shared motion timeline")
    return dict(host=hstats,guest=gstats,settledPeerGap=gap,motionPeerGap=max(delta),
                matched=len(delta),unbracketed=len(gm)-len(delta),receipt=h["receipt"])


def verify(root):
    meta=json.loads((root/"report.json").read_bytes())
    token=meta["run"]
    check(uuid.UUID(token).hex==token and uuid.UUID(token).version==4 and
          root.name=="road-drive-pair-"+token and meta["mode"]=="road-drive","run identity")
    signals={"listening","loaded","park","run.txt"} | {r+"."+s for r in ROLES for s in BARRIERS}
    expected=signals | {"load.txt"} | {r+"."+s for r in ROLES for s in ("json","log")}
    check(set(meta["files"])==expected and meta["files"]==hashes(root),"missing or modified evidence")
    check(all((root/s).read_text()==token for s in signals),"stale barrier")
    peers={}
    for role in ROLES:
        log=(root/(role+".log")).read_text(encoding="utf-8",errors="replace")
        check(log.strip() and not ERROR.search(log),"unclean "+role)
        p=peers[role]=json.loads((root/(role+".json")).read_bytes())
        check(p["role"]==role and p["token"]==token and p["pid"]==meta["pids"][role]>0 and
              meta["exit"][role]==0 and p["error"]=="" and p["phase"]=="clean" and
              all(p[k] is True for k in ("complete","slotless","cleaned")),"role or cleanup")
        ep=re.fullmatch(r"127\.0\.0\.1:([1-9][0-9]{0,4})",p["endpoint"])
        check(ep and int(ep[1])<=65535 and (int(ep[1])==17985)==(role=="host") and
              re.fullmatch("crew-save-[a-f0-9]{32}",p["scope"]),"endpoint or scope")
    host,guest=peers["host"],peers["guest"]
    check(host["pid"]!=guest["pid"] and host["scope"]!=guest["scope"] and
          (root/"load.txt").read_text()==f"{token}|{host['body']}|{host['receipt']}","process or load")
    return "PASS "+json.dumps(compare(host,guest),allow_nan=False)


def process_summary(root,role,pid,status):
    names=[role+"."+s for s in (*BARRIERS,"failure")]
    if role=="host":
        names.extend(("listening","loaded","park"))
    last=max((root/n for n in names if (root/n).is_file()),default=None,key=lambda p:p.stat().st_mtime_ns)
    result=f"{role} pid={pid} exit={status} last={last.name if last else 'none'}"
    report=root/(role+".json")
    if report.is_file():
        try:
            p=json.loads(report.read_bytes())
            result+=f" phase={p.get('phase')} {str(p.get('error',''))[:240]}"
        except ValueError:
            result+=" unreadable report"
    path=root/(role+".log")
    if path.is_file():
        seen=set()
        with path.open(encoding="utf-8",errors="replace") as f:
            for number,line in enumerate(f,1):
                if ERROR.search(line):
                    kind="native" if re.search("crash|overflow in memory allocator",line,re.I) else "managed"
                    if kind not in seen:
                        result+=f" {kind} line {number} {line.strip()[:160]}"
                        seen.add(kind)
    return result


def launch(build):
    check(sys.platform=="win32","Windows preview required")
    build=build.resolve()
    exe=build/"ClawCanopyPrototype.exe"
    dll=build/"ClawCanopyPrototype_Data/Managed/Assembly-CSharp.dll"
    binary=dll.read_bytes()
    check(exe.is_file() and all(s.encode("utf-16le") in binary for s in
          ("-cs-road-drive-pair","clearConsumed")),"missing road-drive teardown barrier")
    token=uuid.uuid4().hex
    root=Path(tempfile.gettempdir())/("road-drive-pair-"+token)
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
                    raise RuntimeError(f"{role} {p['error']} phase {p['phase']}")
                check(child.poll() is None or (child.returncode==0 and (root/(role+".done")).exists()),
                      role+" early exit")
            check(time.monotonic()<end,"road-drive timeout")
            time.sleep(.1)

    try:
        for role in ROLES:
            players[role]=subprocess.Popen([str(exe),"-csdev","-cs-road-drive-pair","-cs-road-role",role,
                "-cs-road-drive-run",token,"-logFile",str(root/(role+".log"))],cwd=build)
            if role=="host":
                wait(lambda:(root/"listening").exists(),60)
                check((root/"listening").read_text()==token and players[role].poll() is None,"host lost")
        wait(lambda:all(p.poll() is not None for p in players.values()),165)
        with (root/"report.json").open("x",encoding="ascii") as report:
            json.dump(dict(run=token,mode="road-drive",files=hashes(root),pids={r:p.pid for r,p in players.items()},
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


if __name__=="__main__":
    parser=argparse.ArgumentParser(description=__doc__)
    source=parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--build",type=Path)
    source.add_argument("--verify",type=Path)
    args=parser.parse_args()
    try:
        print(verify(args.verify) if args.verify else launch(args.build))
    except Exception as exc:
        sys.exit("FAIL "+str(exc))
