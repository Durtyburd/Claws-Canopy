using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>
    /// Local scenery for a ten metre cargo launcher. Build once under the scene's unscaled
    /// world root. The host controls receipts and damage separately. Only the red switch
    /// has collision, so the truck and cargo keep using the authored ground surface.
    /// </summary>
    internal sealed class OrbitalPadArt
    {
        private readonly Transform _crate;
        private readonly Transform[] _hinges = new Transform[4];
        private readonly Transform[] _lid = new Transform[2];
        private readonly Transform _jets;
        private readonly Light _beacon;
        private float _last = -1;

        // One shared palette across reconnects. Emission keeps the hazard markings legible
        // without putting a real-time light at every corner of the deck.
        private static Material _metal, _panel, _amber, _red, _exhaust;
        private static Material _warningText;
        private static Font _warningFont;

        // Only the cargo plate uses depth-tested text. Keep the built-in font
        // material intact for the other consoles, including after atlas rebuilds.
        private static void RefreshWarningAtlas(Font font)
        {
            if (_warningText && font && font == _warningFont)
                _warningText.mainTexture = font.material.mainTexture;
        }

        private static Material WarningMaterial(Font font)
        {
            if (!_warningText)
            {
                _warningText = new Material(Resources.Load<Shader>("CargoWarning"))
                {
                    name = "Cargo warning text", hideFlags = HideFlags.HideAndDontSave
                };
            }
            _warningFont = font;
            Font.textureRebuilt -= RefreshWarningAtlas;
            Font.textureRebuilt += RefreshWarningAtlas;
            RefreshWarningAtlas(font);
            return _warningText;
        }

        private static Material Paint(Color color, float glow = 0)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"))
            {
                color = color, enableInstancing = true, hideFlags = HideFlags.HideAndDontSave
            };
            mat.SetFloat("_Smoothness", 0.27f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color.linear * glow);
            return mat;
        }

        private static Transform Pivot(Transform parent, string name, Vector3 offset)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = offset;
            return t;
        }

        private static Transform Block(Transform parent, Vector3 offset, Vector3 size, Material finish, bool button = false)
        {
            var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.name = button ? "OrbitalButton" : "Plating";
            if (!button)
            {
                var collider = part.GetComponent<Collider>();
                collider.enabled = false;
                Object.Destroy(collider);
            }
            part.transform.SetParent(parent, false);
            part.transform.localPosition = offset;
            part.transform.localScale = size;
            part.GetComponent<Renderer>().sharedMaterial = finish;
            return part.transform;
        }

        internal OrbitalPadArt(Transform parent, Vector3 floorCenter)
        {
            if (!_metal)
            {
                _metal = Paint(new Color(0.18f, 0.23f, 0.27f), 0.12f);
                _panel = Paint(new Color(0.35f, 0.42f, 0.46f), 0.15f);
                _amber = Paint(new Color(1, 0.63f, 0.09f), 0.58f);
                _red = Paint(new Color(1, 0.045f, 0.015f), 1.5f);
                _exhaust = Paint(new Color(0.26f, 0.82f, 1), 3);
            }
            var root = Pivot(parent, "Orbital freight terminal", floorCenter);
            Block(root, new Vector3(0, -0.09f, 0), new Vector3(10, 0.2f, 10), _metal);
            _crate = Pivot(root, "Freight capsule", Vector3.zero);
            Block(_crate, new Vector3(0, -0.07f, 0), new Vector3(9.9f, 0.2f, 9.9f), _panel);
            _jets = Pivot(_crate, "Thrusters", Vector3.zero);

            for (int i = 0; i < 4; ++i)
            {
                var edge = Pivot(_crate, "Edge", Vector3.zero);
                edge.localRotation = Quaternion.Euler(0, 90 * i, 0);
                // Two perpendicular pairs stack at slightly different heights when flat.
                var wall = _hinges[i] = Pivot(edge, "Folding side", new Vector3(0, 0.066f + (i % 2) * 0.047f, 4.93f));
                Block(wall, new Vector3(0, 0, -2.44f), new Vector3(9.86f, 0.04f, 4.88f), _panel);
                Block(wall, new Vector3(0, 0.025f, -0.27f), new Vector3(9.8f, 0.01f, 0.48f), _metal);
                for (int k = -5; k <= 5; ++k)
                    Block(wall, new Vector3(k * 0.83f, 0.034f, -0.27f), new Vector3(0.34f, 0.008f, 0.48f), _amber)
                        .localRotation = Quaternion.Euler(0, 32, 0);
                Block(wall, new Vector3(0, -0.035f, -3.7f), new Vector3(9.8f, 0.04f, 0.23f), _amber);
                Block(wall, new Vector3(0, -0.04f, -1.3f), new Vector3(9.8f, 0.06f, 0.6f), _metal);
                var jet = Pivot(_jets, "Plume", Vector3.zero);
                jet.localRotation = edge.localRotation;
                Block(jet, new Vector3(3, -2, 3), new Vector3(1, 4, 1), _exhaust);
            }
            for (int i = 0; i < 2; ++i)
            {
                _lid[i] = Pivot(_crate, "Sliding seal", new Vector3(0, 4.98f, i == 0 ? -4.93f : 4.93f));
                Block(_lid[i], new Vector3(0, 0, i == 0 ? 2.47f : -2.47f), new Vector3(9.9f, 0.11f, 4.94f), _metal);
            }

            var console = Pivot(root, "Launch control", new Vector3(-5.7f, 0, -3.5f));
            Block(console, new Vector3(0, 0.53f, 0), new Vector3(0.52f, 1.06f, 0.52f), _metal);
            Block(console, new Vector3(0, 1.06f, 0), new Vector3(0.72f, 0.12f, 0.72f), _amber);
            Block(console, new Vector3(0, 1.23f, 0), new Vector3(0.56f, 0.22f, 0.56f), _red, true);
            _beacon = Pivot(console, "Launch indicator", Vector3.up * 1.55f).gameObject.AddComponent<Light>();
            _beacon.color = Color.red;
            _beacon.range = 3;
            _beacon.shadows = LightShadows.None;

            var sign = Pivot(console, "Warning", new Vector3(-0.39f, 0.68f, 0));
            sign.localRotation = Quaternion.Euler(0, 90, 0);
            Block(sign, Vector3.zero, new Vector3(1.45f, 0.52f, 0.05f), _metal);
            var text = Pivot(sign, "Keep clear", Vector3.back * 0.03f).gameObject.AddComponent<TextMesh>();
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.GetComponent<MeshRenderer>().sharedMaterial = WarningMaterial(text.font);
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.fontSize = 48;
            text.characterSize = 0.033f;
            text.color = new Color(1, 0.74f, 0.18f);
            text.text = "CARGO ONLY\nLETHAL LAUNCH";
            Animate(0);
        }

        /// <summary>Absolute seconds from launch. Zero restores the ready pad, including after interrupted launches.</summary>
        internal void Animate(float seconds)
        {
            float t = Mathf.Clamp(seconds, 0, 4);
            if (_last == t) return;
            _last = t;
            float angle = Mathf.SmoothStep(0, 90, t / 1.1f);
            foreach (var hinge in _hinges) hinge.localRotation = Quaternion.Euler(angle, 0, 0);
            float seal = Mathf.SmoothStep(0, 1, (t - 1.1f) / 0.4f);
            foreach (var lid in _lid)
            {
                lid.gameObject.SetActive(seal > 0);
                lid.localScale = new Vector3(1, 1, seal);
            }
            float burn = Mathf.Max(0, t - 1.5f);
            _crate.localPosition = Vector3.up * (45 * burn * burn);
            _jets.gameObject.SetActive(burn > 0);
            _beacon.intensity = t > 0 && t < 1.5f ? 3 + 2 * Mathf.Sin(t * 22) : 0.6f;
        }
    }
}
