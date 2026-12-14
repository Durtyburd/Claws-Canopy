"""Synthetic dock-only controls. Does not launch a player."""
import unittest
from road_drive_pair_test import point, evidence
import road_drive_pair as road


def dock(host):
    p=evidence("synthetic",host)
    p.update(retained=False,bindings="E|W|Space|A|D|G",dock=True,unloads=1,exit=point(13,7),
             beforeRoot=point(11,4),beforeRb=point(11,4),pad=dict(x=11,y=.16,z=0))
    for i,r in enumerate(p["packets"]):
        r.update(axis=-1 if i==3 else 0,keyAxis=-1 if i==3 and not host else 0)
    p["packets"].append(dict(p["packets"][-1],kind="unload",time=1.,frame=50,scaled=1.,
                             winch=p["truck"],revision=p["revision"],range=3.5))
    orig=p["rows"]
    rows=p["rows"]=[]
    def row(phase,leg,pos,tick=0,stop=False):
        frame=len(rows)+1
        moving=tick and phase=="motion"
        r=dict(orig[0],phase=phase,leg=leg,frame=frame,tick=tick,pos=pos,real=frame*.02,time=frame*.02,
               gas=int(bool(moving)),move=int(bool(moving)),brake=not moving,playerBrake=not moving,
               speed=2 if moving else 0,steer=-1 if moving else 0,receivedTurn=-1 if moving else 0,
               wheel=-.5 if moving else 0,pathError=0,yaw=90,feet=p["exit"],supported=phase=="foot",
               driven=phase in ("cab","motion","stop"),finalBrake=stop,requestPedal=-1 if stop else 0,stopLead=.5)
        rows.append(r)
    for phase in ("start","cab"):
        for _ in range(3):
            row(phase,1,point(20))
    for i in range(1,12):
        pos=point(17) if i==1 else point(*road.ROUTE[i])
        row("motion",i,pos,stop=i==11)
        if host:
            row("motion",i,pos,i)
    for phase in ("stop","foot"):
        for _ in range(3):
            row(phase,11,point(12,3.5))
    if host:
        for i in range(12,37):
            row("stop" if i<27 else "foot",11,point(12,3.5),i)
    p["dispatchTick"]=36 if host else 0
    p["drops"]=[dict(body=p["body"],receipt=p["receipt"],cash=100,credit=0,frame=i+52,tick=37+i if host else 0,
                     time=1+i*.02,real=1+i*.02,root=point(11,0),rb=point(11,0),truck=point(12,3.5),
                     feet=p["exit"],yaw=90,speed=0,loose=True,onPad=True,count=0,revision="4")
                for i in range(100 if host else 6)]
    return p


class Dock(unittest.TestCase):
    def setUp(self):
        self.h,self.g=dock(True),dock(False)

    def test_release_without_field(self):
        self.g["drops"][0].update(loose=False,count=1,revision="3",root=point(11,5.1),onPad=False)
        self.h["drops"][0]["root"]=self.h["beforeRoot"]
        result=road.compare(self.h,self.g)
        self.assertEqual(result["guest"]["release"]["firstLoose"],1)
        self.assertEqual(result["host"]["release"]["samples"],100)

    def test_loss(self):
        for change in (dict(onPad=False,root=point(11,5.01)),dict(body=13),dict(credit=1),
                       dict(receipt="a"*32),dict(speed=.15),dict(revision="5"),dict(loose=False),
                       dict(count=1),dict(feet=point(13,4)),dict(yaw=112),dict(tick=45)):
            with self.subTest(change=change):
                h=dock(True)
                h["drops"][0].update(change)
                with self.assertRaises(ValueError):
                    road.compare(h,self.g)
        self.h["drops"].pop()
        with self.assertRaises(ValueError):
            road.compare(self.h,self.g)

    def test_guest_convergence(self):
        self.g["drops"][-1].update(loose=False)
        with self.assertRaises(ValueError):
            road.compare(self.h,self.g)
        for d in self.g["drops"]:
            d.update(loose=True,time=d["time"]+3)
        with self.assertRaises(ValueError):
            road.compare(self.h,self.g)

    def test_command(self):
        for replacement in (dict(revision="2"),dict(scaled=.45),dict(winch=9),dict(range=5)):
            g=dock(False)
            g["packets"][-1].update(replacement)
            with self.assertRaises(ValueError):
                road.compare(self.h,g)
        self.g["packets"].append(self.g["packets"][-1])
        with self.assertRaises(ValueError):
            road.compare(self.h,self.g)

    def test_bends(self):
        for update in (dict(leg=6),dict(pos=point(0,30)),dict(pathError=3.2),dict(steer=0),dict(wheel=2)):
            h=dock(True)
            next(r for r in h["rows"] if r["tick"]==3).update(update)
            with self.assertRaises(ValueError):
                road.compare(h,self.g)
        self.g["packets"][3]["keyAxis"]=0
        with self.assertRaises(ValueError):
            road.compare(self.h,self.g)


if __name__=="__main__":
    unittest.main()
