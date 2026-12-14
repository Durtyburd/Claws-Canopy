"""Synthetic driver sidecars only. No player or socket."""
import copy
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import uuid

import driver_pair as pair


class DriverEvidence(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.token = uuid.uuid4().hex
        self.root = Path(temp.name) / ("driver-pair-" + self.token)
        self.root.mkdir()
        self.peers = {}
        for key in pair.SIGNALS:
            (self.root / key).write_text(self.token)
        for role in pair.ROLES:
            host = role == "host"
            for key in pair.BARRIERS:
                (self.root / (role + "." + key)).write_text(self.token)
            (self.root / (role + ".log")).write_text("synthetic")
            rows = []
            for i, phase in enumerate(pair.PHASES):
                driver = i in (1, 2, 5, 6, 7)
                denied = not host and i in (2, 6, 7)
                rows.append(dict(phase=phase, frame=10+i, time=i*.4, expiry=(3 if i==2 else 4) if denied else 0,
                                 vehicle=5 if driver else 0, driven=driver, controller=host and not driver,
                                 listeners=1, fov=70 if driver and not host else 60, viewError=0,
                                 denials=0 if host or i<2 else 1 if i<6 else 2, notice=denied,
                                 feet=dict(x=-.5 if driver else -3.4, y=151 if driver else 150, z=-.5 if i==4 else 1),
                                 truck=dict(x=0,y=150.5,z=0), brake=True, steer=.625 if i==7 else 0,
                                 throttle=.375 if i==7 else 0))
            self.peers[role] = dict(run=self.token, role=role, pid=10 if host else 11, day=1,
                                    scope="crew-save-"+uuid.uuid4().hex, host=3, guest=4, truck=5,
                                    endpoint="127.0.0.1:" + ("17985" if host else "53000"),
                                    complete=True, slotless=True, cleaned=True, error="", oldViewGone=not host,
                                    finalListeners=1, finalSteer=0, finalThrottle=0, finalWheel=0, finalBrake=host,
                                    footFov=60, exit=dict(x=-3.4,y=150.1,z=1), forward=5 if host else 0,
                                    neutral=int(host), steering=int(host), denials=0 if host else 2, samples=rows)
        self.seal()

    def seal(self, arm=None, pose=False, hook=False, haul=False):
        for role, peer in self.peers.items():
            (self.root / (role + ".json")).write_text(json.dumps(peer))
        meta = dict(run=self.token, pids=dict(host=10, guest=11), exit=dict(host=0, guest=0),
                    files=pair.hashes(self.root))
        if arm:
            meta["arm"] = arm
        if pose:
            meta["pose"] = True
        if hook:
            meta["hook"] = True
        if haul:
            meta["haul"] = True
        (self.root / "report.json").write_text(json.dumps(meta))

    def test_ok(self):
        self.assertIn("PASS", pair.verify(self.root))
        with self.assertRaisesRegex(ValueError, "cargo arm mismatch"):
            pair.verify(self.root, "small")

    def load(self, arm):
        (self.root / "loaded").write_text(self.token)
        large = arm == "large"
        for role, peer in self.peers.items():
            host = role == "host"
            for marker in ("empty", "loaded", "departed"):
                (self.root / (role + "." + marker)).write_text(self.token)
            for i, row in enumerate(peer["samples"]):
                row["frame"] = (i+1)*10
            peer.update(arm=arm, cargoStage="released" if host else "offline",
                        releaseRequests=int(host), loads=[])
            for i, phase in enumerate(pair.LOAD_PHASES + (pair.HOST_PHASES if host else ())):
                driver = 4 if i in (1,2,3) else 3 if phase == "takeover" else 0
                released = phase in ("released", "stable")
                peer["loads"].append(dict(
                    phase=phase, frame=55 if not i else 50+10*i, truck=5, winch=5, body=61, driver=driver,
                    receipt="a"*32, species="TRex" if large else "Raptor", large=large,
                    driven=bool(driver), revision="17" if released else "16", count=int(not released),
                    claimed=not released, attached=not released, secured=not released, delivered=False,
                    smallFits=released or not large, largeFits=released, hook=False, cash=100, credit=0,
                    parts=15, frozen=not host or (not released and not large), bedGap=0,
                    center=dict(x=0,y=151,z=-2), pairs=90 if host else 0, ignored=90 if host and not released else 0))
        self.seal(arm)

    def traces(self, arm="small"):
        self.load(arm)
        for name in ("poseStart", "poseEnd"):
            (self.root / name).write_text(self.token)
        vec = dict(x=0, y=0, z=0)
        q = dict(vec, w=1)
        traces = {}
        for role, peer in self.peers.items():
            host = role == "host"
            for name in ("poseReady", "poseSaved"):
                (self.root / (role+"."+name)).write_text(self.token)
            shape = dict(path=".", kind="CharacterController", owner=-1, enabled=False, active=True,
                         trigger=False, local=vec, world=vec, boundsCenter=vec, extents=vec)
            shapes = [shape] + [dict(shape, path="./"+str(i), kind="CapsuleCollider", enabled=True, owner=i)
                                for i in range(15)]
            load = peer["loads"][0]
            peer["poseRows"] = 8
            rows = []
            for i in range(4):
                for phase in ("fixed", "render"):
                    t = (9.75 + i*.65 if host else 10 + i*.5) + .01*(phase == "render")
                    rows.append(dict(phase=phase, pair=i, frame=56+i, local=t if host else t-3, timeline=t,
                                     fixedTime=i, realtime=t, buffer=.1, lastBatch=t+.1, adjustment=0, offset=.02,
                                     playback=t, boneTimes=[] if host else [9.5], snapshots=[], generation=3,
                                     interpolation=0, body=61, truck=5, revision="16", kinematic=load["frozen"],
                                     autoCom=True, rendererEnabled=True, root=vec, rb=vec, scale=dict(x=1,y=1,z=1),
                                     localCom=dict(vec,x=-1 if host else 0), worldCom=dict(vec,x=-1 if host else 0),
                                     bed=vec, truckPosition=vec, rotation=q, rbRotation=q, truckRotation=q,
                                     source=[vec]*14, rigid=[vec]*14, render=[vec]*14, colliders=shapes))
            traces[role] = dict(format="driver-pose-1", run=self.token, pid=peer["pid"], role=role, arm=arm,
                                truck=5, body=61, revision="16", receipt=load["receipt"], complete=True,
                                shapes=len(shapes), mesh="Fallen sample", bones=list(map(str,range(14))), count=8, rows=rows)
        return traces

    def seal_trace(self, traces):
        for role, data in traces.items():
            (self.root / (role+".pose.json")).write_text(json.dumps(data))
        self.seal(traces["host"]["arm"], pose=True)

    def test_pose_pair(self):
        for arm in ("small", "large"):
            self.seal_trace(self.traces(arm))
            result = pair.verify(self.root, arm, True)
            diagnostic = json.loads(result.split("\n",1)[1])
            self.assertFalse(diagnostic["recoveryCenterVerified"])
            for phase in ("fixed", "render"):
                data = diagnostic[phase]["measured"]
                self.assertEqual(data["matched"], 4)
                self.assertEqual(data["meanSigned"]["worldCom"], [1,0,0])
                self.assertEqual(data["maxNorm"]["zeroResidual"], 0)

    def recovery_traces(self, arm="small"):
        traces = self.traces(arm)
        for role, trace in traces.items():
            self.peers[role]["poseFormat"] = trace["format"] = "driver-pose-2"
            for r in trace["rows"]:
                r["colliders"][1]["world"] = dict(x=-.99, y=.02, z=0)
                r["recoveryCenter"] = dict(r["worldCom"] if role == "host" else r["colliders"][1]["world"])
        return traces

    def test_recovery_comparison(self):
        for arm in ("small", "large"):
            traces = self.recovery_traces(arm)
            traces["host"]["rows"][0]["recoveryCenter"]["z"] = .0001
            self.seal_trace(traces)
            result = json.loads(pair.verify(self.root, arm, True).split("\n",1)[1])
            self.assertTrue(result["recoveryCenterVerified"])
            self.assertEqual(result["fixed"]["host"]["maxRecoveryVsWorldCom"], .0001)
            for phase in ("fixed", "render"):
                self.assertEqual(result[phase]["guest"]["maxRecoveryVsCapsule"], 0)
                measured = result[phase]["measured"]
                self.assertAlmostEqual(measured["meanSigned"]["recoveryCenter"][0], .01)
                self.assertAlmostEqual(measured["maxNorm"]["guestRecoveryVsHostCom"], .0005**.5)

    def test_recovery_failures(self):
        traces = self.recovery_traces()
        for role in pair.ROLES:
            for failure in ("missing", "downgrade", "nan", "fixed", "render", "disabled", "multiple"):
                with self.subTest(role=role, failure=failure):
                    bad = copy.deepcopy(traces)
                    r = bad[role]["rows"][-1 if failure == "render" else -2]
                    if failure == "missing":
                        del r["recoveryCenter"]
                    elif failure == "downgrade":
                        bad[role]["format"] = "driver-pose-1"
                    elif failure == "disabled":
                        r["colliders"][1]["enabled"] = False
                    elif failure == "multiple":
                        r["colliders"][2]["owner"] = 0
                    else:
                        r["recoveryCenter"]["z"] = float("nan") if failure == "nan" else .000101
                    self.seal_trace(bad)
                    with self.assertRaisesRegex(ValueError, "driver pose"):
                        pair.verify(self.root, "small", True)

    def test_signed_rotation(self):
        from driver_pair_pose import signed
        def pose(origin, local, world):
            return dict(rb=dict(x=origin,y=0,z=0), rbRotation=dict(x=0,y=0,z=1,w=0),
                        root=dict(x=origin,y=0,z=0), bed=dict(x=0,y=0,z=0),
                        localCom=dict(x=local,y=0,z=0), worldCom=dict(x=world,y=0,z=0))
        d = signed(pose(1,3,-2),pose(5,1,4))
        self.assertEqual(d["predictedIfGuestZero"], (7,0,0))
        self.assertEqual(d["zeroResidual"], (-1,0,0))
        self.assertEqual(d["fullResidual"], (0,0,0))

    def test_pose_corruption(self):
        traces = self.traces()
        for issue in ("short", "half", "run", "owner", "receipt", "generation", "id", "phase",
                      "binding", "controller", "time", "window", "incomplete", "nan"):
            with self.subTest(issue=issue):
                bad = copy.deepcopy(traces)
                g = bad["guest"]
                r = g["rows"][2]
                if issue == "short":
                    g["rows"] = g["rows"][:-2]
                    g["count"] -= 2
                if issue == "half":
                    g["rows"].pop()
                if issue == "run":
                    g["run"] = uuid.uuid4().hex
                if issue == "owner":
                    g["role"] = "host"
                if issue == "receipt":
                    g["receipt"] = "b"*32
                if issue == "generation":
                    r["generation"] += 1
                if issue == "id":
                    r["body"] = 1
                if issue == "phase":
                    r["phase"] = "render"
                if issue == "binding":
                    g["bones"][0] = "swapped"
                if issue == "controller":
                    r["colliders"][0]["kind"] = "BoxCollider"
                if issue == "time":
                    r["timeline"] = 1
                if issue == "window":
                    for row in g["rows"]:
                        row["timeline"] += 2
                if issue == "incomplete":
                    g["complete"] = False
                if issue == "nan":
                    r["worldCom"]["x"] = float("nan")
                self.seal_trace(bad)
                with self.assertRaisesRegex(ValueError, "driver pose"):
                    pair.verify(self.root, "small", True)
        self.seal_trace(traces)
        (self.root / "guest.pose.json").write_text('{"rows":[')
        self.seal("small", pose=True)
        with self.assertRaises(json.JSONDecodeError):
            pair.verify(self.root, "small", True)

    def test_pose_required(self):
        self.load("small")
        with self.assertRaisesRegex(ValueError, "pose option"):
            pair.verify(self.root, "small", True)

    def test_both_loads(self):
        for arm in ("small", "large"):
            self.load(arm)
            self.assertIn("one release", pair.verify(self.root, arm))
            self.assertIn(arm, pair.verify(self.root))

    def test_player_and_vehicle_id_domains(self):
        # Guard the actual fixture predicate too. Valid JSON alone cannot catch
        # the fixture rejecting truck 1 when driven by guest 4 or host 3.
        source = (Path(__file__).resolve().parents[2] /
                  "Assets/Scripts/Prototype/DriverPairCheck.cs").read_text(encoding="utf-8-sig")
        block = source.split("private void LoadSample(", 1)[1].split("private IEnumerator Takeover(", 1)[0]
        for role in pair.ROLES:
            self.assertIn(f"{role}.DriverId == (driver == report.{role} ? report.truck : 0u)",
                          " ".join(block.split()))
        self.load("small")
        for peer in self.peers.values():
            peer["truck"] = 1
            for row in peer["samples"]:
                row["vehicle"] = 1 if row["driven"] else 0
            for row in peer["loads"]:
                row.update(truck=1, winch=1, body=20)
        self.seal("small")
        self.assertIn("(3, 4, 1)", pair.verify(self.root, "small"))
        for role, table, phase, field, bad in [
            ("guest", "samples", "cab2", "vehicle", 4),
            ("host", "loads", "cab2", "driver", 1),
            ("guest", "loads", "denied2", "winch", 4),
            ("host", "loads", "takeover", "driver", 1),
            ("host", "loads", "takeover", "truck", 3),
        ]:
            with self.subTest(role=role, phase=phase, field=field):
                row = next(r for r in self.peers[role][table] if r["phase"] == phase)
                original = row[field]
                row[field] = bad
                self.seal("small")
                with self.assertRaisesRegex(ValueError, "seat|takeover"):
                    pair.verify(self.root, "small")
                row[field] = original

    def test_loaded_negatives(self):
        self.load("small")
        for role, phase, bad in [
            ("host", None, dict(releaseRequests=2)), ("host", None, dict(cargoStage="setup")),
            ("guest", None, dict(arm="large")), ("guest", "loaded", dict(winch=9)),
            ("guest", "cab2", dict(secured=False)), ("guest", "steering", dict(revision="18")),
            ("host", "departed", dict(claimed=False)), ("host", "departed", dict(body=62)),
            ("host", "takeover", dict(driver=4)), ("host", "hostFoot", dict(driven=True)),
            ("host", "released", dict(secured=True)), ("host", "released", dict(largeFits=False)),
            ("host", "stable", dict(delivered=True)), ("host", "stable", dict(cash=180)),
            ("host", "stable", dict(credit=80)), ("host", "stable", dict(ignored=2)),
            ("host", "stable", dict(frozen=True)), ("host", "stable", dict(revision="18")),
        ]:
            with self.subTest(role=role, phase=phase, bad=bad):
                saved = copy.deepcopy(self.peers[role])
                p = self.peers[role]
                target = next(r for r in p["loads"] if r["phase"] == phase) if phase else p
                target.update(bad)
                self.seal("small")
                with self.assertRaises(ValueError):
                    pair.verify(self.root)
                self.peers[role] = saved
        self.load("large")
        for row in self.peers["guest"]["loads"]:
            row["receipt"] = "b"*32
        self.seal("large")
        with self.assertRaisesRegex(ValueError, "peer mismatch"):
            pair.verify(self.root)

    def hook_records(self):
        from PIL import Image
        for name in pair.HOOK_SIGNALS:
            (self.root/name).write_text(self.token)
        origin = dict(x=0, y=0, z=0)
        pos = dict(origin, x=3)
        plan = dict(run=self.token, body=20, limb="arm", revision="10", receipt="a"*32, point=pos)
        (self.root/"hook.json").write_text(json.dumps(plan))
        for phase in pair.HOOK_PHASES:
            im = Image.new("RGB", (20,20))
            im.putpixel((0,0), (255,255,255))
            im.save(self.root/("guest."+phase+".png"))
        for role,p in self.peers.items():
            for name in pair.HOOK_BARRIERS:
                (self.root/(role+"."+name)).write_text(self.token)
            p["hookMode"] = True
            for sample in p["samples"][1:]:
                sample["frame"] += 30
            host = role == "host"
            h = p["hook"] = dict(plan=plan, species="Raptor", removed=True, frames=[], cash=20, credit=0)
            if host:
                h.update(uses=1, releases=1, expected=20, commandLimb="arm", commandRange=3,
                         releaseTruck=5, releaseRevision="11")
            else:
                h.update(use="E", release="G", reel="R", secure="T", drag="V", useEdge=True, releaseEdge=True,
                         progress=.9, holdFrames=10, duration=.46)
            for i,phase in enumerate(pair.HOOK_PHASES):
                hooked = i==1
                for j in range(5 if host else 3):
                    h["frames"].append(dict(phase=phase, timeline=i*10+j+int(not host), frame=11+i*5+j,
                        body=20, receipt=plan["receipt"], limb="arm", revision=str(10+i),
                        target=20 if hooked else 0, enabled=hooked, claimed=hooked, attached=hooked,
                        dragging=False, delivered=False, secured=False, count=0, credit=0, cash=20,
                        anchor=pos, raw=pos if host else origin, capsule=pos, before=pos, mount=origin,
                        start=origin, end=pos, range=2, reach=3, operatorRange=4, gap=3, rawGap=3 if host else 0,
                        motion=0, lateShift=0, startError=0, cableError=0, status="ready",
                        prompt="" if hooked else "E Tap grip / Hold hook"))

    def test_hook_route(self):
        self.hook_records()
        self.seal(hook=True)
        self.assertIn("pending visual review", pair.verify(self.root, require_hook=True))
        for role,index,change in [
                ("host",None,dict(uses=2)), ("host",None,dict(releaseRevision="10")),
                ("guest",None,dict(duration=.4)), ("guest",None,dict(releaseEdge=False)),
                ("guest",1,dict(enabled=True)), ("guest",4,dict(target=21)),
                ("host",6,dict(limb="foot")), ("guest",4,dict(end=dict(x=3.001,y=0,z=0),cableError=.001)),
                ("guest",4,dict(anchor=dict(x=0,y=0,z=0))), ("guest",7,dict(enabled=True)),
                ("guest",8,dict(prompt="")), ("guest",8,dict(timeline=30)), ("guest",8,dict(credit=1))]:
            with self.subTest(change=change):
                saved=copy.deepcopy(self.peers[role]["hook"])
                h=self.peers[role]["hook"]
                (h if index is None else h["frames"][index]).update(change)
                self.seal(hook=True)
                with self.assertRaisesRegex(ValueError, "driver hook"):
                    pair.verify(self.root)
                self.peers[role]["hook"]=saved
        from PIL import Image
        Image.new("RGB",(20,20)).save(self.root/"guest.hooked.png")
        self.seal(hook=True)
        with self.assertRaisesRegex(ValueError,"blank"):
            pair.verify(self.root)
        (self.root/"guest.hooked.png").unlink()
        self.seal(hook=True)
        with self.assertRaisesRegex(ValueError,"incomplete"):
            pair.verify(self.root)

    def haul_records(self):
        from PIL import Image
        self.load("small")
        for key in pair.HAUL_SIGNALS:
            (self.root/key).write_text(self.token)
        origin = dict(x=0,y=0,z=0)
        plan = dict(run=self.token, body=61, receipt="a"*32, limb="hip", point=origin, revision="13")
        (self.root/"hook.json").write_text(json.dumps(plan))
        for name in pair.HAUL_SHOTS:
            im = Image.new("RGB", (20,20))
            im.putpixel((0,0),(255,255,255))
            im.save(self.root/("guest."+name+".png"))
        for role,p in self.peers.items():
            for key in pair.HAUL_BARRIERS:
                (self.root/(role+"."+key)).write_text(self.token)
            host = role=="host"
            p["haulMode"] = True
            for s in p["samples"][5:]:
                s["frame"] += 50
            for s in p["loads"]:
                s["frame"] += 50
            h = p["hook"] = dict(plan=plan, frames=[], cash=100, credit=0, species="Raptor", generation=1,
                                 removed=False, releases=0, releaseEdge=False)
            if host:
                h.update(uses=1, securePackets=1, secureTruck=5, secureRevision="14", expected=61,
                         commandLimb="hip", commandRange=3, reelPackets=2, neutralPackets=2, ticks=[])
                for i in range(5):
                    gap = 4 if i<2 else 3
                    h["ticks"].append(dict(time=i, positive=min(i,2), neutral=max(0,i-2), generation=1,
                        held=i in (1,2), active=1<=i<=3, refreshAge=.6 if i==4 else 0, speed=1, gap=gap,
                        center=dict(origin,x=gap), mount=origin, operatorCenter=dict(origin,z=2),
                        status="Reeling" if i==1 else "Ready to secure", clearance=1.5, radius=.5))
            else:
                h.update(use="E",secure="T",reel="R",drag="V",duration=.48,progress=.97,holdFrames=12,
                         useEdge=True,secureEdge=True,reelEdge=True,reelUp=True)
            for i,phase in enumerate(("loose","hooked","pull","ready","bed")):
                for j in range(5 if host else 3):
                    gap = 4 if i<2 or (i==2 and j==0) else 3
                    pos = dict(origin,x=gap)
                    hook = 1<=i<=3
                    h["frames"].append(dict(phase=phase, timeline=i*10+j+int(not host), frame=51+i*5+j,
                        body=61, receipt=plan["receipt"], limb="hip", revision=str(13 if i==0 else 16 if i==4 else 14),
                        target=61 if hook else 0, enabled=hook, claimed=i>0, attached=i>0, dragging=False,
                        delivered=False, secured=i==4, count=int(i==4), credit=0, cash=100, frozen=i==4 or not host,
                        anchor=pos, raw=pos if host else origin, capsule=pos, before=pos, mount=origin, bed=pos,
                        start=origin, end=pos, range=2, reach=3, operatorRange=4, gap=gap, rawGap=gap if host else 0,
                        motion=int(i==2 and j==1), lateShift=0, startError=0, cableError=0, status="Ready to secure",
                        prompt="E grip / hook" if not i else ""))

    def test_haul_route(self):
        self.haul_records()
        self.seal("small",haul=True)
        self.assertIn("haul state verified",pair.verify(self.root,require_haul=True))
        for role,group,index,change in [
            ("host","ticks",0,dict(gap=3,center=dict(x=3,y=0,z=0))),
            ("host","ticks",2,dict(held=False)), ("host","ticks",3,dict(held=True)),
            ("host","ticks",2,dict(generation=2)), ("host","ticks",4,dict(active=True)),
            ("host","ticks",1,dict(operatorCenter=dict(x=1,y=0,z=0))),
            ("host",None,0,dict(reelPackets=1)), ("host",None,0,dict(secureRevision="13")),
            ("host",None,0,dict(securePackets=2)), ("host",None,0,dict(neutralPackets=0)),
            ("guest",None,0,dict(reelUp=False)), ("guest",None,0,dict(secureEdge=False)),
            ("guest","frames",7,dict(enabled=False)), ("host","frames",22,dict(bed=dict(x=3.011,y=0,z=0))),
            ("guest","frames",14,dict(bed=dict(x=3.051,y=0,z=0))), ("guest","frames",14,dict(target=61)),
            ("guest","frames",14,dict(receipt="b"*32)), ("guest","frames",14,dict(credit=1))]:
            with self.subTest(change=change):
                saved=copy.deepcopy(self.peers[role]["hook"])
                h=self.peers[role]["hook"]
                (h[group][index] if group else h).update(change)
                self.seal("small",haul=True)
                with self.assertRaisesRegex(ValueError,"driver hook"):
                    pair.verify(self.root)
                self.peers[role]["hook"]=saved

    def test_old_build_rejected_before_start(self):
        build = self.root
        (build / "ClawCanopyPrototype.exe").touch()
        managed = build / "ClawCanopyPrototype_Data" / "Managed"
        managed.mkdir(parents=True)
        (managed / "Assembly-CSharp.dll").write_bytes("-cs-driver-pair".encode("utf-16le"))
        with patch.object(pair.sys, "platform", "win32"), patch.object(pair.subprocess, "Popen") as popen:
            with self.assertRaisesRegex(ValueError, "missing driver cargo fixture"):
                pair.launch(build, "large")
            with self.assertRaisesRegex(ValueError, "hook requires"):
                pair.launch(build, hook=True)
            with self.assertRaisesRegex(ValueError, "haul requires"):
                pair.launch(build, haul=True)
            popen.assert_not_called()

    def test_false_success(self):
        for role, phase, changes in [
            ("host", None, dict(denials=1)), ("guest", None, dict(denials=1)),
            ("guest", None, dict(endpoint="0.0.0.0:53000")), ("guest", None, dict(guest=31)),
            ("guest", None, dict(scope=self.peers["host"]["scope"])), ("host", None, dict(slotless=False)),
            ("guest", "denied1", dict(notice=False)), ("host", "denied2", dict(notice=True)),
            ("guest", "denied2", dict(denials=1)), ("guest", "denied1", dict(expiry=1)),
            ("guest", "foot", dict(expiry=3)), ("guest", "cab2", dict(notice=True)),
            ("host", "foot", dict(controller=False)), ("guest", "cab1", dict(fov=60)),
            ("guest", "foot", dict(fov=70)), ("host", "cab2", dict(viewError=.2)),
            ("guest", "steering", dict(listeners=2)), ("host", "steering", dict(steer=0)),
            ("guest", "walk", dict(feet=dict(x=-3.4,y=150,z=1))),
            ("host", None, dict(forward=0)), ("host", None, dict(neutral=0)),
            ("host", None, dict(steering=0)), ("host", None, dict(finalThrottle=.375)),
            ("host", None, dict(finalBrake=False)), ("guest", None, dict(oldViewGone=False)),
            ("host", None, dict(finalListeners=2)), ("guest", None, dict(cleaned=False)),
        ]:
            with self.subTest(role=role, phase=phase, changes=changes):
                saved = copy.deepcopy(self.peers[role])
                target = self.peers[role]
                if phase:
                    target = target["samples"][pair.PHASES.index(phase)]
                target.update(changes)
                self.seal()
                with self.assertRaises(ValueError):
                    pair.verify(self.root)
                self.peers[role] = saved

    def test_teardown(self):
        (self.root / "guest.log").write_text("NullReferenceException: cleanup")
        self.seal()
        with self.assertRaisesRegex(ValueError, "unclean"):
            pair.verify(self.root)

    def test_stale(self):
        (self.root / "notice2").write_text(uuid.uuid4().hex)
        self.seal()
        with self.assertRaisesRegex(ValueError, "stale"):
            pair.verify(self.root)


if __name__ == "__main__":
    unittest.main()
