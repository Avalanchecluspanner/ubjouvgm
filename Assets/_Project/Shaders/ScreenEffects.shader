// Full-screen injury feedback for the player camera (Built-in OnRenderImage): red flash on hits, tunnel vision and
// desaturation with blood loss, chromatic split with pain, fade on death.
Shader "Hidden/Carl/ScreenEffects"
{
    Properties
    {
        _MainTex ("Source", 2D) = "white" {}
    }
    SubShader
    {
        ZTest Always Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;
            float _Damage;
            float _BloodLoss;
            float _Pain;
            float _Fade;
            float _Aspect;

            fixed4 frag (v2f_img i) : SV_Target
            {
                float2 uv = i.uv;
                float2 c = uv - 0.5;
                float dist = length(c * float2(_Aspect, 1.0)) / max(_Aspect, 1.0) * 1.6;
                float split = (_Pain * 0.006 + _Damage * 0.004) * dist;
                fixed3 col;
                col.r = tex2D(_MainTex, uv + c * split).r;
                col.g = tex2D(_MainTex, uv).g;
                col.b = tex2D(_MainTex, uv - c * split).b;

                float lum = dot(col, float3(0.299, 0.587, 0.114));
                col = lerp(col, lum.xxx * float3(1.05, 0.95, 0.95), saturate(_BloodLoss * 1.6));

                float vignette = smoothstep(0.25, 1.0, dist);
                col = lerp(col, float3(0.28, 0.0, 0.0), saturate(vignette * _Damage * 0.9));
                col *= 1.0 - vignette * saturate(_BloodLoss * 1.4 + _Pain * 0.25) * 0.9;
                col *= 1.0 - saturate(_Fade);
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
