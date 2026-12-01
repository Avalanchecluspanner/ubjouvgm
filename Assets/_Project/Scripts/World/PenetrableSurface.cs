using Game.Damage;
using UnityEngine;

namespace Game.World
{
    /// <summary>
    /// A solid that bullets can hit (and possibly pass through) but that never breaks: floors, roofs, sandbags,
    /// barriers, furniture, the fence. Effective thickness is what a round crosses, not the object's size.
    /// </summary>
    public sealed class PenetrableSurface : MonoBehaviour, IDamageable
    {
        [SerializeField] SurfaceMaterial material = SurfaceMaterial.Concrete;
        [Min(0f)] [SerializeField] float thickness = 0.3f;

        public SurfaceMaterial Material => material;

        public void Configure(SurfaceMaterial surface, float effectiveThickness)
        {
            material = surface;
            thickness = effectiveThickness;
        }

        public DamageResult ApplyDamage(in DamageInfo info)
        {
            float cost = thickness * SurfaceTable.Get(material).Resistance;
            float remaining = info.PenetrationPower - cost;
            ImpactEffects.Play(material, info.Point, info.Normal, info.Direction);
            return new DamageResult
            {
                Flags = remaining > 0f ? DamageFlags.Overpenetrated : DamageFlags.ArmorBlocked,
                RemainingPenetration = Mathf.Max(0f, remaining),
                PenetrationDepth = Mathf.Min(thickness, info.PenetrationPower / Mathf.Max(0.01f, SurfaceTable.Get(material).Resistance)),
            };
        }
    }
}
