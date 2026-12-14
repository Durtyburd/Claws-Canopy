"""Synthetic evidence for the continuation only. No players or save files."""
import unittest
import road_drive_pair as road
from road_drive_pair_test import point
from road_drive_pair_dock_test import dock


def sample(host):
    p=dock(host)
    p.update(delivery=True,value=90,destroys=1,recipients=2 if host else 1,clearExit=point(22,7))
    packets=p["after"]=[]
    def cmd(kind,t,use=False):
        hit="OrbitalButton" if kind in ("launch","retry") else "truck"
        packets.append(dict(kind=kind,frame=round(t*100),time=t,scaled=t,player=p["guest"],component=2,
            generation=0,axis=0,keyAxis=0,brake=kind=="brake",use=use,pitch=6,yaw=0,hit=hit,
            eye=point(5,-6),range=2,direction=point(0,1),point=point(5,-4)))
    def press(kind,t):
        field="brake" if kind=="leave" else "neutral"
        cmd(field,t-.05)
        cmd(field,t,True)
        cmd(kind,t)
    press("reenter",4)
    cmd("forward",5)
    cmd("forward",5.05)
    press("leave",10)
    cmd("walk",11)
    press("launch",20)
    press("retry",25)
    rows=p["finish"]=[]
    def add(label,t,n,x=21,feet=None,tick=0,speed=0,gas=0):
        paid=n>=5
        rows.append(dict(phase=label,time=t,real=t,frame=round(t*100),tick=tick,actions=n,
            receipts=[p["receipt"]] if host and paid else [],stamp=20 if paid else 0,
            expiry=(29 if n==6 else 24) if host and paid else 0,
            cash=190 if paid else 100,credit=90 if paid else 0,absent=paid,loose=not paid,root=point(11,0),
            hostNotice="",notice={"success":road.SUCCESS,"empty":road.EMPTY}.get(label,""),
            driven=n==3,brake=not gas,gas=gas,ground=True,speed=speed,inputAge=.02,support=n==4,
            truck=point(x,3.5),yaw=90,clear=x==21,offPad=True,feet=feet or point(22,7)))
    add("before-reenter",4,2,12)
    add("recab",4.1,3,12)
    if host:
        add("depart",5,3,13,tick=50,speed=2,gas=1)
        for i in range(15):
            add("depart",9+i*.02,3,tick=51+i)
    add("parked",9.9,3)
    add("before-leave",10,3)
    if host:
        for i in range(10):
            add("landing2",10.1+i*.02,4,tick=66+i)
    add("landed",10.5,4)
    for i,(x,z) in enumerate(((4,7),(4,-6),(5.3,-6))):
        add(f"walk{i}End",14+i,4,feet=point(x,z))
    add("before-launch",20,4,feet=point(5.3,-6))
    if not host:
        add("launch replication",20.01,5)
        rows[-1].update(credit=0,cash=100,absent=False,stamp=0)
    for label,t,n in (("success",20.1,5),("expired",24.2,5),("before-retry",25,5),
                      ("empty",25.1,6),("settled",29.1,6)):
        add(label,t,n,feet=point(5.3,-6))
    return p


class Delivery(unittest.TestCase):
    def setUp(self):
        self.h,self.g=sample(True),sample(False)

    def test_guest_delay(self):
        self.assertEqual(road.delivery_check(self.h,self.g)["guest"]["credit"],90)

    def test_dispatch(self):
        for kind,change in (("launch",dict(hit="rail")),("reenter",dict(range=5)),
                            ("retry",dict(time=24)),("leave",dict(generation=1))):
            h=sample(True)
            next(p for p in h["after"] if p["kind"]==kind).update(change)
            with self.assertRaises(ValueError):
                road.delivery_check(h,self.g)
        self.g["after"].pop()
        with self.assertRaises(ValueError):
            road.delivery_check(self.h,self.g)

    def test_accounting(self):
        for host,phase,change in ((True,"success",dict(receipts=[self.h["receipt"]]*2)),
                (True,"settled",dict(stamp=25)),(False,"empty",dict(credit=180,cash=280)),
                (False,"success",dict(absent=False)),(True,"before-launch",dict(loose=False)),
                (True,"expired",dict(time=24.01)),(False,"empty",dict(notice=road.SUCCESS)),
                (False,"before-retry",dict(notice=road.SUCCESS)),(True,"success",dict(expiry=23))):
            p=sample(host)
            next(r for r in p["finish"] if r["phase"]==phase).update(change)
            with self.assertRaises(ValueError):
                road.delivery_check(p,self.g) if host else road.delivery_check(self.h,p)
        for bad in (dict(destroys=0),dict(recipients=1),dict(value=112)):
            with self.assertRaises(ValueError):
                road.delivery_check(dict(self.h,**bad),self.g)

    def test_route(self):
        for phase,change in (("parked",dict(clear=False)),("landed",dict(driven=True)),
                ("walk0End",dict(feet=point(5,7))),("landing2",dict(support=False)),
                ("depart",dict(inputAge=.31)),("before-launch",dict(feet=point(11,0)))):
            h=sample(True)
            next(r for r in h["finish"] if r["phase"]==phase).update(change)
            with self.assertRaises(ValueError):
                road.delivery_check(h,self.g)


if __name__=="__main__":
    unittest.main()
