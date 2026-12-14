"""Verify and summarize a -csdev -cs-forest-edge-check capture. Python 3.9+.

Run python -B Tools/Ecosystem/forest_edge.py PATH_TO_TIMESTAMPED_DIRECTORY
or pass --self-test. A complete capture is not a safe-route verdict.
"""
import argparse
import csv
import math
from collections import defaultdict
from pathlib import Path

LANES = dict(south=(0,-32,0,-1), north=(0,170,0,1), west=(-150,69,-1,0),
             east=(150,69,1,0), westDry=(-150,38,-1,0), eastDry=(150,38,1,0),
             bridgeWest=(0,70,0,1), bridgeEast=(65,70,0,1), river=(43,70,1,0),
             camp=(0,-18,0,-1))
HEADER = "lane query index x y z dx dz range campXZ event distance hitY normalY layer layerName trigger rigidbody collider path".split()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def near(a, b):
    return math.isfinite(a) and math.isfinite(b) and abs(a-b) < .0001


def verify(rows):
    groups = defaultdict(list)
    for row in rows:
        require(list(row) == HEADER and None not in row.values(), "Bad CSV fields")
        key = row["lane"], row["query"], int(row["index"])
        groups[key].append(row)
    require(len(groups) == 59*len(LANES), "Missing or extra probe groups")
    result = {}
    for lane, (x,z,dx,dz) in LANES.items():
        for query in ("down","capsule","box"):
            down = query == "down"
            for i in range(57 if down else 1):
                key = lane, query, i
                data = groups.get(key, [])
                require(data and data[-1]["event"] == "free", f"Incomplete {key}")
                offset = i/4-7
                px, pz = x + dx*offset, z + dz*offset
                y = 24 if down else result[lane,"down",0][1] + .10
                limit = 64 if down else 14
                expected = px,y,pz,0 if down else dx,0 if down else dz,limit
                free, support, obstruction = limit, -math.inf, "clear"
                for j, r in enumerate(data):
                    require(all(near(float(r[k]),v) for k,v in zip(HEADER[3:9],expected)), f"Pose {key}")
                    require(r["campXZ"] == str(abs(px)<=18 and -18<=pz<=12), f"Base {key}")
                    d = float(r["distance"])
                    require(0 <= d <= limit, f"Distance {key}")
                    if j == len(data)-1:
                        require(near(free,d), f"Clearance {key}")
                        continue
                    require(r["event"] == "hit" or (not down and r["event"] == "overlap" and d == 0),
                            f"Unexpected event {key}")
                    require(r["path"] and r["collider"] and 0 <= int(r["layer"]) < 32 and
                            all(r[k] in ("True","False") for k in ("trigger","rigidbody")), f"Collider {key}")
                    if down:
                        require(near(24-d,float(r["hitY"])) and abs(float(r["normalY"])) <= 1.001,
                                f"Ray {key}")
                    if r["trigger"] == "True":
                        continue
                    if d < free or obstruction == "clear":
                        free, obstruction = d, r["event"]+" "+r["path"]+" L"+r["layer"]
                    if down and r["rigidbody"] == "False" and float(r["normalY"]) > 0:
                        support = max(support,float(r["hitY"]))
                result[key] = free, support, obstruction
    return result


def report(result):
    for lane in LANES:
        print(lane)
        last = None
        for i in range(57):
            _, height, first = result[lane,"down",i]
            status = "static" if math.isfinite(height) else "no static support"
            if (status,first) != last or i in (28,56):
                print(f"  offset {i/4-7:+.2f}m {status} Y={height if math.isfinite(height) else '-'} first={first}")
            last = status,first
        for shape in ("capsule","box"):
            free,_,first = result[lane,shape,0]
            print(f"  horizontal {shape} {free:.3f}m {first}")


def self_test():
    rows = []
    for lane,(x,z,dx,dz) in LANES.items():
        for shape in ("down","capsule","box"):
            down = shape == "down"
            for i in range(57 if down else 1):
                px,pz = x+dx*(i/4-7),z+dz*(i/4-7)
                base = [lane,shape,i,px,24 if down else .1,pz,0 if down else dx,0 if down else dz,
                        64 if down else 14,abs(px)<=18 and -18<=pz<=12]
                def add(*event):
                    rows.append(dict(zip(HEADER,map(str,base+list(event)))))
                if down and i <= 28:
                    add("hit",24,0,1,0,"Default",False,False,"MeshCollider","floor")
                if not down:
                    add("overlap",0,"","",0,"Default",shape=="box",False,"BoxCollider","post")
                add("free",(24 if i<=28 else 64) if down else (14 if shape=="box" else 0),*([""]*8))
    out = verify(rows)
    require(out["south","box",0][0] == 14 and out["south","capsule",0][0] == 0 and
            not math.isfinite(out["south","down",29][1]), "Overlap, trigger or edge handling")
    for bad in (rows[:-1], rows+[rows[-1]], [*rows[:-1],dict(rows[-1],distance="1")],
                [dict(rows[0],distance="nan"),*rows[1:]]):
        try:
            verify(bad)
        except ValueError:
            continue
        raise AssertionError("Accepted invalid capture")
    print("PASS synthetic only: 590 probes, edge, overlap, trigger and four invalid captures")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("folder",nargs="?",type=Path)
    parser.add_argument("--self-test",action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
    elif args.folder:
        folder = args.folder
        require((folder/"result.txt").read_text().startswith("PASS "), "Capture incomplete")
        context = (folder/"context.txt").read_text()
        require(context.startswith("offline=true slots=closed players=0 "), "Isolation")
        with (folder/"probes.csv").open(encoding="utf-8-sig",newline="") as stream:
            verified = verify(csv.DictReader(stream))
        print(context)
        report(verified)
    else:
        parser.error("Provide a capture directory or --self-test")
