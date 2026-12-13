// Runtime art for the ship and its four-seat forest shuttle. No Inspector setup.
// The session supplies world-space floor origins. Player interaction resolves the
// named colliders. Only the four action signs read the local keyboard layout.
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClawCanopy.Prototype
{
    internal sealed class OrbitalArt : MonoBehaviour
    {
        private static Material _metal, _screen;
        private static readonly Color Hull = new Color32(80, 99, 108, 255);
        private static readonly Color Steel = new Color32(177, 191, 187, 255);
        private static readonly Color Seal = new Color32(26, 38, 48, 255);
        private static readonly Color Orange = new Color32(243, 117, 38, 255);
        private static readonly Color Cyan = new Color32(121, 247, 243, 255);
        private static readonly Color Glass = new Color32(6, 14, 31, 255);

        /// <summary>Build once per scene under a unit-scale parent. Local +Z faces the hatch.</summary>
        internal static void Build(Transform parent, Vector3 podCenter, Vector3 shopCenter)
        {
            BuildPod(Root(parent, "Crew shuttle", podCenter));
            BuildShop(Root(parent, "Orbital supply deck", shopCenter));
        }

        private static Transform Root(Transform parent, string name, Vector3 center)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            root.SetPositionAndRotation(center, Quaternion.identity);
            return root;
        }

        private static void BuildPod(Transform root)
        {
            Box(root, "Deck", 0,-.08f,0, 7,.16f,6, Hull, true);
            Box(root, "Roof", 0,3.43f,0, 7,.24f,6, Hull, true);
            Box(root, "Aft bulkhead", 0,1.65f,-2.88f, 7,3.3f,.24f, Seal, true);
            foreach (int side in new[] {-1, 1})
            {
                Box(root, "Hull", side*3.36f,1.65f,0, .28f,3.3f,6, Steel, true);
                Box(root, "Hatch frame", side*3.08f,1.65f,2.8f, .66f,3.3f,.4f, Orange, true);
                Box(root, "Entry rail", side*2.72f,.012f,1.63f, .07f,.02f,2.7f, Orange);
                Box(root, "Window", side*3.2f,1.84f,-.6f, .06f,.92f,3.3f, Glass);
                Box(root, "Overhead rib", side*2.95f,3.05f,0, .86f,.45f,6, Seal)
                    .localRotation = Quaternion.Euler(0,0,side*45);
                Box(root, "Roof beacon", side*2.54f,3.7f,0, .24f,.34f,4.65f, Orange);
            }
            for (int i=0; i<4; i++)
            {
                float x = (i-1.5f)*1.5f;
                // A single gameplay hitbox spans cushion and back. Trim never intercepts the ray.
                var seat = Box(root, "OrbitalSeat"+i, x,.4f,-1, 1.14f,.28f,1.02f, Orange, true);
                var hit = seat.GetComponent<BoxCollider>();
                hit.center = Vector3.up * 1.5f;
                hit.size = new Vector3(1, 5.7f, 1);
                Box(root, "Seat mount", x,.15f,-1, .72f,.3f,.67f, Seal);
                Box(root, "Harness", x,1.03f,-1.46f, 1.14f,1.28f,.22f, Hull);
                Box(root, "Head rest", x,1.54f,-1.36f, .64f,.36f,.2f, Orange);
                Label(root, "0"+(i+1), x,1.05f,-1.33f,.34f, Color.white, 180);
            }

            // Keep both mesh and hitbox above a standing 1.8 m controller. Seated aim at 27 degrees still hits.
            var screen = Box(root, "OrbitalScreen", 0,2.62f,1.15f, 6,1.1f,.14f, Glass, true);
            // A focused white lamp at arm's length otherwise washes out both sides.
            if (!_screen)
            {
                _screen = new Material(_metal);
                _screen.SetFloat("_Smoothness",0);
                _screen.SetFloat("_SpecularHighlights",0);
                _screen.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                _screen.EnableKeyword("_EMISSION");
                _screen.SetColor("_EmissionColor",new Color(0.005f,0.014f,0.024f));
            }
            var face = screen.GetComponent<MeshRenderer>();
            face.sharedMaterial = _screen;
            face.SetPropertyBlock(null);
            _screen.SetColor("_BaseColor",Color.black);
            var panel = screen.GetComponent<BoxCollider>();
            panel.center = Vector3.zero;
            panel.size = Vector3.one;
            Box(root, "Display support", 0,3.1f,1.15f, 2,.48f,.1f, Hull);
            Box(root, "Signal line", 0,3.09f,1.07f, 5.85f,.035f,.03f, Cyan);
            Label(root, "RETURN TO ORBIT", 0,2.86f,1.06f,.39f,Cyan);
            ActionLabel(root, FieldAction.Use, "LAUNCH", 0,2.39f,1.06f,.31f,5.7f,.54f);
            Label(root, "04   /   CREW POD", 0,2.84f,1.24f,.43f,Color.white,180);
            Label(root, "BOARD   >   SELECT SEAT", 0,2.36f,1.24f,.27f,Cyan,180);
            Lamp(root, 0,2.9f,-.7f, 6, 10, new Color(.69f,.88f,1));
            Lamp(root, 0,2.7f,2.65f, 4, 3, new Color(1,.62f,.32f));
        }

        private static void BuildShop(Transform root)
        {
            Box(root, "Deck", 0,-.14f,0, 16,.28f,18, Hull, true);
            Box(root, "Ceiling", 0,5.14f,0, 16,.28f,18, Seal, true);
            Box(root, "Stern", 0,2.5f,-8.85f, 16,5,.3f, Steel, true);
            Box(root, "Observation port", 0,2.5f,8.85f, 16,5,.3f, Glass, true);
            // Local random stream leaves hunt generation untouched. Stars sit just inside
            // the dark window, avoiding distant geometry in the forest fog.
            var stars = new System.Random(718);
            for (int i=0; i<46; i++)
            {
                float size = i%5==0 ? .066f : .03f;
                float x = (float)stars.NextDouble()*14-7;
                float y = (float)stars.NextDouble()*2.9f+1.9f;
                Box(root, "Star", x,y,8.68f, size,size,.024f, Color.white);
            }
            for (int i=-4; i<=4; i++)
                Box(root, "Deck seam", 0,.003f,i*2, 15.8f,.005f,.034f, Seal);

            foreach (int side in new[] {-1, 1})
            {
                Box(root, "Bulkhead", side*7.85f,2.5f,0, .3f,5,18, Hull, true);
                Box(root, "Deck stripe", side*1.8f,.009f,0, .1f,.014f,17.6f, Orange);
                Box(root, "Monitor rail", side*7.63f,1.2f,0, .14f,.24f,17.6f, Orange);
                Box(root, "Overhead diffuser", side*3.8f,4.9f,0, .45f,.12f,16, Cyan);
                for (int i=-2; i<=2; i++)
                {
                    Box(root, "Rib", side*7.48f,2.5f,i*4, .48f,5,.45f, Seal, true);
                    Box(root, "Haunch", side*6.8f,4.27f,i*4, .62f,2.45f,.45f, Steel)
                        .localRotation = Quaternion.Euler(0,0,side*45);
                }
                float x = side*4.5f;
                Box(root, "Kiosk", x,.6f,5.7f, 4.3f,1.2f,1.55f, Steel, true);
                Box(root, "Counter", x,1.21f,5.7f, 4.47f,.17f,1.65f, Seal);
                Box(root, "Display", x,2.08f,6.27f, 4.22f,1.62f,.24f, Seal, true);
                Box(root, "Service band", x,.77f,4.91f, 4.27f,.18f,.04f, side<0 ? Orange : Cyan);
                Label(root, side<0 ? "MEDICAL" : "POWER", x,2.43f,6.13f,.42f,side<0 ? Orange : Cyan);
                ActionLabel(root, side<0 ? FieldAction.Buy : FieldAction.Service,
                    side<0 ? "HEALTH   $40" : "RECHARGE", x,1.84f,6.13f,.29f,3.96f,.74f);
                Lamp(root, x,3.5f,4, 9, 15, new Color(.82f,.91f,1));
                Lamp(root, x,3.5f,-4, 9, 12, new Color(1,.83f,.68f));
            }
            Box(root, "Departure console", 0,.7f,7, 3.8f,1.4f,1.2f, Seal, true);
            Box(root, "Departure display", 0,1.96f,7, 3.8f,1.12f,.2f, Hull, true);
            ActionLabel(root, FieldAction.Deploy, "DEPLOY", 0,1.96f,6.88f,.43f,3.54f,.96f);
            Label(root, "ORBITAL   /   SUPPLY", 0,3.98f,8.56f,.58f,Cyan);
        }

        // Primitive defaults fall back to the built-in shader in the Windows player.
        // Share one explicit URP material across the hull. Per-renderer tints avoid
        // allocating a material for every detail or modifying a shared project asset.
        private static Transform Box(Transform root, string name, float x,float y,float z,
            float width,float height,float depth, Color color, bool solid = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            var t = go.transform;
            t.SetParent(root,false);
            t.localPosition = new Vector3(x,y,z);
            t.localScale = new Vector3(width,height,depth);
            if (!solid)
            {
                var collider = go.GetComponent<BoxCollider>();
                collider.enabled = false;
                Object.Destroy(collider);
            }
            if (!_metal) _metal = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            go.GetComponent<MeshRenderer>().sharedMaterial = _metal;
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_BaseColor",color);
            tint.SetColor("_Color",color);
            go.GetComponent<MeshRenderer>().SetPropertyBlock(tint);
            return t;
        }

        private static TextMesh Label(Transform root,string caption,float x,float y,float z,
            float size,Color color,float yaw = 0)
        {
            var t = new GameObject(caption).transform;
            t.SetParent(root,false);
            t.localPosition = new Vector3(x,y,z);
            t.localRotation = Quaternion.Euler(0,yaw,0);
            var text = t.gameObject.AddComponent<TextMesh>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 64;
            text.characterSize = size*7.4f/64;
            text.color = color;
            text.text = caption;
            return text;
        }

        private TextMesh _text;
        private MeshRenderer _renderer;
        private FieldAction _action;
        private string _caption;
        private float _width, _height;
        private Key _key;
        private Keyboard _keyboard;

        // Dimensions are the available panel area in metres, excluding headers and margins.
        private static void ActionLabel(Transform root, FieldAction action, string caption,
            float x, float y, float z, float size, float width, float height)
        {
            var text = Label(root,caption,x,y,z,size,Color.white);
            text.richText = false;
            var sign = text.gameObject.AddComponent<OrbitalArt>();
            sign._text = text;
            sign._renderer = text.GetComponent<MeshRenderer>();
            sign._action = action;
            sign._caption = caption;
            sign._width = width;
            sign._height = height;
            sign.RefreshLabel();
        }

        // PrototypeDeliveryBay culls entire sign objects. AddComponent also calls
        // OnEnable before ActionLabel has supplied the text reference.
        private void OnEnable()
        {
            if (_text) RefreshLabel();
        }

        private void Update() => RefreshLabel();

        private void RefreshLabel()
        {
            var key = FieldKeys.For(_action);
            var keyboard = Keyboard.current;
            if (_key == key && _keyboard == keyboard) return;
            _key = key;
            _keyboard = keyboard;

            string nameOnKey = FieldKeys.Label(_action);
            string hint = _action == FieldAction.Use ? $"[ HOLD {nameOnKey} ]" : $"[ {nameOnKey} ]";
            _text.text = hint + "   " + _caption;
            var bounds = _renderer.localBounds.size;
            if (bounds.x > _width)
            {
                _text.text = hint + "\n" + _caption;
                bounds = _renderer.localBounds.size;
            }
            // Local bounds ignore the previous scale, so restoring defaults restores size too.
            float scale = Mathf.Min(1f, Mathf.Min(_width / Mathf.Max(.001f,bounds.x),
                _height / Mathf.Max(.001f,bounds.y)));
            _text.transform.localScale = Vector3.one * scale;
        }

        private static void Lamp(Transform root,float x,float y,float z,float range,float power,Color color)
        {
            var lamp = new GameObject("Cabin light").AddComponent<Light>();
            lamp.transform.SetParent(root,false);
            lamp.transform.localPosition = new Vector3(x,y,z);
            lamp.type = LightType.Point;
            lamp.shadows = LightShadows.None;
            lamp.range = range;
            lamp.intensity = power;
            lamp.color = color;
        }
    }
}
