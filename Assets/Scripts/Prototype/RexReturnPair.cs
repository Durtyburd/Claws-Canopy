#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Snapshot only. Never feed diagnostic validity back into haul outcomes.
    internal static class RexReturnPair
    {
        internal static bool BindEnabled => Environment.GetCommandLineArgs().Count(a=>a=="-cs-rex-bind")==1;
        static readonly int[] Witnesses={2819,2984,934,935,1028,1927};

        internal static void Death(string folder,PrototypeCarcass cargo,ConfigurableJoint[] joints,
            SkinnedMeshRenderer skin)
        {
            if (!BindEnabled) return;
            BindRecord(folder,"death",0,cargo,joints,skin,null);
            try { FullRest(folder,cargo,skin); }
            catch (Exception e) { Debug.LogWarning("Rex full rest unavailable "+e.GetType().Name); }
        }

        // The fallen renderer has replaced its live bones. Resolve original donor names
        // from the TRexTarget prefab order, never substituting a copied Skin transform.
        static void FullRest(string folder,PrototypeCarcass cargo,SkinnedMeshRenderer skin)
        {
            var mesh=skin.sharedMesh;
            var rest=mesh.vertices;
            Check(rest.Length==4322,"Unexpected full rest mesh");
            var names=("Root_M Tail0_M Tail1_M Tail2_M Tail3_M Tail4_M Tail5_M Tail6_M "+
                "Rump_R Hip_R Knee_R Ankle_R Toes_R ToesEnd_R Spine1_M Spine2_M Chest_M "+
                "Shoulder_R Elbow_R Wrist_R Neck0_M Neck1_M Neck2_M Neck3_M Neck4_M Neck5_M "+
                "Head_M Eye_R EyeEnd_R Jaw_M JawEnd_M HeadEnd_M Eye_L EyeEnd_L Shoulder_L "+
                "Elbow_L Wrist_L Rump_L Hip_L Knee_L Ankle_L Toes_L ToesEnd_L joint1 joint2 joint3 joint4 joint5").Split(' ');
            var transforms=cargo.GetComponentsInChildren<Transform>(true);
            using (var bytes=new MemoryStream())
            using (var w=new BinaryWriter(bytes))
            {
                void Matrix(Matrix4x4 m)
                {
                    for (int i=0;i<16;i++) w.Write(m[i]);
                }
                w.Write(Encoding.ASCII.GetBytes("RFR1"));
                w.Write(cargo.netId);
                w.Write(mesh.GetInstanceID());
                w.Write(Time.frameCount);
                w.Write(rest.Length);
                Matrix(skin.transform.localToWorldMatrix);
                foreach (var v in rest) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
                w.Write(names.Length);
                foreach (var name in names)
                {
                    var matches=transforms.Where(t=>t.name==name).ToArray();
                    w.Write(name);
                    w.Write(matches.Length);
                    if (matches.Length==1) Matrix(matches[0].localToWorldMatrix);
                }
                w.Flush();
                Check(bytes.Length<60000,"Unexpected rest size");
                using (var hash=System.Security.Cryptography.SHA256.Create())
                    w.Write(hash.ComputeHash(bytes.ToArray()));
                w.Flush();
                File.WriteAllBytes(Path.Combine(folder,"death.rest.bin"),bytes.ToArray());
            }
        }

        // The sole death observation is after TakeDamage returns, before the first settle yield.
        // Inverse binds recover original pivots. Site zero uses measured COM, never root position.
        static void BindRecord(string folder,string label,int tick,PrototypeCarcass cargo,
            ConfigurableJoint[] joints,SkinnedMeshRenderer skin,Vector3[] baked)
        {
            try
            {
                string text;
                try
                {
                    text=BindSummary(cargo,joints,skin,baked);
                    Check(Encoding.UTF8.GetByteCount(text)<64000,"Bind summary too large");
                }
                catch (Exception e)
                {
                    string reason=Name(e.Message);
                    text="INVALID "+reason.Substring(0,Math.Min(256,reason.Length));
                }
                File.WriteAllText(Path.Combine(folder,label+".bind.txt"),
                    F($"RB01 label={label} tick={tick} net={cargo.netId} frame={Time.frameCount} fixed={Time.fixedTime:R}\n")+text);
            }
            catch (Exception e) { Debug.LogWarning("Rex bind unavailable "+e.GetType().Name); }
        }

        static string BindSummary(PrototypeCarcass cargo,ConfigurableJoint[] joints,
            SkinnedMeshRenderer skin,Vector3[] baked)
        {
            var mesh=skin.sharedMesh;
            var rest=mesh.vertices;
            var bind=mesh.bindposes;
            var weights=mesh.boneWeights;
            var copies=skin.bones;
            var world=skin.transform.localToWorldMatrix;
            bool death=baked==null;
            Check(rest.Length==4322 && weights.Length==rest.Length && bind.Length==15 &&
                copies.Length==15 && copies[0]==cargo.transform && joints.Length==14 &&
                (death || baked.Length==rest.Length),"Unexpected bind roster");
            var sources=new Rigidbody[15];
            var src=new Matrix4x4[15];
            var vis=new Matrix4x4[15];
            var sb=new StringBuilder();
            sb.AppendLine(F($"mesh={mesh.GetInstanceID()} vertices={rest.Length} length={cargo.BodyLengthMetres:R} com={V(cargo.Body.worldCenterOfMass)}"));
            for (int i=0;i<15;i++)
            {
                var r=copies[i];
                var s=i==0 ? cargo.transform : joints.Single(j=>r.name=="Skin "+j.name).transform;
                sources[i]=s.GetComponent<Rigidbody>();
                Check(sources[i]!=null,"Missing body");
                src[i]=s.localToWorldMatrix*bind[i];
                vis[i]=r.localToWorldMatrix*bind[i];
                var site=i==0 ? cargo.Body.worldCenterOfMass : r.position;
                sb.Append(F($"slot={i} name={Name(s.name)} source={V(s.position)} copy={V(r.position)} site={V(site)}"));
                if (death)
                {
                    var pivot=world.MultiplyPoint3x4(bind[i].inverse.MultiplyPoint3x4(Vector3.zero));
                    sb.Append(F($" inversePivot={V(pivot)}"));
                }
                sb.AppendLine();
            }
            Check(sources.Distinct().Count()==15,"Duplicate site");
            if (death)
            {
                var active=cargo.GetComponentsInChildren<Collider>().Where(h=>h.enabled && !h.isTrigger &&
                    h.attachedRigidbody && !(h is CharacterController)).ToArray();
                Check(active.Length==15 && sources.All(b=>active.Count(h=>h.attachedRigidbody==b)==1),"Death hull roster");
                foreach (var h in active)
                {
                    var shape=new Shape(h);
                    sb.AppendLine(F($"shape={Array.IndexOf(sources,h.attachedRigidbody)} name={Name(h.name)} A={V(shape.A)} B={V(shape.B)} radius={shape.Radius:R}"));
                }
            }
            foreach (int i in Witnesses)
            {
                var w=weights[i];
                Vector3 v=rest[i];
                var reference=world.MultiplyPoint3x4(death ? v : baked[i]);
                var source=Apply(src,v,w);
                var copy=Apply(vis,v,w);
                Check(Vector3.Distance(copy,reference)<=.0001f,"Witness reconstruction");
                sb.AppendLine(F($"vertex={i} rest={V(v)} reference={V(reference)} source={V(source)} copy={V(copy)} weights={w.boneIndex0}:{w.weight0:R},{w.boneIndex1}:{w.weight1:R},{w.boneIndex2}:{w.weight2:R},{w.boneIndex3}:{w.weight3:R}"));
                for (int k=0;k<15;k++)
                {
                    var a=src[k].MultiplyPoint3x4(v);
                    var b=vis[k].MultiplyPoint3x4(v);
                    sb.AppendLine(F($"via={k} source={V(a)} copy={V(b)}"));
                }
            }
            return "VALID\n"+sb;
        }

        static string F(FormattableString value) => FormattableString.Invariant(value);
        static string V(Vector3 p) => F($"({p.x:R},{p.y:R},{p.z:R})");
        static string Name(string s) => s.Replace('\n',' ').Replace('\r',' ').Replace(' ','_');

        static void Check(bool ok,string reason)
        {
            if (!ok) throw new InvalidDataException(reason);
        }

        internal static void Write(string folder,string label,int tick,PrototypeCarcass cargo,
            ConfigurableJoint[] joints,Collider[] hulls,SkinnedMeshRenderer skin,Vector3[] vertices,int strideWorst)
        {
            if (BindEnabled && (label=="pickup" || label=="pad"))
                BindRecord(folder,label,tick,cargo,joints,skin,vertices);
            try
            {
                string text;
                try
                {
                    text=Measure(cargo,joints,hulls,skin,vertices,strideWorst);
                    Check(Encoding.UTF8.GetByteCount(text)<64000,"Summary too large");
                }
                catch (Exception e)
                {
                    string reason=Name(e.Message);
                    text="INVALID "+reason.Substring(0,Math.Min(256,reason.Length));
                }
                File.WriteAllText(Path.Combine(folder,label+".pair.txt"),
                    F($"RP01 label={label} tick={tick} net={cargo.netId}\n")+text);
            }
            catch (Exception e) { Debug.LogWarning("Rex pair unavailable "+e.GetType().Name); }
        }

        static Vector3 Apply(Matrix4x4[] m,Vector3 v,BoneWeight w) =>
            m[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0+
            m[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1+
            m[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2+
            m[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3;

        // Same static surface rule and vertical range as ReturnHaulCheck.Floor.
        static string Support(Vector3 p)
        {
            RaycastHit best=default;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x,5,p.z),Vector3.down,10,~0,
                QueryTriggerInteraction.Ignore))
                if (!hit.rigidbody && hit.normal.y>.5f && !hit.collider.GetComponentInParent<PrototypePlayer>()
                    && (!best.collider || hit.point.y>best.point.y)) best=hit;
            if (!best.collider) return "support=none";
            return F($"support={Name(best.collider.name)} id={best.collider.GetInstanceID()} point={V(best.point)} normal={V(best.normal)} clearance={p.y-best.point.y:R}");
        }

        sealed class Shape
        {
            internal readonly Collider Hull;
            internal readonly Vector3 A,B;
            internal readonly float Radius;

            internal Shape(Collider h)
            {
                Hull=h;
                var t=h.transform;
                var scale=t.lossyScale;
                for (int i=0;i<3;i++) scale[i]=Mathf.Abs(scale[i]);
                Vector3 center,half=Vector3.zero;
                if (h is CapsuleCollider c)
                {
                    center=t.TransformPoint(c.center);
                    int axis=c.direction;
                    Radius=c.radius*Mathf.Max(scale[(axis+1)%3],scale[(axis+2)%3]);
                    half[axis]=Mathf.Max(0,c.height*scale[axis]*.5f-Radius);
                    half=t.TransformDirection(half);
                }
                else if (h is SphereCollider s)
                {
                    center=t.TransformPoint(s.center);
                    Radius=s.radius*Mathf.Max(scale.x,Mathf.Max(scale.y,scale.z));
                }
                else throw new InvalidDataException("Unexpected hull "+h.GetType().Name);
                A=center-half;
                B=center+half;
            }

            internal float Signed(Vector3 p)
            {
                var d=B-A;
                float t=d.sqrMagnitude>0 ? Mathf.Clamp01(Vector3.Dot(p-A,d)/d.sqrMagnitude) : 0;
                return (p-A-d*t).magnitude-Radius;
            }
        }

        static string Measure(PrototypeCarcass cargo,ConfigurableJoint[] joints,Collider[] hulls,
            SkinnedMeshRenderer skin,Vector3[] vertices,int strideWorst)
        {
            var output=new StringBuilder();
            var mesh=skin.sharedMesh;
            var render=skin.bones;
            var rest=mesh.vertices;
            var weights=mesh.boneWeights;
            var bind=mesh.bindposes;
            int n=render.Length;
            Check(n==15 && joints.Length==14 && render[0]==cargo.transform && bind.Length==n &&
                vertices.Length==rest.Length && weights.Length==rest.Length && rest.Length>0,"Binding mismatch");
            var physical=new Matrix4x4[n];
            var visible=new Matrix4x4[n];
            var bodies=new Rigidbody[n];
            for (int i=0;i<n;i++)
            {
                var r=render[i];
                var s=i==0 ? cargo.transform : joints.Single(j=>r.name=="Skin "+j.name).transform;
                var b=bodies[i]=s.GetComponent<Rigidbody>();
                Check(b && hulls.Any(h=>h.attachedRigidbody==b),"Missing body or shape");
                physical[i]=s.localToWorldMatrix*bind[i];
                visible[i]=r.localToWorldMatrix*bind[i];
                output.AppendLine(F($"bone={i} name={Name(s.name)} rb={V(b.position)} source={V(s.position)} copy={V(r.position)} bodyGap={Vector3.Distance(b.position,s.position):R} bodyDeg={Quaternion.Angle(b.rotation,s.rotation):R} copyGap={Vector3.Distance(s.position,r.position):R} copyDeg={Quaternion.Angle(s.rotation,r.rotation):R}"));
            }
            var active=cargo.GetComponentsInChildren<Collider>().Where(h=>h.enabled && !h.isTrigger &&
                h.attachedRigidbody && !(h is CharacterController)).ToArray();
            Check(bodies.Distinct().Count()==n && active.Length==hulls.Length &&
                active.All(h=>hulls.Contains(h) && bodies.Contains(h.attachedRigidbody)),"Hull roster changed");
            var shapes=active.Select(h=>new Shape(h)).ToArray();
            for (int i=0;i<shapes.Length;i++)
            {
                var h=shapes[i];
                var low=(h.A.y<=h.B.y ? h.A : h.B)-Vector3.up*h.Radius;
                output.AppendLine(F($"hull={i} name={Name(h.Hull.name)} bone={Array.IndexOf(bodies,h.Hull.attachedRigidbody)} A={V(h.A)} B={V(h.B)} radius={h.Radius:R} boundsMinY={h.Hull.bounds.min.y:R} bottom={V(low)} {Support(low)}"));
            }
            int src=0,baked=0;
            float error=0;
            var world=skin.transform.localToWorldMatrix;
            var source=new Vector3[rest.Length];
            var points=new Vector3[rest.Length];
            for (int i=0;i<rest.Length;i++)
            {
                points[i]=world.MultiplyPoint3x4(vertices[i]);
                source[i]=Apply(physical,rest[i],weights[i]);
                float gap=Vector3.Distance(points[i],Apply(visible,rest[i],weights[i]));
                Check(gap>=0 && source[i].sqrMagnitude<float.PositiveInfinity,"Nonfinite point");
                error=Mathf.Max(error,gap);
                if (source[i].y<source[src].y) src=i;
                if (points[i].y<points[baked].y) baked=i;
            }
            output.AppendLine(F($"vertices={rest.Length} maxBakeError={error:R} sourceMin={src} bakedMin={baked} strideWorst={strideWorst}"));
            foreach (int i in new[]{src,baked,strideWorst}.Where(i=>i>=0).Distinct())
            {
                var w=weights[i];
                output.AppendLine(F($"vertex={i} weights={w.boneIndex0}:{w.weight0:R},{w.boneIndex1}:{w.weight1:R},{w.boneIndex2}:{w.weight2:R},{w.boneIndex3}:{w.weight3:R} bakedMinusSource={V(points[i]-source[i])}"));
                void Describe(string kind,Vector3 p)
                {
                    var nearest=shapes.OrderBy(h=>h.Signed(p)).First();
                    float distance=float.PositiveInfinity;
                    int id=-1;
                    for (int k=0;k<shapes.Length;k++)
                    {
                        float d=Vector3.Distance(p,shapes[k].Hull.ClosestPoint(p));
                        if (d<distance) { distance=d; id=k; }
                    }
                    output.AppendLine(F($"{kind}={V(p)} signedHull={Array.IndexOf(shapes,nearest)} signed={nearest.Signed(p):R} liveHull={id} outside={distance:R} {Support(p)}"));
                }
                Describe("source",source[i]);
                Describe("baked",points[i]);
            }
            return (error<=.0001f ? "VALID\n" : "INVALID bake reconstruction\n")+output;
        }
    }
}
#endif
