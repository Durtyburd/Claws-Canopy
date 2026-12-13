using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Replaces generated forest stand-ins with existing project prefabs and shaped terrain.
    /// Operates only on LoggingForestBlockout, preserving vendor assets and original game scenes.
    /// New URP material copies/terrain meshes belong to Art/ForestEnvironment. Run outside Play Mode.
    /// This pass is scenery and collision, not swimming, dynamic roadblocks or a finished navigation bake.
    /// </summary>
    public static class ForestAssetWorldBuilder
    {
        private const string Folder = "Assets/Art/ForestEnvironment";
        private const string Prefabs = "Assets/lineAcross_ENV.forest/Prefabs/";
        private const string RootName = "Forest environment - existing project assets";
        private static readonly Dictionary<Material, Material> Materials = new Dictionary<Material, Material>();
        private static TerrainData _referenceTerrain;
        private static float _referenceMinimum, _referenceRange;
        private static readonly Vector4[] Roads = {
            new Vector4(0,72,7,72), new Vector4(61,140,68,7),
            new Vector4(122,106,7,34), new Vector4(65,86,7,54), new Vector4(32,40,40,7),
            new Vector4(-32,38,38,5), new Vector4(-29,115,30,5),
            new Vector4(85,91,12,11), new Vector4(-19,48,9.5f,8),
            new Vector4(-21,39,8,7), new Vector4(28,106,8,7)
        };

        [MenuItem("Claw & Canopy/World/Build Forest With Existing Assets")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first.");
            Directory.CreateDirectory(Folder + "/Materials");
            AssetDatabase.Refresh();
            var previous = SceneManager.GetActiveScene();
            var scene = SceneManager.GetSceneByPath(LoggingForestBlockoutBuilder.ScenePath);
            bool loaded = scene.IsValid() && scene.isLoaded;
            if (loaded && scene.isDirty) throw new InvalidOperationException("Save forest scene edits before running its art pass.");
            if (!loaded) scene = EditorSceneManager.OpenScene(LoggingForestBlockoutBuilder.ScenePath, OpenSceneMode.Additive);
            try
            {
                SceneManager.SetActiveScene(scene); Materials.Clear();
                LoadOriginalTerrainShape();
                // Only remove generator-owned scenery, never player/session/cargo or source assets.
                var treePositions = new List<Vector3>();
                foreach (var root in scene.GetRootGameObjects())
                {
                    if (root.name == "Giant redwood trunk blockout") treePositions.Add(new Vector3(root.transform.position.x,0,root.transform.position.z));
                    if (root.name == RootName || root.name == "Giant redwood trunk blockout" ||
                        root.name == "Forest fern clumps - combined static mesh" || root.name == "South forest floor" ||
                        root.name == "North forest floor" || root.name == "Boulder cover landmark" || root.name == "Broken stump landmark" ||
                        root.name == "Camp shelter roof" || root.name == "Shelter post" || root.name == "World wayfinding sign" ||
                        root.name == "Fallen redwood - low clearance")
                        UnityEngine.Object.DestroyImmediate(root);
                    else foreach (var text in root.GetComponentsInChildren<TextMesh>()) text.gameObject.SetActive(false);
                }
                var world = new GameObject(RootName).transform;
                TerrainBank(world, "South", -32, 62);
                TerrainBank(world, "North", 78, 170);
                var random = new System.Random(92831);
                // Deterministic distribution leaves one large loop plus west hunt spurs and clearings.
                if (treePositions.Count == 0)
                    for (int z=-20;z<165;z+=17) for(int x=-143;x<147;x+=19)
                        treePositions.Add(new Vector3(x+(float)random.NextDouble()*6,0,z+(float)random.NextDouble()*6));
                string[] trees = {"tree_1a", "tree_2a", "tree_3a", "tree_5a", "tree_6a"};
                int count = 0;
                foreach (var point in treePositions)
                {
                    if (NearRoad(point.x,point.z,7) || InWater(point.z) || InClearing(point.x,point.z)) continue;
                    float height = 40+(float)random.NextDouble()*20;
                    var tree=Place(Prefabs+"TreesPreFabs/"+trees[count%trees.Length]+".prefab",world,
                        point+Vector3.up*Height(point.x,point.z),new Vector3(8,height,8),random.Next(360),true);
                    tree.name="Ancient forest tree - "+trees[count%trees.Length]; count++;
                }
                for(int i=0;i<580;i++)
                {
                    float x=(float)random.NextDouble()*286-143, z=(float)random.NextDouble()*192-25;
                    if(InWater(z)||NearRoad(x,z,1.5f)||InClearing(x,z))continue;
                    string path=i%4==0 ? Prefabs+"GrassFlowersPreFabs/Bush_1a.prefab" :
                        "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Nature/Fern_Prehistoric.prefab";
                    float size=0.8f+(float)random.NextDouble()*1.5f;
                    Place(path,world,new Vector3(x,Height(x,z),z),new Vector3(size*1.5f,size,size*1.5f),random.Next(360),false);
                }
                // Bank rocks frame the water while keeping both bridge approaches open.
                for(int i=0;i<48;i++)
                {
                    float x=-143+i*6;
                    if(Mathf.Abs(x)<12||Mathf.Abs(x-65)<12)continue;
                    foreach(float z in new[]{60f,80f})
                        Place(Prefabs+"RocksPreFabs/rock_3a.prefab",world,new Vector3(x,-0.2f,z),new Vector3(3.5f,1.2f,2.2f),random.Next(360),true);
                }
                ForestLandmarkBuilder.Build(world);
                ForestCanopyBuilder.Enhance(world);
                AddConcealmentPatches(world);
                ForestWildernessArt.Apply(world);
                foreach(var renderer in world.GetComponentsInChildren<Renderer>())
                {
                    var shared=renderer.sharedMaterials;
                    for(int i=0;i<shared.Length;i++)if(shared[i]!=null)shared[i]=CompatibleMaterial(shared[i]);
                    renderer.sharedMaterials=shared;
                }
                AddHuntSpur(world,new Vector3(-32,0.04f,38),new Vector3(64,0.1f,9));
                AddHuntSpur(world,new Vector3(-29,0.04f,115),new Vector3(58,0.1f,9));
                ForestGroundArt.Apply(scene, world);
                EditorSceneManager.SaveScene(scene); AssetDatabase.SaveAssets();
                Debug.Log("Forest art pass saved: existing tree/fern/bush/rock/building/timber prefabs, shaped banks, west hunt spurs; trees="+count+". Water mechanics and final navigation remain pending.");
            }
            finally
            {
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                if(!loaded&&scene.IsValid()&&scene.isLoaded)EditorSceneManager.CloseScene(scene,true);
            }
        }

        private static bool InWater(float z) => z>60&&z<80;
        private static void AddConcealmentPatches(Transform world)
        {
            // Authored foliage groups match their trigger footprint; scattered decorative ferns
            // elsewhere do not silently grant concealment. The server player counts overlaps.
            foreach (var point in new[] {new Vector2(-18,22),new Vector2(-28,46),new Vector2(24,96),
                new Vector2(-32,103),new Vector2(43,108),new Vector2(94,119),new Vector2(31,154)})
            {
                float ground=Height(point.x,point.y);
                var patch=new GameObject("Dense fern hiding patch");patch.transform.SetParent(world,false);
                patch.transform.position=new Vector3(point.x,ground,point.y);
                var volume=patch.AddComponent<BoxCollider>();volume.isTrigger=true;
                volume.center=new Vector3(0,0.9f,0);volume.size=new Vector3(5,1.8f,5);
                patch.AddComponent<ClawCanopy.Prototype.PrototypeGrass>();
                for(int i=0;i<9;i++)
                {
                    float x=point.x+(i%3-1)*1.65f,z=point.y+(i/3-1)*1.65f;
                    Place("Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Nature/Fern_Prehistoric.prefab",
                        patch.transform,new Vector3(x,Height(x,z),z),new Vector3(2.2f,1.6f,2.2f),i*47,false);
                }
            }
        }
        private static bool InClearing(float x,float z) =>
            (Mathf.Abs(x+65)<15&&Mathf.Abs(z-38)<14)||
            (Mathf.Abs(x+55)<15&&Mathf.Abs(z-115)<14)||
            (Mathf.Abs(x)<28&&z<12);
        private static bool NearRoad(float x,float z,float margin)
        {
            foreach(var road in Roads)if(Mathf.Abs(x-road.x)<road.z+margin&&Mathf.Abs(z-road.y)<road.w+margin)return true;
            return false;
        }
        private static float Height(float x,float z)
        {
            if(NearRoad(x,z,4)||InClearing(x,z)||Mathf.Abs(z-70)<13)return -0.05f;
            // Smooth road shoulders, irregular mounds and higher perimeter conceal sightlines.
            float distance=100;
            foreach(var r in Roads)distance=Mathf.Min(distance,new Vector2(Mathf.Max(0,Mathf.Abs(x-r.x)-r.z),Mathf.Max(0,Mathf.Abs(z-r.y)-r.w)).magnitude);
            float rollingShape = _referenceTerrain != null ? Mathf.Clamp01(
                (_referenceTerrain.GetInterpolatedHeight(Mathf.InverseLerp(-150,150,x),Mathf.InverseLerp(-32,170,z))-_referenceMinimum)/_referenceRange) :
                Mathf.PerlinNoise((x+250)*0.021f,(z+100)*0.021f);
            return -0.05f+Mathf.SmoothStep(0,1,Mathf.Clamp01((distance-4)/16))*(0.6f+rollingShape*9f);
        }
        private static void LoadOriginalTerrainShape()
        {
            // Read the user's preferred landforms as a reference. Rescale only the generated mesh;
            // the original terrain data, splat maps, trees and scene remain untouched.
            _referenceTerrain=AssetDatabase.LoadAssetAtPath<TerrainData>("Assets/New Terrain.asset");
            _referenceMinimum=float.MaxValue; float maximum=float.MinValue;
            if(_referenceTerrain==null){_referenceRange=1;return;}
            for(int z=0;z<=32;z++)for(int x=0;x<=32;x++)
            {
                float height=_referenceTerrain.GetInterpolatedHeight(x/32f,z/32f);
                _referenceMinimum=Mathf.Min(_referenceMinimum,height);maximum=Mathf.Max(maximum,height);
            }
            _referenceRange=Mathf.Max(0.01f,maximum-_referenceMinimum);
        }
        private static void TerrainBank(Transform parent,string name,float minZ,float maxZ)
        {
            const int nx=100,nz=40;
            var vertices=new Vector3[(nx+1)*(nz+1)]; var uv=new Vector2[vertices.Length]; var triangles=new int[nx*nz*6];
            for(int z=0;z<=nz;z++)for(int x=0;x<=nx;x++)
            {int i=z*(nx+1)+x;float px=Mathf.Lerp(-150,150,x/(float)nx),pz=Mathf.Lerp(minZ,maxZ,z/(float)nz);vertices[i]=new Vector3(px,Height(px,pz),pz);uv[i]=new Vector2(px/9,pz/9);}
            int t=0;for(int z=0;z<nz;z++)for(int x=0;x<nx;x++)
            {int i=z*(nx+1)+x;triangles[t++]=i;triangles[t++]=i+nx+1;triangles[t++]=i+1;triangles[t++]=i+1;triangles[t++]=i+nx+1;triangles[t++]=i+nx+2;}
            string path=Folder+"/"+name+"Terrain.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh==null){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,path);}else mesh.Clear();
            mesh.name=name+" shaped forest terrain";mesh.vertices=vertices;mesh.uv=uv;mesh.triangles=triangles;mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);
            var go=new GameObject(name+" shaped forest terrain");go.transform.SetParent(parent,false);go.isStatic=true;
            go.AddComponent<MeshFilter>().sharedMesh=mesh;go.AddComponent<MeshCollider>().sharedMesh=mesh;
            string materialPath=Folder+"/Materials/ForestGround.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if(material==null){material=new Material(Shader.Find("Universal Render Pipeline/Lit"));material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Polytope Studio/Lowpoly_Environments/Sources/Textures/PT_Ground_Generic_03.png"));material.color=new Color(0.45f,0.47f,0.37f);material.SetFloat("_Smoothness",0);AssetDatabase.CreateAsset(material,materialPath);}
            go.AddComponent<MeshRenderer>().sharedMaterial=material;
        }
        private static GameObject Place(string path,Transform parent,Vector3 position,Vector3 size,float yaw,bool solid)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(prefab==null)throw new FileNotFoundException("Missing existing world prefab",path);
            var go=(GameObject)PrefabUtility.InstantiatePrefab(prefab,parent);go.transform.localPosition=Vector3.zero;go.transform.localRotation=Quaternion.identity;
            Bounds bounds=BoundsOf(go);Vector3 old=bounds.size;
            go.transform.localScale=Vector3.Scale(go.transform.localScale,new Vector3(size.x/Mathf.Max(.01f,old.x),size.y/Mathf.Max(.01f,old.y),size.z/Mathf.Max(.01f,old.z)));
            go.transform.rotation=Quaternion.Euler(0,yaw,0);bounds=BoundsOf(go);go.transform.position+=position-new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            if(solid)
            {
                foreach(var filter in go.GetComponentsInChildren<MeshFilter>())
                    if(filter.sharedMesh!=null&&filter.GetComponent<Collider>()==null)filter.gameObject.AddComponent<MeshCollider>().sharedMesh=filter.sharedMesh;
            }
            else { foreach(var collider in go.GetComponentsInChildren<Collider>())collider.enabled=false; }
            foreach(var transform in go.GetComponentsInChildren<Transform>())transform.gameObject.isStatic=true;
            return go;
        }
        private static Bounds BoundsOf(GameObject root)
        {
            var renderers=root.GetComponentsInChildren<Renderer>();if(renderers.Length==0)throw new InvalidOperationException("No renderers: "+root.name);
            var bounds=renderers[0].bounds;foreach(var renderer in renderers)bounds.Encapsulate(renderer.bounds);return bounds;
        }
        private static Material CompatibleMaterial(Material source)
        {
            if(source.shader!=null&&source.shader.name.StartsWith("Universal Render Pipeline/",StringComparison.Ordinal))return source;
            if(Materials.TryGetValue(source,out var existing))return existing;
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source,out string guid,out long localId);
            string path=Folder+"/Materials/"+guid+"_"+localId+".mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material==null)
            {
                material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
                if(source.HasProperty("_MainTex"))material.SetTexture("_BaseMap",source.GetTexture("_MainTex"));
                if(source.HasProperty("_Color"))material.SetColor("_BaseColor",source.GetColor("_Color"));
                material.SetFloat("_Smoothness",0.08f);material.SetFloat("_Cull",0);
                if(source.IsKeywordEnabled("_ALPHATEST_ON")){material.SetFloat("_AlphaClip",1);material.EnableKeyword("_ALPHATEST_ON");}
                AssetDatabase.CreateAsset(material,path);
            }
            Materials[source]=material;return material;
        }
        private static void AddHuntSpur(Transform parent,Vector3 position,Vector3 size)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name="Logging hunt spur";go.transform.SetParent(parent,false);go.transform.position=position;go.transform.localScale=size;
            go.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/WorldBlockout/Road.mat");go.isStatic=true;
        }
    }
}
