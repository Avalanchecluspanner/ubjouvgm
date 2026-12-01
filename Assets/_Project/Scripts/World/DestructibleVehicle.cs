using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.World
{
    /// <summary>
    /// A car you can shoot apart. Bullets punch through its sheet metal; enough damage and it explodes: radius
    /// damage, every window blows out, the body is thrown by its own blast and stays a burnt wreck that still blocks
    /// the NavMesh. Colliders sit on this GameObject so every body hit reaches this component.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DestructibleVehicle : MonoBehaviour, IDamageable
    {
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [Min(1f)] [SerializeField] float health = 450f;
        [Tooltip("Sheet metal crossed by a round going through the body (both sides).")]
        [SerializeField] float metalThickness = 0.006f;
        [SerializeField] float explosionRadius = 7f;
        [SerializeField] float explosionDamage = 260f;
        [SerializeField] float explosionImpulse = 900f;
        [SerializeField] Renderer[] bodyRenderers = new Renderer[0];

        float _health;
        bool _destroyed;
        Rigidbody _body;
        GameObject _lastInstigator;

        public bool IsDestroyed => _destroyed;

        public void Configure(Renderer[] renderers) => bodyRenderers = renderers;

        void Awake()
        {
            _health = health;
            _body = GetComponent<Rigidbody>();
        }

        public DamageResult ApplyDamage(in DamageInfo info)
        {
            ImpactEffects.Play(SurfaceMaterial.Metal, info.Point, info.Normal, info.Direction);
            float remaining = info.PenetrationPower - metalThickness * SurfaceTable.Get(SurfaceMaterial.Metal).Resistance;
            if (!_destroyed)
            {
                _lastInstigator = info.Instigator;
                float structural = info.WoundType == WoundType.Explosive ? info.Amount : SurfaceTable.StructuralDamage(SurfaceMaterial.Metal, info.Amount, info.PenetrationPower);
                _health -= structural;
                if (_health <= 0f) Explode();
            }
            return new DamageResult
            {
                Flags = remaining > 0f ? DamageFlags.Overpenetrated : DamageFlags.ArmorBlocked,
                RemainingPenetration = Mathf.Max(0f, remaining),
            };
        }

        public void Explode()
        {
            if (_destroyed) return;
            _destroyed = true;

            Bounds bounds = new Bounds(transform.position, Vector3.zero);
            foreach (var c in GetComponents<Collider>()) bounds.Encapsulate(c.bounds);
            EventBus<SurfaceBrokenEvent>.Raise(new SurfaceBrokenEvent { Bounds = bounds, Surface = gameObject });

            foreach (var glass in GetComponentsInChildren<DestructibleSurface>())
                glass.Break(glass.transform.position, (glass.transform.position - bounds.center).normalized * 6f);

            var block = new MaterialPropertyBlock();
            foreach (var renderer in bodyRenderers)
            {
                if (renderer == null) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                {
                    renderer.GetPropertyBlock(block, i);
                    Color color = materials[i] != null && materials[i].HasProperty(BaseColorId) ? materials[i].GetColor(BaseColorId) : Color.gray;
                    block.SetColor(BaseColorId, new Color(color.r * 0.12f, color.g * 0.11f, color.b * 0.1f, color.a));
                    renderer.SetPropertyBlock(block, i);
                }
            }

            _body.isKinematic = false;
            _body.AddExplosionForce(_body.mass * 6f, bounds.center - Vector3.up * 0.6f + Random.insideUnitSphere * 0.8f, 5f, 1.5f, ForceMode.Impulse);
            Explosion.Detonate(bounds.center, explosionRadius, explosionDamage, explosionImpulse, _lastInstigator);
            ImpactEffects.Burn(transform, bounds.center - transform.position, 25f);
        }
    }
}
