"""Synthetic disconnect evidence. Does not start players."""
import unittest
from road_drive_pair_disconnect import disconnect_check
from road_drive_pair_pickup_test import peer,pt


def pair():
    h,g=peer("host"),peer("guest")
    for p in (h,g):
        p.update(host=3,owner=7,parts=14,day=1,cash=100,credit=0,receipt="b"*32,
                 packets=[],finish=[],destroys=0,bindings="E|W|Space")
        x=p["pick"]
        samples=x["samples"]
        x.update(wire=x["wire"][:7],samples=[r for r in samples if not r["tick"] and r["frame"]<3],
                 neutral=False,neutrals=0,cross=0,secures=0,secured=False,phase="departure",pressed=True)
    g["loss"]=dict(held=True,offline=True,ticks=[],wire=[])
    x=h["pick"]
    x["phase"]="unloaded"
    x["samples"].append(dict(x["samples"][-1],tick=1,gap=4.9,mount=pt(4.9),speed=.3,
                             reels=2,active=True,held=True))
    wire=[]
    for k,t in zip(("neutral","reel","reel","neutral","secure","unload"),(1,1.61,1.67,1.76,2.32,2.5)):
        wire.append(dict(kind=k,time=t,frame=int(t*100),range=3,revision="4" if k=="unload" else "2",
                         winch=9,player=3,generation=0,component=1,use=False,brake=False))
    rows=[]
    for i in range(90):
        t=1+i*.02
        last=1 if i<31 else min(1.74,t)
        rows.append(dict(index=i+1,at=t,last=last,frame=int(t*100),gap=max(3.2,4.9-i*.04),speed=1,bed=.001,
                         range=3,removed=i>=1,held=31<=i<38,active=t-last<.5,
                         reels=0 if i<31 else 1 if i<34 else 2,
                         target=80 if i<67 else 0,revision="2" if i<67 else "4" if i<76 else "5",
                         hooked=i<67,secured=67<=i<76,loose=i>=76))
    rows[37]["gap"]=3.4
    h["loss"]=dict(wire=wire,ticks=rows,signal=1,armGap=5,startGap=3.7,finishGap=3.4,alreadyInside=False,
                   closing=True,placements=1,generation=0,reels=2,neutrals=1,secures=1,releases=1,
                   emptyReceipts=0,keys="R|T|G",held=True,focused=True,neutral=True,secured=True,unloaded=True)
    return h,g


class TestDisconnect(unittest.TestCase):
    def reject(self,change):
        h,g=pair()
        change(h,g)
        with self.assertRaises(ValueError):
            disconnect_check(h,g)

    def test_outcomes(self):
        h,g=pair()
        self.assertEqual(disconnect_check(h,g)["result"],"survivor closed into range")
        h["loss"].update(alreadyInside=True,startGap=3.4,closing=False)
        self.assertEqual(disconnect_check(h,g)["result"],"already in range")

    def test_departure(self):
        self.reject(lambda h,g:g["loss"].update(offline=False))
        self.reject(lambda h,g:g["pick"]["wire"][-1].update(kind="neutral"))
        self.reject(lambda h,g:h["pick"]["samples"][-1].update(active=False))
        self.reject(lambda h,g:h["pick"]["wire"][1].update(target=81))
        self.reject(lambda h,g:h["loss"].update(focused=False))

    def test_transfer(self):
        for i,bad in [(1,dict(active=False)),(9,dict(target=0)),(11,dict(last=1.2)),
                      (16,dict(removed=False)),(28,dict(active=True)),(33,dict(revision="3")),
                      (74,dict(bed=.2)),(80,dict(index=83))]:
            self.reject(lambda h,g:h["loss"]["ticks"][i].update(bad))
        self.reject(lambda h,g:h["loss"].update(closing=False))
        self.reject(lambda h,g:h["loss"].update(alreadyInside=True))

    def test_actions_and_earnings(self):
        for i,bad in [(1,dict(player=5)),(2,dict(generation=1)),(3,dict(kind="reel")),
                      (4,dict(revision="1")),(5,dict(winch=3))]:
            self.reject(lambda h,g:h["loss"]["wire"][i].update(bad))
        self.reject(lambda h,g:h["loss"].update(emptyReceipts=1))
        self.reject(lambda h,g:h.update(receipt="c"*32))
        self.reject(lambda h,g:h.update(credit=90))
        self.reject(lambda h,g:h["loss"]["wire"].append(h["loss"]["wire"][-1]))


if __name__=="__main__":
    unittest.main()
