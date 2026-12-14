// Offline only. Ground and StandingRoom query geometry for the actual ForestHabitat methods.
namespace ClawCanopy.Prototype
{
    public static class Maroon
    {
        static CharacterController motor=new(){radius=.11f,height=.43246284f,skinWidth=.015f,transform=new Transform()};
        static List<Face> faces;
        static List<(float x,float z,float r,float lo,float hi)> trunks;
        static bool obstruction,missing;
        static Vector3 origin;
        record Face(Vector3 a,Vector3 u,Vector3 v,Vector3 n)
        {
            internal bool Inside(Vector3 p)
            {
                var q=p-a;
                float det=u.x*v.z-u.z*v.x;
                float s=(q.x*v.z-q.z*v.x)/det,t=(u.x*q.z-u.z*q.x)/det;
                return s>=-1e-6f && t>=-1e-6f && s+t<=1.000001f;
            }
            static float Edge(Vector3 q,Vector3 d)
            {
                float t=Mathf.Clamp01(Vector3.Dot(q,d)/d.sqrMagnitude);
                return (q-d*t).sqrMagnitude;
            }
            internal float Gap(Vector3 center)
            {
                Vector3 q=center-a;
                float dist=Vector3.Dot(q,n);
                if(Inside(center-n*dist)) return dist*dist;
                return Mathf.Min(Edge(q,u),Mathf.Min(Edge(q,v),Edge(q-u,v-u)));
            }
        }
        static Face At(Vector3 p)
        {
            foreach(var f in faces) if(f.Inside(p)) return f;
            throw new Exception($"Unsupported test coordinate {p.x} {p.z}");
        }
        static Vector3 Support(Vector3 p)
        {
            var f=At(p);
            return new Vector3(p.x,f.a.y-((p.x-f.a.x)*f.n.x+(p.z-f.a.z)*f.n.z)/f.n.y,p.z);
        }
        static float Margin(Vector3 low,Vector3 high,float r)
        {
            // The upright axis starts above this continuous heightfield. Any
            // contact higher up requires crossing the bottom sphere first.
            float minimum=float.PositiveInfinity;
            foreach(var f in faces) minimum=Mathf.Min(minimum,f.Gap(low));
            float gap=MathF.Sqrt(minimum)-r;
            foreach(var t in trunks)
            {
                float dy=Mathf.Max(0,Mathf.Max(t.lo-high.y,low.y-t.hi));
                float dx=low.x-t.x,dz=low.z-t.z;
                gap=Mathf.Min(gap,MathF.Sqrt(dx*dx+dy*dy+dz*dz)-t.r-r);
            }
            return gap;
        }
        public static bool Block(Vector3 low,Vector3 high,float r) =>
            (obstruction && (low-origin).sqrMagnitude>.09f) || Margin(low,high,r)<=0;
        public static bool Missing(Vector3 p) => missing && (p.x-origin.x)*(p.x-origin.x)+(p.z-origin.z)*(p.z-origin.z)>.04f;
        static void Expect(bool ok,string why) { if(!ok) throw new Exception(why); }
        static bool Search(Vector3 p,float range,ref Vector3 d) =>
            ForestHabitat.TryDescent(p,motor,range,ref d,out _);
        static void Pose(string name,Vector3 start,List<Face> local,List<(float,float,float,float,float)> trees)
        {
            origin=start;
            faces=local; trunks=trees;
            Physics.groundPoint=Support;
            Physics.normalAt=p=>At(p).n;
            var n=At(start).n;
            var downhill=new Vector3(n.x,0,n.z).normalized;
            var ground=Support(start);
            float gap=Margin(ground+Vector3.up*.1558f,ground+Vector3.up*.33746284f,.11f);
            int walk=0,run=0;
            for(int angle=0;angle<360;angle++)
            {
                var dir=Quaternion.Euler(0,angle,0)*Vector3.forward;
                if(ForestHabitat.CanStep(start,start+dir*.82f,motor)) walk++;
                if(ForestHabitat.CanStep(start,start+dir*1.45f,motor)) run++;
            }
            Console.WriteLine($"{name} slope={MathF.Acos(n.y)*180/MathF.PI:F3} supportGap={start.y-ground.y:F5} clearance={gap:F5} ordinary={walk}/{run}");
            foreach(float range in new[]{.82f,1.64f,2.46f})
            {
                Vector3 chosen=Vector3.zero;
                Physics.rays=Physics.overlaps=0;
                bool ok=Search(start,range,ref chosen);
                long rays=Physics.rays, overlaps=Physics.overlaps;
                Expect(rays<=1+9*Mathf.CeilToInt(range/.05f) && overlaps<=rays,"unbounded search");
                int passes=0,extra=0;
                var legal=new List<int>();
                foreach(int angle in new[]{0,32,-32,64,-64,90,-90,77,-77,16,-16,48,-48})
                {
                    Vector3 d=Quaternion.Euler(0,angle,0)*downhill;
                    if(!Search(start,range,ref d)) continue;
                    if(Math.Abs(angle)==16 || Math.Abs(angle)==48) extra++;
                    else legal.Add(angle);
                }
                Expect(ok==(legal.Count!=0),"production heading mismatch");
                for(int angle=0;angle<360;angle++)
                {
                    Vector3 d=Quaternion.Euler(0,angle,0)*downhill;
                    if(Search(start,range,ref d)) passes++;
                }
                var p=start;
                int steps=0;
                float remaining=range;
                Physics.rays=Physics.overlaps=0;
                while(ok && At(p).n.y<.788f)
                {
                    Expect(Search(p,remaining,ref chosen),"lost route during revalidation "+name);
                    p=Support(p+chosen*.05f)+Vector3.up*.015f;
                    remaining-=.05f;
                    steps++;
                }
                Console.WriteLine($"  {range:F2} nine=[{string.Join(",",legal)}] extra={extra} all={passes} queries={rays}/{overlaps} idealSteps={steps} repeat={Physics.rays}/{Physics.overlaps}");
                if(name.StartsWith("control") && range==.82f) Expect(ok,"lost positive "+name);
                if(name.StartsWith("origin")) Expect(!ok && passes==0,"origin bypass");
                if(name.StartsWith("shelf"))
                {
                    if(range==.82f) Expect(!ok && passes==0,"short escape changed");
                    else
                    {
                        Expect(ok && legal[0]==(range==1.64f?32:0),"shelf heading");
                        // A supplied heading still runs the origin and complete
                        // corridor gates. Compare a bounded second probe.
                        var diagonal=Quaternion.Euler(0,32,0)*downhill;
                        Physics.rays=Physics.overlaps=0;
                        Expect(Search(start,range,ref diagonal),"lost diagonal");
                        Console.WriteLine($"  {range:F2} single+32={Physics.rays}/{Physics.overlaps}");
                        var d=chosen;
                        var next=Support(start+d*.05f)+Vector3.up*.015f;
                        obstruction=true;
                        Expect(!Search(next,range-.05f,ref d),"new obstacle after movement");
                        obstruction=false;
                        missing=true;
                        Expect(!Search(next,range-.05f,ref d),"support lost after movement");
                        missing=false;
                        Physics.normalAt=q=>Vector3.up;
                        Expect(!Search(start,range,ref d),"flat origin accepted");
                        Physics.normalAt=q=>At(q).n;
                        foreach(float drop in new[]{.085f,.2f,3f})
                        {
                            Physics.groundPoint=q=>Support(q)-Vector3.up*(q.z>start.z+.01f?drop:0);
                            Expect(!Search(start,range,ref d),"drop accepted "+drop);
                        }
                        Physics.groundPoint=Support;
                        // A uniform vertical translation tests water in isolation.
                        // Shift the mesh too, preserving the same capsule margin.
                        var shift=Vector3.down*(ground.y+.60f);
                        faces=local.ConvertAll(f=>new Face(f.a+shift,f.u,f.v,f.n));
                        Expect(!Search(start+shift,range,ref d),"water crossing");
                        faces=local;
                        Console.WriteLine($"  {range:F2} landed=({p.x:F4},{p.y:F4},{p.z:F4})");
                    }
                }
                if(name=="control24" && ok)
                {
                    var d=chosen;
                    obstruction=true;
                    Expect(!Search(start,range,ref d),"blocked corridor");
                    obstruction=false;
                    missing=true;
                    Expect(!Search(start,range,ref d),"missing support");
                    missing=false;
                }
            }
        }
        public static void Run()
        {
            // CASES
        }
    }
}
