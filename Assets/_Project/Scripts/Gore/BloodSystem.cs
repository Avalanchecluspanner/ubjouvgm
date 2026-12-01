using System.Collections.Generic;
using Game.Core;
using Game.Damage;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Gore
{
    /// <summary>
    /// All blood in the scene. Listens to damage events from every character (player and NPCs alike) and produces:
    /// droplet sprays, stuck spatter where droplets land, big cast-off splats on whatever is behind the victim,
    /// red mist, arterial spurts, coughed blood after lung hits, blood painted on the victim's (and bystanders')
    /// models, and floor pools that grow with the blood actually lost, merge, and stay for the whole session.
    /// Spatter is never removed: when a chunk of 4096 quads fills, another chunk (one more draw call) is added.
    /// The only exception is blood on something that gets destroyed, which goes with it.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class BloodSystem : MonoBehaviour
    {
        public static BloodSystem Instance { get; private set; }

        static readonly int BloodTimeId = Shader.PropertyToID("_BloodTime");
        static readonly int BloodArrayId = Shader.PropertyToID("_BloodArray");

        [Header("Assets (generated at runtime when left empty)")]
        [Tooltip("Blood variants. The editor bakes 500 at 256×256; runtime fallback generates 140 at 128×128.")]
        [SerializeField] Texture2DArray variants;
        [SerializeField] Material decalMaterial;
        [SerializeField] Material poolMaterial;
        [SerializeField] Material dropletMaterial;
        [SerializeField] Material mistMaterial;

        [Header("Budgets")]
        [Tooltip("Spatter quads per draw call.")]
        [SerializeField] int decalsPerChunk = 4096;
        [Tooltip("Safety ceiling on chunks (64 × 4096 = 262k spatters). Only past it is old spatter reused.")]
        [SerializeField] int maxDecalChunks = 64;
        [SerializeField] int maxPools = 256;
        [SerializeField] int maxDroplets = 500;
        [SerializeField] int maxMistParticles = 96;
        [SerializeField] int maxDecalsPerFrame = 48;

        [Header("Intensity")]
        [Range(0.25f, 4f)] [SerializeField] float goreScale = 1.5f;
        [Tooltip("Pool millilitres per millilitre of blood actually lost.")]
        [Range(0.5f, 6f)] [SerializeField] float poolVolumeScale = 2.5f;
        [SerializeField] Color32 bloodColor = new Color32(110, 4, 4, 255);
        [SerializeField] LayerMask worldMask = GameLayers.WorldMask;

        sealed class Bleeder
        {
            public CharacterHealth Health;
            public readonly Transform[] Bones = new Transform[DamageEnumUtil.RegionCount];
            public float DripAccumulator;
            public float IdleTime;
            public float NextCough;
        }

        struct Spurt
        {
            public Transform Bone;
            public Vector3 LocalPoint;
            public Vector3 LocalDirection;
            public float EndTime;
            public float Strength;
            public float Phase;
            public float Accumulator;
        }

        readonly List<BloodQuadBatch> _decalChunks = new List<BloodQuadBatch>();
        Vector3[] _decalCenters = new Vector3[0];
        int _decalCount, _recycleCursor;
        BloodQuadBatch _poolBatch;
        BloodPools _pools;
        BloodParticles _droplets;
        ParticleSystem _mist;
        int _slices;
        int _decalFrame = -1, _decalsThisFrame;
        float _bleedTimer;

        readonly List<Bleeder> _bleeders = new List<Bleeder>(32);
        readonly List<Spurt> _spurts = new List<Spurt>(16);
        readonly Collider[] _overlap = new Collider[24];
        readonly List<CharacterHealth> _splashed = new List<CharacterHealth>(4);

        GameEventHandler<DamageEvent> _onDamage;
        GameEventHandler<ZoneStatusChangedEvent> _onZone;
        GameEventHandler<VitalStateChangedEvent> _onVital;
        GameEventHandler<SurfaceBrokenEvent> _onSurfaceBroken;

        public BloodPools Pools => _pools;
        public int ActiveDroplets => _droplets != null ? _droplets.AliveCount : 0;
        public int DecalsPlaced { get; private set; }
        public int DecalCount => _decalCount;
        public int DecalDrawCalls => _decalChunks.Count;
        public int VariantCount => _slices;

        // ------------------------------------------------------------------ setup

        public void Configure(Texture2DArray bloodVariants, Material decals, Material pools, Material droplets, Material mist)
        {
            variants = bloodVariants;
            decalMaterial = decals;
            poolMaterial = pools;
            dropletMaterial = droplets;
            mistMaterial = mist;
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            // All batches are built in world space.
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            transform.localScale = Vector3.one;

            EnsureAssets();
            AddDecalChunk();
            _poolBatch = new BloodQuadBatch(maxPools, "Blood Pools");
            _pools = new BloodPools(_poolBatch, _slices);
            CreateBatchRenderer("Pools", _poolBatch.Mesh, poolMaterial);

            var dropletObject = new GameObject("Droplets", typeof(ParticleSystem));
            dropletObject.transform.SetParent(transform, false);
            _droplets = dropletObject.AddComponent<BloodParticles>();
            _droplets.Initialize(this, maxDroplets, dropletMaterial, worldMask);

            _mist = CreateMist();

            _onDamage = OnDamage;
            _onZone = OnZoneStatusChanged;
            _onVital = OnVitalStateChanged;
            _onSurfaceBroken = OnSurfaceBroken;
        }

        void OnEnable()
        {
            if (Instance != this) return;
            EventBus<DamageEvent>.Subscribe(_onDamage);
            EventBus<ZoneStatusChangedEvent>.Subscribe(_onZone);
            EventBus<VitalStateChangedEvent>.Subscribe(_onVital);
            EventBus<SurfaceBrokenEvent>.Subscribe(_onSurfaceBroken);
        }

        void OnDisable()
        {
            if (_onDamage == null) return;
            EventBus<DamageEvent>.Unsubscribe(_onDamage);
            EventBus<ZoneStatusChangedEvent>.Unsubscribe(_onZone);
            EventBus<VitalStateChangedEvent>.Unsubscribe(_onVital);
            EventBus<SurfaceBrokenEvent>.Unsubscribe(_onSurfaceBroken);
        }

        void OnDestroy()
        {
            foreach (var chunk in _decalChunks) chunk.Dispose();
            _poolBatch?.Dispose();
            if (Instance == this) Instance = null;
        }

        void EnsureAssets()
        {
            if (variants == null) variants = BloodAtlas.GenerateArray(128, 140);
            _slices = variants.depth;

            var surface = Shader.Find("Game/Blood Surface");
            var particle = Shader.Find("Game/Blood Particle");
            if (surface == null || particle == null)
                Debug.LogError("Blood shaders are missing (Assets/_Project/Shaders). Blood will not render.", this);

            if (decalMaterial == null && surface != null)
                decalMaterial = new Material(surface) { name = "Blood Decals (runtime)", renderQueue = 2900 };
            if (poolMaterial == null && surface != null)
            {
                poolMaterial = new Material(surface) { name = "Blood Pools (runtime)", renderQueue = 2899 };
                poolMaterial.SetFloat("_DryTime", 900f);
                poolMaterial.SetFloat("_WetSmoothness", 0.97f);
                poolMaterial.SetFloat("_Opacity", 0.97f);
            }
            if (decalMaterial != null && decalMaterial.GetTexture(BloodArrayId) == null) decalMaterial.SetTexture(BloodArrayId, variants);
            if (poolMaterial != null && poolMaterial.GetTexture(BloodArrayId) == null) poolMaterial.SetTexture(BloodArrayId, variants);

            if (dropletMaterial == null && particle != null)
                dropletMaterial = new Material(particle) { name = "Blood Droplets (runtime)", mainTexture = BloodAtlas.GenerateSoftDot(64, 0.6f) };
            if (mistMaterial == null && particle != null)
                mistMaterial = new Material(particle) { name = "Blood Mist (runtime)", mainTexture = BloodAtlas.GenerateSoftDot(128, 0f) };
        }

        void AddDecalChunk()
        {
            var chunk = new BloodQuadBatch(decalsPerChunk, "Blood Decals " + _decalChunks.Count);
            _decalChunks.Add(chunk);
            CreateBatchRenderer("Decals " + (_decalChunks.Count - 1), chunk.Mesh, decalMaterial);
            System.Array.Resize(ref _decalCenters, _decalChunks.Count * decalsPerChunk);
        }

        void CreateBatchRenderer(string objectName, Mesh mesh, Material material)
        {
            var go = new GameObject(objectName, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(transform, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        }

        ParticleSystem CreateMist()
        {
            var go = new GameObject("Mist", typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxMistParticles;
            main.gravityModifier = 0.08f;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.35f), new Keyframe(0.25f, 0.85f), new Keyframe(1f, 1.5f)));

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2.5f;
            drag.limit = 50f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = mistMaterial;
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        // ------------------------------------------------------------------ public API

        /// <summary>Droplet burst. Droplets that land become stuck spatter and feed floor pools.</summary>
        public void Spray(Vector3 point, Vector3 direction, float spreadDegrees, int count, float speedMin, float speedMax, float size = 0.035f)
        {
            _droplets.Emit(point, direction, spreadDegrees, speedMin, speedMax, count, size, bloodColor);
        }

        /// <summary>Short-lived red fog for headshots, explosions and severed limbs.</summary>
        public void Mist(Vector3 point, Vector3 drift, int count, float size)
        {
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                emit.position = point + Random.insideUnitSphere * 0.12f;
                emit.velocity = drift * Random.Range(0.3f, 1.2f) + Random.insideUnitSphere * 1.1f;
                emit.startSize = size * Random.Range(0.6f, 1.4f);
                emit.startLifetime = Random.Range(0.7f, 1.7f);
                emit.rotation = Random.Range(0f, 360f);
                emit.startColor = new Color32(bloodColor.r, bloodColor.g, bloodColor.b, (byte)Random.Range(70, 130));
                _mist.Emit(emit, 1);
            }
        }

        /// <summary>Stuck blood on a static surface. Layers stack and stay for the whole session.</summary>
        public bool AddDecal(Vector3 point, Vector3 normal, float halfSize, BloodAtlas.Pattern pattern, Vector3 flowDirection, float opacity = 1f)
        {
            if (_decalFrame != Time.frameCount) { _decalFrame = Time.frameCount; _decalsThisFrame = 0; }
            if (_decalsThisFrame >= maxDecalsPerFrame) return false;
            _decalsThisFrame++;

            normal.Normalize();
            Vector3 tangent = Vector3.ProjectOnPlane(flowDirection, normal);
            if (!BloodAtlas.IsDirectional(pattern) || tangent.sqrMagnitude < 1e-4f)
            {
                Vector3 reference = Mathf.Abs(normal.y) < 0.95f ? Vector3.up : Vector3.right;
                tangent = Quaternion.AngleAxis(Random.Range(0f, 360f), normal) * Vector3.Cross(normal, reference);
            }
            tangent.Normalize();
            halfSize = FitToSurface(point, normal, tangent, halfSize);

            int slot;
            if (_decalCount < _decalChunks.Count * decalsPerChunk) slot = _decalCount++;
            else if (_decalChunks.Count < maxDecalChunks) { AddDecalChunk(); slot = _decalCount++; }
            else { slot = _recycleCursor; _recycleCursor = (_recycleCursor + 1) % _decalCount; }

            // Stagger the lift so stacked layers don't z-fight each other.
            float lift = 0.003f + (slot & 15) * 0.0004f;
            Vector3 center = point + normal * lift;
            byte shade = (byte)Random.Range(185, 256);
            _decalCenters[slot] = center;
            _decalChunks[slot / decalsPerChunk].SetQuad(slot % decalsPerChunk, center, normal, tangent, halfSize, halfSize,
                BloodAtlas.RandomSlice(pattern, _slices), new Color32(shade, shade, shade, (byte)(Mathf.Clamp01(opacity) * 255f)), Time.time);
            DecalsPlaced++;
            return true;
        }

        public void AddPoolBlood(Vector3 point, Vector3 normal, float ml) => _pools.AddBlood(point, normal, ml * poolVolumeScale);

        /// <summary>Throws a splat at whatever static surface lies along the ray.</summary>
        public bool Splat(Vector3 origin, Vector3 direction, float maxDistance, float halfSize, BloodAtlas.Pattern pattern)
        {
            if (!Physics.Raycast(origin, direction, out var hit, maxDistance, worldMask, QueryTriggerInteraction.Ignore)) return false;
            if (hit.rigidbody != null && !hit.rigidbody.isKinematic) return false;
            // Farther surfaces catch a wider, thinner pattern.
            float spread = 1f + hit.distance * 0.12f;
            bool wall = Mathf.Abs(hit.normal.y) < 0.5f;
            if (!AddDecal(hit.point, hit.normal, halfSize * spread, pattern, wall ? Vector3.down + direction * 0.3f : direction,
                    Mathf.Lerp(1f, 0.75f, hit.distance / maxDistance))) return false;
            // Heavy splats on walls run down.
            if (wall && halfSize > 0.2f && Random.value < 0.5f)
                AddDecal(hit.point + Vector3.down * halfSize * 0.6f, hit.normal, halfSize * 0.7f, BloodAtlas.Pattern.Run, Vector3.down);
            if (hit.normal.y > 0.6f) AddPoolBlood(hit.point, hit.normal, 6f * halfSize * 10f);
            return true;
        }

        public CharacterBloodSkin GetSkin(CharacterHealth character)
        {
            if (character == null) return null;
            if (!character.TryGetComponent<CharacterBloodSkin>(out var skin)) skin = character.gameObject.AddComponent<CharacterBloodSkin>();
            return skin;
        }

        // ------------------------------------------------------------------ event reactions

        void OnDamage(in DamageEvent e)
        {
            if (e.Target == null || e.WoundType == WoundType.Fire) return;

            bool blocked = (e.Flags & DamageFlags.ArmorBlocked) != 0;
            bool corpse = (e.Flags & DamageFlags.CorpseHit) != 0;
            bool exits = (e.Flags & DamageFlags.Overpenetrated) != 0;
            bool headshot = e.Region == BodyRegion.Head;

            float power = Mathf.Clamp01(e.Damage / 60f) * 0.6f + Mathf.Clamp01(e.BleedRateAdded / 60f) * 0.4f;
            float amount = Mathf.Lerp(0.4f, 1f, power) * RegionScale(e.Region) * WoundScale(e.WoundType) * goreScale;
            if (blocked) amount *= 0.1f;
            if (corpse) amount *= 0.6f;

            var pattern = PatternFor(e.WoundType);
            Vector3 back = e.Normal.sqrMagnitude > 1e-4f ? e.Normal.normalized : -e.Direction;
            int count = Mathf.Clamp(Mathf.RoundToInt(110f * amount), blocked ? 3 : 50, 200);

            // Entry: back-splash toward the shooter.
            Spray(e.Point + back * 0.02f, back, 55f, exits ? count * 2 / 5 : count, 1.2f, 5f);

            if (exits)
            {
                // Exit wound: the bulk of the blood leaves along the shot and paints whatever is behind the victim.
                Vector3 exit = e.Point + e.Direction * 0.28f;
                Spray(exit, e.Direction, 22f, count * 3 / 5, 3f, 9f, 0.04f);
                int splats = 2 + Mathf.RoundToInt(amount * 2.5f);
                for (int i = 0; i < splats; i++)
                {
                    Vector3 dir = (e.Direction + Random.insideUnitSphere * 0.22f).normalized;
                    Splat(exit, dir, 8f, Random.Range(0.25f, 0.6f) * Mathf.Min(amount, 2f), i == 0 ? pattern : BloodAtlas.Pattern.Spray);
                }
            }
            else if (!blocked)
            {
                // No exit: blood is thrown back and sideways off the wound.
                for (int i = 0; i < 2; i++)
                    Splat(e.Point, (back + Random.insideUnitSphere * 0.7f).normalized, 3.5f, Random.Range(0.15f, 0.35f) * Mathf.Min(amount, 2f), pattern);
            }

            if (!blocked)
            {
                // Something always reaches the floor under the victim.
                if (Physics.Raycast(e.Point, Vector3.down, out var ground, 3f, worldMask, QueryTriggerInteraction.Ignore))
                {
                    AddDecal(ground.point, ground.normal, Random.Range(0.18f, 0.4f) * Mathf.Min(amount, 2f), pattern, e.Direction);
                    AddPoolBlood(ground.point, ground.normal, 12f + e.Damage * 0.8f * amount);
                }

                if (headshot || e.WoundType == WoundType.Explosive || e.Damage >= 80f)
                    Mist(e.Point, e.Direction, Mathf.RoundToInt(Mathf.Lerp(6f, 16f, power) * Mathf.Min(goreScale, 2f)), headshot ? 0.7f : 1f);

                bool arterial = e.Region == BodyRegion.Neck || (e.OrgansHit & OrganMask.Heart) != 0 || (e.Flags & DamageFlags.Severed) != 0;
                if (arterial && e.Zone != null) AddSpurt(e.Zone.transform, e.Point, back, corpse ? 2.5f : 7f, 1f);
            }

            if (e.Zone != null)
            {
                float radius = (0.035f + 0.05f * power) * (e.WoundType == WoundType.Explosive ? 1.6f : 1f) * (blocked ? 0.4f : 1f);
                GetSkin(e.Target).AddWound(e.Zone.transform, e.Point, radius, !blocked);
            }

            if (amount > 0.9f && !blocked) SplashBystanders(e.Target, e.Point);
            if (!corpse) Track(e.Target);
        }

        void OnZoneStatusChanged(in ZoneStatusChangedEvent e)
        {
            if (e.Target == null || !e.Became(ZoneStatus.Severed)) return;
            Transform bone = FindZoneBone(e.Target, e.Region);
            if (bone == null) return;
            Vector3 outward = e.Direction.sqrMagnitude > 1e-4f ? e.Direction.normalized : Vector3.up;
            Spray(bone.position, outward, 60f, 160, 2f, 8f, 0.045f);
            Mist(bone.position, outward, 14, 1.1f);
            AddSpurt(bone.parent != null ? bone.parent : bone, bone.position, outward, 9f, 1.6f);
        }

        void OnVitalStateChanged(in VitalStateChangedEvent e)
        {
            if (e.Target == null || e.Current != VitalState.Dead) return;
            // Death releases a last surge so every body ends up lying in its own blood.
            Vector3 origin = e.Cause.Point.sqrMagnitude > 1e-4f ? e.Cause.Point : e.Target.transform.position + Vector3.up;
            if (Physics.Raycast(origin, Vector3.down, out var ground, 4f, worldMask, QueryTriggerInteraction.Ignore))
                AddPoolBlood(ground.point, ground.normal, 180f * goreScale);
            Track(e.Target);
        }

        void OnSurfaceBroken(in SurfaceBrokenEvent e)
        {
            var bounds = e.Bounds;
            bounds.Expand(0.04f);
            for (int slot = 0; slot < _decalCount; slot++)
            {
                if (!bounds.Contains(_decalCenters[slot])) continue;
                _decalChunks[slot / decalsPerChunk].ClearQuad(slot % decalsPerChunk);
                _decalCenters[slot] = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            }
            _pools.RemoveInside(bounds);
        }

        /// <summary>Called by BloodParticles for every droplet that hits something.</summary>
        public void OnDropletLanded(Vector3 point, Vector3 normal, Vector3 velocity, Collider collider)
        {
            if (collider == null) return;
            var body = collider.attachedRigidbody;
            // World-space decals can't follow moving bodies; those get their blood through other paths.
            if (body != null && !body.isKinematic) return;

            float speed = velocity.magnitude;
            float size = Mathf.Lerp(0.035f, 0.13f, Mathf.Clamp01(speed / 9f)) * Random.Range(0.7f, 1.4f);
            if (normal.y > 0.6f)
            {
                AddDecal(point, normal, size, Random.value < 0.6f ? BloodAtlas.Pattern.Drip : BloodAtlas.Pattern.Puncture, velocity);
                AddPoolBlood(point, normal, 2.5f);
            }
            else if (normal.y < -0.6f)
            {
                // Ceiling: blood hangs in drops.
                AddDecal(point, normal, size, BloodAtlas.Pattern.Drip, Vector3.zero);
            }
            else
            {
                // Walls: the stain runs down.
                AddDecal(point, normal, size * 1.4f, BloodAtlas.Pattern.Run, Vector3.down);
            }
        }

        // ------------------------------------------------------------------ ongoing bleeding

        void Track(CharacterHealth health)
        {
            for (int i = 0; i < _bleeders.Count; i++)
                if (_bleeders[i].Health == health) { _bleeders[i].IdleTime = 0f; return; }

            var bleeder = new Bleeder { Health = health, NextCough = Time.time + Random.Range(1f, 3f) };
            var zones = health.HitZones;
            for (int i = 0; i < zones.Count; i++)
                if (zones[i] != null) bleeder.Bones[(int)zones[i].Region] = zones[i].transform;
            _bleeders.Add(bleeder);
        }

        void AddSpurt(Transform bone, Vector3 worldPoint, Vector3 worldDirection, float duration, float strength)
        {
            if (_spurts.Count >= 16) _spurts.RemoveAt(0);
            _spurts.Add(new Spurt
            {
                Bone = bone,
                LocalPoint = bone.InverseTransformPoint(worldPoint),
                LocalDirection = bone.InverseTransformDirection(worldDirection),
                EndTime = Time.time + duration,
                Strength = strength,
                Phase = Random.value,
            });
        }

        void Update()
        {
            Shader.SetGlobalFloat(BloodTimeId, Time.time);
            float dt = Time.deltaTime;
            if (dt <= 0f) return;

            UpdateSpurts(dt);

            _bleedTimer += dt;
            if (_bleedTimer >= 0.1f)
            {
                UpdateBleeders(_bleedTimer);
                _bleedTimer = 0f;
            }
            _pools.Update(dt);
        }

        void LateUpdate()
        {
            for (int i = 0; i < _decalChunks.Count; i++) _decalChunks[i].Upload();
            _poolBatch.Upload();
        }

        void UpdateSpurts(float dt)
        {
            for (int i = _spurts.Count - 1; i >= 0; i--)
            {
                var s = _spurts[i];
                if (s.Bone == null || Time.time >= s.EndTime) { _spurts.RemoveAt(i); continue; }

                // Heartbeat pulses that weaken as the pressure drops.
                float beat = Mathf.Sin((Time.time * 1.4f + s.Phase) * Mathf.PI * 2f);
                float pulse = beat > 0f ? beat * beat : 0f;
                float remaining = Mathf.Clamp01((s.EndTime - Time.time) / 4f);
                s.Accumulator += pulse * s.Strength * remaining * goreScale * 90f * dt;
                int count = (int)s.Accumulator;
                if (count > 0)
                {
                    s.Accumulator -= count;
                    Vector3 origin = s.Bone.TransformPoint(s.LocalPoint);
                    Vector3 direction = (s.Bone.TransformDirection(s.LocalDirection) + Vector3.up * 0.35f).normalized;
                    Spray(origin, direction, 9f, count, 2f + 2.5f * pulse * remaining, 3f + 4f * pulse * remaining, 0.04f);
                }
                _spurts[i] = s;
            }
        }

        void UpdateBleeders(float dt)
        {
            for (int i = _bleeders.Count - 1; i >= 0; i--)
            {
                var b = _bleeders[i];
                if (b.Health == null) { _bleeders.RemoveAt(i); continue; }

                float total = 0f;
                for (int r = 0; r < DamageEnumUtil.RegionCount; r++)
                {
                    float rate = b.Health.GetExternalBleedRate((BodyRegion)r);
                    if (rate < 0.5f) continue;
                    Transform bone = b.Bones[r];
                    if (bone == null) continue;
                    total += rate;

                    // The blood the damage model says was lost ends up on the floor under the wound.
                    if (Physics.Raycast(bone.position, Vector3.down, out var ground, 3f, worldMask, QueryTriggerInteraction.Ignore))
                        AddPoolBlood(ground.point, ground.normal, rate * dt);

                    b.DripAccumulator += Mathf.Min(rate, 60f) * 0.12f * dt * goreScale;
                    int drips = (int)b.DripAccumulator;
                    if (drips > 0)
                    {
                        b.DripAccumulator -= drips;
                        Spray(bone.position, Vector3.down, 25f, Mathf.Min(drips, 6), 0.1f, 0.9f, 0.03f);
                    }
                }

                bool lungsHit = b.Health.IsAlive && (b.Health.GetOrganHealth01(OrganType.LungLeft) < 0.999f || b.Health.GetOrganHealth01(OrganType.LungRight) < 0.999f);
                if (lungsHit && Time.time >= b.NextCough) Cough(b);

                b.IdleTime = total > 0f || lungsHit ? 0f : b.IdleTime + dt;
                if (b.IdleTime > 5f) _bleeders.RemoveAt(i);
            }
        }

        /// <summary>Lung wounds fill the airway: the character coughs blood out of the mouth.</summary>
        void Cough(Bleeder b)
        {
            b.NextCough = Time.time + Random.Range(2.5f, 5.5f);
            Transform head = b.Bones[(int)BodyRegion.Head];
            if (head == null) return;
            bool lying = Physics.Raycast(head.position, Vector3.down, 0.45f, worldMask, QueryTriggerInteraction.Ignore);
            Vector3 forward = lying ? Vector3.up : b.Health.transform.forward;
            Vector3 mouth = head.position + forward * 0.1f + Vector3.down * 0.04f;
            Spray(mouth, (forward + Vector3.down * 0.25f).normalized, 28f, Mathf.RoundToInt(30 * goreScale), 1.2f, 3.6f, 0.03f);
            Mist(mouth, forward, 4, 0.35f);
        }

        // ------------------------------------------------------------------ helpers

        void SplashBystanders(CharacterHealth victim, Vector3 point)
        {
            int n = Physics.OverlapSphereNonAlloc(point, 1.8f, _overlap, GameLayers.HitboxMask, QueryTriggerInteraction.Ignore);
            _splashed.Clear();
            for (int i = 0; i < n && _splashed.Count < 3; i++)
            {
                if (!_overlap[i].TryGetComponent<HitZone>(out var zone) || zone.Owner == null || zone.Owner == victim) continue;
                if (_splashed.Contains(zone.Owner)) continue;
                _splashed.Add(zone.Owner);
                GetSkin(zone.Owner).AddWound(zone.transform, _overlap[i].ClosestPoint(point), Random.Range(0.04f, 0.08f), false, 0.85f);
            }
        }

        float FitToSurface(Vector3 point, Vector3 normal, Vector3 tangent, float halfSize)
        {
            if (halfSize < 0.1f) return halfSize;
            Vector3 bitangent = Vector3.Cross(tangent, normal);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                bool supported = true;
                for (int c = 0; c < 4 && supported; c++)
                {
                    Vector3 corner = point + tangent * ((c & 1) == 0 ? -halfSize : halfSize) * 0.8f
                                           + bitangent * ((c & 2) == 0 ? -halfSize : halfSize) * 0.8f;
                    supported = Physics.Raycast(corner + normal * 0.1f, -normal, 0.2f, worldMask, QueryTriggerInteraction.Ignore);
                }
                if (supported) return halfSize;
                // Hanging over an edge: shrink rather than float in the air.
                halfSize *= 0.55f;
            }
            return halfSize;
        }

        static Transform FindZoneBone(CharacterHealth health, BodyRegion region)
        {
            var zones = health.HitZones;
            for (int i = 0; i < zones.Count; i++)
                if (zones[i] != null && zones[i].Region == region) return zones[i].transform;
            return null;
        }

        static BloodAtlas.Pattern PatternFor(WoundType wound)
        {
            switch (wound)
            {
                case WoundType.Incision: return BloodAtlas.Pattern.Spray;
                case WoundType.Blunt: return BloodAtlas.Pattern.Smear;
                case WoundType.Explosive: return BloodAtlas.Pattern.Splash;
                default: return BloodAtlas.Pattern.Puncture;
            }
        }

        static float WoundScale(WoundType wound)
        {
            switch (wound)
            {
                case WoundType.Explosive: return 2f;
                case WoundType.Incision: return 1.4f;
                case WoundType.Blunt: return 0.55f;
                default: return 1f;
            }
        }

        static float RegionScale(BodyRegion region)
        {
            switch (region)
            {
                case BodyRegion.Head: return 1.6f;
                case BodyRegion.Neck: return 1.8f;
                case BodyRegion.UpperTorso:
                case BodyRegion.LowerTorso:
                case BodyRegion.Pelvis: return 1.2f;
                case BodyRegion.ThighLeft:
                case BodyRegion.ThighRight: return 0.9f;
                default: return 0.65f;
            }
        }
    }
}
