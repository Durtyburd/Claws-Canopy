"""Synthetic pickup evidence only. No Unity or player process."""
import unittest
from road_drive_pair_pickup import pickup_check


def pt(x):
    return dict(x=x,y=0,z=0)


def peer(role):
    host=role=="host"
    rows=[]
    for i,k in enumerate("hold hook neutral walk neutral reel reel neutral secure walk neutral".split()):
        r=dict(kind=k,player=5,component=1,generation=0,frame=i,time=i,scaled=i,yaw=0,pitch=0,
               use=k=="hold",brake=False,range=0,winch=0,target=0,revision=str(1 if i<2 else 2 if i<=8 else 4))
        if k=="hook":
            r.update(target=80,hit="skin",limb="foot" if host else "hip",range=2,eye=pt(0),point=pt(2))
        if k=="secure":
            r.update(winch=9,range=3)
        rows.append(r)
    samples=[]
    for i,phase in enumerate(("staging","hook","operate","reel","secure","approach")):
        s=dict(frame=i,time=i,real=i,tick=0,phase=phase,range=8 if i<2 else 4,reach=2,
               revision=str(1 if i==0 else 2 if i<=3 else 4),hooked=1<=i<=3,cable=1<=i<=3,secured=i>3,
               startError=0,endError=0,speed=0,clearance=1,age=.05,refresh=.05,
               mount=pt(5 if i<3 else 3),feet=pt(2),center=pt(0),gap=5 if i<3 else 3,
               status="Ready to secure",reels=2 if i>=3 else 0,neutrals=int(i>=3),held=False,active=False)
        if host and i==2:
            samples.append(dict(s,tick=1))
        if host and i==3:
            samples.append(dict(s,tick=2,held=True,active=True,neutrals=0))
            samples.append(dict(s,tick=3,refresh=.52))
        samples.append(s)
    pick=dict(body=80,initialRevision="1",phase="cab",staged=True,placements=int(host),walked=True,
              secured=True,approached=True,pinned=True,released=True,pressed=True,neutral=True,held=.46,
              uses=1,reels=2,secures=1,neutrals=1,reelKey="R",secureKey="T",cross=2 if host else 0,
              samples=samples,wire=rows)
    return dict(role=role,pickup=True,guest=5,body=80,truck=9,generation=0,revision="4",pick=pick,
                packets=[dict(component=1)],bindings="E|W|Space|A|D|G")


class TestPickup(unittest.TestCase):
    def test_same_body_different_limbs(self):
        result=pickup_check(peer("host"),peer("guest"))
        self.assertEqual(result["crossTick"],2)
        self.assertNotEqual(result["guestHit"],result["hostHit"])

    def reject(self,change):
        h,g=peer("host"),peer("guest")
        change(h["pick"],g["pick"])
        with self.assertRaises(ValueError):
            pickup_check(h,g)

    def test_mapped_controls(self):
        for bad in [dict(held=.2),dict(pinned=False),dict(neutral=False),dict(reelKey="G"),dict(placements=1)]:
            self.reject(lambda h,g:g.update(bad))
        self.reject(lambda h,g:g["wire"].append(g["wire"][1]))

    def test_wire(self):
        for i,bad in [(1,dict(target=81)),(1,dict(range=5)),(3,dict(kind="neutral")),
                      (5,dict(generation=1)),(6,dict(yaw=7)),(7,dict(kind="reel")),
                      (8,dict(revision="1")),(8,dict(range=3.6)),(9,dict(kind="neutral"))]:
            self.reject(lambda h,g:h["wire"][i].update(bad))

    def test_physics(self):
        for i,bad in [(2,dict(gap=3,mount=pt(3))),(2,dict(clearance=0)),(4,dict(held=False)),
                      (4,dict(active=False)),(4,dict(age=.4)),(5,dict(neutrals=0))]:
            self.reject(lambda h,g:h["samples"][i].update(bad))

    def test_replication(self):
        for i,bad in [(1,dict(cable=False)),(1,dict(endError=.002)),(2,dict(range=5)),
                      (3,dict(status="busy")),(4,dict(revision="3")),(5,dict(secured=False))]:
            self.reject(lambda h,g:g["samples"][i].update(bad))


if __name__=="__main__":
    unittest.main()
