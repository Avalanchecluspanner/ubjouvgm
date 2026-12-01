// Character skin and clothing (URP): metallic PBR + wrapped subsurface scattering + blood painted on the model.
// Property names match URP/Lit, so swapping a Lit material to this shader keeps its textures and values.
// Wounds are spheres in the mesh's rest pose (rest positions are baked into UV3 by CharacterBloodSkin), so
// stains stay glued to the skin through animation and ragdoll, spread as they age and run toward the feet.
Shader "Game/Character"
{
    Properties
    {
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        [MainTexture] _BaseMap ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "white" {}
        [Toggle] _UseMetallicMap ("Use Metallic Map", Float) = 0
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Smoothness ("Smoothness", Range(0, 1)) = 0.4
        _OcclusionMap ("Occlusion (G)", 2D) = "white" {}
        _OcclusionStrength ("Occlusion Strength", Range(0, 1)) = 1

        [Header(Subsurface scattering)]
        _SSSColor ("Scatter Color", Color) = (1, 0.25, 0.15, 1)
        _SSSStrength ("Scatter Strength", Range(0, 2)) = 0
        _SSSWrap ("Scatter Wrap", Range(0, 1)) = 0.5

        [Header(Blood)]
        _BloodColor ("Fresh Blood", Color) = (0.40, 0.008, 0.008, 1)
        _BloodDryColor ("Dried Blood", Color) = (0.13, 0.018, 0.014, 1)
        _BloodDryTime ("Seconds To Dry", Float) = 120

        // Read by the depth and shadow passes borrowed from URP/Lit.
        [HideInInspector] _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.5
        [HideInInspector] _Cull ("Cull", Float) = 2
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            #define MAX_WOUNDS 16

            TEXTURE2D(_BaseMap);            SAMPLER(sampler_BaseMap);
            TEXTURE2D(_BumpMap);            SAMPLER(sampler_BumpMap);
            TEXTURE2D(_MetallicGlossMap);   SAMPLER(sampler_MetallicGlossMap);
            TEXTURE2D(_OcclusionMap);       SAMPLER(sampler_OcclusionMap);

            CBUFFER_START(UnityPerMaterial)
                float4 _BaseMap_ST;
                half4 _BaseColor;
                half _BumpScale;
                half _UseMetallicMap;
                half _Metallic;
                half _Smoothness;
                half _OcclusionStrength;
                half4 _SSSColor;
                half _SSSStrength;
                half _SSSWrap;
                half4 _BloodColor;
                half4 _BloodDryColor;
                half _BloodDryTime;
                half _Cutoff;
                half _Cull;
            CBUFFER_END

            float _BloodTime;
            // xyz = wound centre in rest space, w = radius.
            float4 _WoundPos[MAX_WOUNDS];
            // x = spawn time, y = run speed, z = intensity, w = max run length.
            float4 _WoundData[MAX_WOUNDS];
            // xyz = rest-space "down", w = noise frequency in rest-space units.
            float4 _WoundDown;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 uv : TEXCOORD0;
                float3 restPos : TEXCOORD3;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                float3 restPos : TEXCOORD4;
                half fogFactor : TEXCOORD5;
            };

            float Hash13(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            float Noise3(float3 p)
            {
                float3 i = floor(p);
                float3 f = frac(p);
                f = f * f * (3 - 2 * f);
                float a = lerp(lerp(Hash13(i), Hash13(i + float3(1, 0, 0)), f.x),
                               lerp(Hash13(i + float3(0, 1, 0)), Hash13(i + float3(1, 1, 0)), f.x), f.y);
                float b = lerp(lerp(Hash13(i + float3(0, 0, 1)), Hash13(i + float3(1, 0, 1)), f.x),
                               lerp(Hash13(i + float3(0, 1, 1)), Hash13(i + float3(1, 1, 1)), f.x), f.y);
                return lerp(a, b, f.z);
            }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                output.restPos = input.restPos;
            #if !defined(_FOG_FRAGMENT)
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 albedo = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;
                half4 metalGloss = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv);
                half metallic = lerp(_Metallic, metalGloss.r, _UseMetallicMap);
                half smoothness = lerp(_Smoothness, metalGloss.a * _Smoothness, _UseMetallicMap);
                half occlusion = lerp(1, SAMPLE_TEXTURE2D(_OcclusionMap, sampler_OcclusionMap, input.uv).g, _OcclusionStrength);
                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);

                float3 down = _WoundDown.xyz;
                half blood = 0;
                half fresh = 0;
                for (int i = 0; i < MAX_WOUNDS; i++)
                {
                    float4 wound = _WoundPos[i];
                    float4 data = _WoundData[i];
                    float age = max(0, _BloodTime - data.x);
                    // The stain soaks outward for the first couple of seconds.
                    float radius = max(wound.w, 1e-5) * (1 + 0.6 * saturate(age * 0.4));

                    float3 d = input.restPos - wound.xyz;
                    float along = dot(d, down);
                    float3 lateral = d - along * down;

                    // Bleeding wounds run: points below the wound count as closer the longer it has bled,
                    // and the trail narrows as it gets away from the wound.
                    float run = min(data.y * age, data.w);
                    float below = max(along, 0);
                    along = along > 0 ? max(0, along - run) : along;
                    lateral *= lerp(1, 2.4, saturate(below / radius) * step(1e-6, run));

                    half m = (1 - saturate(length(lateral + along * down) / radius)) * data.z;
                    blood = max(blood, m);
                    fresh = max(fresh, m * saturate(1 - age / max(_BloodDryTime, 0.01)));
                }

                // Break the edge up so stains are ragged, not airbrushed circles.
                half grain = Noise3(input.restPos * _WoundDown.w);
                half mask = smoothstep(0.18, 0.5, blood + (grain - 0.5) * 0.3 * step(0.001, blood));
                half wet = saturate(fresh / max(blood, 1e-4));
                half3 bloodColor = lerp(_BloodDryColor.rgb, _BloodColor.rgb, wet) * lerp(1, 0.6, saturate(blood * 1.5));

                float3 bitangent = input.tangentWS.w * cross(input.normalWS.xyz, input.tangentWS.xyz);
                half3x3 tangentToWorld = half3x3(input.tangentWS.xyz, bitangent, input.normalWS.xyz);

                InputData inputData = (InputData)0;
                inputData.positionWS = input.positionWS;
                inputData.positionCS = input.positionCS;
                inputData.normalWS = NormalizeNormalPerPixel(TransformTangentToWorld(normalTS, tangentToWorld));
                inputData.viewDirectionWS = GetWorldSpaceNormalizeViewDir(input.positionWS);
            #if defined(MAIN_LIGHT_CALCULATE_SHADOWS)
                inputData.shadowCoord = TransformWorldToShadowCoord(input.positionWS);
            #endif
                inputData.fogCoord = InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor);
                inputData.bakedGI = SampleSH(inputData.normalWS);
                inputData.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(input.positionCS);
                inputData.shadowMask = half4(1, 1, 1, 1);

                SurfaceData surface = (SurfaceData)0;
                surface.albedo = lerp(albedo.rgb, bloodColor, mask);
                surface.metallic = lerp(metallic, 0, mask);
                surface.smoothness = lerp(smoothness, lerp(0.35, 0.88, wet), mask);
                surface.normalTS = normalTS;
                surface.occlusion = occlusion;
                surface.alpha = 1;

                half4 color = UniversalFragmentPBR(inputData, surface);

                // Subsurface scattering: light bleeding past the terminator, tinted by the blood under the skin.
                Light mainLight = GetMainLight(inputData.shadowCoord, inputData.positionWS, inputData.shadowMask);
                half ndl = dot(inputData.normalWS, mainLight.direction);
                half wrapped = saturate((ndl + _SSSWrap) / (1 + _SSSWrap));
                half scatter = max(0, wrapped - saturate(ndl)) * _SSSStrength * (1 - mask);
                color.rgb += surface.albedo * mainLight.color * _SSSColor.rgb
                             * (scatter * mainLight.distanceAttenuation * lerp(0.35, 1, mainLight.shadowAttenuation));

                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = 1;
                return color;
            }
            ENDHLSL
        }

        // Shadows, depth prepass, SSAO normals and motion vectors do not depend on blood: reuse URP/Lit's.
        UsePass "Universal Render Pipeline/Lit/ShadowCaster"
        UsePass "Universal Render Pipeline/Lit/DepthOnly"
        UsePass "Universal Render Pipeline/Lit/DepthNormals"
        UsePass "Universal Render Pipeline/Lit/MotionVectors"
    }
    FallBack "Universal Render Pipeline/Lit"
}
