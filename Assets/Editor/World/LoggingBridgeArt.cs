using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace ClawCanopy.EditorTools
{
    // Keep the continuous road and shoulder colliders for tires, dragging and habitat probes.
    internal static class LoggingBridgeArt
    {
        const string Folder = "Assets/Art/ForestEnvironment";
        const string Label = "Timber trestle";

        [MenuItem("Tools/Claw Canopy/Fit timber crossings")]
        internal static void Fit()
        {
            var scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool loaded = scene.isLoaded;
            if (loaded && scene.isDirty) throw new InvalidOperationException("Unsaved forest edits");
            if (!loaded) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                var crossings = new List<MeshRenderer>();
                foreach (var root in scene.GetRootGameObjects())
                foreach (var road in root.GetComponentsInChildren<MeshRenderer>(true))
                    if (road.name == "Dirt route - East bridge" || road.name == "Dirt route - West bridge")
                        crossings.Add(road);
                if (crossings.Count != 2) throw new InvalidOperationException($"Expected two spans, got {crossings.Count}");
                // Replacing a span destroys its child renderer. Finish traversal before mutation.
                foreach (var road in crossings) Dress(road);
                AssetDatabase.SaveAssets();
                if (!EditorSceneManager.SaveScene(scene)) throw new InvalidOperationException("Unable to save forest");
            }
            finally { if (!loaded) EditorSceneManager.CloseScene(scene, true); }
        }

        internal static void Dress(MeshRenderer road)
        {
            var b = road.GetComponent<MeshCollider>().bounds;
            if (Mathf.Abs(b.size.z-21)>.1f || Mathf.Abs(b.size.x-16)>.1f)
                throw new InvalidOperationException("Recheck bridge dimensions " + b);
            var old = road.transform.Find(Label);
            if (old) Object.DestroyImmediate(old.gameObject);
            road.enabled = false;
            var span = new GameObject(Label);
            span.transform.SetParent(road.transform,false);
            span.transform.position = new Vector3(b.center.x,b.max.y,b.center.z);

            var cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            var groups = new List<CombineInstance>[5];
            for (int i=0;i<groups.Length;i++) groups[i]=new List<CombineInstance>();
            void Beam(int kind,Vector3 start,Vector3 end,float width,float height)
            {
                var delta=end-start;
                var up=Mathf.Abs(delta.normalized.y)>.99f?Vector3.forward:Vector3.up;
                groups[kind].Add(new CombineInstance { mesh=cube, transform=Matrix4x4.TRS(
                    (start+end)*.5f, Quaternion.LookRotation(delta,up),new Vector3(width,height,delta.magnitude)) });
            }
            // Split boards over the centre stringer, iron dogs along the weathered wheel tracks.
            var random=new System.Random(82);
            for(int i=0;i<70;i++)
            {
                float z=-10.35f+i*.30f;
                float seam=(float)random.NextDouble()*.36f-.18f;
                foreach(int side in new[]{-1,1})
                {
                    float y=-.082f+(float)random.NextDouble()*.005f;
                    Beam(random.Next(2),new Vector3(seam+side*.006f,y,z),new Vector3(side*6.55f,y,z),.288f,.18f);
                    if(i%3==0)
                        Beam(3,new Vector3(side*2.9f,.009f,z),new Vector3(side*2.9f,.02f,z),.054f,.054f);
                }
            }
            for(int i=-2;i<=2;i++)
                Beam(2,new Vector3(i*3,-.38f,-10.5f),new Vector3(i*3,-.38f,10.5f),.42f,.49f);
            foreach(int side in new[]{-1,1})
            {
                // The collision mesh slopes from the flat edge at 6.5 m to the
                // river-side lip at 8 m. Cover it with longitudinal sill timbers.
                for(int strip=0;strip<6;strip++)
                {
                    float lateral=6.625f+.25f*strip;
                    float top=-.18f*(lateral-6.5f)/1.5f;
                    Beam(strip%2==0?2:1,new Vector3(side*lateral,top-.16f,-10.5f),
                        new Vector3(side*lateral,top-.16f,10.5f),.248f,.32f);
                }
                float x=side*6.34f;
                var rail=span.AddComponent<BoxCollider>();
                rail.center=new Vector3(x,.55f,0);
                rail.size=new Vector3(.31f,1.12f,20.7f);
                Beam(2,new Vector3(x,.11f,-10.35f),new Vector3(x,.11f,10.35f),.34f,.22f);
                Beam(0,new Vector3(x,1.05f,-10.35f),new Vector3(x,1.05f,10.35f),.28f,.16f);
                for(int i=0;i<=8;i++)
                {
                    float z=(i-4)*2.55f;
                    bool end=i==0 || i==8;
                    float top=end?1.52f:1.22f;
                    Beam(2,new Vector3(x,-.6f,z),new Vector3(x,top,z),.28f,.28f);
                    Beam(3,new Vector3(x,top-.08f,z),new Vector3(x,top+.015f,z),.32f,.32f);
                    if(end || i==4)
                        Beam(4,new Vector3(x,top-.34f,z),new Vector3(x,top-.16f,z),.30f,.30f);
                    if(i<8)
                        Beam(1,new Vector3(x,i%2==0?.20f:1,z),new Vector3(x,i%2==0?1:.20f,z+2.55f),.14f,.16f);
                    if(i==2 || i==4 || i==6)
                    {
                        Beam(2,new Vector3(x,-3.3f,z),new Vector3(x,-.4f,z),.48f,.48f);
                        Beam(2,new Vector3(x,-1.65f,z),new Vector3(x,-.38f,z+2.3f),.26f,.28f);
                        Beam(2,new Vector3(x,-1.65f,z),new Vector3(x,-.38f,z-2.3f),.26f,.28f);
                        if(side==1) Beam(1,new Vector3(-6.7f,-.61f,z),new Vector3(6.7f,-.61f,z),.54f,.28f);
                    }
                }
            }
            var parts = new CombineInstance[groups.Length];
            var mats = new Material[groups.Length];
            var tones = new[]{"846449","70553F","48352A","343537","F4AE39"};
            for(int i=0;i<parts.Length;i++)
            {
                var sub=new Mesh();
                sub.CombineMeshes(groups[i].ToArray());
                parts[i]=new CombineInstance { mesh=sub };
                string file=$"{Folder}/Materials/Trestle{i}.mat";
                var mat=AssetDatabase.LoadAssetAtPath<Material>(file);
                if(!mat)
                {
                    mat=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                    AssetDatabase.CreateAsset(mat,file);
                }
                ColorUtility.TryParseHtmlString("#"+tones[i],out var color);
                mat.SetColor("_BaseColor",color);
                mat.SetFloat("_Smoothness",i==3?.48f:.14f);
                if(i==4)
                {
                    mat.SetColor("_EmissionColor",color.linear*.24f);
                    mat.globalIlluminationFlags=MaterialGlobalIlluminationFlags.BakedEmissive;
                    mat.EnableKeyword("_EMISSION");
                }
                EditorUtility.SetDirty(mat);
                mats[i]=mat;
            }
            const string path=Folder+"/RoadMeshes/Trestle.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh) { mesh=new Mesh {name=Label}; AssetDatabase.CreateAsset(mesh,path); }
            mesh.Clear();
            mesh.CombineMeshes(parts,false,false);
            foreach(var part in parts) Object.DestroyImmediate(part.mesh);
            EditorUtility.SetDirty(mesh);
            span.AddComponent<MeshFilter>().sharedMesh=mesh;
            span.AddComponent<MeshRenderer>().sharedMaterials=mats;
        }
    }
}
