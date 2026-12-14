#if UNITY_STANDALONE_WIN && DEVELOPMENT_BUILD && !UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using UnityEngine;
using UnityEngine.Rendering;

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
        static int securedFrame;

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

        // Only the existing inspection camera renders while the overrides are active.
        // Leave shadow casters in the shadow pass. Noncasters stay noncasting.
        sealed class Visibility
        {
            readonly Renderer target;
            readonly bool forced;
            internal readonly ShadowCastingMode Shadows;

            internal Visibility(Renderer renderer,Camera camera)
            {
                target=renderer;
                forced=target.forceRenderingOff;
                Shadows=target.shadowCastingMode;
                Check(target.enabled && target.gameObject.activeInHierarchy && !forced &&
                    (camera.cullingMask & (1<<target.gameObject.layer))!=0 &&
                    (Shadows==ShadowCastingMode.On || Shadows==ShadowCastingMode.Off));
            }

            internal void Hide()
            {
                if (Shadows==ShadowCastingMode.Off) target.forceRenderingOff=true;
                else target.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
            }

            internal void Restore()
            {
                target.shadowCastingMode=Shadows;
                target.forceRenderingOff=forced;
            }

            internal bool Restored => target && target.enabled && target.forceRenderingOff==forced &&
                target.shadowCastingMode==Shadows;
        }

        internal static void ShellOff(string folder,int tick,PrototypeTruck truck,PrototypeCarcass cargo,
            SkinnedMeshRenderer skin,Camera camera,RenderTexture image,Texture2D pixels)
        {
            Check(run==folder && lastIndex==1 && tick==lastTick && securedFrame==Time.frameCount &&
                identity==cargo.netId && cargo.IsSecured && source==skin.sharedMesh &&
                !camera.enabled && camera.targetTexture==image && image.width==960 && image.height==540);
            var visual=truck.transform.Find("Supplied tow truck visual");
            Check(visual && visual.localPosition.sqrMagnitude<1e-8f &&
                Quaternion.Angle(visual.localRotation,Quaternion.identity)<.01f &&
                (visual.localScale-Vector3.one*6.2f).sqrMagnitude<1e-6f);
            var shell=visual.GetComponentsInChildren<MeshRenderer>().Single(r=>r.enabled);
            var model=shell.GetComponent<MeshFilter>().sharedMesh;
            Check(model && model.subMeshCount==1 && model.GetIndexCount(0)==16644 &&
                shell.sharedMaterial && shell.sharedMaterial.name=="TruckPaint");
            var vehicle=new Visibility(shell,camera);
            var load=new Visibility(skin,camera);
            var view=camera.worldToCameraMatrix;
            var projection=camera.projectionMatrix;
            var truckWorld=truck.transform.localToWorldMatrix;
            var skinWorld=skin.transform.localToWorldMatrix;
            var com=cargo.Body.worldCenterOfMass;
            var active=RenderTexture.active;
            void Capture(string label)
            {
                camera.Render();
                RenderTexture.active=image;
                pixels.ReadPixels(new Rect(0,0,960,540),0,0);
                pixels.Apply();
                Check(Time.frameCount==securedFrame && camera.targetTexture==image &&
                    camera.worldToCameraMatrix==view && camera.projectionMatrix==projection &&
                    truckWorld==truck.transform.localToWorldMatrix && skinWorld==skin.transform.localToWorldMatrix &&
                    source==skin.sharedMesh && com==cargo.Body.worldCenterOfMass);
                File.WriteAllBytes(Path.Combine(folder,"secured-"+label+".png"),pixels.EncodeToPNG());
            }
            try
            {
                load.Hide();
                Capture("cargo-off");
                vehicle.Hide();
                Capture("both-off");
                load.Restore();
                Capture("shell-off");
            }
            finally
            {
                try { vehicle.Restore(); }
                finally
                {
                    try { load.Restore(); }
                    finally { RenderTexture.active=active; }
                }
            }
            Check(vehicle.Restored && load.Restored && RenderTexture.active==active);
            using (var w=new BinaryWriter(File.Create(Path.Combine(folder,"secured.view"))))
            {
                w.Write(new byte[]{66,86,48,49}); // BV01
                w.Write(tick); w.Write(securedFrame); w.Write(identity); w.Write(source.GetInstanceID());
                w.Write((int)vehicle.Shadows); w.Write((int)load.Shadows);
                Matrix(w,view); Matrix(w,projection); Matrix(w,truckWorld);
                Point(w,com);
            }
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
            if (index==1) securedFrame=Time.frameCount;
        }
    }
}
#endif
