"""Compare two isolated Rex listener recordings. No playback, recording or writes."""
import math
from pathlib import Path
import sys
import wave

from verify_dino_mix import compare, dot, identify, require, stereo


def swap(ears):
    return ears[::-1]


def mono(ears):
    centre = [(a+b)/2 for a,b in zip(*ears)]
    return centre, centre


def geometry(rows, poses, side):
    require(len(poses)==len(rows)==3 and side in (-1,1), "Expected one pose per contact")
    result = []
    for n,(row,pose) in enumerate(zip(rows,poses),1):
        require(len(pose)==15 and int(pose[0])==n and int(pose[1])==side, "Wrong pose sequence or side")
        v = list(map(float,pose[2:]))
        require(all(map(math.isfinite,v)), "Nonfinite pose")
        eye,source,fwd,right = v[:3],v[3:6],v[6:9],v[9:12]
        require(abs(math.hypot(*right)-1)<.0001 and abs(math.hypot(*fwd)-1)<.0001
                and abs(dot(right,fwd))<.0001, "Invalid listener basis")
        minimum = math.cos(math.radians(5))
        require(-side*fwd[0]>=minimum and side*right[2]>=minimum, "Incorrect listener heading")
        distance = math.dist(eye,source)
        require(distance>0 and abs(distance-float(row[5]))<.001 and abs(source[2]-float(row[4]))<.001,
                "Pose and contact disagree")
        projection = dot([a-b for a,b in zip(source,eye)],right)/distance
        require(abs(projection-v[-1])<.0001 and side*projection>=.9, "Wrong signed lateral projection")
        require(abs(eye[0]+109)<.2 and abs(eye[2]-94)<.2 and abs(source[0]+109)<.5,
                "Outside staged corridor")
        result.append((eye,source,distance,projection,right))
    return result


def advantage(left,right,side):
    require(side in (-1,1) and all(math.isfinite(e) and e>=0 for e in (left,right))
            and max(left,right)>0, "Silent or invalid energy pair")
    wanted,other = (left,right) if side==-1 else (right,left)
    # Clip only the reported ratio to +/-120 dB. Never amplify the raw values.
    floor = max(left,right)*1e-12
    return 10*math.log10(max(wanted,floor)/max(other,floor))


def measure(ears,rate,rows,transform=None):
    energies = {}
    _,hits = identify(transform(ears) if transform else ears,rate,
                      reference_channels=transform,energies=energies)
    compare(hits,rows,rate)
    return [energies[event[0]] for event in hits]


def check_side(ears,rate,rows,poses,side):
    require(rate in (24000,44100,48000) and all(len(x)==8*rate for x in ears), "Expected eight seconds")
    require(len(rows)==3 and all(len(r)==7 for r in rows), "Expected three Rex rows")
    points = geometry(rows,poses,side)
    energies = measure(ears,rate,rows)
    for row,point,energy in zip(rows,points,energies):
        _,_,distance,projection,right = point
        (l,sl),(r,sr) = energy
        db = advantage(sl,sr,side)
        print(f"side={side:+d} {row[1]} distance={distance:.3f}m right={right} projection={projection:+.4f} "
              f"mix L/R={l:.7g}/{r:.7g} step L/R={sl:.7g}/{sr:.7g} expected advantage={db:+.2f} dB")
        require(db>=3, "Insufficient correct-side contact energy")
    # Keep identity and canopy lock intact. A failed fit is not a passing negative.
    for control in (swap,mono):
        values = measure(ears,rate,rows,control)
        margins = [advantage(a[1],b[1],side) for a,b in values]
        require(all(d<=-3 if control==swap else abs(d)<.001 for d in margins),
                "Direction control failed: "+control.__name__)
        print("PASS rejected",control.__name__,[round(d,3) for d in margins])
    return points


def matched(left,right):
    for a,b in zip(left,right):
        require(math.dist(a[0],b[0])<=.2 and math.dist(a[1],b[1])<=.5 and abs(a[2]-b[2])<=.5,
                "Corresponding listener positions or Rex routes differ")


def read(folder,name):
    return [line.split("\t") for line in (folder/name).read_text(encoding="utf-8-sig").splitlines()]


def verify(left,right):
    sides = []
    for folder,side in ((left,-1),(right,1)):
        ears,rate = stereo(folder/"listener.wav")
        rows = read(folder,"steps.tsv")
        poses = read(folder,"poses.tsv")
        sides.append((rate,[row[1] for row in rows if len(row)==7],check_side(ears,rate,rows,poses,side)))
    require(sides[0][:2]==sides[1][:2],"Different output rates or contact takes")
    matched(sides[0][2],sides[1][2])
    print("PASS matched Rex route, six lateral contacts and both stereo controls")


if __name__=="__main__":
    if len(sys.argv)!=3:
        sys.exit("Usage: python -B verify_rex_direction.py <left-run> <right-run>")
    try:
        verify(Path(sys.argv[1]),Path(sys.argv[2]))
    except (OSError,ValueError,EOFError,wave.Error) as error:
        sys.exit(f"FAIL {error}")
