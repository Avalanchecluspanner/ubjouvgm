// Rocketbox-style texture sets on the Built-in pipeline: albedo, normal and an HDRP-style mask map
// (R metallic, G occlusion, A smoothness), plus persistent wet blood painted into _BloodMask (UV space).
Shader "Carl/Character"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _BumpScale ("Normal strength", Float) = 1
        _MaskMap ("Mask (R metallic, G occlusion, A smoothness)", 2D) = "white" {}
        _UseMask ("Use mask map", Range(0,1)) = 1
        _Smoothness ("Smoothness without mask", Range(0,1)) = 0.35
        _BloodColor ("Blood colour", Color) = (0.30, 0.012, 0.010, 1)
        [HideInInspector] _BloodMask ("Blood mask", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "Queue"="Geometry" }
        LOD 300

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _MaskMap;
        sampler2D _BloodMask;
        fixed4 _Color;
        fixed4 _BloodColor;
        half _BumpScale;
        half _UseMask;
        half _Smoothness;

        struct Input
        {
            float2 uv_MainTex;
            float3 worldPos;
        };

        float hash21(float2 p)
        {
            p = frac(p * float2(123.34, 456.21));
            p += dot(p, p + 45.32);
            return frac(p.x * p.y);
        }

        float valueNoise(float2 p)
        {
            float2 i = floor(p);
            float2 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = hash21(i);
            float b = hash21(i + float2(1, 0));
            float c = hash21(i + float2(0, 1));
            float d = hash21(i + float2(1, 1));
            return lerp(lerp(a, b, f.x), lerp(c, d, f.x), f.y);
        }

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 albedo = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            half4 mask = tex2D(_MaskMap, IN.uv_MainTex);
            half metallic = mask.r * _UseMask;
            half occlusion = lerp(1.0, mask.g, _UseMask);
            half smoothness = lerp(_Smoothness, mask.a, _UseMask);
            half3 normal = UnpackScaleNormal(tex2D(_BumpMap, IN.uv_MainTex), _BumpScale);

            half blood = tex2D(_BloodMask, IN.uv_MainTex).r;
            half n = valueNoise(IN.uv_MainTex * 220.0) * 0.6 + valueNoise(IN.uv_MainTex * 57.0) * 0.4;
            half coverage = smoothstep(0.12, 0.55, blood * (0.7 + 0.6 * n));
            half thick = saturate(blood * 1.4 - 0.2);
            half3 bloodAlbedo = _BloodColor.rgb * lerp(1.15, 0.45, thick) * (0.8 + 0.4 * n);

            o.Albedo = lerp(albedo.rgb, bloodAlbedo, coverage);
            o.Metallic = lerp(metallic, 0.0, coverage);
            o.Smoothness = lerp(smoothness, 0.78 + 0.15 * thick, coverage);
            o.Occlusion = occlusion;
            o.Normal = normalize(lerp(normal, half3(0, 0, 1), coverage * 0.6));
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Standard"
}
