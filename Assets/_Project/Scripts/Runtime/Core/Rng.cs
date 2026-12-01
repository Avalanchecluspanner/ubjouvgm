using UnityEngine;

namespace Carl.Core
{
    /// <summary>Small deterministic xorshift generator. Mutating struct: keep it in a field or local, never readonly.</summary>
    public struct Rng
    {
        ulong state;

        public Rng(uint seed)
        {
            state = (seed + 1UL) * 0x9E3779B97F4A7C15UL;
            state ^= state >> 31;
            if (state == 0) state = 0x2545F4914F6CDD1DUL;
            NextUInt();
            NextUInt();
        }

        public uint NextUInt()
        {
            state ^= state << 13;
            state ^= state >> 7;
            state ^= state << 17;
            return (uint)(state >> 32);
        }

        /// <summary>Uniform in [0, 1).</summary>
        public float Value => (NextUInt() >> 8) * (1f / 16777216f);

        public float Range(float min, float max) => min + (max - min) * Value;

        /// <summary>Uniform integer in [min, maxExclusive).</summary>
        public int Range(int min, int maxExclusive)
        {
            if (maxExclusive <= min) return min;
            return min + (int)(NextUInt() % (uint)(maxExclusive - min));
        }

        public bool Chance(float probability) => Value < probability;

        public float Sign() => Value < 0.5f ? -1f : 1f;

        public Vector2 InsideUnitCircle()
        {
            float angle = Value * Mathf.PI * 2f;
            float radius = Mathf.Sqrt(Value);
            return new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius);
        }

        public Vector3 OnUnitSphere()
        {
            float z = Range(-1f, 1f);
            float angle = Value * Mathf.PI * 2f;
            float r = Mathf.Sqrt(1f - z * z);
            return new Vector3(r * Mathf.Cos(angle), r * Mathf.Sin(angle), z);
        }

        /// <summary>Standard normal sample (Box-Muller).</summary>
        public float Gaussian()
        {
            float u1 = Mathf.Max(1e-7f, Value);
            float u2 = Value;
            return Mathf.Sqrt(-2f * Mathf.Log(u1)) * Mathf.Cos(2f * Mathf.PI * u2);
        }

        /// <summary>Random direction inside a cone around <paramref name="forward"/> (half angle in degrees).</summary>
        public Vector3 InCone(Vector3 forward, float halfAngleDegrees)
        {
            Vector2 disc = InsideUnitCircle() * Mathf.Tan(halfAngleDegrees * Mathf.Deg2Rad);
            Quaternion basis = Quaternion.LookRotation(forward.sqrMagnitude > 1e-8f ? forward : Vector3.forward);
            return (basis * new Vector3(disc.x, disc.y, 1f)).normalized;
        }

        static uint globalSeed = 0x1234567u;

        /// <summary>A generator seeded from a shared counter; for gameplay randomness that need not be reproducible.</summary>
        public static Rng CreateRandom()
        {
            globalSeed = globalSeed * 1664525u + 1013904223u + (uint)Time.frameCount;
            return new Rng(globalSeed);
        }
    }
}
