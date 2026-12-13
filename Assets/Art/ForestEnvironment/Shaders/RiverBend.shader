// Opaque river surface. World-space ripples keep the current independent of the bed UVs.
Shader "ClawCanopy/RiverBend"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float _ForestSkyFade;
            struct Varyings { float4 clip : SV_POSITION; float3 world : TEXCOORD0; half fog : TEXCOORD1; };
            Varyings Vert(float4 p : POSITION)
            {
                Varyings o;
                o.world = TransformObjectToWorld(p.xyz);
                o.clip = TransformWorldToHClip(o.world);
                o.fog = ComputeFogFactor(o.clip.z);
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float2 p = i.world.xz;
                float t = _Time.y;
                float curl = sin(p.x*2.7 + p.y*1.1 - t) + 0.4*sin(p.x*5.6 + t);
                float wave = sin(p.y*8 + curl) + 0.55*sin(p.y*16 + p.x*2.4 - t*1.8 + curl);
                half glint = smoothstep(1.29,1.53,wave) * saturate(0.4 + 0.6*sin(p.x*4.9+p.y*1.4-t));
                half grazing = pow(1.0 - saturate(GetWorldSpaceNormalizeViewDir(i.world).y), 4);
                half3 c = lerp(half3(0.009,0.032,0.036), half3(0.045,0.09,0.12), grazing);
                return half4(MixFog((c * 0.11h + glint * half3(0.024,0.035,0.05)) * (1-_ForestSkyFade), ComputeFogFactor(TransformWorldToHClip(i.world).z)),1);
            }
            ENDHLSL
        }
    }
}
