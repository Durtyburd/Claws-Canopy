"""Cross-check the two species with same-frame baked .foot vertices. Read only."""
import csv
import math
from pathlib import Path
import struct
import sys

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).resolve().parents[1]/"Art"/"FootTrial"))
from compare import load, pose, transform


def compare_skin(folder):
    with (folder/"eyes.csv").open(encoding="utf-8-sig", newline="") as file:
        rows=list(csv.DictReader(file))
    for species in ("Raptor","Compsognathus"):
        _,names,_,mesh=load(species)
        def affected(predicate):
            return [i for i,(weights,ids) in enumerate(zip(mesh["weights"],mesh["indices"]))
                    if any(w>0 and predicate(names[j]) for w,j in zip(weights,ids))]
        head=affected(lambda name:name=="Head_M")
        eyes=affected(lambda name:name in ("Eye_L","Eye_R"))
        print(species,"vertices with any Head_M weight",len(head),"Eye_L/R",len(eyes))
        for phase in ("Idle","Walk","Run"):
            path=folder/f"{species}-{phase}.foot"
            _,points,world=pose(path,names,len(mesh["positions"]))
            frame=struct.unpack_from("<i",path.read_bytes(),4)[0]
            pivots={r["path"].split("/")[-1].split("[")[0]:
                    tuple(float(r[k]) for k in ("x_m","y_m","z_m")) for r in rows
                    if r["species"]==species and r["phase"]==phase and int(r["frame"])==frame}
            # Each actor has unit root scale in the gait check prefabs.
            skull=[transform(world,points[i]) for i in set(head+eyes)]
            heights=[p[1] for p in skull]
            print(f"  head/eye weighted Y bounds {min(heights):.4f}..{max(heights):.4f}")
            for key in ("Head_M","Eye_L","Eye_R"):
                p=pivots[key]
                print(f"  {key} y={p[1]:.4f} nearest weighted vertex={min(math.dist(p,q) for q in skull):.4f} m")


if __name__=="__main__":
    compare_skin(Path(sys.argv[1]))
