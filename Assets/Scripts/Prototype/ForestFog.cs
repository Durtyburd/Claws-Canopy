using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace ClawCanopy.Prototype
{
    /// <summary>Forest hollows in world metres. Both sight and the depth pass integrate
    /// the same parabolic density squared along a finite segment through each ellipsoid.</summary>
    internal static class ForestFog
    {
        internal static readonly Vector4[] Banks = {
            new(-109f,2.20f,107f,15f), new(97f,2.53f,7f,14f), new(-91f,2.47f,9f,15f)
        };
        private static readonly float[] ShelterSteps = { 3.5f, 4.5f, 6f, 7.5f };
        internal const float Height=6.5f, Density=.26f;
        internal static bool VisualsEnabled { get; set; } = true;
        private static float Primitive(float t,float q) =>
            t*(q*q+t*t*(.2f*t*t-2f*q/3f));

        internal static float Transmission(Vector3 from,Vector3 to)
        {
            Vector3 delta=to-from;
            float depth=0;
            foreach (var b in Banks)
            {
                if (Mathf.Min(from.x,to.x)>b.x+b.w || Mathf.Max(from.x,to.x)<b.x-b.w ||
                    Mathf.Min(from.z,to.z)>b.z+b.w || Mathf.Max(from.z,to.z)<b.z-b.w) continue;
                Vector3 p=from-(Vector3)b;
                Vector3 v=delta;
                p.y*=b.w/Height;
                v.y*=b.w/Height;
                float len=v.magnitude;
                if (len<.0001f) continue;
                v/=len;
                float centre=-Vector3.Dot(p,v);
                float q=1f-(p+v*centre).sqrMagnitude/(b.w*b.w);
                if (q<=0) continue;
                float r=Mathf.Sqrt(q);
                float lo=Mathf.Max(-r,-centre/b.w), hi=Mathf.Min(r,(len-centre)/b.w);
                if (hi>lo) depth+=b.w*(Primitive(hi,q)-Primitive(lo,q))*delta.magnitude/len;
            }
            return Mathf.Exp(-Density*depth);
        }

        // Only consider a short, supported approach that improves occlusion.
        // The caller owns search throttling and revalidation against current movement.
        internal static bool TryShelter(Vector3 feet,Vector3 observerEye,CharacterController motor,float sightHeight,out Vector3 goal)
        {
            goal=feet;
            if (!motor) return false;
            foreach (var b in Banks)
            {
                var toward=(Vector3)b-feet;
                toward.y=0;
                if (toward.sqrMagnitude>(b.w+8)*(b.w+8)) continue;
                Vector3 target=feet+Vector3.up*sightHeight;
                float before=Transmission(observerEye,target);
                if (before<=.35f) return true;
                foreach (float step in ShelterSteps)
                for (int i=0;i<3;i++)
                {
                    if (toward.sqrMagnitude<.01f) break;
                    var direction=Quaternion.AngleAxis(i==0 ? 0 : i==1 ? 32 : -32,Vector3.up)*toward.normalized;
                    var sample=feet+direction*Mathf.Min(step,toward.magnitude);
                    if (Vector3.Dot(sample-feet,observerEye-feet)>0 && (sample-observerEye).sqrMagnitude<25) continue;
                    if (Transmission(observerEye,sample+Vector3.up*sightHeight)>.35f ||
                        !ForestHabitat.CanStep(feet,sample,motor)) continue;
                    goal=sample;
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>One local camera surface renders the banks up to scene depth.
    /// Automatic cleanup follows the player camera across disconnects.</summary>
    internal sealed class ForestFogView : MonoBehaviour
    {
        private Material _material;
        private Mesh _mesh;
        private MeshRenderer _surface;
        private Camera _owner;
        private void OnEnable() => RenderPipelineManager.beginCameraRendering += SelectCamera;
        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= SelectCamera;
        private void SelectCamera(ScriptableRenderContext context, Camera current)
        {
            if (_surface) _surface.forceRenderingOff = current != _owner;
        }
        internal static void Attach(Camera camera)
        {
            var shader=Resources.Load<Shader>("ForestFog");
            if (!shader || !shader.isSupported) { Debug.LogError("Missing forest mist shader"); return; }
            camera.GetUniversalAdditionalCameraData().requiresDepthTexture=true;
            var go=new GameObject("Valley mist");
            go.transform.SetParent(camera.transform,false);
            go.transform.localPosition=Vector3.forward;
            var effect=go.AddComponent<ForestFogView>();
            effect._owner=camera;
            effect._mesh=new Mesh { name="Mist screen triangle",
                vertices=new[]{new Vector3(-1,-1),new Vector3(-1,3),new Vector3(3,-1)},
                triangles=new[]{0,1,2} };
            go.AddComponent<MeshFilter>().sharedMesh=effect._mesh;
            effect._material=new Material(shader);
            effect._material.SetVectorArray("_Banks",ForestFog.Banks);
            effect._material.SetFloat("_Height",ForestFog.Height);
            effect._material.SetFloat("_Density",ForestFog.Density);
            effect._surface=go.AddComponent<MeshRenderer>();
            effect._surface.shadowCastingMode=ShadowCastingMode.Off;
            effect._surface.receiveShadows=false;
            effect._surface.sharedMaterial=effect._material;
            effect._surface.allowOcclusionWhenDynamic=false;
        }
        private void LateUpdate()
        {
            bool near=false;
            foreach (var b in ForestFog.Banks)
                if ((transform.position-(Vector3)b).sqrMagnitude<100*100) { near=true; break; }
            _surface.enabled=near && ForestFog.VisualsEnabled;
        }
        private void OnDestroy() { Destroy(_material); Destroy(_mesh); }
    }
}
