using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// Everything a weapon knows about one hit. Built by the weapon system and passed by `in`.
    /// </summary>
    public struct DamageInfo
    {
        public float Amount;
        public WoundType WoundType;
        /// <summary>World-space impact point on the hit collider.</summary>
        public Vector3 Point;
        /// <summary>Normalized travel direction of the projectile/blade/blast at impact.</summary>
        public Vector3 Direction;
        /// <summary>Surface normal at the impact point. Zero = angle ignored.</summary>
        public Vector3 Normal;
        /// <summary>Impulse magnitude in N·s forwarded to physics.</summary>
        public float Impulse;
        /// <summary>Meters of flesh-equivalent the hit can travel through. 0 = surface only.</summary>
        public float PenetrationPower;
        public float Distance;
        /// <summary>Weapon effective range, or blast radius for explosives. 0 = no distance falloff.</summary>
        public float EffectiveRange;
        /// <summary>Weapon-specific bleed scaling (e.g. hollow-point 1.5).</summary>
        public float BleedMultiplier;
        public GameObject Instigator;
        /// <summary>Weapon definition or other source asset, for audio/kill-feed lookups.</summary>
        public Object Source;
        public Collider HitCollider;

        public static DamageInfo Create(float amount, WoundType wound, Vector3 point, Vector3 direction, Vector3 normal = default)
        {
            return new DamageInfo
            {
                Amount = amount,
                WoundType = wound,
                Point = point,
                Direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.forward,
                Normal = normal,
                BleedMultiplier = 1f,
            };
        }
    }

    /// <summary>Returned synchronously to the attacker (hit markers, penetration continuation).</summary>
    public struct DamageResult
    {
        public DamageFlags Flags;
        public BodyRegion Region;
        public OrganMask OrgansHit;
        public float DamageApplied;
        public float PenetrationDepth;
        /// <summary>Penetration left after exiting the body; continue the trace if &gt; 0.</summary>
        public float RemainingPenetration;
        public VitalState ResultingState;
    }

    /// <summary>Anything that can take a hit: hit zones, destructible props, vehicles.</summary>
    public interface IDamageable
    {
        DamageResult ApplyDamage(in DamageInfo info);
    }
}
