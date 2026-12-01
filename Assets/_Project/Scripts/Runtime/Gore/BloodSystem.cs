using System.Collections.Generic;
using Carl.Body;
using Carl.Core;
using Carl.Damage;
using UnityEngine;
using UnityEngine.Rendering;

namespace Carl.Gore
{
    /// <summary>
    /// Central blood simulation: entry/exit sprays, mist, wall and floor splatter from the 500-variant atlas, droplets that
    /// paint whatever they land on, arterial spurts, drips and crawl trails, growing pools under downed and dead bodies, and
    /// blood painted onto character skin. Everything it paints persists for the whole session.
    /// </summary>
    [DefaultExecutionOrder(50)]
    public sealed class BloodSystem : MonoBehaviour
    {
        public static BloodSystem Instance { get; private set; }

        [Header("Assets (assigned by the map builder; generated at runtime if missing)")]
        [SerializeField] Texture2DArray atlas;
        [SerializeField] Shader decalShader;
        [SerializeField] Shader particleShader;
        [SerializeField] Shader paintShader;

        [Header("Intensity")]
        [Tooltip("Global multiplier on droplet counts, splat sizes and pool growth.")]
        [SerializeField, Range(0.25f, 4f)] float goreIntensity = 1.6f;
        [SerializeField] int maxDropletsInFlight = 3000;
        [SerializeField] int maxDecalsPerFrame = 220;
        [Tooltip("Pool radius (m) per sqrt(ml). Real pools are ~0.018; higher reads better at gameplay distance.")]
        [SerializeField] float poolRadiusPerSqrtMl = 0.026f;

        [Header("Colours")]
        [SerializeField] Color freshBlood = new Color(0.34f, 0.012f, 0.01f, 1f);
        [SerializeField] Color driedBlood = new Color(0.11f, 0.008f, 0.006f, 1f);

        DecalBatch splats;
        DecalBatch poolBatch;
        Material decalMaterial;
        Material poolMaterial;
        Material particleMaterial;
        Material paintMaterial;
        ParticleSystem droplets;
        ParticleSystem mist;
        Rng rng;
        int decalsThisFrame;
        float poolTimer;
        readonly List<Pool> pools = new List<Pool>(512);
        readonly List<ParticleCollisionEvent> collisionEvents = new List<ParticleCollisionEvent>(256);

        sealed class Pool
        {
            public Vector3 Position;
            public Vector3 Normal;
            public Vector3 Right;
            public float Volume;
            public float Radius;
            public int Slice;
            public DecalBatch.Handle Handle;
            public Color32 Tint;
        }

        public int DecalCount => (splats != null ? splats.Count : 0);
        public int PoolCount => pools.Count;
        public float PooledVolumeMl { get; private set; }
        public int DropletsInFlight => droplets != null ? droplets.particleCount : 0;
        public int DrawChunks => (splats != null ? splats.ChunkCount : 0) + (poolBatch != null ? poolBatch.ChunkCount : 0);
        public Texture2DArray Atlas => atlas;
        public Material PaintMaterial => paintMaterial;
        public float GoreIntensity { get => goreIntensity; set => goreIntensity = Mathf.Clamp(value, 0.25f, 4f); }

        public void Configure(Texture2DArray bloodAtlas, Shader decal, Shader particle, Shader paint)
        {
            atlas = bloodAtlas;
            decalShader = decal;
            particleShader = particle;
            paintShader = paint;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            rng = new Rng((uint)System.Environment.TickCount);

            if (atlas == null) atlas = BloodAtlasGenerator.CreateArray(128);
            if (decalShader == null) decalShader = Shader.Find("Carl/BloodDecal");
            if (particleShader == null) particleShader = Shader.Find("Carl/BloodParticle");
            if (paintShader == null) paintShader = Shader.Find("Hidden/Carl/BloodPaint");

            decalMaterial = new Material(decalShader) { name = "Blood Splats", enableInstancing = false };
            decalMaterial.SetTexture("_Atlas", atlas);
            decalMaterial.SetFloat("_AtlasTexel", 1f / atlas.width);
            decalMaterial.SetColor("_Color", freshBlood);
            decalMaterial.SetColor("_DryColor", driedBlood);
            decalMaterial.renderQueue = 2460;

            poolMaterial = new Material(decalMaterial) { name = "Blood Pools" };
            poolMaterial.SetFloat("_Smoothness", 0.93f);
            poolMaterial.SetFloat("_BumpStrength", 2.4f);
            poolMaterial.renderQueue = 2455;

            paintMaterial = new Material(paintShader) { name = "Blood Paint" };

            splats = CreateBatch("Blood Splats", decalMaterial, 4096, 24f);
            poolBatch = CreateBatch("Blood Pools", poolMaterial, 1024, 48f);

            particleMaterial = new Material(particleShader) { name = "Blood Droplets" };
            particleMaterial.SetTexture("_MainTex", CreateDropletTexture());
            particleMaterial.SetColor("_Color", freshBlood);
            droplets = CreateDropletSystem();
            mist = CreateMistSystem();

            EventBus<CharacterHitEvent>.Subscribe(OnCharacterHit);
            EventBus<SurfaceBrokenEvent>.Subscribe(OnSurfaceBroken);
        }

        void OnDestroy()
        {
            EventBus<CharacterHitEvent>.Unsubscribe(OnCharacterHit);
            EventBus<SurfaceBrokenEvent>.Unsubscribe(OnSurfaceBroken);
            if (Instance == this) Instance = null;
        }

        DecalBatch CreateBatch(string batchName, Material material, int quadsPerChunk, float cell)
        {
            var go = new GameObject(batchName);
            go.transform.SetParent(transform, false);
            var batch = go.AddComponent<DecalBatch>();
            batch.Configure(material, quadsPerChunk, cell);
            return batch;
        }

        static Texture2D CreateDropletTexture()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "Droplet", wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01((1f - d) * 3f);
                    float shade = Mathf.Clamp01(0.75f + 0.25f * (dx * -0.6f + dy * 0.8f));
                    px[y * size + x] = new Color32((byte)(shade * 255), (byte)(shade * 255), (byte)(shade * 255), (byte)(a * 255));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(true, true);
            return tex;
        }

        ParticleSystem CreateDropletSystem()
        {
            var go = new GameObject("Blood Droplets");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = 4f;
            main.startSpeed = 0f;
            main.startSize = 0.02f;
            main.gravityModifier = 1f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxDropletsInFlight;
            main.startColor = Color.white;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.collidesWith = GameLayers.WorldMask;
            collision.enableDynamicColliders = false;
            collision.lifetimeLoss = 1f;
            collision.dampen = 1f;
            collision.bounce = 0f;
            collision.radiusScale = 0.4f;
            collision.sendCollisionMessages = true;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.03f;
            renderer.lengthScale = 1.4f;
            renderer.sharedMaterial = particleMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.maxParticleSize = 0.2f;
            go.AddComponent<BloodDropletCollisions>().Init(this, ps);
            ps.Play();
            return ps;
        }

        ParticleSystem CreateMistSystem()
        {
            var go = new GameObject("Blood Mist");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = 0.45f;
            main.startSpeed = 0f;
            main.startSize = 0.12f;
            main.gravityModifier = 0.15f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1200;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.dampen = 0.25f;
            limit.limit = 0.4f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.8f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0.35f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = particleMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------------------------------------ events

        void OnCharacterHit(CharacterHitEvent e)
        {
            if (e.Victim == null) return;
            float caliber = Mathf.Max(4f, e.CaliberMm);
            float g = goreIntensity;
            bool explosion = e.Kind == DamageKind.Explosion;
            float energy = Mathf.Clamp(e.Damage / 35f, 0.35f, 2.5f);

            // Entry: back-spatter toward the shooter plus mist.
            Vector3 back = (e.Normal - e.Direction * 0.4f).normalized;
            EmitDroplets(e.Point, back, 32f, Mathf.RoundToInt(12 * g * energy), 1.2f, 4.5f);
            EmitMist(e.Point, back, Mathf.RoundToInt(10 * g * energy), 0.08f);

            if (e.HasExit)
            {
                // Exit: the big forward cone that paints whatever is behind the victim.
                EmitDroplets(e.ExitPoint, e.Direction, 16f, Mathf.RoundToInt(55 * g * energy), 3f, 11f);
                EmitMist(e.ExitPoint, e.Direction, Mathf.RoundToInt(26 * g * energy), 0.16f);
                SprayOnto(e.ExitPoint, e.Direction, 4.5f, 0.45f + 0.35f * energy * g, BloodSplatKind.Spray);
            }
            else if (!explosion)
            {
                EmitDroplets(e.Point, e.Direction, 50f, Mathf.RoundToInt(8 * g * energy), 0.8f, 2.5f);
            }

            if (explosion)
            {
                for (int i = 0; i < 6; i++)
                {
                    Vector3 dir = (e.Direction + rng.OnUnitSphere() * 0.9f).normalized;
                    EmitDroplets(e.Point, dir, 35f, Mathf.RoundToInt(22 * g), 3f, 9f);
                    SprayOnto(e.Point, dir, 5f, 0.8f * g, BloodSplatKind.Splatter);
                }
            }

            if (e.Arterial)
            {
                EmitDroplets(e.HasExit ? e.ExitPoint : e.Point, e.HasExit ? e.Direction : e.Normal, 10f, Mathf.RoundToInt(30 * g), 4f, 8f);
            }

            // Floor splatter below the impact.
            if (Physics.Raycast(e.Point + Vector3.up * 0.1f, Vector3.down, out var floorHit, 2.5f, GameLayers.DecalMask, QueryTriggerInteraction.Ignore))
            {
                Vector2 o = rng.InsideUnitCircle() * 0.35f;
                PlaceSplat(floorHit.point + new Vector3(o.x, 0f, o.y), floorHit.normal, rng.OnUnitSphere(), rng.Range(0.25f, 0.55f) * Mathf.Sqrt(g) * energy,
                    rng.Chance(0.5f) ? BloodSplatKind.Splatter : BloodSplatKind.Drops, 1f);
            }

            var skin = e.Victim.GetComponent<BloodSkin>();
            if (skin != null)
            {
                float r = (0.05f + caliber * 0.004f) * Mathf.Sqrt(g);
                skin.Paint(e.Point, e.Direction, r, 1f, 0.25f);
                if (e.HasExit) skin.Paint(e.ExitPoint, e.Direction, r * 1.6f, 1f, 0.35f);
                if (explosion) skin.PaintEverywhere(0.6f);
            }
        }

        void OnSurfaceBroken(SurfaceBrokenEvent e)
        {
            splats.RemoveInside(e.Bounds);
            poolBatch.RemoveInside(e.Bounds);
        }

        // ------------------------------------------------------------------------------------------------ public API

        /// <summary>Raycasts along a direction and paints a directional splat where it lands.</summary>
        public void SprayOnto(Vector3 origin, Vector3 direction, float maxDistance, float size, BloodSplatKind kind)
        {
            if (!Physics.Raycast(origin, direction, out var hit, maxDistance, GameLayers.DecalMask, QueryTriggerInteraction.Ignore)) return;
            float distanceFactor = Mathf.Lerp(0.7f, 1.5f, hit.distance / maxDistance);
            float grazing = 1f - Mathf.Abs(Vector3.Dot(direction, hit.normal));
            var useKind = grazing > 0.45f ? BloodSplatKind.Spray : kind;
            PlaceSplat(hit.point, hit.normal, direction, size * distanceFactor, useKind, 1f + grazing * 1.5f);
        }

        /// <summary>Places a decal; <paramref name="stretch"/> elongates it along <paramref name="along"/>.</summary>
        public void PlaceSplat(Vector3 point, Vector3 normal, Vector3 along, float size, BloodSplatKind kind, float stretch)
        {
            if (decalsThisFrame >= maxDecalsPerFrame || size <= 0.005f) return;
            decalsThisFrame++;
            int slice = BloodAtlasLayout.Pick(kind, ref rng);
            byte shade = (byte)rng.Range(200, 256);
            var tint = new Color32(shade, (byte)rng.Range(200, 256), (byte)rng.Range(200, 256), (byte)rng.Range(215, 256));
            float w = size * stretch, h = size;
            if (size > 0.3f) FitToSurface(ref point, normal, along, ref w, ref h);
            splats.Add(point, normal, along, w, h, slice, tint, rng.Range(0.55f, 1f), 0.004f + rng.Value * 0.004f);
        }

        /// <summary>Shrinks large decals that would hang over an edge.</summary>
        static void FitToSurface(ref Vector3 point, Vector3 normal, Vector3 along, ref float width, ref float height)
        {
            Vector3 r = Vector3.ProjectOnPlane(along, normal).normalized;
            if (r.sqrMagnitude < 1e-4f) return;
            Vector3 u = Vector3.Cross(normal, r);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool ok = true;
                for (int k = 0; k < 4 && ok; k++)
                {
                    float sx = (k & 1) == 0 ? -0.4f : 0.4f, sy = (k & 2) == 0 ? -0.4f : 0.4f;
                    Vector3 corner = point + r * width * sx + u * height * sy + normal * 0.06f;
                    ok = Physics.Raycast(corner, -normal, 0.14f, GameLayers.DecalMask, QueryTriggerInteraction.Ignore);
                }
                if (ok) return;
                width *= 0.6f;
                height *= 0.6f;
            }
        }

        public void EmitDroplets(Vector3 origin, Vector3 direction, float coneDegrees, int count, float minSpeed, float maxSpeed)
        {
            if (droplets == null || count <= 0) return;
            count = Mathf.Min(count, maxDropletsInFlight - droplets.particleCount);
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = rng.InCone(direction, coneDegrees);
                float speed = rng.Range(minSpeed, maxSpeed);
                p.position = origin + dir * 0.02f;
                p.velocity = dir * speed;
                p.startSize = rng.Range(0.006f, 0.022f);
                p.startLifetime = rng.Range(2.5f, 4f);
                byte s = (byte)rng.Range(170, 256);
                p.startColor = new Color32(s, s, s, 255);
                droplets.Emit(p, 1);
            }
        }

        public void EmitMist(Vector3 origin, Vector3 direction, int count, float size)
        {
            if (mist == null || count <= 0) return;
            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = rng.InCone(direction, 40f);
                p.position = origin;
                p.velocity = dir * rng.Range(0.8f, 3.5f);
                p.startSize = size * rng.Range(0.5f, 1.4f);
                p.startLifetime = rng.Range(0.25f, 0.6f);
                p.rotation = rng.Range(0f, 360f);
                p.startColor = new Color(1f, 1f, 1f, rng.Range(0.4f, 0.8f));
                mist.Emit(p, 1);
            }
        }

        /// <summary>Called by the droplet system when droplets land.</summary>
        internal void OnDropletCollisions(GameObject other, ParticleSystem system)
        {
            int n = system.GetCollisionEvents(other, collisionEvents);
            for (int i = 0; i < n; i++)
            {
                var ev = collisionEvents[i];
                Vector3 v = ev.velocity;
                float speed = v.magnitude;
                Vector3 dir = speed > 0.01f ? v / speed : Vector3.down;
                float grazing = 1f - Mathf.Abs(Vector3.Dot(dir, ev.normal));
                float size = Mathf.Clamp(0.03f + speed * 0.012f, 0.03f, 0.16f) * rng.Range(0.7f, 1.3f) * Mathf.Sqrt(goreIntensity);
                BloodSplatKind kind = grazing > 0.55f ? BloodSplatKind.Spray : (speed < 2.5f ? BloodSplatKind.Drops : BloodSplatKind.Splatter);
                PlaceSplat(ev.intersection, ev.normal, dir, size, kind, 1f + grazing * 2.2f);
            }
        }

        /// <summary>Adds blood to the pool at a ground point, merging with an existing pool nearby.</summary>
        public void AddPoolVolume(Vector3 groundPoint, Vector3 normal, float volumeMl)
        {
            if (volumeMl <= 0f) return;
            PooledVolumeMl += volumeMl;
            Pool best = null;
            float bestDist = float.MaxValue;
            for (int i = pools.Count - 1; i >= 0 && i >= pools.Count - 160; i--)
            {
                var p = pools[i];
                float d = (p.Position - groundPoint).sqrMagnitude;
                float reach = p.Radius * 0.75f + 0.12f;
                if (d < reach * reach && d < bestDist && Mathf.Abs(p.Position.y - groundPoint.y) < 0.25f) { best = p; bestDist = d; }
            }
            if (best == null)
            {
                best = new Pool
                {
                    Position = groundPoint,
                    Normal = normal,
                    Right = Quaternion.AngleAxis(rng.Range(0f, 360f), normal) * MathUtil.AnyPerpendicular(normal),
                    Slice = BloodAtlasLayout.Pick(BloodSplatKind.Pool, ref rng),
                    Tint = new Color32((byte)rng.Range(215, 256), 255, 255, 250),
                    Handle = DecalBatch.Handle.None,
                };
                pools.Add(best);
            }
            else
            {
                float w = volumeMl / (best.Volume + volumeMl);
                best.Position = Vector3.Lerp(best.Position, groundPoint, w * 0.35f);
            }
            best.Volume += volumeMl;
        }

        void Update()
        {
            decalsThisFrame = 0;
            float dt = Time.deltaTime;
            poolTimer += dt;
            bool poolTick = poolTimer >= 0.25f;
            float poolDt = poolTimer;
            if (poolTick) poolTimer = 0f;

            var all = CarlHealth.All;
            for (int c = 0; c < all.Count; c++)
            {
                var h = all[c];
                if (h == null) continue;
                UpdateCharacterBleeding(h, dt, poolTick, poolDt);
            }

            UpdatePools(dt);
        }

        void UpdateCharacterBleeding(CarlHealth h, float dt, bool poolTick, float poolDt)
        {
            var wounds = h.Wounds;
            bool lying = h.State != LifeState.Alive || h.Mobility == Mobility.Crawling;
            var skin = h.GetComponent<BloodSkin>();
            for (int i = 0; i < wounds.Count; i++)
            {
                var w = wounds[i];
                if (w.Bone == null || w.BleedRate < 0.05f) continue;
                Vector3 pos = w.WorldPosition;
                Vector3 nrm = w.WorldNormal;

                if (w.Arterial && h.State != LifeState.Dead)
                {
                    // ~72 bpm pulse: strong jets on systole.
                    float phase = Mathf.Repeat(Time.time * 1.2f + w.SpurtPhase, 1f);
                    float prev = Mathf.Repeat(phase - dt * 1.2f, 1f);
                    if (prev > phase)
                    {
                        int n = Mathf.RoundToInt(Mathf.Clamp(w.BleedRate * 0.12f, 4f, 16f) * goreIntensity);
                        EmitDroplets(pos, (nrm + Vector3.up * 0.25f).normalized, 9f, n, 2.5f, 5.5f);
                        if (skin != null) skin.Paint(pos, Vector3.down, 0.06f, 0.9f, 0.5f);
                    }
                }

                if (!lying)
                {
                    float interval = Mathf.Clamp(1.4f / (w.BleedRate * goreIntensity), 0.06f, 2.5f);
                    float timer = Mathf.Repeat((h.GetInstanceID() & 0xFFFF) * 0.37f + i * 0.13f + Time.time, interval);
                    if (timer < dt) EmitDroplets(pos, Vector3.down, 25f, 1, 0.1f, 0.6f);
                }
                else if (poolTick && h.State != LifeState.Alive)
                {
                    if (Physics.Raycast(pos + Vector3.up * 0.15f, Vector3.down, out var g, 1.6f, GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
                        AddPoolVolume(g.point, g.normal, w.BleedRate * poolDt * goreIntensity);
                }
                else if (poolTick && h.Mobility == Mobility.Crawling && Random.value < 0.6f)
                {
                    // Crawling leaves a smeared trail.
                    if (Physics.Raycast(pos + Vector3.up * 0.2f, Vector3.down, out var g, 1.2f, GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
                        PlaceSplat(g.point, g.normal, h.transform.forward, rng.Range(0.18f, 0.35f), BloodSplatKind.Smear, 1.8f);
                }

                if (skin != null && poolTick && Random.value < 0.15f) skin.Paint(pos, Vector3.down, 0.035f, 0.8f, 0.6f);
            }

            // Blood from the mouth: airway/lung/stomach injuries and heavy internal bleeding once down.
            if (poolTick && (h.IsCoughingBlood || (h.State != LifeState.Alive && h.InternalBleedRate > 5f)))
            {
                var head = h.Rig[CarlBone.Head];
                if (head != null)
                {
                    Vector3 mouth = head.TransformPoint(new Vector3(0f, 0.02f, 0.09f) * h.Rig.Scale);
                    if (h.State == LifeState.Alive && Random.value < 0.25f)
                    {
                        EmitDroplets(mouth, head.forward, 25f, Mathf.RoundToInt(8 * goreIntensity), 1f, 3f);
                        if (skin != null) skin.Paint(mouth, Vector3.down, 0.05f, 0.9f, 0.4f);
                    }
                    else if (h.State != LifeState.Alive &&
                             Physics.Raycast(mouth + Vector3.up * 0.1f, Vector3.down, out var g, 1f, GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
                    {
                        AddPoolVolume(g.point, g.normal, Mathf.Min(h.InternalBleedRate, 30f) * 0.08f * poolDt * goreIntensity);
                    }
                }
            }
        }

        void UpdatePools(float dt)
        {
            for (int i = 0; i < pools.Count; i++)
            {
                var p = pools[i];
                float target = poolRadiusPerSqrtMl * Mathf.Sqrt(p.Volume) * Mathf.Sqrt(goreIntensity);
                if (target - p.Radius < 0.002f && p.Handle.Valid) continue;
                p.Radius = Mathf.MoveTowards(p.Radius, target, dt * Mathf.Max(0.05f, (target - p.Radius) * 1.5f));
                float d = p.Radius * 2.6f;
                if (!p.Handle.Valid)
                    p.Handle = poolBatch.Add(p.Position, p.Normal, p.Right, d, d, p.Slice, p.Tint, 1f, 0.002f + (i % 7) * 0.0004f);
                else
                    poolBatch.Update(p.Handle, p.Position, p.Normal, p.Right, d, d, p.Slice, p.Tint, 1f, 0.002f + (i % 7) * 0.0004f);
            }
        }
    }

    /// <summary>Forwards Shuriken collision messages from the droplet system to <see cref="BloodSystem"/>.</summary>
    public sealed class BloodDropletCollisions : MonoBehaviour
    {
        BloodSystem system;
        ParticleSystem particles;

        public void Init(BloodSystem owner, ParticleSystem ps)
        {
            system = owner;
            particles = ps;
        }

        void OnParticleCollision(GameObject other)
        {
            if (system != null) system.OnDropletCollisions(other, particles);
        }
    }
}
