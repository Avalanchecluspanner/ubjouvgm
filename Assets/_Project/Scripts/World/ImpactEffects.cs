using Game.Core;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.World
{
    /// <summary>
    /// Pooled world effects: impact dust and sparks, debris chunks and glass shards, explosions and fires.
    /// One particle system per effect type, so impacts cost a handful of draw calls however many there are.
    /// Created by the map builder with its materials; creates itself with runtime materials if missing.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class ImpactEffects : MonoBehaviour
    {
        const int FlashLights = 3;

        [SerializeField] Material dustMaterial;
        [SerializeField] Material additiveMaterial;
        [Min(16)] [SerializeField] int maxDebris = 120;

        static ImpactEffects s_instance;
        static bool s_quitting;

        ParticleSystem _dust, _sparks, _fire, _smoke;
        readonly List<Rigidbody> _debris = new List<Rigidbody>();
        int _debrisCursor;
        Mesh _cube;
        Light[] _flashes;
        float[] _flashEnd;
        float[] _flashPeak;

        public static ImpactEffects Instance
        {
            get
            {
                if (s_instance == null && Application.isPlaying && !s_quitting)
                    new GameObject("Impact Effects").AddComponent<ImpactEffects>();
                return s_instance;
            }
        }

        public void Configure(Material dust, Material additive)
        {
            dustMaterial = dust;
            additiveMaterial = additive;
        }

        void Awake()
        {
            if (s_instance != null && s_instance != this) { Destroy(gameObject); return; }
            s_instance = this;
            transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            var dot = SoftDot(64);
            if (dustMaterial == null)
            {
                var shader = Shader.Find("Game/Blood Particle");
                if (shader != null) dustMaterial = new Material(shader) { mainTexture = dot };
            }
            if (additiveMaterial == null)
            {
                var shader = Shader.Find("Game/Additive Particle");
                if (shader != null) additiveMaterial = new Material(shader) { mainTexture = dot };
            }

            _dust = CreateSystem("Dust", dustMaterial, 800, 0.35f, ParticleSystemRenderMode.Billboard);
            _sparks = CreateSystem("Sparks", additiveMaterial, 400, 1f, ParticleSystemRenderMode.Stretch);
            _fire = CreateSystem("Fire", additiveMaterial, 300, -0.15f, ParticleSystemRenderMode.Billboard);
            _smoke = CreateSystem("Smoke", dustMaterial, 300, -0.08f, ParticleSystemRenderMode.Billboard);
            _cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");

            _flashes = new Light[FlashLights];
            _flashEnd = new float[FlashLights];
            _flashPeak = new float[FlashLights];
            for (int i = 0; i < FlashLights; i++)
            {
                var light = new GameObject("Flash").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.type = LightType.Point;
                light.color = new Color(1f, 0.62f, 0.3f);
                light.shadows = LightShadows.None;
                light.enabled = false;
                _flashes[i] = light;
            }
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void OnApplicationQuit() => s_quitting = true;

        ParticleSystem CreateSystem(string systemName, Material material, int max, float gravity, ParticleSystemRenderMode mode)
        {
            var go = new GameObject(systemName, typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            var ps = go.GetComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = max;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, 1.6f)));

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 1.5f;
            drag.limit = 100f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.renderMode = mode;
            renderer.velocityScale = 0.03f;
            renderer.lengthScale = 2f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            ps.Play();
            return ps;
        }

        // ---------------------------------------------------------------- public API

        public static void Play(SurfaceMaterial material, Vector3 point, Vector3 normal, Vector3 direction)
        {
            var fx = Instance;
            if (fx != null) fx.PlayImpact(material, point, normal.sqrMagnitude > 1e-4f ? normal.normalized : -direction);
        }

        public static void SpawnDebris(SurfaceMaterial material, Bounds bounds, Material renderMaterial, Vector3 point, Vector3 velocity, int count)
        {
            var fx = Instance;
            if (fx != null) fx.Debris(material, bounds, renderMaterial, point, velocity, count);
        }

        public static void Explode(Vector3 center, float radius)
        {
            var fx = Instance;
            if (fx != null) fx.Fireball(center, radius);
        }

        /// <summary>Burning wreck: fire and smoke attached to <paramref name="parent"/> for <paramref name="duration"/> seconds.</summary>
        public static void Burn(Transform parent, Vector3 localOffset, float duration)
        {
            var fx = Instance;
            if (fx != null) fx.StartFire(parent, localOffset, duration);
        }

        // ---------------------------------------------------------------- effects

        void PlayImpact(SurfaceMaterial material, Vector3 point, Vector3 normal)
        {
            var props = SurfaceTable.Get(material);
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            int count = material == SurfaceMaterial.Glass ? 10 : material == SurfaceMaterial.Fabric ? 4 : 8;
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (normal + Random.insideUnitSphere * 0.7f).normalized;
                emit.position = point + normal * 0.02f;
                emit.velocity = dir * Random.Range(0.5f, material == SurfaceMaterial.Glass ? 4f : 2.2f);
                emit.startSize = Random.Range(0.04f, material == SurfaceMaterial.Concrete || material == SurfaceMaterial.Drywall ? 0.22f : 0.1f);
                emit.startLifetime = Random.Range(0.5f, 1.4f);
                emit.rotation = Random.Range(0f, 360f);
                float shade = Random.Range(0.8f, 1.1f);
                emit.startColor = new Color(props.DustColor.r * shade, props.DustColor.g * shade, props.DustColor.b * shade, 0.75f);
                _dust.Emit(emit, 1);
            }

            if (!props.Sparks) return;
            for (int i = 0; i < 12; i++)
            {
                Vector3 dir = Vector3.Reflect(-normal, normal + Random.insideUnitSphere * 0.9f).normalized;
                emit.position = point + normal * 0.01f;
                emit.velocity = (normal + Random.insideUnitSphere).normalized * Random.Range(3f, 9f) + dir;
                emit.startSize = Random.Range(0.012f, 0.03f);
                emit.startLifetime = Random.Range(0.15f, 0.45f);
                emit.startColor = new Color(1f, Random.Range(0.55f, 0.85f), 0.3f, 1f);
                _sparks.Emit(emit, 1);
            }
        }

        void Debris(SurfaceMaterial material, Bounds bounds, Material renderMaterial, Vector3 point, Vector3 velocity, int count)
        {
            if (renderMaterial == null || count <= 0) return;
            for (int i = 0; i < count; i++)
            {
                var body = NextDebris();
                var t = body.transform;
                Vector3 size;
                switch (material)
                {
                    case SurfaceMaterial.Glass: size = new Vector3(Random.Range(0.05f, 0.16f), Random.Range(0.06f, 0.2f), 0.008f); break;
                    case SurfaceMaterial.Wood: size = new Vector3(Random.Range(0.02f, 0.05f), Random.Range(0.02f, 0.04f), Random.Range(0.12f, 0.35f)); break;
                    case SurfaceMaterial.Drywall: size = new Vector3(Random.Range(0.08f, 0.25f), Random.Range(0.08f, 0.25f), 0.015f); break;
                    default: size = Vector3.one * Random.Range(0.06f, 0.22f); break;
                }
                Vector3 position = new Vector3(
                    Random.Range(bounds.min.x, bounds.max.x),
                    Random.Range(bounds.min.y, bounds.max.y),
                    Random.Range(bounds.min.z, bounds.max.z));
                t.SetPositionAndRotation(position, Random.rotation);
                t.localScale = size;
                body.GetComponent<MeshRenderer>().sharedMaterial = renderMaterial;
                body.gameObject.SetActive(true);
                body.isKinematic = false;
                body.mass = Mathf.Max(0.05f, size.x * size.y * size.z * (material == SurfaceMaterial.Concrete ? 2400f : 700f));
                // Pieces near the impact fly hardest.
                float near = 1f - Mathf.Clamp01(Vector3.Distance(position, point) / Mathf.Max(0.3f, bounds.extents.magnitude * 2f));
                body.SetVelocity(velocity * Mathf.Lerp(0.3f, 1.2f, near) + Random.insideUnitSphere * 1.5f);
                body.angularVelocity = Random.insideUnitSphere * 12f;
            }
        }

        Rigidbody NextDebris()
        {
            if (_debris.Count < maxDebris)
            {
                var go = new GameObject("Debris", typeof(MeshFilter), typeof(MeshRenderer), typeof(BoxCollider), typeof(Rigidbody));
                go.transform.SetParent(transform, false);
                go.layer = GameLayers.Gib;
                go.GetComponent<MeshFilter>().sharedMesh = _cube;
                var renderer = go.GetComponent<MeshRenderer>();
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                var body = go.GetComponent<Rigidbody>();
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.SetDamping(0.05f, 0.3f);
                _debris.Add(body);
                return body;
            }
            // Pool full: the oldest piece is reused.
            var reused = _debris[_debrisCursor];
            _debrisCursor = (_debrisCursor + 1) % _debris.Count;
            return reused;
        }

        void Fireball(Vector3 center, float radius)
        {
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 40; i++)
            {
                emit.position = center + Random.insideUnitSphere * radius * 0.25f;
                emit.velocity = Random.insideUnitSphere * radius * 1.4f + Vector3.up * 2f;
                emit.startSize = Random.Range(0.8f, 2.2f) * radius * 0.35f;
                emit.startLifetime = Random.Range(0.35f, 0.8f);
                emit.rotation = Random.Range(0f, 360f);
                emit.startColor = new Color(1f, Random.Range(0.4f, 0.7f), Random.Range(0.1f, 0.25f), 1f);
                _fire.Emit(emit, 1);
            }
            for (int i = 0; i < 30; i++)
            {
                emit.position = center + Random.insideUnitSphere * radius * 0.4f;
                emit.velocity = Random.insideUnitSphere * radius * 0.6f + Vector3.up * Random.Range(1.5f, 4f);
                emit.startSize = Random.Range(1.5f, 3.5f) * radius * 0.3f;
                emit.startLifetime = Random.Range(2.5f, 5f);
                emit.rotation = Random.Range(0f, 360f);
                float grey = Random.Range(0.08f, 0.18f);
                emit.startColor = new Color(grey, grey, grey, 0.7f);
                _smoke.Emit(emit, 1);
            }
            for (int i = 0; i < 30; i++)
            {
                emit.position = center;
                emit.velocity = Random.onUnitSphere * Random.Range(6f, 18f) + Vector3.up * 4f;
                emit.startSize = Random.Range(0.02f, 0.05f);
                emit.startLifetime = Random.Range(0.4f, 1.2f);
                emit.startColor = new Color(1f, 0.7f, 0.35f, 1f);
                _sparks.Emit(emit, 1);
            }
            Flash(center, radius * 3.5f, 9f, 0.25f);
        }

        void StartFire(Transform parent, Vector3 localOffset, float duration)
        {
            var go = new GameObject("Fire");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localOffset;
            go.AddComponent<BurningEmitter>().Begin(this, duration);
        }

        internal void EmitFire(Vector3 position, float dt)
        {
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            int flames = Mathf.Max(1, Mathf.RoundToInt(45f * dt));
            for (int i = 0; i < flames; i++)
            {
                emit.position = position + new Vector3(Random.Range(-1f, 1f), Random.Range(-0.2f, 0.3f), Random.Range(-0.6f, 0.6f));
                emit.velocity = Vector3.up * Random.Range(1f, 2.5f) + Random.insideUnitSphere * 0.3f;
                emit.startSize = Random.Range(0.35f, 0.9f);
                emit.startLifetime = Random.Range(0.4f, 0.9f);
                emit.rotation = Random.Range(0f, 360f);
                emit.startColor = new Color(1f, Random.Range(0.35f, 0.6f), 0.12f, 1f);
                _fire.Emit(emit, 1);
            }
            if (Random.value < dt * 8f)
            {
                emit.position = position + Vector3.up * 0.8f;
                emit.velocity = Vector3.up * Random.Range(1f, 2f) + Random.insideUnitSphere * 0.4f;
                emit.startSize = Random.Range(1f, 2.2f);
                emit.startLifetime = Random.Range(3f, 6f);
                emit.startColor = new Color(0.07f, 0.07f, 0.07f, 0.55f);
                _smoke.Emit(emit, 1);
            }
        }

        void Flash(Vector3 position, float range, float intensity, float duration)
        {
            int slot = 0;
            for (int i = 1; i < FlashLights; i++)
                if (_flashEnd[i] < _flashEnd[slot]) slot = i;
            var light = _flashes[slot];
            light.transform.position = position;
            light.range = range;
            light.intensity = intensity;
            light.enabled = true;
            _flashEnd[slot] = Time.time + duration;
            _flashPeak[slot] = intensity;
        }

        void Update()
        {
            for (int i = 0; i < FlashLights; i++)
            {
                if (!_flashes[i].enabled) continue;
                float left = _flashEnd[i] - Time.time;
                if (left <= 0f) { _flashes[i].enabled = false; continue; }
                _flashes[i].intensity = _flashPeak[i] * Mathf.Clamp01(left / 0.2f);
            }
        }

        static Texture2D SoftDot(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "SoftDot", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                a = a * a * (3f - 2f * a);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
            texture.SetPixels32(pixels);
            texture.Apply(true, false);
            return texture;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_instance = null;
            s_quitting = false;
        }
    }

    [AddComponentMenu("")]
    sealed class BurningEmitter : MonoBehaviour
    {
        ImpactEffects _owner;
        float _end;

        public void Begin(ImpactEffects owner, float duration)
        {
            _owner = owner;
            _end = Time.time + duration;
        }

        void Update()
        {
            if (_owner == null || Time.time > _end) { Destroy(gameObject); return; }
            _owner.EmitFire(transform.position, Time.deltaTime);
        }
    }
}
