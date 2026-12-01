// Paints blood into a character's UV-space mask. The skinned mesh is rasterised with its UVs as positions; each texel
// receives blood according to its world-space distance from the wound, with noisy edges and a downward run.
// Parameters are global (set from the command buffer), so they are intentionally not declared as Properties.
Shader "Hidden/Carl/BloodPaint"
{
    SubShader
    {
        Cull Off
        ZWrite Off
        ZTest Always
        BlendOp Max
        Blend One One

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _HitPos;
            float4 _HitDir;
            float _Radius;
            float _Strength;
            float _Drip;
            float _Seed;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 world : TEXCOORD0;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float2 uv = v.uv;
                #if UNITY_UV_STARTS_AT_TOP
                uv.y = 1.0 - uv.y;
                #endif
                o.pos = float4(uv * 2.0 - 1.0, 0.5, 1.0);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                return o;
            }

            float hash31(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float noise3(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash31(i + float3(0,0,0)), hash31(i + float3(1,0,0)), f.x),
                                 lerp(hash31(i + float3(0,1,0)), hash31(i + float3(1,1,0)), f.x), f.y),
                            lerp(lerp(hash31(i + float3(0,0,1)), hash31(i + float3(1,0,1)), f.x),
                                 lerp(hash31(i + float3(0,1,1)), hash31(i + float3(1,1,1)), f.x), f.y), f.z);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float3 d = i.world - _HitPos.xyz;
                float n = noise3(i.world * 34.0 + _Seed) * 0.6 + noise3(i.world * 95.0 + _Seed * 1.7) * 0.4;
                float radius = _Radius * (0.6 + 0.8 * n);
                float splat = saturate(1.0 - length(d) / max(radius, 1e-4));
                splat = splat * splat * (3.0 - 2.0 * splat);

                // Runs: narrow bands below the wound that thin out with length.
                float below = -d.y;
                float lateral = length(d.xz);
                float runWidth = _Radius * 0.3 * (0.5 + n);
                float run = (below > 0.0 && _Drip > 0.0)
                    ? saturate(1.0 - lateral / max(runWidth, 1e-4)) * saturate(1.0 - below / _Drip) * step(0.35, n)
                    : 0.0;

                float v = saturate(max(splat, run * 0.85) * _Strength);
                return fixed4(v, v, v, v);
            }
            ENDCG
        }
    }
}
