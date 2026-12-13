using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.EditorTools
{
    /// <summary>Editor-only static visual batching. Does not copy colliders, scripts or lights.
    /// Mesh combining reduces renderer count; player profiling is still required.</summary>
    public sealed class ForestPrefabBatcher
    {
        private sealed class Batch
        {
            public Material source;
            public readonly List<CombineInstance> parts = new List<CombineInstance>();
        }
        private readonly string folder;
        private readonly SortedDictionary<string, Batch> batches = new SortedDictionary<string, Batch>();

        public ForestPrefabBatcher(string outputFolder)
        {
            folder = (outputFolder ?? "").Replace('\\', '/').TrimEnd('/');
            if (!folder.StartsWith("Assets/", StringComparison.Ordinal) || folder.Contains(".."))
                throw new ArgumentException("Output folder must be owned project content under Assets/.", nameof(outputFolder));
        }

        public void Add(GameObject prefab, Matrix4x4 placement)
        {
            if (prefab == null) return;
            Matrix4x4 rootInverse = prefab.transform.worldToLocalMatrix;
            HashSet<Renderer> excluded = LowerLods(prefab);
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                Mesh mesh = filter.sharedMesh;
                if (renderer == null || !renderer.enabled || excluded.Contains(renderer) || mesh == null || !Visible(filter.transform, prefab.transform)) continue;
                Material[] materials = renderer.sharedMaterials;
                Matrix4x4 matrix = placement * rootInverse * filter.transform.localToWorldMatrix;
                for (int sub = 0; sub < mesh.subMeshCount; sub++)
                {
                    if (materials.Length == 0) continue;
                    Material material = materials[Mathf.Min(sub, materials.Length - 1)];
                    if (material == null) continue;
                    string key = MaterialKey(material);
                    if (!batches.TryGetValue(key, out Batch batch))
                    {
                        batch = new Batch { source = material };
                        batches.Add(key, batch);
                    }
                    batch.parts.Add(new CombineInstance { mesh = mesh, subMeshIndex = sub, transform = matrix });
                }
            }
        }

        public static Bounds LocalBounds(GameObject prefab)
        {
            if (prefab == null) return new Bounds(Vector3.zero, Vector3.one);
            Bounds result = default;
            bool found = false;
            Matrix4x4 inverse = prefab.transform.worldToLocalMatrix;
            HashSet<Renderer> excluded = LowerLods(prefab);
            foreach (MeshFilter filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                MeshRenderer renderer = filter.GetComponent<MeshRenderer>();
                if (filter.sharedMesh == null || renderer == null || !renderer.enabled || excluded.Contains(renderer) || !Visible(filter.transform, prefab.transform)) continue;
                Bounds bounds = filter.sharedMesh.bounds;
                Matrix4x4 matrix = inverse * filter.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    Vector3 corner = bounds.center + Vector3.Scale(bounds.extents,
                        new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    Vector3 point = matrix.MultiplyPoint3x4(corner);
                    if (!found) { result = new Bounds(point, Vector3.zero); found = true; }
                    else result.Encapsulate(point);
                }
            }
            return found ? result : new Bounds(Vector3.zero, Vector3.one);
        }

        /// <summary>Fits visible height, centers XZ and grounds minimum Y. Width scales XZ only.</summary>
        public static Matrix4x4 Placement(GameObject prefab, Vector3 ground, float desiredHeight, float yaw, float widthFactor = 1f)
        {
            Bounds bounds = LocalBounds(prefab);
            float scale = Mathf.Max(0.001f, desiredHeight) / Mathf.Max(0.001f, bounds.size.y);
            Vector3 dimensions = new Vector3(scale * Mathf.Max(0.001f, widthFactor), scale, scale * Mathf.Max(0.001f, widthFactor));
            Vector3 anchor = new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
            return Matrix4x4.TRS(ground, Quaternion.Euler(0, yaw, 0), dimensions) * Matrix4x4.Translate(-anchor);
        }

        /// <summary>Placement matrices are world-space. Output objects stay correctly positioned under parent.</summary>
        public Renderer[] Save(Transform parent, string prefix, bool castShadows)
        {
            EnsureFolder(folder);
            var renderers = new List<Renderer>();
            string safePrefix = SafeName(prefix);
            foreach (KeyValuePair<string, Batch> entry in batches)
            {
                Batch batch = entry.Value;
                string id = Digest(entry.Key);
                Material material = SaveMaterial(batch.source, folder + "/ForestMaterial_" + id + ".mat");
                var combined = new Mesh { name = safePrefix + "_" + id };
                long vertices = 0;
                foreach (CombineInstance part in batch.parts) vertices += part.mesh.vertexCount;
                combined.indexFormat = vertices > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                combined.CombineMeshes(batch.parts.ToArray(), true, true, false);
                if (combined.vertexCount == 0) throw new InvalidOperationException("Prefab batch produced no geometry: " + safePrefix);
                combined.RecalculateBounds();
                string path = folder + "/" + safePrefix + "_" + id + ".asset";
                Mesh saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if (saved == null) { AssetDatabase.CreateAsset(combined, path); saved = combined; }
                else
                {
                    EditorUtility.CopySerialized(combined, saved);
                    EditorUtility.SetDirty(saved);
                    UnityEngine.Object.DestroyImmediate(combined);
                }
                var go = new GameObject(safePrefix + "_" + id);
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                go.transform.localScale = Vector3.one;
                go.transform.SetParent(parent, true);
                go.isStatic = true;
                go.AddComponent<MeshFilter>().sharedMesh = saved;
                MeshRenderer renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
                renderer.receiveShadows = true;
                renderers.Add(renderer);
            }
            AssetDatabase.SaveAssets();
            return renderers.ToArray();
        }

        private static HashSet<Renderer> LowerLods(GameObject prefab)
        {
            var excluded = new HashSet<Renderer>();
            var preferred = new HashSet<Renderer>();
            foreach (LODGroup group in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                LOD[] lods = group.GetLODs();
                for (int i = 0; i < lods.Length; i++)
                    foreach (Renderer renderer in lods[i].renderers)
                        if (renderer != null) { if (i == 0) preferred.Add(renderer); else excluded.Add(renderer); }
            }
            excluded.ExceptWith(preferred);
            return excluded;
        }

        private static bool Visible(Transform child, Transform root)
        {
            for (Transform current = child; current != null; current = current.parent)
            {
                if (!current.gameObject.activeSelf) return false;
                if (current == root) break;
            }
            return true;
        }

        private static Texture MainTexture(Material source)
        {
            Texture texture = source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null;
            if (texture == null && source.HasProperty("_MainTex")) texture = source.GetTexture("_MainTex");
            // Known vendor palette fallback when embedded FBX texture assignment is absent.
            if (texture == null && Legacy(source) && AssetDatabase.GetAssetPath(source).Replace('\\', '/').StartsWith("Assets/lineAcross_ENV.forest/", StringComparison.Ordinal))
                texture = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/lineAcross_ENV.forest/Textures/1024 palette.png");
            return texture;
        }
        private static Color MainColor(Material source)
        {
            if (Legacy(source) && AssetDatabase.GetAssetPath(source).Replace('\\', '/').StartsWith("Assets/lineAcross_ENV.forest/", StringComparison.Ordinal)
                && (source.HasProperty("_BaseMap") ? source.GetTexture("_BaseMap") : null) == null
                && (source.HasProperty("_MainTex") ? source.GetTexture("_MainTex") : null) == null) return Color.white;
            if (source.HasProperty("_BaseColor")) return source.GetColor("_BaseColor");
            return source.HasProperty("_Color") ? source.GetColor("_Color") : Color.white;
        }
        private static bool Legacy(Material source)
        {
            string shader = source.shader != null ? source.shader.name : "";
            return shader == "Standard" || shader.StartsWith("Legacy Shaders/", StringComparison.Ordinal)
                || shader.StartsWith("Nature/", StringComparison.Ordinal);
        }
        private static bool Palette(Material source)
        {
            string path = AssetDatabase.GetAssetPath(MainTexture(source));
            return path.IndexOf("1024 palette", StringComparison.OrdinalIgnoreCase) >= 0;
        }
        private static string MaterialKey(Material source)
        {
            Texture texture = MainTexture(source);
            string texturePath = AssetDatabase.GetAssetPath(texture);
            string sourcePath = AssetDatabase.GetAssetPath(source);
            // Standard palette materials differ only by embedded FBX identity; merge their visual contract.
            if (Palette(source) && (Legacy(source) || source.shader != null && source.shader.name == "Universal Render Pipeline/Lit"))
            {
                Color color = MainColor(source);
                Vector2 uvScale = source.HasProperty("_BaseMap") ? source.GetTextureScale("_BaseMap") : source.GetTextureScale("_MainTex");
                Vector2 uvOffset = source.HasProperty("_BaseMap") ? source.GetTextureOffset("_BaseMap") : source.GetTextureOffset("_MainTex");
                float clip = source.HasProperty("_AlphaClip") ? source.GetFloat("_AlphaClip") : source.IsKeywordEnabled("_ALPHATEST_ON") ? 1 : 0;
                float cutoff = source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f;
                return "palette|" + AssetDatabase.AssetPathToGUID(texturePath) + "|" + color.ToString("R") + "|" + uvScale.ToString("R")
                    + "|" + uvOffset.ToString("R") + "|" + clip.ToString(CultureInfo.InvariantCulture) + "|" + cutoff.ToString(CultureInfo.InvariantCulture)
                    + "|" + (Legacy(source) ? "legacy-to-urp|cull=" + (source.HasProperty("_Cull") ? source.GetFloat("_Cull") : 2).ToString(CultureInfo.InvariantCulture) : Regex.Replace(EditorJsonUtility.ToJson(source), "\"m_Name\":\"[^\"]*\"", "\"m_Name\":\"Palette\""));
            }
            // Preserve already valid URP/glTF/custom material contracts, including keywords and render state.
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(source, out string guid, out long localId);
            return "source|" + guid + "|" + localId + "|" + sourcePath + "|" + source.name;
        }
        private static Material SaveMaterial(Material source, string path)
        {
            Material generated;
            if (Legacy(source))
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null) throw new InvalidOperationException("URP Lit shader unavailable.");
                generated = new Material(shader);
                Texture texture = MainTexture(source);
                generated.SetTexture("_BaseMap", texture);
                generated.SetColor("_BaseColor", MainColor(source));
                string uv = source.HasProperty("_MainTex") ? "_MainTex" : "_BaseMap";
                generated.SetTextureScale("_BaseMap", source.GetTextureScale(uv));
                generated.SetTextureOffset("_BaseMap", source.GetTextureOffset(uv));
                generated.SetFloat("_Metallic", 0);
                generated.SetFloat("_Smoothness", 0);
                generated.SetFloat("_SpecularHighlights", 0);
                generated.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                if (source.IsKeywordEnabled("_ALPHATEST_ON"))
                {
                    generated.SetFloat("_AlphaClip", 1);
                    generated.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f);
                    generated.EnableKeyword("_ALPHATEST_ON");
                    generated.SetOverrideTag("RenderType", "TransparentCutout");
                    generated.renderQueue = 2450;
                }
                generated.SetFloat("_Cull", source.HasProperty("_Cull") ? source.GetFloat("_Cull") : 2);
            }
            else generated = new Material(source);
            generated.name = Path.GetFileNameWithoutExtension(path);
            generated.enableInstancing = true;
            Material saved = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (saved == null) { AssetDatabase.CreateAsset(generated, path); return generated; }
            EditorUtility.CopySerialized(generated, saved);
            EditorUtility.SetDirty(saved);
            UnityEngine.Object.DestroyImmediate(generated);
            return saved;
        }
        private static void EnsureFolder(string path)
        {
            string[] pieces = path.Split('/');
            string current = pieces[0];
            for (int i = 1; i < pieces.Length; i++)
            {
                string next = current + "/" + pieces[i];
                if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, pieces[i]);
                current = next;
            }
        }
        private static string SafeName(string name)
        {
            if (string.IsNullOrEmpty(name)) return "ForestBatch";
            var result = new StringBuilder();
            foreach (char c in name) result.Append(char.IsLetterOrDigit(c) || c == '_' || c == '-' ? c : '_');
            return result.ToString();
        }
        private static string Digest(string key)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(key));
                var result = new StringBuilder(24);
                for (int i = 0; i < 12; i++) result.Append(hash[i].ToString("x2"));
                return result.ToString();
            }
        }
    }
}
