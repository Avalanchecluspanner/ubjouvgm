using System.Collections.Generic;
using UnityEngine;

namespace Game.Gore
{
    /// <summary>
    /// Blood droplets: one world-space ParticleSystem with a hard particle budget. When the budget is hit the
    /// oldest droplets are faded out early to make room. Every droplet that lands is reported to the BloodSystem,
    /// which turns it into a stuck spatter and feeds floor pools.
    /// </summary>
    [RequireComponent(typeof(ParticleSystem))]
    public sealed class BloodParticles : MonoBehaviour
    {
        ParticleSystem _particles;
        ParticleSystem.Particle[] _buffer;
        readonly List<ParticleCollisionEvent> _collisions = new List<ParticleCollisionEvent>(32);
        BloodSystem _owner;
        int _max;

        public int AliveCount => _particles != null ? _particles.particleCount : 0;

        public void Initialize(BloodSystem owner, int maxParticles, Material material, LayerMask collideWith)
        {
            _owner = owner;
            _max = maxParticles;
            _particles = GetComponent<ParticleSystem>();
            _buffer = new ParticleSystem.Particle[maxParticles];
            _particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = _particles.main;
            main.loop = true;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = maxParticles;
            main.gravityModifier = 1.35f;
            main.startLifetime = 3f;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Local;

            var emission = _particles.emission;
            emission.enabled = false;
            var shape = _particles.shape;
            shape.enabled = false;

            var collision = _particles.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.mode = ParticleSystemCollisionMode.Collision3D;
            collision.quality = ParticleSystemCollisionQuality.High;
            collision.collidesWith = collideWith;
            collision.bounce = 0f;
            collision.dampen = 1f;
            collision.lifetimeLoss = 1f;
            collision.radiusScale = 0.5f;
            collision.enableDynamicColliders = true;
            collision.sendCollisionMessages = true;

            var fade = _particles.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            // Droplets stretch along their velocity so a spray reads as streaks, not dots.
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.025f;
            renderer.lengthScale = 1.6f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            _particles.Play();
        }

        public void Emit(Vector3 position, Vector3 direction, float spreadDegrees, float speedMin, float speedMax,
            int count, float size, Color32 color)
        {
            if (count <= 0 || _particles == null) return;
            count = Mathf.Min(count, _max);
            MakeRoom(count);

            float spread = Mathf.Tan(Mathf.Min(spreadDegrees, 85f) * Mathf.Deg2Rad);
            var emit = new ParticleSystem.EmitParams { applyShapeToPosition = false };
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = (direction + Random.insideUnitSphere * spread).normalized;
                float shade = Random.Range(0.55f, 1f);
                emit.position = position + Random.insideUnitSphere * 0.02f;
                emit.velocity = dir * Random.Range(speedMin, speedMax);
                emit.startSize = size * Random.Range(0.5f, 1.6f);
                emit.startLifetime = Random.Range(1.5f, 3.5f);
                emit.startColor = new Color32((byte)(color.r * shade), (byte)(color.g * shade), (byte)(color.b * shade), color.a);
                _particles.Emit(emit, 1);
            }
        }

        void MakeRoom(int needed)
        {
            int excess = _particles.particleCount + needed - _max;
            if (excess <= 0) return;
            int alive = _particles.GetParticles(_buffer);
            for (int i = 0; i < alive && excess > 0; i++)
            {
                float age = _buffer[i].startLifetime - _buffer[i].remainingLifetime;
                if (age < 0.3f || _buffer[i].remainingLifetime <= 0.1f) continue;
                // Jump to the fade-out tail of the lifetime instead of popping.
                _buffer[i].remainingLifetime = _buffer[i].startLifetime * 0.1f;
                excess--;
            }
            _particles.SetParticles(_buffer, alive);
        }

        void OnParticleCollision(GameObject other)
        {
            if (_owner == null) return;
            int count = _particles.GetCollisionEvents(other, _collisions);
            for (int i = 0; i < count; i++)
            {
                var hit = _collisions[i];
                _owner.OnDropletLanded(hit.intersection, hit.normal, hit.velocity, hit.colliderComponent as Collider);
            }
        }
    }
}
