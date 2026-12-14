// Camera-space fill for the held prop only. The spot cannot illuminate its own
// housing, and the silhouette stays readable when all world lights are gone.
Shader "ClawCanopy/HeldTorch"
{
    Properties
    {
        _BaseMap ("Albedo", 2D) = "white" {}
        _BaseColor ("Finish",Color) = (1,1,1,1)
        _Glow ("Visibility",Float) = 0.2
        _Smoothness ("Sheen",Float) = 0.25
    }
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Tags { "LightMode"="UniversalForwardOnly" }
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_BaseMap);
            SAMPLER(sampler_BaseMap);
            CBUFFER_START(UnityPerMaterial)
                float4 _BaseColor;
                float4 _BaseMap_ST;
                float _Glow;
                float _Smoothness;
            CBUFFER_END
            struct Varyings { float4 clip : SV_POSITION; float3 normal : TEXCOORD0; float2 uv : TEXCOORD1; };
            Varyings Vert(float4 p : POSITION, float3 n : NORMAL, float2 uv : TEXCOORD0)
            {
                Varyings o;
                o.uv = TRANSFORM_TEX(uv, _BaseMap);
                o.clip = TransformObjectToHClip(p.xyz);
                o.normal = TransformWorldToViewDir(TransformObjectToWorldNormal(n));
                return o;
            }
            half4 Frag(Varyings i) : SV_Target
            {
                float3 n = normalize(i.normal);
                half key = saturate(dot(n,normalize(float3(-0.52,0.75,0.4))));
                half rim = pow(key,12)*_Smoothness;
                half3 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).rgb * _BaseColor.rgb;
                half3 tint = albedo*(_Glow*(0.38+key)+0.06);
                return half4(tint+rim*half3(0.10,0.15,0.19),1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Unlit/DEPTHNORMALSONLY"
        UsePass "Universal Render Pipeline/Unlit/DEPTHONLY"
    }
}
