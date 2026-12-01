// Stuck blood and floor pools. One material per batch = one draw call per batch.
// Geometry-queue alpha decal, so it receives shadows and every light like the surface under it.
// Vertex data: color = tint and opacity, texcoord1.x = spawn time (wet -> dry without touching the mesh again).
Shader "Game/Blood Surface"
{
    Properties
    {
        _MainTex ("Atlas (R thickness, A coverage)", 2D) = "black" {}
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
        Tags { "Queue" = "AlphaTest+2" "RenderType" = "Transparent" "IgnoreProjector" = "True" "ForceNoShadowCasting" = "True" }
        Offset -1, -1
        Cull Off

        CGPROGRAM
        #pragma surface surf StandardSpecular decal:blend vertex:vert nolightmap nodynlightmap nometa
        #pragma target 3.0

        sampler2D _MainTex;
        float4 _MainTex_TexelSize;
        fixed4 _FreshColor;
        fixed4 _DryColor;
        half _DryTime;
        half _WetSmoothness;
        half _DrySmoothness;
        half _NormalStrength;
        half _Opacity;
        float _BloodTime;

        struct Input
        {
            float2 uv_MainTex;
            fixed4 color : COLOR;
            float spawnTime;
        };

        void vert(inout appdata_full v, out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input, o);
            o.spawnTime = v.texcoord1.x;
        }

        void surf(Input IN, inout SurfaceOutputStandardSpecular o)
        {
            fixed4 tex = tex2D(_MainTex, IN.uv_MainTex);
            float2 texel = _MainTex_TexelSize.xy * 1.5;
            half hx = tex2D(_MainTex, IN.uv_MainTex + float2(texel.x, 0)).r;
            half hy = tex2D(_MainTex, IN.uv_MainTex + float2(0, texel.y)).r;
            half thickness = tex.r;

            half wet = saturate(1 - (_BloodTime - IN.spawnTime) / max(_DryTime, 0.01));

            // Thin edges stay bright red, thick centres go almost black; drying browns everything.
            fixed3 blood = lerp(_DryColor.rgb, _FreshColor.rgb, wet) * lerp(1.3, 0.5, thickness);

            o.Albedo = blood * IN.color.rgb;
            o.Specular = lerp(0.03, 0.09, wet);
            o.Smoothness = lerp(_DrySmoothness, _WetSmoothness, wet * saturate(0.4 + thickness * 2));
            // Raised meniscus from the thickness gradient, so wet blood catches highlights along its rim.
            o.Normal = normalize(float3((thickness - hx) * _NormalStrength, (thickness - hy) * _NormalStrength, 1));
            o.Alpha = tex.a * IN.color.a * _Opacity * saturate(0.55 + thickness * 3);
        }
        ENDCG
    }
    FallBack Off
}
