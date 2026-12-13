using System;
using System.Collections.Generic;
using System.IO;
using ClawCanopy.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace ClawCanopy.EditorTools
{
    /// <summary>
    /// Replaces generated forest trees and plants in the saved logging blockout with the supplied
    /// normalized redwood/fern GLBs. Requires the working LOD0 exports at Art/ImportedModels/Environment
    /// and an existing forest world with terrain colliders and fitted road bounds. Operates only in a
    /// loaded LoggingForestBlockout and its own prefab/root assets; terrain, roads, rocks, base and source
    /// models remain untouched. Main trunks alone receive simple capsule collision. Ferns are render-only.
    /// </summary>
    public static class SuppliedVegetationWorldBuilder
    {
        private const string ScenePath = "Assets/Scenes/LoggingForestBlockout.unity";
        private const string EnvironmentPath = "Assets/Art/ImportedModels/Environment/";
        private const string PrefabFolder = "Assets/Art/Vegetation/Prefabs";
        private const string MaterialFolder = "Assets/Art/Vegetation/Materials";
        private const string GroundMeshFolder = "Assets/Art/Vegetation/SupportMeshes";
        private const string ForestRootName = "Forest environment - existing project assets";
        private const string NewRootName = "Approved redwood and fern forest";
        private const string LegacyPerimeterRoot = "Generated Forest Perimeter";
        private const string LegacyHeroRoot = "Reference forest hero section";
        private const string TreePrefix = "Ancient forest tree - tree_";
        private const string TrunkPrefix = "Ancient redwood trunk - Ancient forest tree -";
        private const int Seed = 91137;
        private const float WaterMinZ = 60f;
        private const float WaterMaxZ = 80f;
        private const int MaxHeroFerns = 780;
        private const int ForestScatterAttempts = 200;
        private const int PerimeterTreeTarget = 180;

        private sealed class ModelPrefabSet
        {
            public GameObject prefab;
        }

        private struct RouteBounds
        {
            public float minX, maxX, minZ, maxZ;
        }

        /// <summary>
        /// Creates/updates normalized model prefabs, disables replaced procedural vegetation, and
        /// instantiates the new forest. Requires a clean, already loaded destination scene; the caller
        /// controls scene saving and lifetime. Re-running replaces only this builder's own scene root.
        /// </summary>
        public static void Apply()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("Exit Play Mode before rebuilding supplied vegetation.");
            Scene scene = SceneManager.GetSceneByPath(ScenePath);
            if (!scene.IsValid() || !scene.isLoaded)
                throw new InvalidOperationException("Load LoggingForestBlockout additively before applying supplied vegetation.");
            if (scene.isDirty)
                throw new InvalidOperationException("Save or discard LoggingForestBlockout edits before replacing vegetation.");

            Directory.CreateDirectory(PrefabFolder);
            Directory.CreateDirectory(MaterialFolder);
            AssetDatabase.Refresh();

            ModelPrefabSet redwoods = BuildNormalizedPrefab(scene,
                "redwood", "ApprovedRedwood.prefab", new[] { 0.35f, 0.15f, 0.03f });
            ModelPrefabSet ferns = BuildNormalizedPrefab(scene,
                "fern", "ApprovedFern.prefab", new[] { 0.12f, 0.03f, 0.008f });

            GameObject forestWorld = FindRoot(scene, ForestRootName);
            if (forestWorld == null)
                throw new InvalidOperationException("Forest world root is missing; build the terrain and existing roads first.");
            List<Vector2> sourceTreeSites = CollectTreeSites(forestWorld.transform);
            if (sourceTreeSites.Count == 0)
                throw new InvalidOperationException("No existing Ancient forest tree placements were found to replace.");

            Collider[] terrain = FindTerrainColliders(scene);
            if (terrain.Length == 0)
                throw new InvalidOperationException("Forest terrain colliders are required for vegetation grounding.");
            List<RouteBounds> routes = FindRouteBounds(scene);
            if (routes.Count == 0)
                throw new InvalidOperationException("No generated dirt-route bounds were found; refusing to plant without road clearance.");

            DisableLegacyVegetation(forestWorld.transform);
            SetRootActive(scene, LegacyPerimeterRoot, false);
            SetRootActive(scene, LegacyHeroRoot, false);
            DisableInvisiblePlaceholderRock(scene);
            GameObject previous = FindRoot(scene, NewRootName);
            if (previous != null) UnityEngine.Object.DestroyImmediate(previous);

            var root = new GameObject(NewRootName);
            SceneManager.MoveGameObjectToScene(root, scene);
            BuildPerimeterGroundSupport(root.transform, terrain);
            int mainTrees = BuildMainTrees(root.transform, redwoods.prefab, sourceTreeSites, terrain, routes);
            var distant = new GameObject("Distant redwoods");
            distant.transform.SetParent(root.transform, false);
            int perimeterTrees = BuildPerimeterTrees(distant.transform, redwoods.prefab, terrain);
            int restoredRockCover = BuildRockCover(root.transform, terrain, routes);
            int heroFerns = BuildHeroFerns(root.transform, ferns.prefab, terrain, routes);
            int scatterFerns = BuildForestScatter(root.transform, ferns.prefab, terrain, routes);
            int concealmentPatches = BuildConcealmentPatches(root.transform, terrain, routes);

            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            Debug.Log("Supplied vegetation authored in LoggingForestBlockout: normalized tree/fern prefabs with LODGroups; " +
                      "main trees=" + mainTrees + ", far redwoods=" + perimeterTrees + ", hero ferns=" + heroFerns +
                      ", broad forest ferns=" + scatterFerns + ", rock cover props=" + restoredRockCover +
                      ", concealment patches=" + concealmentPatches +
                      ". Count evidence only; no visual-quality or performance pass is claimed.");
        }

        private static ModelPrefabSet BuildNormalizedPrefab(Scene scene, string modelBase, string outputName, float[] requestedThresholds)
        {
            string outputPath = PrefabFolder + "/" + outputName;
            string lod0Path = EnvironmentPath + modelBase + "_LOD0.glb";
            GameObject lod0Source = LoadModel(lod0Path, true);
            var sources = new List<GameObject> { lod0Source };
            for (int level = 1; level <= 2; level++)
            {
                GameObject lod = LoadModel(EnvironmentPath + modelBase + "_LOD" + level + ".glb", false);
                if (lod != null) sources.Add(lod);
            }

            var prefabRoot = new GameObject(modelBase == "redwood" ? "Approved Redwood LOD Prefab" : "Approved Fern LOD Prefab");
            SceneManager.MoveGameObjectToScene(prefabRoot, scene);
            try
            {
                var levelRoots = new List<GameObject>();
                foreach (GameObject source in sources)
                    levelRoots.Add(AddNormalizedLevel(prefabRoot.transform, source, "LOD" + levelRoots.Count, scene));

                Renderer[] lod0Renderers = levelRoots[0].GetComponentsInChildren<Renderer>(true);
                if (lod0Renderers.Length == 0)
                    throw new InvalidOperationException("LOD0 GLB has no visible renderers: " + lod0Path);
                var materialSets = new Material[lod0Renderers.Length][];
                for (int i = 0; i < lod0Renderers.Length; i++)
                    materialSets[i] = CopyInstancedMaterials(lod0Renderers[i].sharedMaterials, modelBase);
                ApplyLod0Materials(lod0Renderers, materialSets);

                for (int level = 1; level < levelRoots.Count; level++)
                {
                    Renderer[] renderers = levelRoots[level].GetComponentsInChildren<Renderer>(true);
                    for (int i = 0; i < renderers.Length; i++)
                        renderers[i].sharedMaterials = materialSets[Mathf.Min(i, materialSets.Length - 1)];
                }

                var lodGroup = prefabRoot.AddComponent<LODGroup>();
                lodGroup.localReferencePoint = Vector3.up * 0.5f;
                lodGroup.size = 1f;
                var lods = new LOD[levelRoots.Count];
                for (int level = 0; level < levelRoots.Count; level++)
                {
                    float height = TransitionHeight(levelRoots.Count, level, requestedThresholds);
                    Renderer[] renderers = levelRoots[level].GetComponentsInChildren<Renderer>(true);
                    lods[level] = new LOD(height, renderers);
                }
                lodGroup.SetLODs(lods);
                lodGroup.RecalculateBounds();

                GameObject saved = PrefabUtility.SaveAsPrefabAsset(prefabRoot, outputPath);
                if (saved == null)
                    throw new IOException("Could not save normalized vegetation prefab: " + outputPath);
                return new ModelPrefabSet { prefab = saved };
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(prefabRoot);
            }
        }

        private static GameObject AddNormalizedLevel(Transform parent, GameObject source, string levelName, Scene scene)
        {
            GameObject instance = PrefabUtility.InstantiatePrefab(source, scene) as GameObject;
            if (instance == null)
                throw new InvalidOperationException("Could not instantiate imported vegetation model: " + source.name);
            instance.name = levelName;
            instance.transform.SetParent(parent, false);
            Bounds bounds = RendererBounds(instance);
            if (bounds.size.y <= 0.0001f)
                throw new InvalidOperationException("Imported vegetation model has no measurable height: " + source.name);

            // Normalize the complete imported hierarchy, retaining the model import's local orientation.
            Vector3 sourceScale = instance.transform.localScale;
            float unitScale = 1f / bounds.size.y;
            instance.transform.localScale = sourceScale * unitScale;
            bounds = RendererBounds(instance);
            instance.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);
            return instance;
        }

        private static float TransitionHeight(int count, int level, float[] requested)
        {
            if (count == 1) return requested[requested.Length - 1];
            if (count == 2) return level == 0 ? requested[0] : requested[requested.Length - 1];
            return requested[Mathf.Min(level, requested.Length - 1)];
        }

        private static void ApplyLod0Materials(Renderer[] renderers, Material[][] materialSets)
        {
            for (int i = 0; i < renderers.Length; i++)
                renderers[i].sharedMaterials = materialSets[i];
        }

        private static Material[] CopyInstancedMaterials(Material[] source, string modelBase)
        {
            var result = new Material[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                Material original = source[i];
                if (original == null) throw new InvalidOperationException("LOD0 vegetation has a null material.");
                AssetDatabase.TryGetGUIDAndLocalFileIdentifier(original, out string guid, out long localId);
                if (string.IsNullOrEmpty(guid))
                    throw new InvalidOperationException("Could not resolve the imported LOD0 material asset identity: " + original.name);

                string path = MaterialFolder + "/" + modelBase + "_" + guid + "_" + localId + ".mat";
                Material saved = AssetDatabase.LoadAssetAtPath<Material>(path);
                var copy = new Material(original) { name = modelBase + " " + original.name + " Instanced" };
                copy.enableInstancing = true;
                if (saved == null)
                {
                    AssetDatabase.CreateAsset(copy, path);
                    saved = copy;
                }
                else
                {
                    EditorUtility.CopySerialized(copy, saved);
                    UnityEngine.Object.DestroyImmediate(copy);
                    saved.enableInstancing = true;
                    EditorUtility.SetDirty(saved);
                }
                result[i] = saved;
            }
            return result;
        }

        private static int BuildMainTrees(Transform parent, GameObject prefab, List<Vector2> sites,
            Collider[] terrain, List<RouteBounds> routes)
        {
            var random = new System.Random(Seed + 1);
            int count = 0;
            foreach (Vector2 site in sites)
            {
                if (InWater(site.y) || NearRoute(routes, site.x, site.y, 2.2f)) continue;
                if (!TryGround(terrain, site.x, site.y, out Vector3 ground)) continue;
                float height = Range(random, 40f, 60f);
                float width = Range(random, 0.9f, 1.12f);
                GameObject tree = InstantiateVegetation(parent, prefab, ground,
                    new Vector3(height * width, height, height * width), Range(random, 0f, 360f), true);
                tree.name = "Approved playable redwood " + (++count).ToString("000");
                var trunk = tree.AddComponent<CapsuleCollider>();
                trunk.direction = 1;
                trunk.radius = 0.045f;
                trunk.height = 1f;
                trunk.center = new Vector3(0f, 0.5f, 0f);
            }
            return count;
        }

        private static int BuildPerimeterTrees(Transform parent, GameObject prefab, Collider[] terrain)
        {
            var random = new System.Random(Seed + 2);
            List<Vector2> sites = MakePerimeterTreeSites(random);
            int count = 0;
            foreach (Vector2 site in sites)
            {
                float y = PerimeterGroundHeight(terrain, site.x, site.y);
                float height = Range(random, 40f, 60f);
                float width = Range(random, 0.92f, 1.18f);
                GameObject tree = InstantiateVegetation(parent, prefab, new Vector3(site.x, y, site.y),
                    new Vector3(height * width, height, height * width), Range(random, 0f, 360f), false);
                tree.name = "Approved distant redwood " + (++count).ToString("000");
            }
            return count;
        }

        private static List<Vector2> MakePerimeterTreeSites(System.Random random)
        {
            var sites = new List<Vector2>(PerimeterTreeTarget);
            // Irregular staggered bands remain outside playable ground and use no collision at all.
            for (int side = -1; side <= 1; side += 2)
            for (int row = 0; row < 2; row++)
            for (float z = -42f + row * 5f; z < 181f; z += 12f + Range(random, 0f, 3.5f))
                sites.Add(new Vector2(side * (156f + row * 14f + Range(random, 0f, 3f)), z + Range(random, -2f, 2f)));

            for (int row = 0; row < 2; row++)
            for (float x = -190f + row * 5f; x < 191f; x += 12f + Range(random, 0f, 3.5f))
            {
                float jitteredX = x + Range(random, -2f, 2f);
                sites.Add(new Vector2(jitteredX, 178f + row * 14f + Range(random, 0f, 4f)));
                sites.Add(new Vector2(jitteredX, -65f - row * 14f - Range(random, 0f, 4f)));
            }
            return sites;
        }

        private static int BuildHeroFerns(Transform parent, GameObject prefab, Collider[] terrain,
            List<RouteBounds> routes)
        {
            var random = new System.Random(Seed + 3);
            int count = 0;
            for (float z = 13f; z < 61f && count < MaxHeroFerns; z += 1.5f)
            for (float x = -28f; x < 28f && count < MaxHeroFerns; x += 1.5f)
            {
                float px = x + Range(random, -0.22f, 0.22f);
                float pz = z + Range(random, -0.22f, 0.22f);
                if (NearRoute(routes, px, pz, 1.6f)) continue;
                if (!TryGround(terrain, px, pz, out Vector3 ground)) continue;
                float height = Range(random, 0.8f, 1.3f);
                InstantiateVegetation(parent, prefab, ground,
                    new Vector3(height * 1.1f, height, height * 1.1f), Range(random, 0f, 360f), false)
                    .name = "Approved hero fern " + (++count).ToString("0000");
            }
            return count;
        }

        private static int BuildForestScatter(Transform parent, GameObject prefab, Collider[] terrain,
            List<RouteBounds> routes)
        {
            var random = new System.Random(Seed + 4);
            int count = 0;
            for (int attempts = 0; count < ForestScatterAttempts && attempts < ForestScatterAttempts * 5; attempts++)
            {
                float x = Range(random, -142f, 142f);
                float z = Range(random, -22f, 162f);
                if (InWater(z) || (z < 14f && Mathf.Abs(x) < 25f) ||
                    (x > -30f && x < 30f && z > 12f && z < 62f) || NearRoute(routes, x, z, 1.8f)) continue;
                if (!TryGround(terrain, x, z, out Vector3 ground)) continue;
                float height = Range(random, 1.0f, 2.3f);
                InstantiateVegetation(parent, prefab, ground,
                    new Vector3(height * Range(random, 1.0f, 1.35f), height, height * Range(random, 1.0f, 1.35f)),
                    Range(random, 0f, 360f), false).name = "Approved forest fern " + (++count).ToString("000");
            }
            return count;
        }

        private static int BuildConcealmentPatches(Transform parent, Collider[] terrain, List<RouteBounds> routes)
        {
            Vector2[] patches = { new Vector2(-20f, 20f), new Vector2(20f, 20f), new Vector2(20f, 55f) };
            int count = 0;
            foreach (Vector2 point in patches)
            {
                if (NearRoute(routes, point.x, point.y, 3f)) continue;
                if (!TryGround(terrain, point.x, point.y, out Vector3 ground)) continue;
                var trigger = new GameObject("Approved dense fern concealment ");
                trigger.name += (++count).ToString("00");
                trigger.transform.SetParent(parent, false);
                trigger.transform.position = ground;
                var volume = trigger.AddComponent<BoxCollider>();
                volume.isTrigger = true;
                volume.center = new Vector3(0f, 0.7f, 0f);
                volume.size = new Vector3(6f, 1.4f, 6f);
                trigger.AddComponent<PrototypeGrass>();
            }
            return count;
        }

        private static int BuildRockCover(Transform parent, Collider[] terrain, List<RouteBounds> routes)
        {
            string[] paths = {
                "Assets/lineAcross_ENV.forest/Prefabs/RocksPreFabs/rock_1a.prefab",
                "Assets/lineAcross_ENV.forest/Prefabs/RocksPreFabs/rock_3a.prefab",
                "Assets/lineAcross_ENV.forest/Prefabs/RocksPreFabs/rock_5a.prefab"
            };
            var prefabs = new GameObject[paths.Length];
            for (int i = 0; i < paths.Length; i++)
            {
                prefabs[i] = AssetDatabase.LoadAssetAtPath<GameObject>(paths[i]);
                if (prefabs[i] == null) throw new FileNotFoundException("Existing forest rock prefab is missing.", paths[i]);
            }

            var rockRoot = new GameObject("Restored trail rock cover");
            rockRoot.transform.SetParent(parent, false);
            Vector2[] coverCenters = { new Vector2(-11f, 23f), new Vector2(20f, 22f), new Vector2(20f, 55f) };
            var random = new System.Random(Seed + 5);
            int placed = 0;
            foreach (Vector2 center in coverCenters)
            for (int i = 0; i < 4; i++)
            {
                float jitter = center.x < 0f ? 1.8f : 2.5f;
                float x = center.x + Range(random, -jitter, jitter);
                float z = center.y + Range(random, -jitter, jitter);
                if (NearRoute(routes, x, z, 2.5f) || !TryGround(terrain, x, z, out Vector3 ground)) continue;
                GameObject rock = PrefabUtility.InstantiatePrefab(prefabs[(placed + i) % prefabs.Length], rockRoot.transform) as GameObject;
                if (rock == null) continue;
                rock.name = "Trail rock cover " + (++placed).ToString("000");
                rock.transform.SetPositionAndRotation(ground, Quaternion.Euler(0f, Range(random, 0f, 360f), 0f));
                rock.transform.localScale = Vector3.one;
                Bounds bounds = RendererBounds(rock);
                float size = Range(random, 1.25f, 2.1f);
                Vector3 measured = bounds.size;
                Vector3 desired = new Vector3(size * 1.1f, size, size * 0.95f);
                rock.transform.localScale = Vector3.Scale(rock.transform.localScale, new Vector3(
                    desired.x / Mathf.Max(0.001f, measured.x), desired.y / Mathf.Max(0.001f, measured.y), desired.z / Mathf.Max(0.001f, measured.z)));
                bounds = RendererBounds(rock);
                rock.transform.position += Vector3.up * (ground.y - bounds.min.y);
                foreach (MeshFilter mesh in rock.GetComponentsInChildren<MeshFilter>(true))
                {
                    if (mesh.sharedMesh == null || mesh.GetComponent<Collider>() != null) continue;
                    mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
                }
            }
            return placed;
        }

        private static void DisableInvisiblePlaceholderRock(Scene scene)
        {
            GameObject placeholder = FindRoot(scene, "Rock cover");
            if (placeholder == null) return;
            // ForestHeroEnvironmentBuilder hid this primitive but left its box collider active. The
            // nearby authored rock-prefab cluster replaces it, so remove the invisible blocker.
            foreach (Collider collider in placeholder.GetComponentsInChildren<Collider>(true))
                collider.enabled = false;
        }

        private static GameObject InstantiateVegetation(Transform parent, GameObject prefab, Vector3 ground,
            Vector3 scale, float yaw, bool castShadows)
        {
            var instance = PrefabUtility.InstantiatePrefab(prefab, parent) as GameObject;
            if (instance == null) throw new InvalidOperationException("Could not instantiate normalized vegetation prefab: " + prefab.name);
            instance.transform.SetPositionAndRotation(ground, Quaternion.Euler(0f, yaw, 0f));
            instance.transform.localScale = scale;
            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                renderer.shadowCastingMode = castShadows ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }
            return instance;
        }

        private static void BuildPerimeterGroundSupport(Transform parent, Collider[] terrain)
        {
            Material ground = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/ForestEnvironment/Materials/ForestGround.mat");
            if (ground == null) throw new FileNotFoundException("Existing ForestGround material is required for perimeter support.");
            Directory.CreateDirectory(GroundMeshFolder);
            AssetDatabase.Refresh();
            var support = new GameObject("Perimeter ground support");
            support.transform.SetParent(parent, false);

            int ordinal = 0;
            for (float z = -105f; z < 225f; z += 55f)
            {
                float end = Mathf.Min(z + 55f, 225f);
                AddSupportQuad(support.transform, ground, terrain, "west_" + ordinal++, -205f, -150f, z, end);
                AddSupportQuad(support.transform, ground, terrain, "east_" + ordinal++, 150f, 205f, z, end);
            }
            ordinal = 0;
            for (float x = -150f; x < 150f; x += 55f)
            {
                float end = Mathf.Min(x + 55f, 150f);
                AddSupportQuad(support.transform, ground, terrain, "south_" + ordinal++, x, end, -105f, -32f);
                AddSupportQuad(support.transform, ground, terrain, "north_" + ordinal++, x, end, 170f, 225f);
            }
        }

        private static void AddSupportQuad(Transform parent, Material material, Collider[] terrain, string name,
            float minX, float maxX, float minZ, float maxZ)
        {
            Vector3[] vertices = {
                new Vector3(minX, PerimeterGroundHeight(terrain, minX, minZ), minZ),
                new Vector3(minX, PerimeterGroundHeight(terrain, minX, maxZ), maxZ),
                new Vector3(maxX, PerimeterGroundHeight(terrain, maxX, maxZ), maxZ),
                new Vector3(maxX, PerimeterGroundHeight(terrain, maxX, minZ), minZ)
            };
            int[] triangles = { 0, 1, 2, 0, 2, 3 };
            Vector2[] uv = {
                new Vector2(minX / 9f, minZ / 9f), new Vector2(minX / 9f, maxZ / 9f),
                new Vector2(maxX / 9f, maxZ / 9f), new Vector2(maxX / 9f, minZ / 9f)
            };
            var generated = new Mesh { name = "Perimeter support " + name };
            generated.vertices = vertices; generated.triangles = triangles; generated.uv = uv;
            generated.RecalculateNormals(); generated.RecalculateBounds();
            string path = GroundMeshFolder + "/Support_" + name + ".asset";
            Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null) { AssetDatabase.CreateAsset(generated, path); saved = generated; }
            else { EditorUtility.CopySerialized(generated, saved); EditorUtility.SetDirty(saved); UnityEngine.Object.DestroyImmediate(generated); }
            var go = new GameObject("Perimeter support tile " + name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = saved;
            var renderer = go.AddComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = true;
        }

        private static float PerimeterGroundHeight(Collider[] terrain, float x, float z)
        {
            const float outsideHeight = -0.075f;
            float sampleX = Mathf.Clamp(x, -150f, 150f);
            float sampleZ = Mathf.Clamp(z, -32f, 170f);
            if (!TryGround(terrain, sampleX, sampleZ, out Vector3 ground)) return outsideHeight;
            float sideBlend = Mathf.InverseLerp(150f, 205f, Mathf.Abs(x));
            float endBlend = z > 170f ? Mathf.InverseLerp(170f, 225f, z) :
                z < -32f ? Mathf.InverseLerp(-32f, -105f, z) : 0f;
            return Mathf.Lerp(ground.y, outsideHeight, Mathf.Max(sideBlend, endBlend));
        }

        private static List<Vector2> CollectTreeSites(Transform forest)
        {
            var result = new List<Vector2>();
            foreach (Transform child in forest)
            {
                if (!child.name.StartsWith(TreePrefix, StringComparison.Ordinal)) continue;
                // ForestCanopyBuilder raises some source tree roots; their XZ remain original placement.
                result.Add(new Vector2(child.position.x, child.position.z));
            }
            return result;
        }

        private static void DisableLegacyVegetation(Transform forest)
        {
            var deactivate = new List<GameObject>();
            foreach (Transform child in forest)
            {
                if (IsLegacyVegetation(child.name)) deactivate.Add(child.gameObject);
            }
            foreach (GameObject item in deactivate) item.SetActive(false);
        }

        private static bool IsLegacyVegetation(string name)
        {
            if (name.StartsWith(TreePrefix, StringComparison.Ordinal) ||
                name.StartsWith(TrunkPrefix, StringComparison.Ordinal)) return true;
            return name.IndexOf("fern", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("bush", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("grass", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("plant_", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("cycad", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void SetRootActive(Scene scene, string name, bool active)
        {
            GameObject root = FindRoot(scene, name);
            if (root != null) root.SetActive(active);
        }

        private static GameObject FindRoot(Scene scene, string name)
        {
            foreach (GameObject root in scene.GetRootGameObjects())
                if (root.name == name) return root;
            return null;
        }

        private static Collider[] FindTerrainColliders(Scene scene)
        {
            var result = new List<Collider>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (TerrainCollider terrain in root.GetComponentsInChildren<TerrainCollider>(true))
                    if (terrain.enabled && terrain.gameObject.activeInHierarchy) result.Add(terrain);
                foreach (MeshCollider mesh in root.GetComponentsInChildren<MeshCollider>(true))
                {
                    if (!mesh.enabled || !mesh.gameObject.activeInHierarchy || mesh.sharedMesh == null) continue;
                    if (mesh.name.IndexOf("shaped forest terrain", StringComparison.OrdinalIgnoreCase) >= 0) result.Add(mesh);
                }
            }
            return result.ToArray();
        }

        private static bool TryGround(Collider[] terrain, float x, float z, out Vector3 point)
        {
            var ray = new Ray(new Vector3(x, 1000f, z), Vector3.down);
            bool found = false;
            float nearest = float.MaxValue;
            point = default;
            foreach (Collider collider in terrain)
            {
                if (collider.Raycast(ray, out RaycastHit hit, 2000f) && hit.distance < nearest)
                {
                    nearest = hit.distance;
                    point = hit.point;
                    found = true;
                }
            }
            return found;
        }

        private static List<RouteBounds> FindRouteBounds(Scene scene)
        {
            var result = new List<RouteBounds>();
            var seen = new HashSet<int>();
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    if (!IsRouteObject(renderer.gameObject.name) || !seen.Add(renderer.gameObject.GetInstanceID())) continue;
                    AddRouteBounds(result, renderer.bounds);
                }
                foreach (Collider collider in root.GetComponentsInChildren<Collider>(true))
                {
                    if (!IsRouteObject(collider.gameObject.name) || !seen.Add(collider.gameObject.GetInstanceID())) continue;
                    AddRouteBounds(result, collider.bounds);
                }
            }
            return result;
        }

        private static bool IsRouteObject(string name)
        {
            return name.StartsWith("Dirt route -", StringComparison.OrdinalIgnoreCase) ||
                   name.IndexOf("road", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("bridge", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("turnout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   name.IndexOf("spur", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static void AddRouteBounds(List<RouteBounds> result, Bounds bounds)
        {
            result.Add(new RouteBounds {
                minX = bounds.min.x, maxX = bounds.max.x, minZ = bounds.min.z, maxZ = bounds.max.z
            });
        }

        private static bool NearRoute(List<RouteBounds> routes, float x, float z, float margin)
        {
            foreach (RouteBounds bounds in routes)
                if (x >= bounds.minX - margin && x <= bounds.maxX + margin &&
                    z >= bounds.minZ - margin && z <= bounds.maxZ + margin) return true;
            return false;
        }

        private static bool InWater(float z) => z > WaterMinZ && z < WaterMaxZ;

        private static GameObject LoadModel(string path, bool required)
        {
            GameObject model = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (model == null && required) throw new FileNotFoundException("Required working vegetation export is missing.", path);
            return model;
        }

        private static Bounds RendererBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0) throw new InvalidOperationException("Imported vegetation model has no renderers: " + root.name);
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds);
            return bounds;
        }

        private static float Range(System.Random random, float min, float max)
        {
            return Mathf.Lerp(min, max, (float)random.NextDouble());
        }
    }
}
