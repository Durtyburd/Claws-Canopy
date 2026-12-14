"""Saved starts plus synthetic on-foot bearings. Run with python -B night_opportunities.py."""
from SpawnReview.review import ROOT, ground, hatch, counts
import re,math,collections
s=(ROOT/"Assets/Scenes/LoggingForestBlockout.unity").read_text()
caps={b.split('\n')[0]:b for b in s.split('\n--- !u!136 &')[1:]}
trees=[]
for b in s.split('\n--- !u!1001 &')[1:]:
    b=b.split('\n--- !u!')[0]
    m=re.search('value: ((?:Approved playable redwood|Ridge redwood|Trail-frame redwood) .*)',b)
    if not m:continue
    p={k:float(v) for k,v in re.findall(r'propertyPath: m_Local(Position\..|Rotation\..|Scale\..)\n      value: (.*)',b)}
    cap=caps[re.search(r'addedObject: {fileID: (\d+)}',b)[1]]
    radius=float(re.search('m_Radius: (.*)',cap)[1])*p['Scale.x']
    bias=float(re.search('m_Center: {x: (.*?),',cap)[1])*p['Scale.x']
    x=p['Position.x']+bias*(1-2*p['Rotation.y']**2)
    z=p['Position.z']-bias*2*p['Rotation.y']*p['Rotation.w']
    cy=p["Position.y"]+float(re.search('m_Center: .*?y: (.*?),',cap)[1])*p["Scale.y"]
    half=float(re.search('m_Height: (.*)',cap)[1])*p["Scale.y"]/2
    trees.append((x,z,radius,cy-half+radius,cy+half-radius))
parts=s.split('\n--- !u!')[1:]
blocks={v.split('\n')[0].split('&')[1].split()[0]:v for v in parts if '&' in v.split('\n')[0]}
def read(b,key,default=''):
 m=re.search(r'^  '+key+r': (.+)$',b,re.M)
 return m[1] if m else default
def vec(b,key):
 return [float(n) for n in re.findall(r'[xyzw]: ([-0-9.e+]+)',read(b,key))]
def ref(b,key):
 m=re.search(r'fileID: (\-?\d+)',read(b,key))
 return m[1] if m else ''
trans={ref(b,'m_GameObject'):b for b in parts if b.startswith('4 &') and read(b,'m_LocalPosition')}

grass=[]
for b in parts:
    if 'b4c538e4250cb4946bf591619eb3ff8f' not in b:
        continue
    g=ref(b,'m_GameObject')
    t=trans[g]
    if read(blocks[g],'m_IsActive')!='1':
        continue
    assert vec(t,'m_LocalRotation')==[0,0,0,1]
    for i in re.findall(r'component: {fileID: (\d+)',blocks[g]):
        c=blocks[i]
        if 'BoxCollider:' not in c or read(c,'m_Enabled')!='1':
            continue
        pos,scale=vec(t,'m_LocalPosition'),vec(t,'m_LocalScale')
        center=[u+k*v for u,k,v in zip(pos,scale,vec(c,'m_Center'))]
        grass.append((*center,*(k*v/2 for k,v in zip(scale,vec(c,'m_Size')))))

def in_grass(x,y,z):
    return any(abs(x-a)<w+.3 and abs(z-c)<d+.3 and y<b+h and y+1.8>b-h
               for a,b,c,w,h,d in grass)

def clear(a,b,trunks):
    x,y,z=a
    dx,dy,dz=[q-p for p,q in zip(a,b)]
    length=math.hypot(dx,dz)
    for cx,cz,r,lo,hi in trunks:
        # Closest point on segment to the upright capsule axis, clamped to end caps.
        u=max(0,min(1,((cx-x)*dx+(cz-z)*dz)/(length*length)))
        if (x+u*dx-cx)**2+(z+u*dz-cz)**2>r*r:
            continue
        if not lo<=y+u*dy<=hi:
            cap=lo if y+u*dy<lo else hi
            u=max(0,min(1,((cx-x)*dx+(cz-z)*dz+(cap-y)*dy)/(length*length+dy*dy)))
        if (x+u*dx-cx)**2+(z+u*dz-cz)**2+max(0,lo-y-u*dy,y+u*dy-hi)**2<=r*r:
            return False
    n=math.ceil(length/.5)
    for i in range(1,n):
        u=i/n
        if ground(x+dx*u,z+dz*u)[0]>=y+dy*u:
            return False
    return True

def transmission(a,b):
    # Midpoint quadrature of ForestFog's squared parabolic density.
    depth=0
    for cx,cy,cz,r in [(-109,2.2,107,15),(97,2.53,7,14),(-91,2.47,9,15)]:
        if abs(a[0]-cx)>r+26 or abs(a[2]-cz)>r+26:
            continue
        for i in range(96):
            x,y,z=(p+(q-p)*(i+.5)/96 for p,q in zip(a,b))
            depth+=max(0,1-((x-cx)**2+(z-cz)**2)/r**2-((y-cy)/6.5)**2)**2
    return math.exp(-.26*math.dist(a,b)*depth/96)

def audit():
    starts=collections.defaultdict(list)
    for path in sorted((ROOT/'Builds').glob('*/GaitChecks/*/states.txt')):
        rows=re.findall(r'^spawn (\w+) \(([-.\d]+), ([-.\d]+), ([-.\d]+)\)',path.read_text(),re.M)
        if rows:
            print(path.parent.name,len(rows))
        for kind,x,y,z in rows:
            starts[kind].append((float(x),float(y),float(z)))
    print(len(trees),"tree capsules",len(grass),"active grass boxes")
    for name in counts:
        poses=starts[name]
        if not poses:
            continue
        gaps=[hatch((x,z)) for x,y,z in poses]
        print(name,len(poses),"nearest lane",round(min(gaps),2),"within 33",sum(d<=33 for d in gaps))
        for distance in (8,15,25):
            eligible=heard=blocked=fogged=covered=0
            mismatch=[0,0]
            visible=[0,0,0]
            for x,y,z in poses:
                nearby=[t for t in trees if math.hypot(t[0]-x,t[1]-z)<=distance+t[2]+.3]
                eye=(x,y+1.2,z)
                for i in range(8):
                    angle=math.pi*i/4
                    px,pz=x+distance*math.sin(angle),z+distance*math.cos(angle)
                    if abs(px)>150 or not (-32<=pz<=62 or 78<=pz<=170) or (pz-70)*(z-70)<0:
                        continue
                    py,up=ground(px,pz)
                    if up<.9 or any(math.hypot(px-u,pz-v)<r+.3 for u,v,r,*_ in nearby):
                        continue
                    py+=.08
                    eligible+=1
                    in_box=in_grass(px,py,pz)
                    covered+=in_box
                    heard+=math.dist((x,y,z),(px,py,pz))<=12
                    rays=[(px,py+h,pz) for h in (1.65,.9075)]
                    open_rays=[b for b in rays if clear(eye,b,nearby)]
                    if name in ("Iguanodon","Compsognathus"):
                        other=(x,y+(4.064 if name=="Iguanodon" else .43246284),z)
                        alternate=any(clear(other,b,nearby) for b in rays)
                        if alternate!=bool(open_rays):
                            mismatch[int(alternate)]+=1
                    if not open_rays:
                        blocked+=1
                        continue
                    lengths=[math.dist(eye,b) for b in open_rays if transmission(eye,b)>.35]
                    if not lengths:
                        fogged+=1
                        continue
                    for j,limit in enumerate((11.44,18.04,33)):
                        visible[j]+=min(lengths)<=limit*(.6 if in_box else 1)
            print(distance,"sites",eligible,"grass",covered,"solid",blocked,"fog",fogged,
                  "off/red/white",*visible,"sprint radius",heard,"solid ray current-only/proxy-only",mismatch if name in ("Iguanodon","Compsognathus") else "-")

if __name__=='__main__':
    audit()
