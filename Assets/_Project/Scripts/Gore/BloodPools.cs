using System.Collections.Generic;
using UnityEngine;

namespace Game.Gore
{
    /// <summary>
    /// Persistent, growing, merging blood pools. Volume is tracked in millilitres and spreads as a ~1 mm film,
    /// so a litre covers about a square metre. Pools never expire; when the buffer is full new blood feeds the nearest pool.
    /// </summary>
    public sealed class BloodPools
    {
        struct Pool
        {
            public Vector3 Center;
            public Vector3 Normal;
            public Vector3 Tangent;
            public float Volume;        // ml currently spread out
            public float Target;        // ml that has arrived
            public float Radius;
            public float LastFed;
            public int Slice;
        }

        // r = sqrt(V / (pi * thickness)), V in ml -> m^3, thickness 1 mm.
        const float RadiusFactor = 3.183e-4f;
        const float MinRadius = 0.03f;
        const float VisualScale = 1.3f; // pool art fills ~77% of its slice

        readonly BloodQuadBatch _batch;
        readonly List<Pool> _pools;
        readonly int _capacity;
        readonly int _slices;
        float _mergeTimer;

        public int Count => _pools.Count;
        public float TotalVolumeMl { get; private set; }

        public BloodPools(BloodQuadBatch batch, int variantCount)
        {
            _batch = batch;
            _capacity = batch.Capacity;
            _slices = variantCount;
            _pools = new List<Pool>(_capacity);
        }

        public void AddBlood(Vector3 point, Vector3 normal, float ml)
        {
            if (ml <= 0f || normal.y < 0.6f) return;
            TotalVolumeMl += ml;

            int nearest = -1;
            float nearestScore = float.MaxValue;
            for (int i = 0; i < _pools.Count; i++)
            {
                var p = _pools[i];
                if (Mathf.Abs(p.Center.y - point.y) > 0.25f) continue;
                float dx = p.Center.x - point.x, dz = p.Center.z - point.z;
                float score = Mathf.Sqrt(dx * dx + dz * dz) - p.Radius;
                if (score < nearestScore) { nearestScore = score; nearest = i; }
            }

            // Lands inside (or right next to) an existing pool: feed it.
            if (nearest >= 0 && (nearestScore < 0.12f || _pools.Count >= _capacity))
            {
                var p = _pools[nearest];
                p.Target += ml;
                p.LastFed = Time.time;
                _pools[nearest] = p;
                return;
            }
            if (_pools.Count >= _capacity) return;

            float angle = Random.value * Mathf.PI * 2f;
            var tangent = Vector3.ProjectOnPlane(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), normal).normalized;
            var pool = new Pool
            {
                Center = point, Normal = normal, Tangent = tangent,
                Target = ml, Volume = Mathf.Min(ml, 4f), LastFed = Time.time,
                Slice = BloodAtlas.RandomSlice(BloodAtlas.Pattern.Pool, _slices),
            };
            pool.Radius = RadiusFor(pool.Volume);
            _pools.Add(pool);
            Write(_pools.Count - 1);
        }

        public void Update(float dt)
        {
            for (int i = 0; i < _pools.Count; i++)
            {
                var p = _pools[i];
                float remaining = p.Target - p.Volume;
                if (remaining <= 0.01f) continue;
                // Spreads fast at first, then creeps: reads as viscous liquid finding its level.
                p.Volume += Mathf.Min(remaining, Mathf.Max(25f, remaining * 0.9f) * dt);
                p.Radius = RadiusFor(p.Volume);
                _pools[i] = p;
                Write(i);
            }

            _mergeTimer -= dt;
            if (_mergeTimer <= 0f)
            {
                _mergeTimer = 0.3f;
                MergeOverlapping();
            }
        }

        /// <summary>Drops pools standing on something that no longer exists (a destroyed crate or vehicle).</summary>
        public void RemoveInside(Bounds bounds)
        {
            for (int i = _pools.Count - 1; i >= 0; i--)
                if (bounds.Contains(_pools[i].Center)) RemoveAt(i);
        }

        void MergeOverlapping()
        {
            for (int i = 0; i < _pools.Count; i++)
            for (int j = _pools.Count - 1; j > i; j--)
            {
                var a = _pools[i];
                var b = _pools[j];
                if (Mathf.Abs(a.Center.y - b.Center.y) > 0.25f) continue;
                float reach = (a.Radius + b.Radius) * 0.7f;
                if ((a.Center - b.Center).sqrMagnitude > reach * reach) continue;

                float total = a.Target + b.Target;
                if (total <= 0f) continue;
                float w = b.Target / total;
                if (b.Target > a.Target) { a.Slice = b.Slice; a.Tangent = b.Tangent; }
                a.Center = Vector3.Lerp(a.Center, b.Center, w);
                a.Target = total;
                a.Volume += b.Volume;
                a.Radius = RadiusFor(a.Volume);
                a.LastFed = Mathf.Max(a.LastFed, b.LastFed);
                _pools[i] = a;
                Write(i);
                RemoveAt(j);
            }
        }

        void RemoveAt(int index)
        {
            int last = _pools.Count - 1;
            if (index != last)
            {
                _pools[index] = _pools[last];
                Write(index);
            }
            _pools.RemoveAt(last);
            _batch.ClearQuad(last);
        }

        void Write(int index)
        {
            var p = _pools[index];
            float half = p.Radius * VisualScale;
            _batch.SetQuad(index, p.Center + p.Normal * 0.006f, p.Normal, p.Tangent, half, half,
                p.Slice, new Color32(255, 255, 255, 255), p.LastFed);
        }

        static float RadiusFor(float ml) => Mathf.Max(MinRadius, Mathf.Sqrt(ml * RadiusFactor));

        /// <summary>True when the point stands in blood (wet footsteps, squelch audio, bloody footprints).</summary>
        public bool Contains(Vector3 point, out float depth01)
        {
            depth01 = 0f;
            for (int i = 0; i < _pools.Count; i++)
            {
                var p = _pools[i];
                if (Mathf.Abs(p.Center.y - point.y) > 0.3f) continue;
                float dx = p.Center.x - point.x, dz = p.Center.z - point.z;
                float d = Mathf.Sqrt(dx * dx + dz * dz);
                if (d > p.Radius) continue;
                depth01 = Mathf.Max(depth01, 1f - d / p.Radius);
            }
            return depth01 > 0f;
        }
    }
}
