"""Read-only Unity YAML mesh inspection for current six generated dinosaur skins.
Run from the repository root. No Unity imports or asset writes.
"""
import re,struct,math,collections
from pathlib import Path

def decode(path):
 """Return vertex arrays, bind count and triangle list, indexed like the Unity asset."""
 s=Path(path).read_text()
 n=int(re.search('m_VertexCount: ([0-9]+)',s).group(1))
 ch=[tuple(map(int,row)) for row in re.findall(r'- stream: (\d+)\s+offset: (\d+)\s+format: (\d+)\s+dimension: (\d+)',s)]
 data=bytes.fromhex(re.search(r'_typelessdata: (\w+)',s).group(1))
 strides=collections.defaultdict(int)
 for a,b,c,d in ch:
  if d:strides[a]=max(strides[a],b+{0:4,10:4,2:1,1:2}[c]*d)
 def read(i):
  a,b,c,d=ch[i];start=sum((v*n+15)//16*16 for j,v in strides.items() if j<a)+b
  return [struct.unpack_from('<'+str(d)+{0:'f',10:'I'}[c],data,start+t*strides[a]) for t in range(n)]
 p,uv,w,bi=map(read,[0,4,12,13])
 bind=len(re.findall(r'  - e00:',s))
 invalid=sum(abs(sum(t)-1)>1e-4 or any(k>=bind for k,f in zip(ind,t) if f>0) for t,ind in zip(w,bi))
 raw=bytes.fromhex(re.search(r'm_IndexBuffer: (\w+)',s).group(1))
 tri=list(struct.iter_unpack('<3I' if 'm_IndexFormat: 1' in s else '<3H',raw))
 return dict(positions=p, uv=uv, weights=w, indices=bi, triangles=tri, bind_count=bind, invalid=invalid, channels=ch)

if __name__ == "__main__":
 for path in Path("Assets/Art/CreatureVisuals").rglob("*.asset"):
  if 'm_BindPose:' not in path.read_text(): continue
  mesh=decode(path)
  print(path.name, len(mesh['positions']),len(mesh['triangles']),mesh['invalid'])
