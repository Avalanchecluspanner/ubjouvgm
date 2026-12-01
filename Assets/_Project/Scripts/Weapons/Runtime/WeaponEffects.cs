using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Weapons
{
    /// <summary>Pooled tracers and muzzle flashes shared by every weapon in the scene.</summary>
    [DefaultExecutionOrder(-40)]
    public sealed class WeaponEffects : MonoBehaviour
    {
        const int TracerCount = 48;
        const int FlashLightCount = 4;

        [SerializeField] Material additiveMaterial;
        [SerializeField] float tracerLifetime = 0.06f;

        static WeaponEffects s_instance;
        static bool s_quitting;

        LineRenderer[] _tracers;
        float[] _tracerAge;
        int _nextTracer;
        ParticleSystem _flash;
        Light[] _lights;
        float[] _lightEnd;
        int _nextLight;

        public static WeaponEffects Instance
        {
            get
            {
                if (s_instance == null && Application.isPlaying && !s_quitting)
                    new GameObject("Weapon Effects").AddComponent<WeaponEffects>();
                return s_instance;
            }
        }

        public void Configure(Material additive) => additiveMaterial = additive;

        void Awake()
        {
            if (s_instance != null && s_instance != this) { Destroy(gameObject); return; }
            s_instance = this;
            if (additiveMaterial == null)
            {
                var shader = Shader.Find("Game/Additive Particle");
                if (shader != null) additiveMaterial = new Material(shader);
            }
            var flashTexture = FlashTexture(64);
            var tracerMaterial = additiveMaterial != null ? new Material(additiveMaterial) { mainTexture = Texture2D.whiteTexture } : null;
            var flashMaterial = additiveMaterial != null ? new Material(additiveMaterial) { mainTexture = flashTexture } : null;

            _tracers = new LineRenderer[TracerCount];
            _tracerAge = new float[TracerCount];
            for (int i = 0; i < TracerCount; i++)
            {
                var line = new GameObject("Tracer").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.widthMultiplier = 0.014f;
                line.sharedMaterial = tracerMaterial;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.enabled = false;
                _tracers[i] = line;
                _tracerAge[i] = float.MaxValue;
            }

            var go = new GameObject("Muzzle Flash", typeof(ParticleSystem));
            go.transform.SetParent(transform, false);
            _flash = go.GetComponent<ParticleSystem>();
            _flash.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = _flash.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 200;
            main.startSpeed = 0f;
            var emission = _flash.emission;
            emission.enabled = false;
            var shape = _flash.shape;
            shape.enabled = false;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = flashMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            _flash.Play();

            _lights = new Light[FlashLightCount];
            _lightEnd = new float[FlashLightCount];
            for (int i = 0; i < FlashLightCount; i++)
            {
                var light = new GameObject("Muzzle Light").AddComponent<Light>();
                light.transform.SetParent(transform, false);
                light.type = LightType.Point;
                light.range = 6f;
                light.intensity = 3f;
                light.color = new Color(1f, 0.72f, 0.38f);
                light.shadows = LightShadows.None;
                light.enabled = false;
                _lights[i] = light;
            }
        }

        void OnDestroy()
        {
            if (s_instance == this) s_instance = null;
        }

        void OnApplicationQuit() => s_quitting = true;

        public static void Tracer(Vector3 from, Vector3 to, Color color)
        {
            var fx = Instance;
            if (fx == null) return;
            var line = fx._tracers[fx._nextTracer];
            fx._tracerAge[fx._nextTracer] = 0f;
            fx._nextTracer = (fx._nextTracer + 1) % TracerCount;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startColor = new Color(color.r, color.g, color.b, 0.15f);
            line.endColor = color;
            line.enabled = true;
        }

        public static void MuzzleFlash(Vector3 position, Vector3 direction, float scale)
        {
            var fx = Instance;
            if (fx == null) return;
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < 4; i++)
            {
                emit.position = position + direction * (0.03f + i * 0.035f) * scale;
                emit.velocity = direction * 2f;
                emit.startSize = Random.Range(0.08f, 0.16f) * scale * (1f - i * 0.18f);
                emit.startLifetime = 0.045f;
                emit.rotation = Random.Range(0f, 360f);
                emit.startColor = new Color(1f, Random.Range(0.7f, 0.85f), 0.45f, 1f);
                fx._flash.Emit(emit, 1);
            }
            var light = fx._lights[fx._nextLight];
            fx._lightEnd[fx._nextLight] = Time.time + 0.05f;
            fx._nextLight = (fx._nextLight + 1) % FlashLightCount;
            light.transform.position = position + direction * 0.1f;
            light.enabled = true;
        }

        void Update()
        {
            for (int i = 0; i < TracerCount; i++)
            {
                if (_tracerAge[i] > tracerLifetime) continue;
                _tracerAge[i] += Time.unscaledDeltaTime;
                if (_tracerAge[i] > tracerLifetime) _tracers[i].enabled = false;
            }
            for (int i = 0; i < FlashLightCount; i++)
                if (_lights[i].enabled && Time.time > _lightEnd[i]) _lights[i].enabled = false;
        }

        /// <summary>Four-point star with a hot core.</summary>
        static Texture2D FlashTexture(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true, true) { name = "MuzzleFlash", wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float core = Mathf.Clamp01(1f - r * 2.2f);
                float spikes = Mathf.Clamp01(1f - Mathf.Min(Mathf.Abs(dx), Mathf.Abs(dy)) * 9f) * Mathf.Clamp01(1f - r);
                float a = Mathf.Clamp01(core * core + spikes * 0.8f);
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
}
