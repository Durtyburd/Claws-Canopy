"""Read only. Compare BV01 color controls within independently projected BDF1 geometry."""
import json
import math
import struct
import sys
from pathlib import Path

from PIL import Image, ImageChops
from read_fit import read, transform, truck, require
from screen import cross, dot, sub

W,H=960,540


def depth(triangles,project):
    # Pixel-center two-sided depth, linear interpolation of reciprocal clip W.
    hits={}
    for face in triangles:
        (x,y,w),(u,v,b),(s,t,c)=map(project,face)
        den=(u-x)*(t-y)-(s-x)*(v-y)
        if abs(den)<1e-9:
            continue
        start=max(0,math.ceil(min(x,u,s)-.5))
        end=min(W-1,math.floor(max(x,u,s)-.5))
        for j in range(max(0,math.ceil(min(y,v,t)-.5)),min(H-1,math.floor(max(y,v,t)-.5))+1):
            dy=j+.5-y
            for i in range(start,end+1):
                dx=i+.5-x
                f=(dx*(t-y)-dy*(s-x))/den
                g=((u-x)*dy-(v-y)*dx)/den
                if f>=0 and g>=0 and f+g<=1:
                    k=j*W+i
                    z=(1-f-g)*w+f*b+g*c
                    if z>hits.get(k,0):
                        hits[k]=z
    return hits


def delta(folder,a,b):
    def load(s):
        with Image.open(folder/("secured"+s+".png")) as image:
            require(image.size==(W,H) and image.format=="PNG","image")
            return image.convert("RGB")
    r,g,b=ImageChops.difference(load(a),load(b)).split()
    return ImageChops.lighter(r,ImageChops.lighter(g,b)).tobytes()


def geometry(folder,pre,s,project):
    require(math.dist(project(s.com)[:2],(W/2,H/2))<.1,"COM focus")
    truck.check_scene()
    skin=depth((tuple(s.points[i] for i in face) for face in pre.faces),project)
    shell=depth(truck.triangles(),project)
    visible={k for k,d in skin.items() if d>shell.get(k,0)}
    require(skin and shell,"empty projection")
    print(folder.name,"projected cargo",len(skin),"geometric front",len(visible),"shell nearer",len(skin)-len(visible))
    return skin,visible


def run(folder,legacy=False):
    pre=read(folder/"presecure.bdf",0)
    s=read(folder/"secured.bdf",1)
    report=json.loads((folder/"result.json").read_bytes())
    photo,=[p for p in report["photos"] if p["label"]=="secured"]
    if legacy:
        require(pre.key==s.key and pre.tick+25==s.tick==photo["tick"],"legacy identity")
        print("Nominal level camera geometry only, no color controls")
        def unit(a):
            return tuple(i/math.hypot(*a) for i in a)
        forward=unit((-6,-3.5,2))
        right=unit(cross((0,1,0),forward))
        up=cross(forward,right)
        def nominal(p):
            r=sub(p,s.com)
            z=math.hypot(6,3.5,2)+dot(r,forward)
            k=270/math.tan(math.radians(27.5))/z
            return 480+dot(r,right)*k,270-dot(r,up)*k,1/z
        geometry(folder,pre,s,nominal)
        return
    raw=(folder/"secured.view").read_bytes()
    magic,tick,frame,net,mesh,vehicle,load,*values=struct.unpack("<4siiIiii51f",raw)
    require(magic==b"BV01" and tick==s.tick==pre.tick+25==photo["tick"] and s.key==pre.key
            and net==report["netId"]==s.key[0] and mesh==s.key[1] and frame>0
            and vehicle in (0,1) and load in (0,1) and all(map(math.isfinite,values)),"BV01 identity")
    view,proj,world,com=values[:16],values[16:32],values[32:48],values[48:]
    require(tuple(world)==s.world and math.dist(transform(world,s.com),com)<.0001,"camera pose")
    def project(p):
        q=transform(view,transform(world,p))
        x,y,z=transform(proj,q)
        w=sum(a*b for a,b in zip(proj[3::4],(*q,1)))
        require(w>0 and -w<z<w,"clipped geometry")
        return (1+x/w)*W/2,(1-y/w)*H/2,1/w
    skin,visible=geometry(folder,pre,s,project)
    print(folder.name,"tick/frame",tick,frame,"shadow modes",vehicle,load)
    print("projected cargo",len(skin),"geometric front",len(visible),"shell nearer",len(skin)-len(visible))
    on=delta(folder,"","-cargo-off")
    off=delta(folder,"-shell-off","-both-off")
    for threshold in (1,4,12):
        a={k for k in skin if on[k]>=threshold}
        b={k for k in skin if off[k]>=threshold}
        require(b,"no cargo signal with shell hidden")
        print("threshold",threshold,"shell on/off",len(a),len(b),
              "both",len(a&b),"lost",len(b-a),"on-only",len(a-b),
              "lost behind shell",len((b-a)-visible),"on in front",len(a&visible),
              "off outside silhouette",sum(d>=threshold for d in off)-len(b),
              "on outside silhouette",sum(d>=threshold for d in on)-len(a))


if __name__=="__main__":
    run(Path(sys.argv[1]),"--legacy" in sys.argv[2:])
