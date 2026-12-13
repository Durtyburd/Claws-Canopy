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
            float2 basin : TEXCOORD1;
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

        half3 ForestAlbedo(float3 positionWS, float cameraDistance, half2 alignment)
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
            // Read blade and leaf detail close up, retaining broad patches at distance.
            half3 turf = SAMPLE_TEXTURE2D(_GrassTex, sampler_GrassTex, xz / 2.35).rgb;
            // Preserve leaf litter and soil colour near the camera. Mipmaps soften distant detail.
            grass = lerp(grass, turf * half3(0.58h,0.84h,0.42h), saturate(_TextureInfluence * 1.88h));

            // Paint stays inside the existing physical corridor; broad yards retain their footprint.
            float along = lerp(xz.y, xz.x, saturate(_RoadAxis.w));
            float across = lerp(xz.x - _RoadAxis.x, xz.y - _RoadAxis.y, saturate(_RoadAxis.w));
            if (alignment.y < -1.5h && _SurfaceKind > 0.5) across = alignment.x;
            float halfWidth = max(_RoadAxis.z, 1.0);
            float isTrail = 1.0 - step(12.01, halfWidth);
            // Global along-coordinate keeps the bend continuous between separately painted segments.
            float bend = (sin(along * 0.027 + 0.8) * 0.52 + sin(along * 0.061 - 0.4) * 0.24) * isTrail;
            float trailAcross = across - bend;
            float absAcross = abs(trailAcross);
            float roadNoise = ValueNoise(xz * 0.32 + 12.8);
            float shoulderNoise = ValueNoise(xz * 0.63 + 44.2);
            float shoulder = (mid - 0.5) * 0.65 + (shoulderNoise - 0.5) * 0.85;
            // Six-metre total dirt paint on the usual twelve-metre corridor leaves lush shoulders.
            float trailEdge = min(halfWidth - 0.15, max(1.25, halfWidth * 0.49 + shoulder * 1.34));
            float edge = lerp(halfWidth, trailEdge, isTrail);
            float coreHalfWidth = max(0.2, edge - lerp(0.65, 1.05, isTrail));
            float roadBlend = 1.0 - smoothstep(coreHalfWidth, edge, absAcross);
            float mottling = ValueNoise(xz * 1.25 + 61.4);
            half3 road = _SoilColor.rgb * (0.98 + 0.19 * roadNoise + 0.07 * (mottling - 0.5));
            half3 soilSample = SAMPLE_TEXTURE2D(_SoilTex, sampler_SoilTex, xz / 2.65).rgb;
            // Texture contributes grain without turning the entire haul road into a black strip.
            road *= lerp(half3(1,1,1), clamp(soilSample * 2.4h + 0.18h, 0.43h, 1.62h), saturate(_TextureInfluence * 2.7h));

            // Fine grit in compacted dirt fades before it aliases at distance.
            float grit = ValueNoise(xz * 18.0) - 0.5;
            float clay = ValueNoise(xz * 4.7 + 5.8) - 0.5;
            road *= 1.0 + (grit * 0.76 + clay * 0.49) * saturate(1.0 - cameraDistance / 22.0);

            // Uneven interrupted wheel ruts follow the bend. Yard paint remains free of road stripes.
            float trackCenter = 0.98 + (ValueNoise(float2(along * 0.12, 7.3)) - 0.5) * 0.14;
            float trackDistance = abs(absAcross - trackCenter);
            float trackWidth = 0.11 + roadNoise * 0.065;
            float tracks = (1.0 - smoothstep(trackWidth, trackWidth + 0.12, trackDistance)) * isTrail;
            float trackWear = 0.35 + 0.65 * smoothstep(0.25, 0.7, ValueNoise(float2(along * 0.28, trailAcross * 0.6)));
            road *= 1.0 - tracks * trackWear * 0.39;
            float centerGrass = 1.0 - smoothstep(0.17, 0.62, absAcross);
            road = lerp(road, grass, centerGrass * smoothstep(0.22, 0.70, roadNoise) * 0.82 * isTrail);
            // Small grass incursions break the boundary without cutting across the clear driving center.
            float edgeIntrusion = smoothstep(coreHalfWidth * 0.75, edge, absAcross)
                * smoothstep(0.46, 0.74, shoulderNoise) * 0.36 * isTrail;
            roadBlend *= 1.0 - edgeIntrusion;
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
            half2 basin : TEXCOORD3;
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
            output.basin = input.basin;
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
                    distance(GetCameraPositionWS(), input.positionWS), input.basin);
                // A noisy damp margin follows the bank elevation, never a rectangular decal.
                float3 pWS = input.positionWS;
                float detail = ValueNoise(pWS.xz * 3.5);
                half shore = (1.0h - step(0.5h, _SurfaceKind)) *
                    (1.0h - smoothstep(7.8,8.15,abs(pWS.z-70))) *
                    (1.0h - smoothstep(-0.46,-0.06,pWS.y + 0.11*(detail-0.5)));
                half3 silt = lerp(half3(0.052,0.038,0.026),half3(0.19,0.143,0.079),detail);
                surfaceData.albedo = lerp(surfaceData.albedo,silt,shore);
                surfaceData.metallic = 0.0h;
                surfaceData.specular = 0.0h;
                // UV1 stores dampness and a water flag only on baked basin geometry.
                // Meshes without UV1 may feed their regular UVs into this channel.
                half graded = step(0.5h, _SurfaceKind) * step(-1.5h, input.basin.y);
                half wet = max(shore * (1-smoothstep(-0.61,-0.24,pWS.y)), graded * saturate(input.basin.x));
                half pool = graded * step(0.5h, input.basin.y);
                surfaceData.albedo *= 1.0h - wet * 0.57h;
                surfaceData.albedo = lerp(surfaceData.albedo, half3(0.028h,0.031h,0.029h), pool);
                surfaceData.smoothness = lerp(0.08h, 0.29h, wet) + pool * 0.47h;
                if (pool > 0.5h)
                {
                    float2 p = input.positionWS.xz;
                    float2 drift = float2(0.12,0.23) * _Time.y;
                    float ripples = ValueNoise(p * float2(5,13) + drift) - 0.5;
                    float crosswind = ValueNoise(p * 8.0 - drift) - 0.5;
                    normalWS = normalize(normalWS + half3(crosswind * 0.022h, 0, ripples * 0.038h));
                }
                surfaceData.normalTS = half3(0.0h, 0.0h, 1.0h);
                half sky = pow(1.0h - saturate(dot(normalWS,viewDirectionWS)), 4.0h);
                surfaceData.emission = half3(0.001h,0.002h,0.004h) * pool * sky;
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
                // Soft sky floor on exposed dirt keeps the route legible through cloud cover.
                // Exclude underwater banks and let distance fog swallow the far road.
                half dirtSky = step(0.5h,_SurfaceKind) * smoothstep(-0.4,0.0,input.positionWS.y);
                half3 reflected = half3(0.0019h,0.0023h,0.0031h) + surfaceData.albedo*0.011h;
                color.rgb = MixFog(max(color.rgb,reflected*dirtSky), input.fogFactor);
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
