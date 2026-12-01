using UnityEngine;

namespace Game.Gore
{
    /// <summary>
    /// Procedural 4x4 blood splatter atlas. R = thickness, A = coverage.
    /// Row 0: puncture splats. Row 1: directional arterial/incision spray (stream along +U).
    /// Row 2: blunt smears (2) and explosive splashes (2). Row 3: drips (2) and pool shapes (2).
    /// </summary>
    public static class BloodAtlas
    {
        public enum Pattern { Puncture, Spray, Smear, Splash, Drip, Pool }

        public const int Columns = 4;
        public const int Rows = 4;
        const float Threshold = 0.4f;

        public static bool IsDirectional(Pattern pattern) => pattern == Pattern.Spray || pattern == Pattern.Smear;

        public static int RandomTile(Pattern pattern)
        {
            switch (pattern)
            {
                case Pattern.Puncture: return Random.Range(0, 4);
                case Pattern.Spray: return 4 + Random.Range(0, 4);
                case Pattern.Smear: return 8 + Random.Range(0, 2);
                case Pattern.Splash: return 10 + Random.Range(0, 2);
                case Pattern.Drip: return 12 + Random.Range(0, 2);
                default: return 14 + Random.Range(0, 2);
            }
        }

        public static Rect TileRect(int tile)
        {
            float w = 1f / Columns, h = 1f / Rows;
            return new Rect((tile % Columns) * w, (tile / Columns) * h, w, h);
        }

        /// <summary>Builds the atlas. 1024 takes a fraction of a second; bake 4096 in the editor.</summary>
        public static Texture2D Generate(int size, int seed = 1337)
        {
            int tileSize = size / Columns;
            var pixels = new Color32[size * size];
            var field = new float[tileSize * tileSize];
            var rng = new System.Random(seed);

            for (int tile = 0; tile < Columns * Rows; tile++)
            {
                System.Array.Clear(field, 0, field.Length);
                PaintTile(tile, field, tileSize, rng);
                WriteTile(tile, field, tileSize, pixels, size, rng.Next());
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true)
            {
                name = "BloodAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }

        static void PaintTile(int tile, float[] f, int n, System.Random rng)
        {
            int row = tile / Columns, col = tile % Columns;
            if (row == 0) PaintPuncture(f, n, rng);
            else if (row == 1) PaintSpray(f, n, rng);
            else if (row == 2 && col < 2) PaintSmear(f, n, rng);
            else if (row == 2) PaintSplash(f, n, rng);
            else if (col < 2) PaintDrip(f, n, rng);
            else PaintPool(f, n, rng);
        }

        static float R(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);

        static void PaintPuncture(float[] f, int n, System.Random rng)
        {
            Splat(f, n, 0.5f, 0.5f, R(rng, 0.09f, 0.13f), 1f);
            int lobes = rng.Next(3, 6);
            for (int i = 0; i < lobes; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, 0.03f, 0.08f);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.05f, 0.09f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, rng.Next(35, 60), 0.15f, 0.41f, 0.022f);
            RadialStreaks(f, n, rng, 0.5f, 0.5f, rng.Next(4, 8), 0.12f, 0.4f, 0.016f);
        }

        static void PaintSpray(float[] f, int n, System.Random rng)
        {
            const float ox = 0.1f, oy = 0.5f;
            Splat(f, n, ox + 0.04f, oy, R(rng, 0.035f, 0.055f), 1f);
            int streams = rng.Next(5, 9);
            for (int s = 0; s < streams; s++)
            {
                float angle = R(rng, -0.33f, 0.33f);
                float length = R(rng, 0.45f, 0.78f);
                float curve = R(rng, -0.12f, 0.12f);
                int steps = rng.Next(14, 26);
                for (int i = 0; i < steps; i++)
                {
                    float t = (i + R(rng, 0f, 0.6f)) / steps;
                    float x = ox + Mathf.Cos(angle) * length * t;
                    float y = oy + Mathf.Sin(angle) * length * t + curve * t * t;
                    // Beads thin out and break apart toward the end of the stream.
                    if (t > 0.45f && rng.NextDouble() < 0.35) continue;
                    Splat(f, n, x, y, Mathf.Lerp(0.03f, 0.006f, t) * R(rng, 0.7f, 1.3f), 1f);
                }
            }
            for (int i = 0; i < 70; i++)
            {
                float t = R(rng, 0.1f, 0.85f), a = R(rng, -0.45f, 0.45f);
                Splat(f, n, ox + Mathf.Cos(a) * t, oy + Mathf.Sin(a) * t, R(rng, 0.003f, 0.009f), 1f);
            }
        }

        static void PaintSmear(float[] f, int n, System.Random rng)
        {
            float wobble = R(rng, -0.08f, 0.08f);
            int steps = 22;
            for (int i = 0; i < steps; i++)
            {
                float t = i / (float)(steps - 1);
                float x = Mathf.Lerp(0.2f, 0.8f, t);
                float y = 0.5f + Mathf.Sin(t * Mathf.PI) * wobble + R(rng, -0.025f, 0.025f);
                Splat(f, n, x, y, Mathf.Lerp(0.085f, 0.04f, t) * R(rng, 0.8f, 1.2f), 0.9f);
            }
            // Dry-brush streaks trailing off the end of the smear.
            for (int s = 0; s < 9; s++)
            {
                float y = 0.5f + R(rng, -0.09f, 0.09f);
                float x0 = R(rng, 0.55f, 0.75f), len = R(rng, 0.08f, 0.18f);
                for (int i = 0; i < 8; i++) Splat(f, n, x0 + len * i / 8f, y, R(rng, 0.006f, 0.014f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, 18, 0.2f, 0.4f, 0.012f);
        }

        static void PaintSplash(float[] f, int n, System.Random rng)
        {
            Splat(f, n, 0.5f, 0.5f, 0.13f, 1f);
            int lobes = rng.Next(9, 15);
            for (int i = 0; i < lobes; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, 0.07f, 0.19f);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.06f, 0.11f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, rng.Next(80, 120), 0.2f, 0.43f, 0.026f);
            RadialStreaks(f, n, rng, 0.5f, 0.5f, rng.Next(10, 16), 0.16f, 0.43f, 0.022f);
        }

        static void PaintDrip(float[] f, int n, System.Random rng)
        {
            Splat(f, n, 0.5f, 0.5f, R(rng, 0.13f, 0.2f), 1f);
            int lobes = rng.Next(2, 5);
            for (int i = 0; i < lobes; i++)
            {
                float a = R(rng, 0f, Mathf.PI * 2f), d = R(rng, 0.06f, 0.14f);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.05f, 0.1f), 1f);
            }
            Satellites(f, n, rng, 0.5f, 0.5f, rng.Next(4, 9), 0.26f, 0.4f, 0.03f);
        }

        static void PaintPool(float[] f, int n, System.Random rng)
        {
            Splat(f, n, 0.5f, 0.5f, 0.2f, 1.2f);
            int lobes = rng.Next(10, 17);
            for (int i = 0; i < lobes; i++)
            {
                float a = i * Mathf.PI * 2f / lobes + R(rng, -0.25f, 0.25f), d = R(rng, 0.12f, 0.25f);
                Splat(f, n, 0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, R(rng, 0.1f, 0.16f), 1f);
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
                float end = R(rng, minDist + 0.08f, maxDist);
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
            float reach = radius * 2f * n;
            float px = cx * n, py = cy * n;
            int x0 = Mathf.Max(0, (int)(px - reach)), x1 = Mathf.Min(n - 1, (int)(px + reach));
            int y0 = Mathf.Max(0, (int)(py - reach)), y1 = Mathf.Min(n - 1, (int)(py + reach));
            float inv = 1f / (reach * reach);
            for (int y = y0; y <= y1; y++)
            {
                float dy = y + 0.5f - py;
                int rowStart = y * n;
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + 0.5f - px;
                    float q = 1f - (dx * dx + dy * dy) * inv;
                    if (q > 0f) f[rowStart + x] += weight * q * q * q;
                }
            }
        }

        static void WriteTile(int tile, float[] f, int n, Color32[] pixels, int atlasSize, int seed)
        {
            int ox = (tile % Columns) * n, oy = (tile / Columns) * n;
            float warp = n * 0.012f;
            float noiseScale = 14f / n;
            for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                // Domain warp gives ragged, organic edges instead of perfect circles.
                float wx = x + (ValueNoise(x * noiseScale, y * noiseScale, seed) - 0.5f) * 2f * warp;
                float wy = y + (ValueNoise(x * noiseScale + 31.7f, y * noiseScale + 11.3f, seed) - 0.5f) * 2f * warp;
                float v = Sample(f, n, wx, wy);

                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(Threshold - 0.07f, Threshold + 0.07f, v));
                float thickness = Mathf.Clamp01((v - Threshold) / 1.1f);

                // Keep a clean border so tiles never bleed into each other through mipmaps.
                float u = (x + 0.5f) / n, w = (y + 0.5f) / n;
                float edge = Mathf.Clamp01((0.5f - Mathf.Max(Mathf.Abs(u - 0.5f), Mathf.Abs(w - 0.5f))) / 0.035f);
                alpha *= edge;

                byte t = (byte)(thickness * 255f);
                pixels[(oy + y) * atlasSize + ox + x] = new Color32(t, t, t, (byte)(alpha * 255f));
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
