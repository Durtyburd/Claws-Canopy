"""Synthetic closed evidence only. No players started."""
import copy
import json
from pathlib import Path
import tempfile
import unittest
import uuid

import delivery_pair_contention as race


class Contention(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.token = uuid.uuid4().hex
        self.root = Path(folder.name)/("delivery-contention-"+self.token)
        self.root.mkdir()
        for name in ["go","listening","run.txt"]+[r+"."+s for r in race.ROLES for s in race.BARRIERS]:
            (self.root/name).write_text(self.token)

    def evidence(self, winner="a", frames=0, dt=0):
        ids = dict(host=3,a=4,b=5)
        loser = "b" if winner=="a" else "a"
        receipt = "b"*32
        cmds = {}
        for i,key in enumerate((winner,loser)):
            cmds[key] = dict(player=ids[key], component=1, owner=22+i, generation=0, frame=200+i*frames,
                             time=10.+dt*i, previousStamp=10.*i, fresh=True, reliable=True, range=2.3,
                             eye=dict(x=4.4 if key=="a" else 6.2,y=1.8,z=-6),direction=dict(x=0,y=0,z=1))
        peers = {}
        for i,key in enumerate(race.ROLES):
            host = key=="host"
            attempts = list(cmds.values()) if host else [dict(copy.deepcopy(cmds[key]),owner=0,previousStamp=0)]
            rows = []
            peers[key] = dict(**ids, local=ids[key], winner=ids[winner], token=self.token, role=key, day=1,
                receipt=receipt, body=20, cash=100, credit=0, value=90, percent=25, offer="Raptor|South",
                selectedAlive=True, suspended=host, restored=host, destroys=1, recipients=3 if host else 1,
                pid=2000+i, phase="clean", endpoint="127.0.0.1:"+str(17985 if host else 53000+i),
                scope="crew-save-"+uuid.uuid4().hex, error="", complete=True, slotless=True, cleaned=True,
                attempts=attempts, states=rows)
            (self.root/(key+".id")).write_text(self.token+"|"+str(ids[key]))
            (self.root/(key+".log")).write_text("closed")
            for phase,frame,t in (("before",190,9.),("firstEntry",200,10.),("secondEntry",200+frames,10.+dt),
                                  ("both",210,10.5),("clear",300,14.2)):
                if not host and phase.endswith("Entry"):
                    continue
                paid = phase in ("secondEntry","both","clear")
                row = dict(phase=phase, frame=frame, timeline=t, hostNotice="", listeners=1, living=True,
                           outside=True, paid=paid, absent=paid, stamp=10 if paid else 0,
                           cash=212 if paid else 100, credit=112 if paid else 0,
                           receipts=[receipt] if paid and host else [])
                for who in (winner,loser):
                    visible = phase=="both" or (phase=="secondEntry" and who==winner)
                    row[who+"Notice"] = (race.ACCEPT if who==winner else race.BUSY) if visible else ""
                    row[who+"Expiry"] = cmds[who]["time"]+4 if host and visible else 0
                rows.append(row)
        return peers

    def close(self, peers):
        for role,p in peers.items():
            (self.root/(role+".json")).write_text(json.dumps(p))
        report = dict(run=self.token,mode="contention",files=race.hashes(self.root),
                      pids={k:v["pid"] for k,v in peers.items()}, exit=dict.fromkeys(peers,0))
        (self.root/"report.json").write_text(json.dumps(report))
        return race.verify(self.root)

    def test_native_failure_even_with_zero_exit(self):
        for marker in ("Overflow in memory allocator.", "Crash!!!"):
            peers = self.evidence("b")
            (self.root/"b.log").write_text("startup\n"+marker+"\nclosed")
            with self.assertRaisesRegex(ValueError, "unclean b"):
                self.close(peers)

    def test_early_exit_without_report(self):
        folder = self.root/"early"
        folder.mkdir()
        self.assertEqual(race.process_summary(folder,"b",88,1),"b pid=88 exit=1 last=none")
        (folder/"b.clearConsumed").write_text(self.token)
        log = folder/"b.log"
        log.write_text("D3D12 upload buffer warning\nUnityEngine.Debug:Log (object)\n")
        self.assertEqual(race.process_summary(folder,"b",88,1),"b pid=88 exit=1 last=clearConsumed")
        with log.open("a") as f:
            f.write("[Unity] A crash has been intercepted by the crash handler.\nCrash!!!")
        self.assertIn("log line 3 [Unity] A crash",race.process_summary(folder,"b",88,1))

    def test_orders(self):
        for winner in ("a","b"):
            same,summary = self.close(self.evidence(winner))
            self.assertTrue(same)
            self.assertIn("time, "+winner+" player",summary)
            self.assertIn("+$112",summary)

    def test_split(self):
        for frames,dt in ((1,.01),(1,0),(0,.01)):
            same,msg = self.close(self.evidence(frames=frames,dt=dt))
            self.assertFalse(same)
            self.assertIn("INCONCLUSIVE",msg)

    def test_invalid_even_when_split(self):
        for frames in (0,1):
            for role,section,index,field,value in (
                ("host","attempts",1,"owner",22), ("host","attempts",1,"player",4),
                ("host","attempts",1,"previousStamp",0), ("a","attempts",0,"generation",1),
                ("a","attempts",0,"component",3), ("b","attempts",0,"direction",dict(x=1,y=0,z=0)),
                ("host","attempts",0,"fresh",False), ("host","attempts",1,"range",4.1),
                ("host","states",2,"absent",False), ("host","states",2,"receipts",[]),
                ("host","states",2,"aNotice",""), ("host","states",2,"bNotice",race.BUSY),
                ("host","states",3,"bExpiry",14.5), ("a","states",1,"bNotice",race.ACCEPT),
                ("b","states",2,"aNotice",race.ACCEPT), ("host","states",4,"cash",324),
                ("host","states",4,"receipts",["b"*32]*2), ("a","states",1,"credit",224),
                ("b","states",1,"stamp",10.001), ("host","states",3,"hostNotice",race.BUSY)):
                with self.subTest(frames=frames,field=field,role=role):
                    peers = self.evidence(frames=frames,dt=.01*frames)
                    peers[role][section][index][field] = value
                    with self.assertRaises(ValueError):
                        self.close(peers)

    def test_integrity(self):
        for field,value in (("destroys",0),("recipients",2),("attempts",[]),("cleaned",False),
                            ("slotless",False),("endpoint","0.0.0.0:17985")):
            peers = self.evidence()
            peers["host"][field] = value
            with self.assertRaises(ValueError):
                self.close(peers)
        peers = self.evidence()
        peers["a"]["attempts"] *= 2
        with self.assertRaises(ValueError):
            self.close(peers)
        self.close(self.evidence())
        (self.root/"b.done").write_text("foreign")
        with self.assertRaises(ValueError):
            race.verify(self.root)
        with self.assertRaisesRegex(ValueError,"stale barrier"):
            self.close(self.evidence())

    def test_all_clear_acknowledgements_required(self):
        for role in race.ROLES:
            marker = self.root/(role+".clearConsumed")
            marker.unlink()
            with self.assertRaisesRegex(ValueError,"missing or modified"):
                self.close(self.evidence())
            marker.write_text(self.token)


if __name__=="__main__":
    unittest.main()
