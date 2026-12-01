// Character skin and clothing: metallic PBR + wrapped subsurface scattering + blood painted on the model.
// Property names match Unity's Standard shader, so swapping a Standard material to this keeps its textures.
// Wounds are spheres in the mesh's rest pose (rest positions are baked into UV3 by CharacterBloodSkin), so
// stains stay glued to the skin through animation and ragdoll, spread as they age and run toward the feet.
Shader "Game/Character"
{
    Properties
    {
        _Color ("Color", Color) = (1, 1, 1, 1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal Map", 2D) = "bump" {}
        _BumpScale ("Normal Scale", Float) = 1
        _MetallicGlossMap ("Metallic (R) Smoothness (A)", 2D) = "white" {}
        [Toggle] _UseMetallicMap ("Use Metallic Map", Float) = 0
        _Metallic ("Metallic", Range(0, 1)) = 0
        _Glossiness ("Smoothness", Range(0, 1)) = 0.4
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
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Skin fullforwardshadows vertex:vert
        #pragma target 3.5
        #include "UnityPBSLighting.cginc"
        #include "UnityStandardUtils.cginc"

        #define MAX_WOUNDS 16

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _MetallicGlossMap;
        sampler2D _OcclusionMap;
        fixed4 _Color;
        half _BumpScale;
        half _UseMetallicMap;
        half _Metallic;
        half _Glossiness;
        half _OcclusionStrength;
        fixed4 _SSSColor;
        half _SSSStrength;
        half _SSSWrap;
        fixed4 _BloodColor;
        fixed4 _BloodDryColor;
        half _BloodDryTime;
        float _BloodTime;

        // xyz = wound centre in rest space, w = radius.
        float4 _WoundPos[MAX_WOUNDS];
        // x = spawn time, y = run speed, z = intensity, w = max run length.
        float4 _WoundData[MAX_WOUNDS];
        // xyz = rest-space "down", w = noise frequency in rest-space units.
        float4 _WoundDown;

        struct Input
        {
            float2 uv_MainTex;
            float3 restPos;
        };

        struct SurfaceOutputSkin
        {
            fixed3 Albedo;
            fixed3 Normal;
            half3 Emission;
            half Metallic;
            half Smoothness;
            half Occlusion;
            fixed Alpha;
            half Scatter;
        };

        inline half4 LightingSkin(SurfaceOutputSkin s, half3 viewDir, UnityGI gi)
        {
            SurfaceOutputStandard r;
            r.Albedo = s.Albedo;
            r.Normal = s.Normal;
            r.Emission = s.Emission;
            r.Metallic = s.Metallic;
            r.Smoothness = s.Smoothness;
            r.Occlusion = s.Occlusion;
            r.Alpha = s.Alpha;
            half4 c = LightingStandard(r, viewDir, gi);

            // Light bleeding past the terminator, tinted by the blood under the skin.
            half ndl = dot(s.Normal, gi.light.dir);
            half wrapped = saturate((ndl + _SSSWrap) / (1 + _SSSWrap));
            half scatter = max(0, wrapped - saturate(ndl));
            c.rgb += s.Albedo * gi.light.color * _SSSColor.rgb * (scatter * s.Scatter);
            return c;
        }

        inline void LightingSkin_GI(SurfaceOutputSkin s, UnityGIInput data, inout UnityGI gi)
        {
            Unity_GlossyEnvironmentData g = UnityGlossyEnvironmentSetup(s.Smoothness, data.worldViewDir, s.Normal,
                lerp(unity_ColorSpaceDielectricSpec.rgb, s.Albedo, s.Metallic));
            gi = UnityGlobalIllumination(data, s.Occlusion, s.Normal, g);
        }

        float hash13(float3 p)
        {
            p = frac(p * 0.1031);
            p += dot(p, p.zyx + 31.32);
            return frac((p.x + p.y) * p.z);
        }

        float noise3(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3 - 2 * f);
            float a = lerp(lerp(hash13(i), hash13(i + float3(1, 0, 0)), f.x),
                           lerp(hash13(i + float3(0, 1, 0)), hash13(i + float3(1, 1, 0)), f.x), f.y);
            float b = lerp(lerp(hash13(i + float3(0, 0, 1)), hash13(i + float3(1, 0, 1)), f.x),
                           lerp(hash13(i + float3(0, 1, 1)), hash13(i + float3(1, 1, 1)), f.x), f.y);
            return lerp(a, b, f.z);
        }

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.restPos = v.texcoord3.xyz;
        }

        void surf(Input IN, inout SurfaceOutputSkin o)
        {
            fixed4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            half4 metalGloss = tex2D(_MetallicGlossMap, IN.uv_MainTex);
            half metallic = lerp(_Metallic, metalGloss.r, _UseMetallicMap);
            half smoothness = lerp(_Glossiness, metalGloss.a * _Glossiness, _UseMetallicMap);
            half occlusion = lerp(1, tex2D(_OcclusionMap, IN.uv_MainTex).g, _OcclusionStrength);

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

                float3 d = IN.restPos - wound.xyz;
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
            half grain = noise3(IN.restPos * _WoundDown.w);
            half mask = smoothstep(0.18, 0.5, blood + (grain - 0.5) * 0.3 * step(0.001, blood));
            half wet = saturate(fresh / max(blood, 1e-4));
            fixed3 bloodColor = lerp(_BloodDryColor.rgb, _BloodColor.rgb, wet) * lerp(1, 0.6, saturate(blood * 1.5));

            o.Albedo = lerp(albedo.rgb, bloodColor, mask);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);
            o.Emission = 0;
            o.Metallic = lerp(metallic, 0, mask);
            o.Smoothness = lerp(smoothness, lerp(0.35, 0.88, wet), mask);
            o.Occlusion = occlusion;
            o.Alpha = 1;
            o.Scatter = _SSSStrength * (1 - mask);
        }
        ENDCG
    }
    FallBack "Diffuse"
}
