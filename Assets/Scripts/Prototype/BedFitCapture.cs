#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;

namespace ClawCanopy.Prototype
{
    // Only called by the opt-in Raptor ReturnHaulCheck. No independent startup.
    internal static class BedFitCapture
    {
        static readonly string[] Labels={"presecure","secured","turn","camp","dock"};
        static string run;
        static Mesh source;
        static int[] topology;
        static uint identity;
        static int lastTick, lastIndex=-1;

        internal static void BeforeSecure(string folder,int tick,PrototypeTruck truck,
            PrototypeCarcass cargo,SkinnedMeshRenderer skin,Mesh mesh)
        {
            skin.BakeMesh(mesh,false);
            Write(folder,"presecure",tick,truck,cargo,skin,mesh.vertices);
        }

        static void Check(bool ok)
        {
            if (!ok) throw new InvalidDataException("BedFit snapshot identity, geometry or tick mismatch");
        }

        static void Number(BinaryWriter w,float n)
        {
            Check(!float.IsNaN(n) && !float.IsInfinity(n));
            w.Write(n);
        }

        static void Point(BinaryWriter w,Vector3 p)
        {
            Number(w,p.x); Number(w,p.y); Number(w,p.z);
        }

        static void Matrix(BinaryWriter w,Matrix4x4 m)
        {
            for (int i=0;i<16;i++) Number(w,m[i]); // Unity column-major
        }

        internal static void Write(string folder,string label,int tick,PrototypeTruck truck,
            PrototypeCarcass cargo,SkinnedMeshRenderer skin,Vector3[] vertices)
        {
            int index=Array.IndexOf(Labels,label);
            if (index<0) return;
            var mesh=skin.sharedMesh;
            var parts=cargo.GetComponentsInChildren<Rigidbody>();
            var boxes=truck.GetComponentsInChildren<BoxCollider>().Where(b=>b.enabled &&
                !b.isTrigger && b.attachedRigidbody==truck.Body).ToArray();
            Check(mesh && mesh.isReadable && mesh.name.StartsWith("Fallen ") &&
                vertices.Length==4988 && mesh.vertexCount==vertices.Length &&
                parts.Length==15 && boxes.Length==2 && cargo.IsSecured==(index>0));
            int[] faces=mesh.triangles;
            Check(faces.Length>0 && faces.Length<=60000 && faces.Length%3==0 &&
                faces.All(i=>i>=0 && i<vertices.Length));
            if (run==null)
            {
                Check(index==0 && cargo.netId!=0);
                run=folder; source=mesh; identity=cargo.netId; topology=faces;
            }
            Check(folder==run && source==mesh && cargo.netId==identity && topology.SequenceEqual(faces)
                && tick>lastTick && (index==lastIndex+1 || (index==0 && lastIndex==0))
                && (index!=1 || tick==lastTick+25));
            var local=truck.transform.worldToLocalMatrix;
            var skinWorld=skin.transform.localToWorldMatrix;
            using (var buffer=new MemoryStream())
            using (var w=new BinaryWriter(buffer))
            {
                w.Write(new byte[]{66,68,70,49});
                w.Write(index); w.Write(tick); w.Write(identity); w.Write(mesh.GetInstanceID());
                w.Write(mesh.name);
                w.Write(vertices.Length); w.Write(faces.Length);
                Matrix(w,truck.transform.localToWorldMatrix); Matrix(w,skinWorld);
                Matrix(w,local*cargo.transform.localToWorldMatrix);
                Point(w,local.MultiplyPoint3x4(cargo.Body.worldCenterOfMass));
                foreach (var part in parts)
                {
                    w.Write(part.name); w.Write(part.GetInstanceID()); w.Write(part.isKinematic);
                    Matrix(w,local*Matrix4x4.TRS(part.position,part.rotation,Vector3.one));
                    Matrix(w,local*part.transform.localToWorldMatrix);
                }
                foreach (var box in boxes)
                {
                    w.Write(box.name); Matrix(w,local*box.transform.localToWorldMatrix);
                    Point(w,box.center); Point(w,box.size);
                }
                foreach (var v in vertices)
                    Point(w,local.MultiplyPoint3x4(skinWorld.MultiplyPoint3x4(v)));
                if (index==0) foreach (int i in faces) w.Write(i);
                w.Flush();
                Check(buffer.Length<=320000);
                using (var hash=SHA256.Create()) w.Write(hash.ComputeHash(buffer.ToArray()));
                w.Flush();
                File.WriteAllBytes(Path.Combine(folder,label+".bdf"),buffer.ToArray());
            }
            lastIndex=index; lastTick=tick;
        }
    }
}
#endif
