using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.World
{
    /// <summary>
    /// A breakable piece of the world: wall panel, window pane, crate. Takes structural damage from every hit,
    /// lets rounds through according to its material and thickness, and when it fails it disappears into pooled
    /// debris (chunks, splinters or glass shards). Glass and thin walls also break when a body is thrown into them.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DestructibleSurface : MonoBehaviour, IDamageable
    {
        [SerializeField] SurfaceMaterial material = SurfaceMaterial.Drywall;
        [Tooltip("Metres a round crosses through this piece.")]
        [Min(0.001f)] [SerializeField] float thickness = 0.12f;
        [Tooltip("Structural hit points. 0 = cannot be destroyed.")]
        [Min(0f)] [SerializeField] float health = 60f;
        [Tooltip("Momentum (kg·m/s) of a body hitting it that breaks it. 0 = only weapons break it.")]
        [Min(0f)] [SerializeField] float impactBreakMomentum;
        [Range(0, 40)] [SerializeField] int debrisPieces = 8;

        float _health;
        bool _broken;
        Collider _collider;
        Renderer _renderer;

        public SurfaceMaterial Material => material;
        public bool IsBroken => _broken;
        public float Health01 => health > 0f ? _health / health : 1f;

        public void Configure(SurfaceMaterial surface, float effectiveThickness, float hitPoints, float breakMomentum, int pieces)
        {
            material = surface;
            thickness = effectiveThickness;
            health = hitPoints;
            impactBreakMomentum = breakMomentum;
            debrisPieces = pieces;
        }

        void Awake()
        {
            _health = health;
            TryGetComponent(out _collider);
            TryGetComponent(out _renderer);
        }

        public DamageResult ApplyDamage(in DamageInfo info)
        {
            if (_broken) return new DamageResult { RemainingPenetration = info.PenetrationPower };

            var props = SurfaceTable.Get(material);
            float remaining = info.PenetrationPower - thickness * props.Resistance;
            ImpactEffects.Play(material, info.Point, info.Normal, info.Direction);

            if (health > 0f)
            {
                _health -= SurfaceTable.StructuralDamage(material, info.Amount, info.PenetrationPower);
                if (_health <= 0f)
                {
                    Break(info.Point, info.Direction * Mathf.Max(2f, info.Impulse * 0.05f));
                    // The round goes on through the hole it just made.
                    remaining = Mathf.Max(remaining, info.PenetrationPower * 0.7f);
                }
            }

            return new DamageResult
            {
                Flags = remaining > 0f ? DamageFlags.Overpenetrated : DamageFlags.ArmorBlocked,
                RemainingPenetration = Mathf.Max(0f, remaining),
                PenetrationDepth = Mathf.Min(thickness, info.PenetrationPower / Mathf.Max(0.01f, props.Resistance)),
            };
        }

        void OnCollisionEnter(Collision collision)
        {
            if (_broken || impactBreakMomentum <= 0f || collision.rigidbody == null) return;
            float momentum = collision.relativeVelocity.magnitude * collision.rigidbody.mass;
            if (momentum < impactBreakMomentum) return;
            Vector3 point = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            Break(point, -collision.relativeVelocity * 0.5f);
        }

        /// <summary>Destroys the piece now: debris flies along <paramref name="velocity"/>.</summary>
        public void Break(Vector3 point, Vector3 velocity)
        {
            if (_broken) return;
            _broken = true;
            var bounds = _collider != null ? _collider.bounds : new Bounds(transform.position, transform.lossyScale);
            if (_collider != null) _collider.enabled = false;
            if (_renderer != null) _renderer.enabled = false;

            ImpactEffects.SpawnDebris(material, bounds, _renderer != null ? _renderer.sharedMaterial : null, point, velocity, debrisPieces);
            EventBus<SurfaceBrokenEvent>.Raise(new SurfaceBrokenEvent { Bounds = bounds, Surface = gameObject });
        }
    }
}
