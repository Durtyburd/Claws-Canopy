"""Synthetic offline evidence only. Never starts the game."""
import copy
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch
import uuid
from PIL import Image

import delivery_pair as d


class DeliveryEvidence(unittest.TestCase):
    def setUp(self):
        temp=tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.token=uuid.uuid4().hex
        self.root=Path(temp.name)/("delivery-pair-"+self.token)
        self.root.mkdir()
        for marker in ["run.txt","listening",*(r+"."+s for r in d.ROLES for s in d.BARRIERS)]:
            (self.root/marker).write_text(self.token)
        for i,shot in enumerate(d.SHOTS):
            im=Image.new("RGB",(32,32))
            im.putpixel((i,i),(255,255,255))
            im.save(self.root/("guest."+shot+".png"))
        self.make("contract")

    def make(self,arm):
        bonus=arm=="contract"
        payout=112 if bonus else 90
        self.peers={}
        for role in d.ROLES:
            host=role=="host"
            (self.root/(role+".log")).write_text("synthetic")
            pad=dict(x=11,y=.16,z=0)
            p=dict(role=role,token=self.token,arm=arm,noticeFormat=d.NOTICE_FORMAT,scope="crew-save-"+uuid.uuid4().hex,
                   endpoint="127.0.0.1:"+("17985" if host else "53266"),pid=11 if host else 12,
                   slotless=True,cleaned=True,setup=True,complete=True,error="",accounting=True,
                   livingAtSelection=True,suspended=host,restored=host,species="Raptor",offer="Raptor|Area",
                   receipt="a"*32,loose=pad,pad=pad,host=3,guest=4,body=20,binding="" if host else "E",
                   day=1,cycle=1,cash=100,credit=0,value=90,percent=25,payout=payout,
                   duplicateTested=host,duplicateAccepted=False,picks=int(host and bonus),commands=3 if host else 0,
                   presses=0 if host else 3,dispatch=[10,15,20] if host else [],ranges=[2.3]*3 if host else [],
                   rows=[],captures=[] if host else list(d.SHOTS),renderError="")
            for i,t in enumerate([9,10.1,14.3,15.1,19.2,20.1,20.5]):
                p["rows"].append(dict(phase=d.PHASES[i],timeline=t,realtime=t+2,frame=i+1,
                    stamp=10 if i else 0,expires=[0,14,14,19,19,24,24][i] if host else 0,
                    attempts=d.ATTEMPTS[i],notice=d.NOTICES[i],hostNotice="",listeners=1,
                    alive=True,offPad=True,night=True,feet=dict(x=5.3,y=.2,z=-6),aim=2.3,
                    selected=0 if bonus else -1,paid=bonus and i>0,absent=i>0,
                    cash=100+(payout if i else 0),credit=payout if i else 0,
                    receipts=[p["receipt"]] if host and i else []))
            self.peers[role]=p
        self.seal()

    def seal(self):
        for role,p in self.peers.items():
            (self.root/(role+".json")).write_text(json.dumps(p))
        m=dict(run=self.token,arm=self.peers["host"]["arm"],exit=dict(host=0,guest=0),
               pids=dict(host=11,guest=12),files=d.hashes(self.root))
        if getattr(self,"held",False):
            m["heldDrag"]=True
        (self.root/"report.json").write_text(json.dumps(m))

    def test_both_routes(self):
        self.assertIn("+$112",d.verify(self.root,"contract"))
        self.make("base")
        self.assertIn("+$90",d.verify(self.root,"base"))
        with self.assertRaises(ValueError):
            d.verify(self.root,"contract")

    def test_held_drag(self):
        self.make("base")
        def verify():
            return d.verify(self.root,"base",held_drag=True)
        with self.assertRaisesRegex(ValueError,"manifest"):
            verify()
        self.held=True
        self.seal()
        with self.assertRaisesRegex(ValueError,"mode mismatch"):
            verify()
        host,guest=self.peers["host"],self.peers["guest"]
        for p in (host,guest):
            p["heldDrag"]=True
            for i,row in enumerate(p["rows"]):
                row.update(frame=10*(i+1),drag=i==1 or (p is guest and i==0))
        host.update(dragPacket=3,combinedPacket=6,actionPacket=7,neutralPacket=9,retryPacket=20)
        guest.update(dragBinding="V",keyboardRemoved=True,dragDownFrame=8,useDownFrame=15,
                     useUpFrame=16,dragUpFrame=22)
        self.seal()
        self.assertIn("held Drag V + Use E",verify())
        for params in ({},{"held_drag":True,"legacy":True}):
            with self.assertRaises(ValueError):
                d.verify(self.root,"base",**params)
        with self.assertRaises(ValueError):
            d.verify(self.root,held_drag=True)
        for obj,key,value in (
            (guest,"heldDrag",False),(guest,"dragBinding","E"),(guest,"keyboardRemoved",False),
            (guest,"dragDownFrame",10),(guest,"useDownFrame",9),(guest,"useUpFrame",15),
            (guest,"dragUpFrame",19),(guest,"dragUpFrame",31),(host,"dragPacket",0),
            (host,"combinedPacket",None),(host,"combinedPacket",5),(host,"neutralPacket",7),
            (host,"retryPacket",8),(guest["rows"][0],"drag",False),(host["rows"][1],"drag",False),
            (guest["rows"][1],"drag",False),(guest["rows"][2],"drag",True),
            (host["rows"][3],"drag",True),(guest,"presses",4),(host,"commands",2)):
            with self.subTest(key=key,value=value):
                old=obj[key]
                obj[key]=value
                self.seal()
                with self.assertRaises(ValueError):
                    verify()
                obj[key]=old

    def test_notice_versions(self):
        for arm in ("contract","base"):
            self.make(arm)
            self.assertIn("singular notice",d.verify(self.root,arm))
            with self.assertRaisesRegex(ValueError,"historical evidence"):
                d.verify(self.root,arm,legacy=True)
            for p in self.peers.values():
                p["rows"][1]["notice"]="Launched 1 specimens"
            self.seal()
            with self.assertRaisesRegex(ValueError,"notice"):
                d.verify(self.root,arm)
            del self.peers["host"]["noticeFormat"]
            self.seal()
            for legacy in (False,True):
                with self.assertRaises(ValueError):
                    d.verify(self.root,arm,legacy=legacy)
            del self.peers["guest"]["noticeFormat"]
            self.seal()
            with self.assertRaisesRegex(ValueError,"--legacy"):
                d.verify(self.root,arm)
            self.assertIn("LEGACY replay",d.verify(self.root,arm,legacy=True))
            self.peers["host"]["rows"][1]["receipts"]=[]
            self.seal()
            with self.assertRaisesRegex(ValueError,"receipt history"):
                d.verify(self.root,arm,legacy=True)

    def test_exact_notice_on_both_peers(self):
        for legacy in (False,True):
            expected="Launched 1 specimens" if legacy else "Launched 1 specimen"
            for p in self.peers.values():
                p["rows"][1]["notice"]=expected
            d.account(self.peers,legacy)
            for role in d.ROLES:
                row=self.peers[role]["rows"][1]
                for wrong in ("", "Launched 2 specimens", "Launched 1 specimen.", expected+" ",
                              expected.lower(), "Launched 1 specimen" if legacy else "Launched 1 specimens"):
                    with self.subTest(legacy=legacy,role=role,wrong=wrong):
                        row["notice"]=wrong
                        with self.assertRaisesRegex(ValueError,"notice"):
                            d.account(self.peers,legacy)
                        row["notice"]=expected

    def test_expiry_rounding(self):
        cmd = 14.0224339994331
        self.assertLess((cmd+4)-4,cmd)
        for peer in self.peers.values():
            for row in peer["rows"]:
                row["timeline"] += cmd-10
                if row["stamp"]:
                    row["stamp"] = cmd
        host = self.peers["host"]
        host["dispatch"] = [cmd,cmd+5,cmd+10]
        for i,dispatch in zip((1,3,5),host["dispatch"]):
            for row in host["rows"][i:i+2]:
                row["expires"] = dispatch+4
        self.seal()
        self.assertIn("+$112",d.verify(self.root,"contract"))
        host["rows"][1]["expires"] -= .000001
        self.seal()
        with self.assertRaisesRegex(ValueError,"notice expiry"):
            d.verify(self.root,"contract")

    def test_tampering(self):
        for role,i,change in [
            ("host",None,dict(endpoint="0.0.0.0:17985")),("guest",None,dict(scope=self.peers["host"]["scope"])),
            ("host",None,dict(livingAtSelection=False)),("host",None,dict(restored=False)),
            ("host",None,dict(picks=0)),("guest",None,dict(presses=2)),("host",None,dict(commands=4)),
            ("host",None,dict(dispatch=[10,12,20])),("host",None,dict(ranges=[5,2,2])),
            ("guest",None,dict(receipt="b"*32)),("host",None,dict(duplicateAccepted=True)),
            ("guest",0,dict(credit=90)),("host",1,dict(receipts=["a"*32]*2)),("guest",1,dict(credit=90)),
            ("guest",1,dict(paid=False)),("guest",1,dict(absent=False)),("host",1,dict(hostNotice=d.ACCEPTED)),
            ("guest",1,dict(aim=4.1)),("host",2,dict(receipts=[])),("guest",2,dict(notice=d.ACCEPTED)),
            ("guest",3,dict(stamp=15)),("guest",3,dict(listeners=2)),("guest",4,dict(notice=d.EMPTY)),
            ("host",5,dict(expires=19)),("guest",5,dict(credit=224)),("host",6,dict(cash=324)),
            ("guest",6,dict(alive=False)),("guest",6,dict(feet=dict(x=11,y=.3,z=0)))]:
            with self.subTest(role=role,i=i,change=change):
                p=self.peers[role]
                saved=copy.deepcopy(p)
                (p if i is None else p["rows"][i]).update(change)
                self.seal()
                with self.assertRaises(ValueError):
                    d.verify(self.root)
                self.peers[role]=saved

    def test_wrong_bonus_on_both(self):
        for p in self.peers.values():
            p["payout"]=113
            for r in p["rows"][1:]:
                r.update(cash=213,credit=113)
        self.seal()
        with self.assertRaisesRegex(ValueError,"bonus"):
            d.verify(self.root)

    def test_render_distinct(self):
        shot=self.root/"guest.success.png"
        Image.new("RGB",(32,32)).save(shot)
        self.seal()
        with self.assertRaisesRegex(ValueError,"accounting PASS.*blank"):
            d.verify(self.root)
        shot.unlink()
        self.seal()
        with self.assertRaisesRegex(ValueError,"accounting PASS.*capture FAIL"):
            d.verify(self.root)

    def test_stale_and_teardown(self):
        marker=self.root/"guest.success"
        marker.write_text("old")
        self.seal()
        with self.assertRaisesRegex(ValueError,"stale"):
            d.verify(self.root)
        marker.write_text(self.token)
        (self.root/"guest.log").write_text("NullReferenceException: shutdown")
        self.seal()
        with self.assertRaisesRegex(ValueError,"unclean"):
            d.verify(self.root)

    def test_old_build(self):
        (self.root/"ClawCanopyPrototype.exe").touch()
        managed=self.root/"ClawCanopyPrototype_Data/Managed"
        managed.mkdir(parents=True)
        (managed/"Assembly-CSharp.dll").write_bytes(b"old")
        with patch.object(d.sys,"platform","win32"), patch.object(d.subprocess,"Popen") as popen:
            with self.assertRaisesRegex(ValueError,"missing delivery"):
                d.launch(self.root,"base")
            (managed/"Assembly-CSharp.dll").write_bytes("-cs-delivery-pair".encode("utf-16le"))
            with self.assertRaisesRegex(ValueError,"singular notice"):
                d.launch(self.root,"contract")
            (managed/"Assembly-CSharp.dll").write_bytes(("-cs-delivery-pair "+d.NOTICE_FORMAT).encode("utf-16le"))
            with self.assertRaisesRegex(ValueError,"missing held Drag"):
                d.launch(self.root,"base",held_drag=True)
            with self.assertRaisesRegex(ValueError,"requires base"):
                d.launch(self.root,"contract",held_drag=True)
            popen.assert_not_called()


if __name__=="__main__":
    unittest.main()
