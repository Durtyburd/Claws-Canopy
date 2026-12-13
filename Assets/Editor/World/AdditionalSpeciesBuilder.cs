// Editor-only importer for the two supplied Tripo surfaces. Runs after the small
// cargo target has been authored. No source GLB or vendor prefab is modified.
using System;
using System.IO;
using System.Linq;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ClawCanopy.EditorTools
{
    /// <summary>Rebuilds the two Resources targets with package animation and articulated recovery.</summary>
    public static class AdditionalSpeciesBuilder
    {
        private const string Targets = "Assets/Prefabs/Prototype/Resources/";
        private const string Art = "Assets/Art/CreatureVisuals/AdditionalSpecies/";
        private const string Package = "Assets/polyperfect/Low Poly Animated Dinosaurs/- Prefabs/Dinosaurs/";

        [MenuItem("Tools/Claw & Canopy/Creatures/Build Compy and Pachy")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit play mode before rebuilding creature assets.");
            Directory.CreateDirectory(Targets);
            Directory.CreateDirectory(Art);
            AssetDatabase.Refresh();
            // The package has no dedicated Compy. Its small theropod controller
            // supplies the locomotion, while the visible surface is the supplied model.
            BuildOne("Compsognathus", "Velociraptor_New", true);
            BuildOne("Pachycephalosaurus", "Pachycephalosaurus_New", false);
            AssetDatabase.SaveAssets();
        }

        private static void BuildOne(string species, string rig, bool compy)
        {
            string path = Targets + species + "Target.prefab";
            var profile = CreatureScaleLibrary.Get(species);
            if (!profile || profile.BodyLength <= 0)
                throw new InvalidOperationException("Missing body length for " + species);
            string source = compy ? "SourceArt/Creatures/Processed/Compsognathus_Clean.glb" :
                "SourceArt/Creatures/Originals/Pachycephalosaurus.glb";
            var surface = ReadSurface(source, compy, profile.BodyLength, out byte[] albedo);
            var sample = new Mesh();
            GameObject root = null;
            try
            {
                var material = BuildMaterial(species, albedo);
                if (!AssetDatabase.LoadAssetAtPath<GameObject>(path) &&
                    !AssetDatabase.CopyAsset("Assets/Prefabs/Prototype/SmallTarget.prefab", path))
                    throw new InvalidOperationException("Build SmallTarget before " + species);
                ExistingDinosaurVisualBuilder.BuildTarget(path, Package + rig + ".prefab", profile);
                root = PrefabUtility.LoadPrefabContents(path);
                root.name = species + "Target";
                var visual = root.transform.Find("DinosaurVisual");
                var animator = visual.GetComponentInChildren<Animator>(true);
                var clips = animator.runtimeAnimatorController.animationClips;
                var idle = clips.First(c => c.name.EndsWith("_Idle", StringComparison.OrdinalIgnoreCase));
                var walk = clips.First(c => c.name.EndsWith("_Walk", StringComparison.OrdinalIgnoreCase));
                var run = clips.First(c => c.name.EndsWith("_Run", StringComparison.OrdinalIgnoreCase));
                if (root.GetComponent<PrototypeCreatureRagdoll>().ArticulatedBodyCount != 14)
                    throw new InvalidOperationException("Unexpected hull for " + species);
                idle.SampleAnimation(animator.gameObject, 0);
                var skins = visual.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                var reference = skins.Where(s => s.sharedMesh && s.bones.Length > 0)
                    .OrderByDescending(s => s.sharedMesh.vertexCount).First();
                Bind(surface, reference, visual, sample);
                foreach (var renderer in visual.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
                var skin = new GameObject("SuppliedSpeciesSkin").AddComponent<SkinnedMeshRenderer>();
                skin.transform.SetParent(visual, false);
                skin.sharedMesh = surface;
                skin.bones = reference.bones;
                skin.rootBone = reference.rootBone;
                skin.sharedMaterial = material;
                var bounds = surface.bounds;
                bounds.Expand(profile.BodyLength * .75f);
                skin.localBounds = bounds;
                Validate(skin, sample, animator, idle, walk, run);
                root.GetComponent<PrototypeCarcass>().ConfigureScale(profile, surface.bounds.size);
                var controller = root.GetComponent<CharacterController>();
                controller.radius = Mathf.Clamp(surface.bounds.size.x * .30f, .11f, .45f);
                controller.height = surface.bounds.size.y;
                controller.center = Vector3.up * (controller.height * .5f);
                controller.stepOffset = Mathf.Min(.24f, controller.height * .3f);
                controller.skinWidth = Mathf.Clamp(controller.radius * .1f, .015f, .045f);

                string meshPath = Art + species + "Skin.asset";
                var saved = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
                surface.name = species + "Skin";
                if (saved)
                {
                    EditorUtility.CopySerialized(surface, saved);
                    EditorUtility.SetDirty(saved);
                    skin.sharedMesh = saved;
                }
                else AssetDatabase.CreateAsset(surface, meshPath);
                if (!PrefabUtility.SaveAsPrefabAsset(root, path))
                    throw new InvalidOperationException("Unable to save " + path);
            }
            finally
            {
                if (root) PrefabUtility.UnloadPrefabContents(root);
                Object.DestroyImmediate(sample);
                if (!AssetDatabase.Contains(surface)) Object.DestroyImmediate(surface);
            }
        }

        private static void Bind(Mesh surface, SkinnedMeshRenderer rig, Transform visual, Mesh sample)
        {
            // Bake without renderer scale. The transform below includes it exactly once.
            rig.BakeMesh(sample, false);
            var fit = visual.worldToLocalMatrix * rig.transform.localToWorldMatrix;
            var points = sample.vertices;
            for (int i=0; i<points.Length; i++) points[i] = fit.MultiplyPoint3x4(points[i]);
            var bounds = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) bounds.Encapsulate(p);
            // Normalize only the weight lookup. The visible mesh keeps original proportions.
            var lookup = surface.vertices;
            var size = surface.bounds.size;
            var ratio = new Vector3(bounds.size.x/size.x,bounds.size.y/size.y,bounds.size.z/size.z);
            for (int i=0; i<lookup.Length; i++)
                lookup[i] = bounds.center + Vector3.Scale(lookup[i]-surface.bounds.center, ratio);
            var bones = rig.bones;
            surface.boneWeights = SkinWeightTransfer.Transfer(points, rig.sharedMesh.boneWeights, lookup, bones.Length);
            surface.bindposes = bones.Select(b => b.worldToLocalMatrix * visual.localToWorldMatrix).ToArray();
        }

        private static void Validate(SkinnedMeshRenderer skin, Mesh sample, Animator animator,
            AnimationClip idle, AnimationClip walk, AnimationClip run)
        {
            var rest = skin.sharedMesh.vertices;
            foreach (var clip in new[] {idle, walk, run})
            {
                clip.SampleAnimation(animator.gameObject, clip == idle ? 0 : clip.length * .37f);
                skin.BakeMesh(sample, false);
                var pose = sample.vertices;
                float max = 0;
                if (pose.Length != rest.Length) throw new InvalidOperationException("Vertex count changed");
                for (int i=0; i<pose.Length; i++)
                {
                    float distance = Vector3.Distance(rest[i], pose[i]);
                    if (!float.IsFinite(distance)) throw new InvalidOperationException("Invalid pose " + clip.name);
                    max = Mathf.Max(max, distance);
                }
                if (clip == idle ? max > .002f : max < .001f || max > skin.sharedMesh.bounds.size.z)
                    throw new InvalidOperationException("Unexpected skin displacement " + max + " m on " + clip.name);
            }
            idle.SampleAnimation(animator.gameObject, 0);
        }

        private static Material BuildMaterial(string species, byte[] jpeg)
        {
            string texturePath = Art + species + ".jpg";
            File.WriteAllBytes(texturePath, jpeg);
            AssetDatabase.ImportAsset(texturePath, ImportAssetOptions.ForceSynchronousImport);
            var albedo = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (!albedo) throw new InvalidOperationException("Missing albedo " + texturePath);
            string path = Art + species + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!material)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetTexture("_BaseMap", albedo);
            material.SetFloat("_Smoothness", .18f);
            material.SetFloat("_Cull", 0);
            EditorUtility.SetDirty(material);
            return material;
        }

        // Deliberately limited to the inspected, tightly packed single-primitive files.
        // Their original armatures have no clips. Read the unposed surface directly so
        // Unity never imports the unused rig or the source's high-resolution PBR maps.
#pragma warning disable 0649
        [Serializable] private class Glb
        {
            public View[] bufferViews;
            public Accessor[] accessors;
            public ImageData[] images;
            public Shape[] meshes;
        }
        [Serializable] private class Shape { public Primitive[] primitives; }
        [Serializable] private class Primitive { public int indices, mode; public Attributes attributes; }
        [Serializable] private class Attributes { public int POSITION, NORMAL, TEXCOORD_0; }
        [Serializable] private class View { public int byteOffset, byteLength, byteStride; }
        [Serializable] private class Accessor { public int bufferView, byteOffset, componentType, count; public string type; }
        [Serializable] private class ImageData { public int bufferView; public string mimeType; }
#pragma warning restore 0649

        private static Mesh ReadSurface(string path, bool compy, float length, out byte[] jpeg)
        {
            using var reader = new BinaryReader(File.OpenRead(path));
            if (reader.ReadUInt32()!=0x46546c67 || reader.ReadInt32()!=2 || reader.ReadUInt32()!=reader.BaseStream.Length)
                throw new InvalidDataException(path);
            int jsonLength = reader.ReadInt32();
            if (reader.ReadUInt32()!=0x4E4F534A) throw new InvalidDataException(path);
            var data = JsonUtility.FromJson<Glb>(System.Text.Encoding.UTF8.GetString(reader.ReadBytes(jsonLength)));
            int binLength = reader.ReadInt32();
            if (reader.ReadUInt32()!=0x004E4942 || data.meshes.Length!=1 || data.meshes[0].primitives.Length!=1 ||
                data.images[0].mimeType!="image/jpeg") throw new InvalidDataException(path);
            long start = reader.BaseStream.Position;
            var image = data.bufferViews[data.images[0].bufferView];
            reader.BaseStream.Position = start + image.byteOffset;
            jpeg = reader.ReadBytes(image.byteLength);
            var primitive = data.meshes[0].primitives[0];
            int count = data.accessors[primitive.attributes.POSITION].count;
            if (primitive.mode!=4 || count<3 || count>65535) throw new InvalidDataException(path);

            void Seek(int index, int items, int width, string type, int component = 5126)
            {
                var a = data.accessors[index];
                var v = data.bufferViews[a.bufferView];
                if (a.count!=items || a.componentType!=component || a.type!=type || v.byteStride!=0 ||
                    (long)items*width+a.byteOffset>v.byteLength || (long)v.byteOffset+v.byteLength>binLength)
                    throw new InvalidDataException("Unexpected GLB layout in " + path);
                reader.BaseStream.Position = start + v.byteOffset + a.byteOffset;
            }

            // Head joints in the supplied files face mesh-local +Z (Compy) and +X
            // (Pachy). Convert handedness and orient each nose along Unity +Z.
            Vector3 ReadVector()
            {
                float x = reader.ReadSingle(), y = reader.ReadSingle(), z = reader.ReadSingle();
                return compy ? new Vector3(-x,y,z) : new Vector3(z,y,x);
            }
            var positions = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            Seek(primitive.attributes.POSITION,count,12,"VEC3");
            for (int i=0; i<count; i++) positions[i] = ReadVector();
            var bounds = new Bounds(positions[0], Vector3.zero);
            foreach (var point in positions) bounds.Encapsulate(point);
            Vector3 floor = new Vector3(bounds.center.x,bounds.min.y,bounds.center.z);
            for (int i=0; i<count; i++) positions[i] = (positions[i]-floor)*(length/bounds.size.z);
            Seek(primitive.attributes.NORMAL,count,12,"VEC3");
            for (int i=0; i<count; i++) normals[i] = ReadVector().normalized;
            Seek(primitive.attributes.TEXCOORD_0,count,8,"VEC2");
            for (int i=0; i<count; i++) uv[i] = new Vector2(reader.ReadSingle(),1-reader.ReadSingle());
            var triangles = new int[data.accessors[primitive.indices].count];
            Seek(primitive.indices,triangles.Length,4,"SCALAR",5125);
            for (int i=0; i<triangles.Length; i+=3)
            {
                triangles[i] = reader.ReadInt32();
                triangles[i+2] = reader.ReadInt32();
                triangles[i+1] = reader.ReadInt32();
            }
            var mesh = new Mesh {vertices=positions,normals=normals,uv=uv,triangles=triangles};
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
