// Local-only view model. PrototypePlayer owns power, lens and focus and calls Show
// after camera updates. No scene setup, collision, lights or networking on this mesh.
using UnityEngine;
using UnityEngine.Rendering;

namespace ClawCanopy.Prototype
{
    /// <summary>Short faceted field lamp with an extending focus collar and lens indicator.</summary>
    internal sealed class FieldTorch
    {
        private readonly GameObject _root;
        private readonly Transform _head;
        private readonly MeshRenderer _indicator;
        private readonly MeshRenderer _rim;

        // A single reusable mesh and palette survive local camera replacement on reconnect.
        private static Mesh _barrel;
        private static readonly System.Collections.Generic.Dictionary<Material,Material> Finishes = new();
        private static Material _rubber, _alloy, _brass, _dark, _red, _white;

        internal FieldTorch(Transform camera, GameObject fieldModel)
        {
            if (!_barrel) _barrel = MakeBarrel();
            if (!_rubber)
            {
                _rubber = Finish(new Color32(49,59,64,255), .19f, .2f);
                _alloy = Finish(new Color32(105,123,128,255), .16f, .42f);
                _brass = Finish(new Color32(217,133,51,255), .23f, .35f);
                _dark = Finish(new Color32(20,26,30,255), .15f, .12f);
                _red = Finish(new Color32(255,37,22,255), 1.2f, .4f);
                _white = Finish(new Color32(195,233,255,255), 1.1f, .4f);
            }

            _root = new GameObject("Field lamp");
            _root.transform.SetParent(camera,false);
            if (fieldModel) AddSurveyProp(_root.transform,fieldModel);
            var grip = new GameObject("Lamp").transform;
            grip.SetParent(_root.transform,false);
            // Metres in camera space. Even the nearest grip edge clears the 8 cm near plane.
            grip.localPosition = new Vector3(-.134f,-.124f,.176f);
            grip.localRotation = Quaternion.Euler(-5,7,0);
            Part(grip, "Grip", 0,.101f,.021f,_rubber);
            Part(grip, "Switch housing", .084f,.023f,.023f,_alloy);
            var mount = Part(grip, "Switch guard", .076f,.008f,.012f,_dark).transform;
            mount.localPosition += Vector3.up*.019f;
            mount.localRotation = Quaternion.Euler(-90,0,0);
            _indicator = Part(grip,"Lens indicator",.076f,.002f,.008f,_dark);
            _indicator.transform.localPosition += Vector3.up*.027f;
            _indicator.transform.localRotation = mount.localRotation;
            Part(grip, "Focus sleeve", .106f,.044f,.022f,_brass);

            _head = new GameObject("Focus collar").transform;
            _head.SetParent(grip,false);
            Part(_head, "Retainer", 0,.009f,.026f,_dark);
            Part(_head, "Bezel", .009f,.034f,.033f,_rubber);
            Part(_head, "Knurled band", .014f,.008f,.034f,_alloy);
            Part(_head, "Guard", .034f,.019f,.035f,_dark);
            _rim = Part(_head, "Filter ring", .041f,.003f,.036f,_dark);
            Show(false,false,true,.5f);
        }

        // Decorative first-person silhouette only. Shares the field visibility and
        // camera lifetime of the lamp, with no colliders or gameplay state.
        private static void AddSurveyProp(Transform parent, GameObject source)
        {
            var model=Object.Instantiate(source,parent,false).transform;
            model.localPosition=new Vector3(.133f,-.174f,.173f);
            model.localRotation=Quaternion.Euler(-4,-7,-3);
            model.localScale=Vector3.one*.56f;
            foreach(var part in model.GetComponentsInChildren<MeshRenderer>())
            {
                part.shadowCastingMode=ShadowCastingMode.Off;
                var original=part.sharedMaterial;
                if (!original || !original.HasProperty("_BaseMap")) continue;
                if (Finishes.TryGetValue(original,out var cached) && cached)
                {
                    part.sharedMaterial=cached;
                    continue;
                }
                var texture=original.GetTexture("_BaseMap");
                if (!texture) continue;
                // The local beam starts inside this view model. Use the same
                // camera-space fill as the lamp to keep texture detail intact.
                var tint=original.HasProperty("_BaseColor") ? original.GetColor("_BaseColor") : Color.white;
                var material=Finish(tint,.48f,.25f);
                material.SetTexture("_BaseMap",texture);
                material.SetTextureScale("_BaseMap",original.GetTextureScale("_BaseMap"));
                material.SetTextureOffset("_BaseMap",original.GetTextureOffset("_BaseMap"));
                part.sharedMaterial=Finishes[original]=material;
            }
        }

        /// <summary>Follow the actual eased beam focus, from zero (wide) to one (narrow).</summary>
        internal void Show(bool visible,bool powered,bool white,float focus)
        {
            if (_root.activeSelf != visible) _root.SetActive(visible);
            if (!visible) return;
            _head.localPosition = Vector3.forward*Mathf.Lerp(.11f,.136f,focus);
            var filter = powered ? (white ? _white : _red) : _dark;
            if (_indicator.sharedMaterial == filter) return;
            _indicator.sharedMaterial = filter;
            _rim.sharedMaterial = filter;
        }

        private static Material Finish(Color color,float glow,float smoothness)
        {
            var mat = new Material(Resources.Load<Shader>("FieldTorch"));
            mat.SetColor("_BaseColor",color);
            mat.SetFloat("_Smoothness",smoothness);
            mat.SetFloat("_Glow",glow);
            return mat;
        }

        // The cylinder extends from local z=0 to z=1. Children use an unscaled parent
        // for mounting dimensions in metres, independent of each part's radius.
        private static MeshRenderer Part(Transform parent,string name,float z,float length,float radius,Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent,false);
            go.transform.localPosition = Vector3.forward*z;
            go.transform.localScale = new Vector3(radius,radius,length);
            go.AddComponent<MeshFilter>().sharedMesh = _barrel;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        // Separate vertices at each edge keep flat faces and end caps under point lights.
        private static Mesh MakeBarrel()
        {
            const int sides = 12;
            var vertices = new Vector3[sides*12];
            for (int i=0; i<sides; i++)
            {
                float angle = (i+.5f)*Mathf.PI*2/sides;
                float next = angle+Mathf.PI*2/sides;
                Vector3 a = new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
                Vector3 b = new Vector3(Mathf.Cos(next),Mathf.Sin(next),0);
                Vector3 c = b+Vector3.forward, d = a+Vector3.forward;
                int j = i*12;
                vertices[j++] = a; vertices[j++] = b; vertices[j++] = c;
                vertices[j++] = a; vertices[j++] = c; vertices[j++] = d;
                vertices[j++] = Vector3.zero; vertices[j++] = b; vertices[j++] = a;
                vertices[j++] = Vector3.forward; vertices[j++] = d; vertices[j] = c;
            }
            var triangles = new int[vertices.Length];
            for (int i=0; i<triangles.Length; i++) triangles[i]=i;
            var mesh = new Mesh {name="Field lamp sleeve",vertices=vertices,triangles=triangles};
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
