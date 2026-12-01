using Carl.Core;
using UnityEngine;

namespace Carl.Gore
{
    public enum BloodSplatKind { Splatter, Spray, Drops, Streak, Pool, Smear, Mist }

    /// <summary>Layout of the 500-variant blood atlas (one Texture2DArray slice per variant).</summary>
    public static class BloodAtlasLayout
    {
        public const int VariantCount = 500;

        public readonly struct Range
        {
            public readonly BloodSplatKind Kind;
            public readonly int Start;
            public readonly int Count;
            public Range(BloodSplatKind kind, int start, int count) { Kind = kind; Start = start; Count = count; }
        }

        public static readonly Range[] Ranges =
        {
            new Range(BloodSplatKind.Splatter, 0, 150),
            new Range(BloodSplatKind.Spray, 150, 110),
            new Range(BloodSplatKind.Drops, 260, 60),
            new Range(BloodSplatKind.Streak, 320, 60),
            new Range(BloodSplatKind.Pool, 380, 50),
            new Range(BloodSplatKind.Smear, 430, 30),
            new Range(BloodSplatKind.Mist, 460, 40),
        };

        public static Range Get(BloodSplatKind kind) => Ranges[(int)kind];

        public static BloodSplatKind KindOf(int index)
        {
            for (int i = Ranges.Length - 1; i >= 0; i--)
                if (index >= Ranges[i].Start) return Ranges[i].Kind;
            return BloodSplatKind.Splatter;
        }

        public static int Pick(BloodSplatKind kind, ref Rng rng)
        {
            var r = Ranges[(int)kind];
            return r.Start + rng.Range(0, r.Count);
        }
    }

    /// <summary>
    /// Procedural blood decal generator. Each variant is built from physically motivated primitives — crenated impact blobs with
    /// radial spines and satellite droplets, elongated tadpole droplets for oblique sprays, crowned drip drops, cast-off trails,
    /// merged-lobe pools with drying rims, striated drag smears and fine mist — then edge-roughened with fractal noise.
    /// Output per pixel: R = coverage (alpha), G = thickness (drives colour depth, wetness and relief).
    /// </summary>
    public static class BloodAtlasGenerator
    {
        const uint BaseSeed = 0xB100D5u;

        /// <summary>Generates one variant into the two buffers (size*size each, row-major, v up).</summary>
        public static void GenerateVariant(int index, int size, float[] coverage, float[] thickness)
        {
            var density = new float[size * size];
            var rng = new Rng(BaseSeed + (uint)index * 2654435761u);
            var kind = BloodAtlasLayout.KindOf(index);
            var canvas = new Canvas(density, size);
            switch (kind)
            {
                case BloodSplatKind.Splatter: Splatter(ref canvas, ref rng); break;
                case BloodSplatKind.Spray: Spray(ref canvas, ref rng); break;
                case BloodSplatKind.Drops: Drops(ref canvas, ref rng); break;
                case BloodSplatKind.Streak: Streak(ref canvas, ref rng); break;
                case BloodSplatKind.Pool: Pool(ref canvas, ref rng); break;
                case BloodSplatKind.Smear: Smear(ref canvas, ref rng); break;
                default: Mist(ref canvas, ref rng); break;
            }
            Finish(density, size, coverage, thickness, kind, (uint)index);
        }

        /// <summary>Builds the whole array (RG16, mipmapped). Takes a few seconds; the editor bakes it to an asset once.</summary>
        public static Texture2DArray CreateArray(int size, int count = BloodAtlasLayout.VariantCount)
        {
            var array = new Texture2DArray(size, size, count, TextureFormat.RG16, true, true)
            {
                name = "BloodAtlas",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            var cov = new float[size * size];
            var thick = new float[size * size];
            var pixels = new byte[size * size * 2];
            for (int i = 0; i < count; i++)
            {
                GenerateVariant(i, size, cov, thick);
                Pack(cov, thick, pixels);
                array.SetPixelData(pixels, 0, i);
            }
            array.Apply(true, false);
            return array;
        }

        public static void Pack(float[] coverage, float[] thickness, byte[] rg)
        {
            for (int p = 0; p < coverage.Length; p++)
            {
                rg[p * 2] = (byte)(Mathf.Clamp01(coverage[p]) * 255f + 0.5f);
                rg[p * 2 + 1] = (byte)(Mathf.Clamp01(thickness[p]) * 255f + 0.5f);
            }
        }

        // ------------------------------------------------------------------------------------------------ canvas

        struct Canvas
        {
            public readonly float[] D;
            public readonly int Size;
            public Canvas(float[] d, int size) { D = d; Size = size; }

            /// <summary>Soft-edged ellipse in UV units, rotated by angle (radians).</summary>
            public void Ellipse(float cx, float cy, float rx, float ry, float angle, float amount)
            {
                float r = Mathf.Max(rx, ry) * 1.2f;
                int x0 = Mathf.Max(0, (int)((cx - r) * Size)), x1 = Mathf.Min(Size - 1, (int)((cx + r) * Size) + 1);
                int y0 = Mathf.Max(0, (int)((cy - r) * Size)), y1 = Mathf.Min(Size - 1, (int)((cy + r) * Size) + 1);
                float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
                float inv = 1f / Size;
                for (int y = y0; y <= y1; y++)
                {
                    float py = (y + 0.5f) * inv - cy;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = (x + 0.5f) * inv - cx;
                        float u = (px * ca + py * sa) / rx;
                        float v = (-px * sa + py * ca) / ry;
                        float d = u * u + v * v;
                        if (d >= 1.21f) continue;
                        float w = d < 0.81f ? 1f : 1f - (Mathf.Sqrt(d) - 0.9f) / 0.2f;
                        D[y * Size + x] += amount * w;
                    }
                }
            }

            public void Disc(float cx, float cy, float r, float amount) => Ellipse(cx, cy, r, r, 0f, amount);

            /// <summary>Tapered capsule from (x0,y0) radius r0 to (x1,y1) radius r1.</summary>
            public void Stroke(float x0, float y0, float x1, float y1, float r0, float r1, float amount)
            {
                float minX = Mathf.Min(x0 - r0, x1 - r1), maxX = Mathf.Max(x0 + r0, x1 + r1);
                float minY = Mathf.Min(y0 - r0, y1 - r1), maxY = Mathf.Max(y0 + r0, y1 + r1);
                int ix0 = Mathf.Max(0, (int)(minX * Size) - 1), ix1 = Mathf.Min(Size - 1, (int)(maxX * Size) + 1);
                int iy0 = Mathf.Max(0, (int)(minY * Size) - 1), iy1 = Mathf.Min(Size - 1, (int)(maxY * Size) + 1);
                float dx = x1 - x0, dy = y1 - y0;
                float len2 = Mathf.Max(1e-8f, dx * dx + dy * dy);
                float inv = 1f / Size;
                for (int y = iy0; y <= iy1; y++)
                {
                    float py = (y + 0.5f) * inv;
                    for (int x = ix0; x <= ix1; x++)
                    {
                        float px = (x + 0.5f) * inv;
                        float t = Mathf.Clamp01(((px - x0) * dx + (py - y0) * dy) / len2);
                        float qx = x0 + dx * t - px, qy = y0 + dy * t - py;
                        float dist = Mathf.Sqrt(qx * qx + qy * qy);
                        float r = Mathf.Lerp(r0, r1, t);
                        if (dist >= r * 1.1f) continue;
                        float w = dist < r * 0.9f ? 1f : 1f - (dist - r * 0.9f) / (r * 0.2f);
                        D[y * Size + x] += amount * w;
                    }
                }
            }

            /// <summary>Irregular blob whose boundary radius is modulated by angular harmonics (crenation).</summary>
            public void Blob(float cx, float cy, float radius, float roughness, int lobes, ref Rng rng, float amount, float stretch = 1f, float angle = 0f)
            {
                const int Harmonics = 6;
                var amp = new float[Harmonics];
                var phase = new float[Harmonics];
                var freq = new int[Harmonics];
                for (int h = 0; h < Harmonics; h++)
                {
                    freq[h] = h == Harmonics - 1 ? lobes : 2 + h * 2 + rng.Range(0, 3);
                    amp[h] = roughness * rng.Range(0.3f, 1f) / (1f + h * 0.6f);
                    phase[h] = rng.Range(0f, Mathf.PI * 2f);
                }
                float r = radius * (1f + roughness * 2.2f) * Mathf.Max(1f, stretch);
                int x0 = Mathf.Max(0, (int)((cx - r) * Size)), x1 = Mathf.Min(Size - 1, (int)((cx + r) * Size) + 1);
                int y0 = Mathf.Max(0, (int)((cy - r) * Size)), y1 = Mathf.Min(Size - 1, (int)((cy + r) * Size) + 1);
                float inv = 1f / Size;
                float ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
                for (int y = y0; y <= y1; y++)
                {
                    float py = (y + 0.5f) * inv - cy;
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = (x + 0.5f) * inv - cx;
                        float u = (px * ca + py * sa) / stretch;
                        float v = -px * sa + py * ca;
                        float dist = Mathf.Sqrt(u * u + v * v);
                        float theta = Mathf.Atan2(v, u);
                        float m = 1f;
                        for (int h = 0; h < Harmonics; h++) m += amp[h] * Mathf.Sin(theta * freq[h] + phase[h]);
                        float edge = radius * Mathf.Max(0.35f, m);
                        if (dist >= edge * 1.12f) continue;
                        float w = dist < edge * 0.88f ? 1f : 1f - (dist - edge * 0.88f) / (edge * 0.24f);
                        D[y * Size + x] += amount * w;
                    }
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ generators

        static void Splatter(ref Canvas c, ref Rng rng)
        {
            float cx = 0.5f + rng.Range(-0.03f, 0.03f), cy = 0.5f + rng.Range(-0.03f, 0.03f);
            float core = rng.Range(0.09f, 0.2f);
            c.Blob(cx, cy, core, rng.Range(0.06f, 0.18f), rng.Range(9, 26), ref rng, 1.3f);
            int spines = rng.Range(6, 26);
            for (int i = 0; i < spines; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float len = core * rng.Range(1.1f, 2.4f);
                float w0 = core * rng.Range(0.12f, 0.3f);
                float bend = rng.Range(-0.15f, 0.15f);
                float ex = cx + Mathf.Cos(a + bend) * len, ey = cy + Mathf.Sin(a + bend) * len;
                ex = Mathf.Clamp(ex, 0.04f, 0.96f); ey = Mathf.Clamp(ey, 0.04f, 0.96f);
                c.Stroke(cx + Mathf.Cos(a) * core * 0.5f, cy + Mathf.Sin(a) * core * 0.5f, ex, ey, w0, w0 * 0.15f, 1.1f);
                if (rng.Chance(0.75f))
                {
                    // Satellite droplet thrown off the spine tip, elongated outward.
                    float d = len * rng.Range(1.08f, 1.5f);
                    float sx = cx + Mathf.Cos(a) * d, sy = cy + Mathf.Sin(a) * d;
                    if (sx > 0.03f && sx < 0.97f && sy > 0.03f && sy < 0.97f)
                    {
                        float sr = w0 * rng.Range(0.4f, 0.9f);
                        c.Ellipse(sx, sy, sr * rng.Range(1.2f, 2.2f), sr, a, 1.2f);
                    }
                }
            }
            int satellites = rng.Range(8, 40);
            for (int i = 0; i < satellites; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float d = rng.Range(core * 1.2f, 0.46f);
                float sx = cx + Mathf.Cos(a) * d, sy = cy + Mathf.Sin(a) * d;
                if (sx < 0.03f || sx > 0.97f || sy < 0.03f || sy > 0.97f) continue;
                float sr = rng.Range(0.003f, 0.016f) * (1f - d);
                c.Ellipse(sx, sy, sr * rng.Range(1f, 2.4f), sr, a, 1.2f);
            }
        }

        static void Spray(ref Canvas c, ref Rng rng)
        {
            // Travel direction is +U. Origin near the left edge; droplets thin out and shrink with distance.
            float oy = 0.5f + rng.Range(-0.08f, 0.08f);
            float ox = rng.Range(0.05f, 0.14f);
            float cone = rng.Range(0.15f, 0.55f);
            int count = rng.Range(40, 170);
            if (rng.Chance(0.6f)) c.Blob(ox + 0.06f, oy, rng.Range(0.04f, 0.09f), 0.15f, rng.Range(10, 20), ref rng, 1.2f, rng.Range(1.3f, 2.2f));
            for (int i = 0; i < count; i++)
            {
                float t = Mathf.Pow(rng.Value, 1.4f);
                float x = ox + t * (0.92f - ox);
                float lateral = rng.Gaussian() * cone * 0.5f * (0.15f + t);
                float y = oy + lateral;
                if (y < 0.03f || y > 0.97f) continue;
                float size = Mathf.Lerp(0.022f, 0.004f, t) * rng.Range(0.5f, 1.3f);
                float aspect = rng.Range(1.4f, 3.8f);
                float angle = Mathf.Atan2(lateral, Mathf.Max(0.05f, x - ox));
                c.Ellipse(x, y, size * aspect, size, angle, 1.25f);
                // Tail toward the travel direction (tadpole droplet).
                if (rng.Chance(0.55f))
                {
                    float tl = size * aspect * rng.Range(1.2f, 2.6f);
                    c.Stroke(x, y, Mathf.Min(0.97f, x + Mathf.Cos(angle) * tl), y + Mathf.Sin(angle) * tl, size * 0.45f, size * 0.08f, 1.1f);
                }
            }
        }

        static void Drops(ref Canvas c, ref Rng rng)
        {
            int drops = rng.Range(1, 4);
            for (int i = 0; i < drops; i++)
            {
                float r = drops == 1 ? rng.Range(0.16f, 0.3f) : rng.Range(0.08f, 0.18f);
                float cx = drops == 1 ? 0.5f : rng.Range(0.25f, 0.75f);
                float cy = drops == 1 ? 0.5f : rng.Range(0.25f, 0.75f);
                c.Blob(cx, cy, r, rng.Range(0.02f, 0.09f), rng.Range(14, 34), ref rng, 1.35f);
                int crown = rng.Range(4, 18);
                for (int k = 0; k < crown; k++)
                {
                    float a = rng.Range(0f, Mathf.PI * 2f);
                    float d = r * rng.Range(1.05f, 1.6f);
                    float sx = cx + Mathf.Cos(a) * d, sy = cy + Mathf.Sin(a) * d;
                    if (sx < 0.03f || sx > 0.97f || sy < 0.03f || sy > 0.97f) continue;
                    c.Ellipse(sx, sy, r * rng.Range(0.05f, 0.14f), r * rng.Range(0.03f, 0.08f), a, 1.2f);
                }
            }
        }

        static void Streak(ref Canvas c, ref Rng rng)
        {
            if (rng.Chance(0.5f))
            {
                // Cast-off line: drops along +U, sizes varying, each elongated along the line.
                float y = 0.5f + rng.Range(-0.1f, 0.1f);
                float slope = rng.Range(-0.12f, 0.12f);
                int n = rng.Range(8, 24);
                for (int i = 0; i < n; i++)
                {
                    float x = Mathf.Lerp(0.06f, 0.94f, (i + rng.Range(0f, 0.8f)) / n);
                    float yy = y + slope * (x - 0.5f) + rng.Range(-0.015f, 0.015f);
                    float s = rng.Range(0.006f, 0.026f);
                    c.Ellipse(x, yy, s * rng.Range(1.4f, 3f), s, Mathf.Atan(slope), 1.2f);
                }
            }
            else
            {
                // Vertical run on a wall: heavy start (top = +V), thinning trail, bulb at the bottom.
                int runs = rng.Range(1, 4);
                for (int r = 0; r < runs; r++)
                {
                    float x = 0.5f + rng.Range(-0.25f, 0.25f) * (runs > 1 ? 1f : 0.2f);
                    float top = rng.Range(0.75f, 0.92f);
                    float bottom = rng.Range(0.08f, 0.45f);
                    float w = rng.Range(0.012f, 0.03f);
                    c.Blob(x, top, w * rng.Range(1.8f, 3f), 0.12f, 14, ref rng, 1.3f);
                    float wobble = rng.Range(-0.02f, 0.02f);
                    c.Stroke(x, top, x + wobble, bottom, w, w * 0.55f, 1.15f);
                    c.Disc(x + wobble, bottom, w * rng.Range(0.9f, 1.4f), 1.25f);
                }
            }
        }

        static void Pool(ref Canvas c, ref Rng rng)
        {
            int lobes = rng.Range(3, 7);
            for (int i = 0; i < lobes; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float d = i == 0 ? 0f : rng.Range(0.05f, 0.18f);
                float r = i == 0 ? rng.Range(0.22f, 0.3f) : rng.Range(0.1f, 0.2f);
                c.Blob(0.5f + Mathf.Cos(a) * d, 0.5f + Mathf.Sin(a) * d, r, rng.Range(0.03f, 0.08f), rng.Range(5, 11), ref rng, 1.4f);
            }
            int fingers = rng.Range(2, 6);
            for (int i = 0; i < fingers; i++)
            {
                float a = rng.Range(0f, Mathf.PI * 2f);
                float d0 = 0.25f, d1 = rng.Range(0.33f, 0.45f);
                float w = rng.Range(0.03f, 0.07f);
                c.Stroke(0.5f + Mathf.Cos(a) * d0, 0.5f + Mathf.Sin(a) * d0, 0.5f + Mathf.Cos(a) * d1, 0.5f + Mathf.Sin(a) * d1, w, w * 0.6f, 1.2f);
            }
        }

        static void Smear(ref Canvas c, ref Rng rng)
        {
            float y = 0.5f + rng.Range(-0.05f, 0.05f);
            float width = rng.Range(0.12f, 0.28f);
            int strands = rng.Range(10, 26);
            for (int i = 0; i < strands; i++)
            {
                float yy = y + rng.Range(-width, width) * 0.5f;
                float x0 = rng.Range(0.05f, 0.25f), x1 = rng.Range(0.6f, 0.95f);
                float w = rng.Range(0.006f, 0.02f);
                c.Stroke(x0, yy, x1, yy + rng.Range(-0.02f, 0.02f), w, w * rng.Range(0.3f, 1f), rng.Range(0.5f, 1f));
            }
            c.Blob(rng.Range(0.12f, 0.25f), y, width * 0.45f, 0.1f, 9, ref rng, 1.2f, 1.6f);
        }

        static void Mist(ref Canvas c, ref Rng rng)
        {
            int n = rng.Range(160, 520);
            float spread = rng.Range(0.12f, 0.22f);
            float cx = 0.5f, cy = 0.5f;
            for (int i = 0; i < n; i++)
            {
                float x = cx + rng.Gaussian() * spread, y = cy + rng.Gaussian() * spread;
                if (x < 0.02f || x > 0.98f || y < 0.02f || y > 0.98f) continue;
                float r = rng.Range(0.0018f, 0.0065f);
                c.Disc(x, y, r, rng.Range(0.8f, 1.3f));
            }
        }

        // ------------------------------------------------------------------------------------------------ finish

        static void Finish(float[] density, int size, float[] coverage, float[] thickness, BloodSplatKind kind, uint seed)
        {
            int period = 8;
            float sharp = kind == BloodSplatKind.Mist ? 3f : 5f;
            var blurred = new float[size * size];
            BoxBlur(density, blurred, size, Mathf.Max(1, size / 96));
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    int i = y * size + x;
                    float u = (float)x / size, v = (float)y / size;
                    float n = Noise.Fbm(u * period, v * period, 4, period, seed * 31u + 7u);
                    float d = density[i] * (0.82f + 0.36f * n);
                    float a = Mathf.Clamp01((d - 0.5f) * sharp + 0.5f);
                    // Fade toward the borders so quads never show hard edges.
                    float edge = Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v));
                    a *= Mathf.Clamp01(edge * 30f);
                    coverage[i] = a;

                    float body = Mathf.Clamp01(blurred[i] * 0.75f);
                    // Drying rim: blood collects at the edge as it dries (coffee-ring effect).
                    float rim = a * (1f - Mathf.Clamp01((blurred[i] - 0.45f) * 3f)) * 0.35f;
                    float speck = Noise.Value(u * 64f, v * 64f, 64, seed + 99u) * 0.12f;
                    float t = kind == BloodSplatKind.Pool ? 0.55f + body * 0.45f : body;
                    thickness[i] = Mathf.Clamp01((t + rim + speck) * a);
                }
            }
        }

        static void BoxBlur(float[] src, float[] dst, int size, int radius)
        {
            var tmp = new float[src.Length];
            float norm = 1f / (radius * 2 + 1);
            for (int y = 0; y < size; y++)
            {
                float acc = 0f;
                for (int k = -radius; k <= radius; k++) acc += src[y * size + Mathf.Clamp(k, 0, size - 1)];
                for (int x = 0; x < size; x++)
                {
                    tmp[y * size + x] = acc * norm;
                    int add = Mathf.Min(size - 1, x + radius + 1), rem = Mathf.Max(0, x - radius);
                    acc += src[y * size + add] - src[y * size + rem];
                }
            }
            for (int x = 0; x < size; x++)
            {
                float acc = 0f;
                for (int k = -radius; k <= radius; k++) acc += tmp[Mathf.Clamp(k, 0, size - 1) * size + x];
                for (int y = 0; y < size; y++)
                {
                    dst[y * size + x] = acc * norm;
                    int add = Mathf.Min(size - 1, y + radius + 1), rem = Mathf.Max(0, y - radius);
                    acc += tmp[add * size + x] - tmp[rem * size + x];
                }
            }
        }
    }
}
