using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.Sandbox
{
    /// <summary>
    /// Placeholder blood VFX until system 3: one world-space ParticleSystem that bursts on every
    /// DamageEvent, sized by wound, body part and bleed rate, with a global per-frame cap.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class SandboxBloodEmitter : MonoBehaviour
    {
        [SerializeField] int maxParticlesPerHit = 60;
        [SerializeField] int maxParticlesPerFrame = 200;
        [SerializeField] int maxAliveParticles = 800;
        [SerializeField] float baseSpeed = 2.5f;
        [SerializeField] Color bloodColor = new Color(0.35f, 0f, 0f, 1f);
        [Tooltip("Configure the ParticleSystem modules from code on Awake.")]
        [SerializeField] bool autoConfigure = true;

        ParticleSystem _particles;
        GameEventHandler<DamageEvent> _onDamage;
        int _frame = -1;
        int _emittedThisFrame;

        public int EmittedThisFrame => _frame == Time.frameCount ? _emittedThisFrame : 0;

        void Awake()
        {
            _particles = GetComponent<ParticleSystem>();
            _onDamage = OnDamage;
            if (autoConfigure) Configure();
        }

        void OnEnable() => EventBus<DamageEvent>.Subscribe(_onDamage);
        void OnDisable() => EventBus<DamageEvent>.Unsubscribe(_onDamage);

        void Configure()
        {
            var main = _particles.main;
            main.loop = true;
            main.playOnAwake = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            main.maxParticles = maxAliveParticles;
            main.startLifetime = 2f;

            var emission = _particles.emission;
            emission.enabled = false;

            var shape = _particles.shape;
            shape.enabled = false;

            var collision = _particles.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.Medium;
            collision.bounce = 0f;
            collision.dampen = 1f;
            collision.lifetimeLoss = 1f;

            if (!_particles.isPlaying) _particles.Play();
        }

        void OnDamage(in DamageEvent e)
        {
            if (e.WoundType == WoundType.Fire) return;

            if (_frame != Time.frameCount) { _frame = Time.frameCount; _emittedThisFrame = 0; }
            int budget = maxParticlesPerFrame - _emittedThisFrame;
            if (budget <= 0) return;

            float regionScale = RegionScale(e.Region);
            float raw = (e.BleedRateAdded * 0.6f + e.Damage * 0.4f) * regionScale;
            if ((e.Flags & DamageFlags.CorpseHit) != 0) raw *= 0.5f;
            if ((e.Flags & DamageFlags.ArmorBlocked) != 0) raw *= 0.15f;
            int count = Mathf.Min(Mathf.Clamp(Mathf.RoundToInt(raw), 2, maxParticlesPerHit), budget);
            _emittedThisFrame += count;

            Vector3 back = e.Normal.sqrMagnitude > 0f ? e.Normal : -e.Direction;
            bool exit = (e.Flags & DamageFlags.Overpenetrated) != 0;
            float speed = baseSpeed * (e.WoundType == WoundType.Explosive ? 2.5f : 1f) * (e.Region == BodyRegion.Head ? 1.6f : 1f);

            var p = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                // Exit wounds spray forward along the shot, entry wounds splash back.
                Vector3 baseDir = exit && (i & 1) == 0 ? e.Direction : back;
                Vector3 dir = Vector3.Slerp(baseDir, Random.onUnitSphere, 0.35f).normalized;
                p.position = e.Point + back * 0.02f;
                p.velocity = dir * speed * Random.Range(0.4f, 1.4f);
                p.startSize = Random.Range(0.015f, 0.05f) * (e.Region == BodyRegion.Head ? 1.3f : 1f);
                p.startLifetime = Random.Range(0.8f, 2f);
                p.startColor = Color.Lerp(bloodColor, Color.black, Random.value * 0.4f);
                _particles.Emit(p, 1);
            }
        }

        static float RegionScale(BodyRegion region)
        {
            switch (region)
            {
                case BodyRegion.Head: return 2f;
                case BodyRegion.Neck: return 1.8f;
                case BodyRegion.UpperTorso:
                case BodyRegion.LowerTorso:
                case BodyRegion.Pelvis: return 1f;
                default: return 0.5f;
            }
        }
    }
}
