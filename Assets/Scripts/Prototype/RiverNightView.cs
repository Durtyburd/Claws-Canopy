using UnityEngine;

namespace ClawCanopy.Prototype
{
    /// <summary>One local view per process. Cache the forest lighting so immersion and
    /// passing clouds can fade out smoothly without changing later scenes or the shop.</summary>
    internal sealed class RiverNightView
    {
        private readonly Camera _view;
        private readonly Light _moon;
        private readonly float _moonPower, _airDensity, _far;
        private readonly Color _sky, _ambient, _background;
        private float _wet, _dark;
        private static readonly int SkyFade = Shader.PropertyToID("_ForestSkyFade");
        internal bool PreviewDarkness;
        internal float Immersion => _wet;

        internal RiverNightView(Camera camera)
        {
            _view=camera;
            _airDensity=RenderSettings.fogDensity;
            _ambient=RenderSettings.ambientLight;
            _sky=RenderSettings.fogColor;
            _background=camera.backgroundColor;
            _far=camera.farClipPlane;
            foreach (var light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type==LightType.Directional && light.enabled)
                {
                    _moon=light;
                    _moonPower=light.intensity;
                    break;
                }
        }

        // Distances are metres. The water plane is opaque. Start the transition
        // just before the near clip plane intersects the surface, including crouch.
        internal static float Submerged(Vector3 eye)
        {
            if (Mathf.Abs(eye.x)>150 || Mathf.Abs(eye.z-70)>8) return 0;
            return Mathf.SmoothStep(0,1,Mathf.InverseLerp(-0.54f,-0.79f,eye.y));
        }

        internal void Tick(PrototypeRun run)
        {
            float wet=Submerged(_view.transform.position);
            float dark=0;
            if (run && run.IsNightActive)
            {
                // Three short, shared moonless periods during a 20-minute night.
                float seconds=Mathf.Abs(Mathf.Repeat(run.SecondsRemaining,400)-200);
                dark=PreviewDarkness ? 1 : Mathf.SmoothStep(0,1,Mathf.InverseLerp(29,11,seconds));
            }
            if (wet==_wet && dark==_dark) return;
            Apply(wet,dark);
        }

        internal void Restore() => Apply(0,0);

        private void Apply(float wet,float dark)
        {
            _wet=wet;
            _dark=dark;
            float shade=Mathf.Max(wet,dark);
            Shader.SetGlobalFloat(SkyFade,shade);
            if (_moon) _moon.intensity=_moonPower*(1-shade);
            RenderSettings.ambientLight=Color.Lerp(_ambient,Color.black,shade);
            Color air=Color.Lerp(_sky,Color.black,dark);
            RenderSettings.fogColor=Color.Lerp(air,new Color(0.002f,0.009f,0.012f),wet);
            RenderSettings.fogDensity=Mathf.Lerp(_airDensity,0.72f,wet*wet);
            if (!_view) return;
            _view.backgroundColor=shade==0 ? _background : RenderSettings.fogColor;
            // A physical cutoff also hides emissive signs and objects ignoring fog.
            _view.farClipPlane=1f/Mathf.Lerp(1f/_far,1f/3.2f,wet*wet);
        }
    }
}
