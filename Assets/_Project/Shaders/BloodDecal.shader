// Persistent blood (and bullet-hole) decals. One draw call per decal chunk: every quad samples its own slice of the
// procedural atlas (Texture2DArray, R = coverage, G = thickness). Lit by the main light, ambient and vertex lights
// (noforwardadd keeps the call count independent of the number of lights). Queue below 2500 so the decals receive
// screen-space directional shadows like the surface underneath.
Shader "Carl/BloodDecal"
{
    Properties
    {
        _Atlas ("Atlas (R coverage, G thickness)", 2DArray) = "" {}
        _AtlasTexel ("Atlas texel size", Float) = 0.0039
        _Color ("Fresh colour", Color) = (0.34, 0.012, 0.010, 1)
        _DryColor ("Dried colour", Color) = (0.11, 0.008, 0.006, 1)
        _Smoothness ("Wet smoothness", Range(0,1)) = 0.86
        _Specular ("Specular", Range(0,0.2)) = 0.035
        _BumpStrength ("Thickness relief", Range(0,6)) = 1.8
        _Opacity ("Opacity", Range(0,1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="AlphaTest+10" "RenderType"="Transparent" "IgnoreProjector"="True" "ForceNoShadowCasting"="True" "DisableBatching"="True" }
        LOD 200
        Offset -1, -1
        ZWrite Off

        CGPROGRAM
        #pragma surface surf StandardSpecular decal:blend vertex:vert noforwardadd nolightmap nodynlightmap nodirlightmap nometa noinstancing exclude_path:deferred exclude_path:prepass
        #pragma target 3.5
        #pragma require 2darray

        UNITY_DECLARE_TEX2DARRAY(_Atlas);
        float _AtlasTexel;
        fixed4 _Color;
        fixed4 _DryColor;
        half _Smoothness;
        half _Specular;
        half _BumpStrength;
        half _Opacity;

        struct Input
        {
            float4 atlasCoord;
            fixed4 tint;
        };

        void vert (inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.atlasCoord = v.texcoord;
            o.tint = v.color;
        }

        void surf (Input IN, inout SurfaceOutputStandardSpecular o)
        {
            float3 uvw = float3(IN.atlasCoord.xy, IN.atlasCoord.z);
            half2 s = UNITY_SAMPLE_TEX2DARRAY(_Atlas, uvw).rg;
            float t = _AtlasTexel * 1.5;
            half tx0 = UNITY_SAMPLE_TEX2DARRAY(_Atlas, uvw + float3(-t, 0, 0)).g;
            half tx1 = UNITY_SAMPLE_TEX2DARRAY(_Atlas, uvw + float3(t, 0, 0)).g;
            half ty0 = UNITY_SAMPLE_TEX2DARRAY(_Atlas, uvw + float3(0, -t, 0)).g;
            half ty1 = UNITY_SAMPLE_TEX2DARRAY(_Atlas, uvw + float3(0, t, 0)).g;

            half wet = IN.atlasCoord.w;
            half thickness = s.g;
            half3 baseColor = lerp(_DryColor.rgb, _Color.rgb, wet);
            o.Albedo = baseColor * lerp(1.2, 0.5, thickness) * IN.tint.rgb;
            o.Specular = _Specular.xxx;
            o.Smoothness = lerp(0.3, _Smoothness, wet) * saturate(0.45 + thickness);
            o.Normal = normalize(half3((tx0 - tx1) * _BumpStrength, (ty0 - ty1) * _BumpStrength, 1));
            o.Alpha = saturate(s.r * IN.tint.a * _Opacity);
        }
        ENDCG
    }
    FallBack Off
}
