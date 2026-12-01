// Stuck blood and floor pools (URP). One material per batch = one draw call per batch.
// Lit like any other surface: main light with shadows, additional lights, reflections, fog.
// Each quad picks one of the 500 variants in _BloodArray (texcoord1.y); texcoord1.x is its spawn time, so
// blood goes from wet to dry without the mesh being touched again.
Shader "Game/Blood Surface"
{
    Properties
    {
        [NoScaleOffset] _BloodArray ("Blood Variants (height field)", 2DArray) = "" {}
        _FreshColor ("Fresh Blood", Color) = (0.32, 0.006, 0.006, 1)
        _DryColor ("Dried Blood", Color) = (0.085, 0.012, 0.010, 1)
        _DryTime ("Seconds To Dry", Float) = 150
        _WetSmoothness ("Wet Smoothness", Range(0, 1)) = 0.92
        _DrySmoothness ("Dry Smoothness", Range(0, 1)) = 0.3
        _NormalStrength ("Thickness Relief", Range(0, 8)) = 3
        _Opacity ("Opacity", Range(0, 1)) = 0.95
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-100" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma target 3.5
            #pragma require 2darray
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D_ARRAY(_BloodArray);
            SAMPLER(sampler_BloodArray);

            CBUFFER_START(UnityPerMaterial)
                float4 _BloodArray_TexelSize;
                half4 _FreshColor;
                half4 _DryColor;
                half _DryTime;
                half _WetSmoothness;
                half _DrySmoothness;
                half _NormalStrength;
                half _Opacity;
            CBUFFER_END

            float _BloodTime;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                half4 color : COLOR;
                float2 uv : TEXCOORD0;
                float2 data : TEXCOORD1;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 tangentWS : TEXCOORD3;
                half4 color : TEXCOORD4;
                float2 data : TEXCOORD5;
                half fogFactor : TEXCOORD6;
            };

            // Stored value s = saturate(field / 2); blood starts at s = 0.2.
            half Coverage(half s) { return smoothstep(0.165, 0.235, s); }
            half Thickness(half s) { return saturate((s - 0.2) / 0.55); }

            Varyings Vert(Attributes input)
            {
                Varyings output = (Varyings)0;
                VertexPositionInputs position = GetVertexPositionInputs(input.positionOS.xyz);
                VertexNormalInputs normal = GetVertexNormalInputs(input.normalOS, input.tangentOS);
                output.positionCS = position.positionCS;
                output.positionWS = position.positionWS;
                output.normalWS = normal.normalWS;
                output.tangentWS = half4(normal.tangentWS, input.tangentOS.w * GetOddNegativeScale());
                output.uv = input.uv;
                output.color = input.color;
                output.data = input.data;
            #if !defined(_FOG_FRAGMENT)
                output.fogFactor = ComputeFogFactor(position.positionCS.z);
            #endif
                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float slice = input.data.y;
                float2 texel = max(_BloodArray_TexelSize.xy, float2(1.0 / 256.0, 1.0 / 256.0)) * 1.5;
                half s = SAMPLE_TEXTURE2D_ARRAY(_BloodArray, sampler_BloodArray, input.uv, slice).r;
                half sx = SAMPLE_TEXTURE2D_ARRAY(_BloodArray, sampler_BloodArray, input.uv + float2(texel.x, 0), slice).r;
                half sy = SAMPLE_TEXTURE2D_ARRAY(_BloodArray, sampler_BloodArray, input.uv + float2(0, texel.y), slice).r;
                half coverage = Coverage(s);
                half thickness = Thickness(s);
                half hx = Thickness(sx);
                half hy = Thickness(sy);

                half wet = saturate(1 - (_BloodTime - input.data.x) / max(_DryTime, 0.01));

                // Thin edges stay bright red, thick centres go almost black; drying browns everything.
                half3 blood = lerp(_DryColor.rgb, _FreshColor.rgb, wet) * lerp(1.3, 0.5, thickness);

                // Raised meniscus from the thickness gradient, so wet blood catches highlights along its rim.
                half3 normalTS = normalize(half3((thickness - hx) * _NormalStrength, (thickness - hy) * _NormalStrength, 1));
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
                surface.albedo = blood * input.color.rgb;
                surface.metallic = 0;
                surface.smoothness = lerp(_DrySmoothness, _WetSmoothness, wet * saturate(0.4 + thickness * 2));
                surface.normalTS = normalTS;
                surface.occlusion = 1;
                surface.alpha = coverage * input.color.a * _Opacity * saturate(0.55 + thickness * 3);

                half4 color = UniversalFragmentPBR(inputData, surface);
                color.rgb = MixFog(color.rgb, inputData.fogCoord);
                color.a = surface.alpha;
                return color;
            }
            ENDHLSL
        }
    }
    FallBack Off
}
