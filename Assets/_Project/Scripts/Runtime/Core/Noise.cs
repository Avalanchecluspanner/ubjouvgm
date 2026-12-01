using UnityEngine;

namespace Carl.Core
{
    /// <summary>
    /// Hash-based periodic noise used by the texture and blood-atlas generators. Every function takes a period so
    /// generated textures tile seamlessly; pass a large period for non-tiling use.
    /// </summary>
    public static class Noise
    {
        public static uint Hash(int x, int y, uint seed)
        {
            unchecked
            {
                uint h = seed;
                h ^= (uint)x * 0x27D4EB2Du;
                h = (h ^ (h >> 15)) * 0x85EBCA6Bu;
                h ^= (uint)y * 0x165667B1u;
                h = (h ^ (h >> 13)) * 0xC2B2AE35u;
                h ^= h >> 16;
                return h;
            }
        }

        public static float Hash01(int x, int y, uint seed) => (Hash(x, y, seed) & 0xFFFFFF) * (1f / 16777215f);

        static int Wrap(int v, int period) => period <= 0 ? v : ((v % period) + period) % period;

        static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        /// <summary>Periodic value noise in [0, 1].</summary>
        public static float Value(float x, float y, int period, uint seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float tx = Fade(x - xi), ty = Fade(y - yi);
            int x0 = Wrap(xi, period), x1 = Wrap(xi + 1, period);
            int y0 = Wrap(yi, period), y1 = Wrap(yi + 1, period);
            float a = Hash01(x0, y0, seed), b = Hash01(x1, y0, seed);
            float c = Hash01(x0, y1, seed), d = Hash01(x1, y1, seed);
            return Mathf.Lerp(Mathf.Lerp(a, b, tx), Mathf.Lerp(c, d, tx), ty);
        }

        /// <summary>Periodic gradient noise in roughly [-1, 1].</summary>
        public static float Gradient(float x, float y, int period, uint seed)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            float fx = x - xi, fy = y - yi;
            float tx = Fade(fx), ty = Fade(fy);
            float n00 = Grad(Wrap(xi, period), Wrap(yi, period), seed, fx, fy);
            float n10 = Grad(Wrap(xi + 1, period), Wrap(yi, period), seed, fx - 1f, fy);
            float n01 = Grad(Wrap(xi, period), Wrap(yi + 1, period), seed, fx, fy - 1f);
            float n11 = Grad(Wrap(xi + 1, period), Wrap(yi + 1, period), seed, fx - 1f, fy - 1f);
            return Mathf.Lerp(Mathf.Lerp(n00, n10, tx), Mathf.Lerp(n01, n11, tx), ty) * 1.41421356f;
        }

        static float Grad(int x, int y, uint seed, float dx, float dy)
        {
            float angle = Hash01(x, y, seed) * Mathf.PI * 2f;
            return Mathf.Cos(angle) * dx + Mathf.Sin(angle) * dy;
        }

        /// <summary>Fractal sum of gradient noise mapped to [0, 1]. Period doubles every octave so tiling is kept.</summary>
        public static float Fbm(float x, float y, int octaves, int period, uint seed, float lacunarity = 2f, float gain = 0.5f)
        {
            float sum = 0f, amp = 0.5f, norm = 0f;
            float freq = 1f;
            int p = period;
            for (int i = 0; i < octaves; i++)
            {
                sum += Gradient(x * freq, y * freq, p, seed + (uint)i * 7919u) * amp;
                norm += amp;
                freq *= lacunarity;
                p = period <= 0 ? 0 : Mathf.RoundToInt(p * lacunarity);
                amp *= gain;
            }
            return Mathf.Clamp01(sum / norm * 0.5f + 0.5f);
        }

        /// <summary>Ridged multifractal in [0, 1]; good for cracks and veins.</summary>
        public static float Ridged(float x, float y, int octaves, int period, uint seed)
        {
            float sum = 0f, amp = 0.5f, norm = 0f, freq = 1f;
            int p = period;
            for (int i = 0; i < octaves; i++)
            {
                float n = 1f - Mathf.Abs(Gradient(x * freq, y * freq, p, seed + (uint)i * 104729u));
                sum += n * n * amp;
                norm += amp;
                freq *= 2f;
                p = period <= 0 ? 0 : p * 2;
                amp *= 0.5f;
            }
            return sum / norm;
        }

        /// <summary>Periodic Worley noise: distance to nearest feature point (F1) and second nearest (F2), in cell units.</summary>
        public static void Worley(float x, float y, int period, uint seed, out float f1, out float f2, out uint cellId)
        {
            int xi = Mathf.FloorToInt(x), yi = Mathf.FloorToInt(y);
            f1 = 9f; f2 = 9f; cellId = 0;
            for (int oy = -1; oy <= 1; oy++)
            {
                for (int ox = -1; ox <= 1; ox++)
                {
                    int cx = xi + ox, cy = yi + oy;
                    int wx = Wrap(cx, period), wy = Wrap(cy, period);
                    uint h = Hash(wx, wy, seed);
                    float px = cx + (h & 0xFFFF) / 65535f;
                    float py = cy + (h >> 16) / 65535f;
                    float dx = px - x, dy = py - y;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    if (d < f1) { f2 = f1; f1 = d; cellId = h; }
                    else if (d < f2) f2 = d;
                }
            }
        }
    }
}
