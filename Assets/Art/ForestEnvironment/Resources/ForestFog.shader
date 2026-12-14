Shader "ClawCanopy/ValleyMist"
{
    SubShader
    {
        Tags { "RenderPipeline"="UniversalPipeline" "Queue"="Transparent-100" "RenderType"="Transparent" }
        Pass
        {
            Tags { "LightMode"="SRPDefaultUnlit" }
            Blend SrcAlpha OneMinusSrcAlpha
            Cull Off ZWrite Off ZTest Always
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            float4 _Banks[3];
            float _Height, _Density;
            float4 vert(float3 p:POSITION) : SV_POSITION { return float4(p.xy,0,1); }
            float primitive(float t,float q) { return t*(q*q+t*t*(.2*t*t-2*q/3)); }
            half4 frag(float4 pixel:SV_POSITION) : SV_Target
            {
                float2 uv=pixel.xy/_ScaledScreenParams.xy;
                float z=SampleSceneDepth(uv);
                #if !UNITY_REVERSED_Z
                z=lerp(UNITY_NEAR_CLIP_VALUE,1,z);
                #endif
                float3 end=ComputeWorldSpacePosition(uv,z,UNITY_MATRIX_I_VP);
                float3 v=end-_WorldSpaceCameraPos;
                float distanceM=length(v);
                float depth=0;
                [unroll] for(int i=0;i<3;i++)
                {
                    float4 b=_Banks[i];
                    float3 scale=float3(1,b.w/_Height,1);
                    float3 p=(_WorldSpaceCameraPos-b.xyz)*scale;
                    float3 dir=v*scale;
                    float len=max(.0001,length(dir));
                    dir/=len;
                    float centre=-dot(p,dir);
                    float3 nearest=p+dir*centre;
                    float q=1-dot(nearest,nearest)/(b.w*b.w);
                    float r=sqrt(saturate(q));
                    float lo=max(-r,-centre/b.w), hi=min(r,(len-centre)/b.w);
                    if(hi>lo) depth+=b.w*(primitive(hi,q)-primitive(lo,q))*distanceM/len;
                }
                if(depth<=0) return 0;
                float3 drift=_WorldSpaceCameraPos+normalize(v)*min(distanceM,11);
                float wave=sin(dot(drift,float3(.38,1.6,.14))+_Time.y*.23)
                    *sin(dot(drift,float3(-.12,1.1,.41))-_Time.y*.16);
                return half4(float3(.019,.036,.043)*(1+.14*wave),saturate(1-exp(-depth*_Density)));
            }
            ENDHLSL
        }
    }
}
