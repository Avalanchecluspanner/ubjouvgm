using System;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Game.Gore
{
    /// <summary>
    /// Procedural blood splatter library: 500 unique variants in a single-channel Texture2DArray (one slice each),
    /// generated with metaball splats, satellite droplets, streaks and domain-warped edges. Each slice stores the
    /// blood "height field": the shader derives coverage (where blood is) and thickness (how much) from it.
    /// Pattern families: puncture splats (100), arterial/incision sprays (90), blunt smears (60), explosive
    /// splashes (70), drip landings (80), pool shapes (50) and runs down walls (50).
    /// Directional families (spray, smear, run) flow along the slice's +U axis.
    /// </summary>
    public static class BloodAtlas
    {
        public enum Pattern { Puncture, Spray, Smear, Splash, Drip, Pool, Run }

        public const int PatternCount = 7;
        public const int DefaultVariants = 500;
        // Field value where blood starts; slices store saturate(field / 2), so the edge sits at 0.2.
        const float Threshold = 0.4f;
        static readonly int[] Weights = { 100, 90, 60, 70, 80, 50, 50 };

        public static bool IsDirectional(Pattern pattern) => pattern == Pattern.Spray || pattern == Pattern.Smear || pattern == Pattern.Run;

        // ---------------------------------------------------------------- slice ranges

        public static int Count(Pattern pattern, int total)
        {
            int index = (int)pattern;
            if (index < PatternCount - 1) return Mathf.Max(1, Mathf.RoundToInt(total * Weights[index] / (float)DefaultVariants));
            int used = 0;
            for (int i = 0; i < PatternCount - 1; i++) used += Count((Pattern)i, total);
            return Mathf.Max(1, total - used);
        }

        public static int Start(Pattern pattern, int total)
        {
            int start = 0;
            for (int i = 0; i < (int)pattern; i++) start += Count((Pattern)i, total);
            return start;
        }

        public static int RandomSlice(Pattern pattern, int total) =>
            Mathf.Min(total - 1, Start(pattern, total) + Random.Range(0, Count(pattern, total)));

        public static Pattern PatternOf(int slice, int total)
        {
            for (int i = 0; i < PatternCount; i++)
            {
                var pattern = (Pattern)i;
                if (slice < Start(pattern, total) + Count(pattern, total)) return pattern;
            }
            return Pattern.Run;
        }

        // ---------------------------------------------------------------- generation

        /// <summary>Runtime generation (R8, mipmapped). The editor bakes a compressed 256×256×500 asset instead.</summary>
        public static Texture2DArray GenerateArray(int size, int total)
        {
            var array = new Texture2DArray(size, size, total, TextureFormat.R8, true, true)
            {
                name = "BloodVariants", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            var field = new float[size * size];
            var bytes = new byte[size * size];
            for (int slice = 0; slice < total; slice++)
            {
                GenerateSlice(slice, total, size, field, bytes);
                array.SetPixelData(bytes, 0, slice);
            }
            array.Apply(true, true);
            return array;
        }

        /// <summary>Fills <paramref name="output"/> (size² bytes) with variant <paramref name="slice"/>. Deterministic.</summary>
        public static void GenerateSlice(int slice, int total, int size, float[] field, byte[] output)
        {
            Array.Clear(field, 0, size * size);
            var rng = new System.Random(slice * 7919 + 1013);
            switch (PatternOf(slice, total))
            {
                case Pattern.Puncture: PaintPuncture(field, size, rng); break;
                case Pattern.Spray: PaintSpray(field, size, rng); break;
                case Pattern.Smear: PaintSmear(field, size, rng); break;
                case Pattern.Splash: PaintSplash(field, size, rng); break;
                case Pattern.Drip: PaintDrip(field, size, rng); break;
                case Pattern.Pool: PaintPool(field, size, rng); break;
                default: PaintRun(field, size, rng); break;
            }
            Write(field, size, output, rng.Next(1, int.MaxValue), (float)rng.NextDouble());
        }

        static float R(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static void PaintPuncture(float[] f, int n, System.Random rng)
        {
            float cx = R(rng, 0.45f, 0.55f), cy = R(rng, 0.45f, 0.55f);
            float core = R(rng, 0.07f, 0.14f);
            Splat(f, n, cx, cy, core, 1f);
            int lobes = rng.Next(3, 8);
            for (int i = 0; i < lobes; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, 0.02f, core);
                Splat(f, n, cx + Mathf.Cos(a) * d, cy + Mathf.Sin(a) * d, R(rng, 0.035f, core * 0.9f), 1f);
            }
            Satellites(f, n, rng, cx, cy, rng.Next(20, 70), core + 0.04f, 0.42f, R(rng, 0.012f, 0.026f));
            RadialStreaks(f, n, rng, cx, cy, rng.Next(2, 10), core * 0.8f, 0.42f, R(rng, 0.01f, 0.02f));
        }

        static void PaintSpray(float[] f, int n, System.Random rng)
        {
            float ox = R(rng, 0.06f, 0.14f), oy = R(rng, 0.4f, 0.6f);
            Splat(f, n, ox + 0.04f, oy, R(rng, 0.025f, 0.06f), 1f);
            int streams = rng.Next(3, 10);
            float fan = R(rng, 0.12f, 0.45f);
            for (int s = 0; s < streams; s++)
            {
                float angle = R(rng, -fan, fan);
                float length = R(rng, 0.4f, 0.82f);
                float curve = R(rng, -0.14f, 0.14f);
                float width = R(rng, 0.018f, 0.034f);
                int steps = rng.Next(12, 28);
                for (int i = 0; i < steps; i++)
                {
                    float t = (i + R(rng, 0f, 0.6f)) / steps;
                    float x = ox + Mathf.Cos(angle) * length * t;
                    float y = oy + Mathf.Sin(angle) * length * t + curve * t * t;
                    // Beads thin out and break apart toward the end of the stream.
                    if (t > 0.4f && rng.NextDouble() < 0.35) continue;
                    Splat(f, n, x, y, Mathf.Lerp(width, width * 0.2f, t) * R(rng, 0.7f, 1.3f), 1f);
                }
            }
            int mist = rng.Next(30, 110);
            for (int i = 0; i < mist; i++)
            {
                float t = R(rng, 0.1f, 0.88f), a = R(rng, -fan - 0.15f, fan + 0.15f);
                Splat(f, n, ox + Mathf.Cos(a) * t, oy + Mathf.Sin(a) * t, R(rng, 0.003f, 0.01f), 1f);
            }
        }

        static void PaintSmear(float[] f, int n, System.Random rng)
        {
            float wobble = R(rng, -0.1f, 0.1f);
            float start = R(rng, 0.12f, 0.25f), end = R(rng, 0.65f, 0.85f);
            float widthStart = R(rng, 0.06f, 0.1f), widthEnd = R(rng, 0.025f, 0.05f);
            int steps = 24;
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)(steps - 1);
                float x = Mathf.Lerp(start, end, t);
                float y = 0.5f + Mathf.Sin(t * Mathf.PI) * wobble + R(rng, -0.02f, 0.02f);
                Splat(f, n, x, y, Mathf.Lerp(widthStart, widthEnd, t) * R(rng, 0.8f, 1.2f), 0.9f);
            }
            int streaks = rng.Next(5, 14);
            for (int s = 0; s < streaks; s++)
            {
                float y = 0.5f + R(rng, -widthStart, widthStart);
                float x0 = R(rng, end - 0.15f, end), len = R(rng, 0.06f, 0.16f);
                for (int i = 0; i < 8; i++) Splat(f, n, x0 + len * i / 8f, y, R(rng, 0.005f, 0.013f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, rng.Next(6, 24), 0.2f, 0.42f, 0.012f);
        }

        static void PaintSplash(float[] f, int n, System.Random rng)
        {
            float core = R(rng, 0.09f, 0.15f);
            Splat(f, n, 0.5f, 0.5f, core, 1f);
            int lobes = rng.Next(8, 18);
            for (int i = 0; i < lobes; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, 0.06f, 0.2f);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.05f, 0.11f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, rng.Next(70, 140), 0.18f, 0.44f, 0.026f);
            RadialStreaks(f, n, rng, 0.5f, 0.5f, rng.Next(8, 18), 0.15f, 0.44f, 0.022f);
        }

        static void PaintDrip(float[] f, int n, System.Random rng)
        {
            float r = R(rng, 0.1f, 0.2f);
            Splat(f, n, 0.5f, 0.5f, r, 1f);
            int lobes = rng.Next(2, 6);
            for (int i = 0; i < lobes; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, 0.04f, r);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.04f, r * 0.7f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, rng.Next(2, 12), r + 0.05f, 0.42f, 0.03f);
        }

        static void PaintPool(float[] f, int n, System.Random rng)
        {
            Splat(f, n, 0.5f, 0.5f, R(rng, 0.17f, 0.22f), 1.2f);
            int lobes = rng.Next(8, 18);
            for (int i = 0; i < lobes; i++)
            {
                float a = i * Mathf.PI * 2f / lobes + R(rng, -0.3f, 0.3f), d = R(rng, 0.1f, 0.25f);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.08f, 0.17f), 1f);
            }
        }

        static void PaintRun(float[] f, int n, System.Random rng)
        {
            // Source blob near -U; runs flow along +U (down the wall).
            float oy = R(rng, 0.35f, 0.65f);
            float blob = R(rng, 0.05f, 0.11f);
            Splat(f, n, 0.12f, oy, blob, 1f);
            Satellites(f, n, rng, 0.12f, oy, rng.Next(4, 16), blob, blob + 0.12f, 0.015f);
            int runs = rng.Next(1, 6);
            for (int s = 0; s < runs; s++)
            {
                float y = oy + R(rng, -blob, blob) * 0.8f;
                float length = R(rng, 0.3f, 0.8f);
                float width = R(rng, 0.008f, 0.02f);
                int steps = 40;
                for (int i = 0; i < steps; i++)
                {
                    float t = i / (float)steps;
                    y += R(rng, -0.003f, 0.003f);
                    Splat(f, n, 0.12f + t * length, y, width * R(rng, 0.85f, 1.15f), 1f);
                }
                // Heavy drop collects at the end of the run.
                Splat(f, n, 0.12f + length, y, width * 1.9f, 1f);
            }
        }

        static void Satellites(float[] f, int n, System.Random rng, float cx, float cy, int count, float minDist, float maxDist, float maxRadius)
        {
            for (int i = 0; i < count; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f);
                float t = R(rng, 0f, 1f);
                float d = Mathf.Lerp(minDist, maxDist, t);
                Splat(f, n, cx + Mathf.Cos(a) * d, cy + Mathf.Sin(a) * d, Mathf.Lerp(maxRadius, maxRadius * 0.2f, t) * R(rng, 0.5f, 1.2f), 1f);
            }
        }

        static void RadialStreaks(float[] f, int n, System.Random rng, float cx, float cy, int count, float minDist, float maxDist, float radius)
        {
            for (int s = 0; s < count; s++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f);
                float end = R(rng, Mathf.Min(minDist + 0.08f, maxDist), maxDist);
                int steps = rng.Next(5, 10);
                for (int i = 0; i < steps; i++)
                {
                    float t = i / (float)(steps - 1);
                    float d = Mathf.Lerp(minDist, end, t);
                    // Teardrop: thin tail near the source, heavy bead at the far end.
                    Splat(f, n, cx + Mathf.Cos(a) * d, cy + Mathf.Sin(a) * d, radius * Mathf.Lerp(0.35f, 1f, t * t), 1f);
                }
            }
        }

        /// <summary>Compact metaball kernel: reaches the threshold at roughly <paramref name="radius"/>.</summary>
        static void Splat(float[] f, int n, float cx, float cy, float radius, float weight)
        {
            float reach = Mathf.Max(1.5f, radius * 2f * n);
            float px = cx * n, py = cy * n;
            int x0 = Mathf.Max(0, (int)(px - reach)), x1 = Mathf.Min(n - 1, (int)(px + reach));
            int y0 = Mathf.Max(0, (int)(py - reach)), y1 = Mathf.Min(n - 1, (int)(py + reach));
            float inv = 1f / (reach * reach);
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - py;
                int row = y * n;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - px;
                    float q = 1f - (dx * dx + dy * dy) * inv;
                    if (q > 0f) f[row + x] += weight * q * q * q;
                }
            }
        }

        static void Write(float[] f, int n, byte[] output, int seed, float roughness)
        {
            // Domain warp gives ragged, organic edges instead of perfect circles; strength varies per variant.
            float warp = n * Mathf.Lerp(0.006f, 0.02f, roughness);
            float noiseScale = 14f / n;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float wx = x + (ValueNoise(x * noiseScale, y * noiseScale, seed) - 0.5f) * 2f * warp;
                float wy = y + (ValueNoise(x * noiseScale + 31.7f, y * noiseScale + 11.3f, seed) - 0.5f) * 2f * warp;
                float v = Sample(f, n, wx, wy);

                // Fade to nothing at the border so mipmaps never smear blood off the edge of the quad.
                float u = (x + 0.5f) / n, w = (y + 0.5f) / n;
                float edge = Mathf.Clamp01((0.5f - Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(w - 0.5f))) / 0.04f);
                output[y * n + x] = (byte)(Mathf.Clamp01(v * edge * 0.5f) * 255f);
            }
        }

        static float Sample(float[] f, int n, float x, float y)
        {
            x = Mathf.Clamp(x, 0f, n - 1.001f);
            y = Mathf.Clamp(y, 0f, n - 1.001f);
            int x0 = (int)x, y0 = (int)y;
            float fx = x - x0, fy = y - y0;
            int i = y0 * n + x0;
            float a = Mathf.Lerp(f[i], f[i + 1], fx);
            float b = Mathf.Lerp(f[i + n], f[i + n + 1], fx);
            return Mathf.Lerp(a, b, fy);
        }

        static float ValueNoise(float x, float y, int seed)
        {
            int x0 = Mathf.FloorToInt(x), y0 = Mathf.FloorToInt(y);
            float fx = x - x0, fy = y - y0;
            fx = fx * fx * (3f - 2f * fx);
            fy = fy * fy * (3f - 2f * fy);
            float a = Mathf.Lerp(Hash(x0, y0, seed), Hash(x0 + 1, y0, seed), fx);
            float b = Mathf.Lerp(Hash(x0, y0 + 1, seed), Hash(x0 + 1, y0 + 1, seed), fx);
            return Mathf.Lerp(a, b, fy);
        }

        static float Hash(int x, int y, int seed)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + seed * 1274126177);
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }

        /// <summary>Soft round dot for droplet and mist particles.</summary>
        public static Texture2D GenerateSoftDot(int size, float hardness)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "BloodDot", wrapMode = TextureWrapMode.Clamp,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                float a = Mathf.Clamp01((1f - d) / Mathf.Max(0.01f, 1f - hardness));
                a = a * a * (3f - 2f * a);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }
    }
}
