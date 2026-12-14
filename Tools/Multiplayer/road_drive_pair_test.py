"""Offline synthetic reports and incomplete process diagnostics. No player execution."""
import json
from pathlib import Path
import tempfile
import unittest
import uuid

import road_drive_pair as road


def point(x,z=40):
    return dict(x=x,y=0,z=z)


def evidence(token,host):
    role="host" if host else "guest"
    packets=[]
    for i,kind in enumerate(("neutral","enter","forward","forward","brake","brake","brake","exit")):
        frame=[1,1,4,5,6,7,8,8][i]
        packets.append(dict(kind=kind,player=4,component=2,generation=0,frame=frame,
            time=frame*.05,scaled=frame*.05,yaw=270,pitch=6,range=2 if i==1 else 0,
            brake=kind=="brake",use=i in (0,6)))
    rows=[]
    def row(phase,x,tick=0):
        frame=len(rows)+1
        r=dict(phase=phase,pos=point(x),feet=point(x),tick=tick,time=frame*.02,frame=frame,
               real=frame*.02,driven=phase not in ("start","foot"),bed=point(x+1),center=point(x+1),
               gap=0,yaw=270,valid=True,viewGap=.001,speed=0,ground=True,gas=0,move=0,brake=True,
               playerBrake=True,inputAge=.04,truckAge=.02,supported=phase=="foot")
        rows.append(r)
        return r
    for k,x in (("start",20),("cab",20)):
        for _ in range(3):
            row(k,x)
    for x in (19.9,18,16,15,14.5):
        row("motion",x)
    if host:
        for i in range(1,18):
            r=row("motion" if i<=2 else "stop",20-i if i<=2 else 14.5,i)
            if i<=2:
                r.update(gas=1,move=1,speed=3,brake=False,playerBrake=False)
    for k in ("stop","foot"):
        for _ in range(3):
            row(k,14.5)
    if host:
        for i in range(18,28):
            row("foot",14.5,i)
    return dict(role=role,token=token,pid=11 if host else 12,error="",phase="clean",
                complete=True,cleaned=True,slotless=True,scope="crew-save-"+uuid.uuid4().hex,
                endpoint="127.0.0.1:"+("17985" if host else "60001"),host=3,guest=4,truck=7,body=10,
                receipt="f"*32,revision="3",bindings="" if host else "E|W|Space",generation=0,
                owner=345 if host else 0,retained=host,parts=15,day=1,cash=100,credit=0,
                packets=packets,rows=rows,exit=point(14.5))


class RoadTest(unittest.TestCase):
    def setUp(self):
        tmp=tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.token=uuid.uuid4().hex
        self.root=Path(tmp.name)/("road-drive-pair-"+self.token)
        self.root.mkdir()
        for s in ["listening","loaded","park","run.txt"]+[r+"."+m for r in road.ROLES for m in road.BARRIERS]:
            (self.root/s).write_text(self.token)
        for r in road.ROLES:
            (self.root/(r+".log")).write_text("Player closed")
        (self.root/"load.txt").write_text(self.token+"|10|"+"f"*32)
        self.h=evidence(self.token,True)
        self.g=evidence(self.token,False)

    def close(self):
        for p in (self.h,self.g):
            (self.root/(p["role"]+".json")).write_text(json.dumps(p))
        report=dict(run=self.token,mode="road-drive",files=road.hashes(self.root),
                    pids=dict(host=11,guest=12),exit=dict(host=0,guest=0))
        (self.root/"report.json").write_text(json.dumps(report))
        return road.verify(self.root)

    def test_closed(self):
        self.assertIn("PASS",self.close())
        (self.root/"host.log").write_text("edited")
        with self.assertRaisesRegex(ValueError,"modified"):
            road.verify(self.root)
        (self.root/"host.clearConsumed").unlink()
        with self.assertRaisesRegex(ValueError,"missing"):
            self.close()

    def test_packets(self):
        for i,k,v in ((0,"use",False),(1,"range",5),(2,"generation",1),(3,"yaw",255),
                      (4,"brake",False),(7,"scaled",.1),(6,"player",3)):
            with self.subTest(field=k):
                g=evidence(self.token,False)
                g["packets"][i][k]=v
                with self.assertRaises(ValueError):
                    road.compare(self.h,g)

    def test_physics(self):
        for tick,k,v in ((1,"truckAge",.5),(1,"inputAge",.3),(2,"gas",0),(3,"speed",.16),
                         (6,"ground",False),(25,"supported",False),(27,"feet",point(12)),
                         (15,"valid",False),(1,"pos",point(19,40.51))):
            with self.subTest(field=k):
                h=evidence(self.token,True)
                next(r for r in h["rows"] if r["tick"]==tick)[k]=v
                with self.assertRaises(ValueError):
                    road.compare(h,self.g)

    def test_replication(self):
        for key,val in (("body",3),("receipt","b"*32),("revision","4"),("cash",150)):
            with self.assertRaises(ValueError):
                road.compare(self.h,dict(self.g,**{key:val}))
        for i,patch in ((0,dict(pos=point(20.06))),(-1,dict(pos=point(16))),
                        (1,dict(gap=.06,center=point(21.06))),(2,dict(viewGap=.03))):
            g=evidence(self.token,False)
            g["rows"][i].update(patch)
            with self.assertRaises(ValueError):
                road.compare(self.h,g)
        for r in self.g["rows"]:
            if r["phase"]=="motion":
                r["pos"]=point(14.5)
        with self.assertRaisesRegex(ValueError,"intermediate"):
            road.compare(self.h,self.g)

    def test_crash(self):
        for marker in ("Overflow in memory allocator.","Crash!!!","A crash has been intercepted by the crash handler"):
            (self.root/"guest.log").write_text("Exception: unrelated\n"+marker+"\n"+("normal\n"*300))
            message=road.process_summary(self.root,"guest",12,23)
            self.assertIn("guest pid=12 exit=23",message)
            self.assertIn("native line 2",message)
            (self.root/"guest.log").write_text(marker+"\nPlayer closed")
            with self.assertRaisesRegex(ValueError,"unclean guest"):
                self.close()

    def test_isolation(self):
        self.g["endpoint"]="0.0.0.0:50000"
        with self.assertRaisesRegex(ValueError,"endpoint"):
            self.close()
        self.g["endpoint"]="127.0.0.1:50000"
        self.g["scope"]=self.h["scope"]
        with self.assertRaisesRegex(ValueError,"process"):
            self.close()


if __name__=="__main__":
    unittest.main()
