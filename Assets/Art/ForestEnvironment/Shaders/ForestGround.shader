// Low-poly forest ground and road surface with lightly blended original-terrain grass/soil textures.
// World-space color patches and subdued pebbles
// give broad terrain variation without stretched UVs; road shoulders fade back into the same forest grass.
// Uses URP's regular lighting so moon shadows, local spotlights, fog and clustered additional lights work.
Shader "ClawCanopy/ForestGround"
{
    Properties
    {
        _BaseColor ("Forest Grass", Color) = (0.23, 0.36, 0.13, 1)
        _SoilColor ("Earthy Soil", Color) = (0.44, 0.29, 0.15, 1)
        _PatchColor ("Lush Grass", Color) = (0.30, 0.43, 0.16, 1)
        [Enum(Ground,0,Road,1)] _SurfaceKind ("Surface Kind", Float) = 0
        _RoadAxis ("Road Axis: center X, center Z, half width, along X", Vector) = (0, 0, 6, 1)
        _GrassTex ("Original Terrain Grass", 2D) = "white" {}
        _SoilTex ("Original Terrain Soil", 2D) = "white" {}
        _TextureInfluence ("Original Texture Influence", Range(0,1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        LOD 200

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            half4 _SoilColor;
            half4 _PatchColor;
            float _SurfaceKind;
            float4 _RoadAxis;
            float _TextureInfluence;
        CBUFFER_END
        TEXTURE2D(_GrassTex); SAMPLER(sampler_GrassTex);
        TEXTURE2D(_SoilTex); SAMPLER(sampler_SoilTex);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS : NORMAL;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float Hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float ValueNoise(float2 p)
        {
            float2 cell = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = Hash21(cell);
            float b = Hash21(cell + float2(1.0, 0.0));
            float c = Hash21(cell + float2(0.0, 1.0));
            float d = Hash21(cell + float2(1.0, 1.0));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        half3 ForestAlbedo(float3 positionWS, float cameraDistance)
        {
            float2 xz = positionWS.xz;
            float broad = ValueNoise(xz * 0.045 + 7.1);
            float mid = ValueNoise(xz * 0.14 + 29.7);
            float variation = broad * 0.72 + mid * 0.28;

            half3 grass = lerp(_BaseColor.rgb, _PatchColor.rgb,
                smoothstep(0.33, 0.76, variation) * 0.64);
            float worn = ValueNoise(xz * 0.075 + 83.4);
            grass = lerp(grass, _SoilColor.rgb, smoothstep(0.55, 0.83, worn) * 0.68);
            grass *= 0.90 + 0.18 * variation;
            grass *= lerp(half3(1,1,1), SAMPLE_TEXTURE2D(_GrassTex, sampler_GrassTex, xz / 5.0).rgb * 2.0h, _TextureInfluence);

            // The mesh sets the surface length; the shader's axis is infinite along the road direction.
            // Axis.w=1 means the road runs along world X, so world Z measures its across-road distance.
            float across = lerp(xz.x - _RoadAxis.x, xz.y - _RoadAxis.y, saturate(_RoadAxis.w));
            float halfWidth = max(_RoadAxis.z, 1.0);
            // Vary only the painted shoulder. Preserve the physical haul corridor and wide yard.
            float shoulder = (mid - 0.5) * 1.4 + (broad - 0.5) * 1.8;
            float edge = halfWidth > 12.0 ? halfWidth : clamp(halfWidth * 0.72 + shoulder, 2.6, halfWidth);
            float coreHalfWidth = max(0.2, edge - 1.65);
            float absAcross = abs(across);
            float roadBlend = 1.0 - smoothstep(coreHalfWidth, edge, absAcross);
            float roadNoise = ValueNoise(xz * 0.32 + 12.8);
            half3 road = _SoilColor.rgb * (0.91 + 0.16 * roadNoise);
            road *= lerp(half3(1,1,1), SAMPLE_TEXTURE2D(_SoilTex, sampler_SoilTex, xz / 15.0).rgb * 2.0h, _TextureInfluence);

            // Packed twin tire marks with a thin grass seam keep the road readable at night.
            float trackDistance = abs(absAcross - (1.05 + 0.25 * shoulder));
            float tracks = 1.0 - smoothstep(0.12, 0.24, trackDistance);
            road *= 1.0 - tracks * 0.22;
            float centerGrass = 1.0 - smoothstep(0.075, 0.19, absAcross);
            road = lerp(road, grass, centerGrass * smoothstep(0.38, 0.75, roadNoise) * 0.58);
            half3 color = _SurfaceKind > 0.5 ? lerp(grass, road, roadBlend) : grass;

            // Sparse fine pebbles are camera-faded to avoid distant shimmer and dense stippling.
            float pebbleFade = saturate(1.0 - cameraDistance / 40.0);
            float2 pebbleCell = floor(xz * 2.8);
            float2 pebbleLocal = frac(xz * 2.8) - 0.5;
            float pebbleSeed = Hash21(pebbleCell + 17.2);
            float radius = 0.085 + 0.045 * pebbleSeed;
            float pebbleShape = 1.0 - smoothstep(radius - 0.035, radius + 0.035, length(pebbleLocal));
            float pebble = pebbleShape * step(0.91, pebbleSeed) * pebbleFade;
            color = lerp(color, color * 0.68 + _SoilColor.rgb * 0.32, pebble * 0.45);
            return color;
        }

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float3 positionWS : TEXCOORD0;
            half3 normalWS : TEXCOORD1;
            half fogFactor : TEXCOORD2;
            UNITY_VERTEX_INPUT_INSTANCE_ID
            UNITY_VERTEX_OUTPUT_STEREO
        };

        Varyings ForestVertex(Attributes input)
        {
            Varyings output = (Varyings)0;
            UNITY_SETUP_INSTANCE_ID(input);
            UNITY_TRANSFER_INSTANCE_ID(input, output);
            UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);
            VertexPositionInputs vertexInput = GetVertexPositionInputs(input.positionOS.xyz);
            output.positionCS = vertexInput.positionCS;
            output.positionWS = vertexInput.positionWS;
            output.normalWS = TransformObjectToWorldNormal(input.normalOS);
            output.fogFactor = ComputeFogFactor(vertexInput.positionCS.z);
            return output;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            // No GBuffer pass: ForwardOnly also draws these surfaces with the project's deferred
            // PC renderer. UniversalForward alone silently omitted terrain and roads in that path.
            Tags { "LightMode"="UniversalForwardOnly" }
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ForestVertex
            #pragma fragment ForestFragment
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/SurfaceData.hlsl"

            half4 ForestFragment(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                float3 viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);

                SurfaceData surfaceData = (SurfaceData)0;
                surfaceData.albedo = ForestAlbedo(input.positionWS,
                    distance(GetCameraPositionWS(), input.positionWS));
                surfaceData.metallic = 0.0h;
                surfaceData.specular = 0.0h;
                surfaceData.smoothness = 0.08h;
                surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
                surfaceData.emission = 0.0h;
                surfaceData.occlusion = 1.0h;
                surfaceData.alpha = 1.0h;
                surfaceData.clearCoatMask = 0.0h;
                surfaceData.clearCoatSmoothness = 0.0h;

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = normalWS;
                inputData.viewDirectionWS = viewDirectionWS;
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
                inputData.fogCoord = input.fogFactor;
                inputData.vertexLighting = 0.0h;
                inputData.bakedGI = SampleSH(normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1.0h, 1.0h, 1.0h, 1.0h);

                half4 color = UniversalFragmentPBR(inputData, surfaceData);
                color.rgb = MixFog(color.rgb, input.fogFactor);
                return color;
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode"="ShadowCaster" }
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex ShadowVertex
            #pragma fragment ShadowFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            float3 _LightPosition;

            float4 ShadowVertex(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                return positionCS;
            }
            half4 ShadowFragment() : SV_Target { return 0; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode"="DepthOnly" }
            ZWrite On
            ColorMask R
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthVertex
            #pragma fragment DepthFragment
            #pragma multi_compile_instancing
            float4 DepthVertex(Attributes input) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(input);
                return TransformObjectToHClip(input.positionOS.xyz);
            }
            half DepthFragment() : SV_Target { return 0.0h; }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode"="DepthNormals" }
            ZWrite On
            Cull Back

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex DepthNormalsVertex
            #pragma fragment DepthNormalsFragment
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Packing.hlsl"

            struct DepthNormalsVaryings
            {
                float4 positionCS : SV_POSITION;
                half3 normalWS : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            DepthNormalsVaryings DepthNormalsVertex(Attributes input)
            {
                DepthNormalsVaryings output = (DepthNormalsVaryings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, output);
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.normalWS = TransformObjectToWorldNormal(input.normalOS);
                return output;
            }

            half4 DepthNormalsFragment(DepthNormalsVaryings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                half3 normalWS = NormalizeNormalPerPixel(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remappedOctNormalWS = saturate(octNormalWS * 0.5 + 0.5);
                    half3 packedNormalWS = PackFloat2To888(remappedOctNormalWS);
                    return half4(packedNormalWS, 0.0h);
                #else
                    return half4(normalWS, 0.0h);
                #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
