// Alpha-tested, double-sided variant of Carl/Character for eyelashes, eyebrows and hair cards.
Shader "Carl/CharacterCutout"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo (A = opacity)", 2D) = "white" {}
        [Normal] _BumpMap ("Normal map", 2D) = "bump" {}
        _Cutoff ("Alpha cutoff", Range(0,1)) = 0.4
        _Smoothness ("Smoothness", Range(0,1)) = 0.3
        _BloodColor ("Blood colour", Color) = (0.30, 0.012, 0.010, 1)
        [HideInInspector] _BloodMask ("Blood mask", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "RenderType"="TransparentCutout" "Queue"="AlphaTest" }
        LOD 300
        Cull Off

        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows addshadow alphatest:_Cutoff
        #pragma target 3.0

        sampler2D _MainTex;
        sampler2D _BumpMap;
        sampler2D _BloodMask;
        fixed4 _Color;
        fixed4 _BloodColor;
        half _Smoothness;

        struct Input
        {
            float2 uv_MainTex;
        };

        void surf (Input IN, inout SurfaceOutputStandard o)
        {
            fixed4 c = tex2D(_MainTex, IN.uv_MainTex) * _Color;
            half blood = smoothstep(0.15, 0.6, tex2D(_BloodMask, IN.uv_MainTex).r);
            o.Albedo = lerp(c.rgb, _BloodColor.rgb * 0.6, blood);
            o.Normal = UnpackNormal(tex2D(_BumpMap, IN.uv_MainTex));
            o.Smoothness = lerp(_Smoothness, 0.8, blood);
            o.Metallic = 0;
            o.Alpha = c.a;
        }
        ENDCG
    }
    FallBack "Legacy Shaders/Transparent/Cutout/Diffuse"
}
