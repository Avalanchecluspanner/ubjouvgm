using UnityEngine;

namespace Game.Damage
{
    public struct HitComputation
    {
        public float ZoneDamage;
        /// <summary>How far into the zone the wound channel reaches (m), clamped to zone thickness.</summary>
        public float PenetrationDepth;
        public float RemainingPenetration;
        /// <summary>Depth at which organs are affected (penetration, or blunt trauma reach).</summary>
        public float OrganReach;
        /// <summary>Multiplier on zone damage for organs inside OrganReach.</summary>
        public float OrganDamageScale;
        public float AngleFactor;
        public float ArmorWear;
        public WoundType EffectiveWound;
        public DamageFlags Flags;
    }

    public struct OrganHit
    {
        public OrganVolume Volume;
        public float Distance;
    }

    /// <summary>Pure, stateless damage math. Unit-testable without scenes.</summary>
    public static class DamageCalculator
    {
        /// <param name="traumaProfile">Profile used when armor converts the hit into blunt trauma (may equal <paramref name="profile"/>).</param>
        public static HitComputation ComputeHit(in DamageInfo info, in ZoneDefinition zone, WoundProfile profile,
            WoundProfile traumaProfile, in ArmorHit armor)
        {
            var result = new HitComputation { EffectiveWound = info.WoundType };

            float falloff = profile.EvaluateFalloff(info.Distance, info.EffectiveRange);
            float impactCos = ImpactCos(info.Direction, info.Normal);
            float angleFactor = Mathf.Lerp(1f, impactCos, profile.AngleSensitivity);
            result.AngleFactor = angleFactor;

            float damage = Mathf.Max(0f, info.Amount) * falloff * angleFactor;
            float penetration = Mathf.Max(0f, info.PenetrationPower) * profile.PenetrationScale * angleFactor;
            bool penetrating = penetration > 0f;

            if (armor.IsValid)
            {
                float stopping = armor.Rating * armor.Effectiveness * armor.DurabilityFraction;
                result.ArmorWear = damage * armor.DurabilityLossPerDamage;

                if (penetrating && info.WoundType == WoundType.Puncture && impactCos < armor.RicochetCos)
                {
                    result.Flags |= DamageFlags.Ricochet | DamageFlags.ArmorBlocked;
                    damage *= armor.BluntTransfer * 0.5f;
                    penetration = 0f;
                    result.EffectiveWound = WoundType.Blunt;
                }
                else if (penetrating && penetration <= stopping)
                {
                    result.Flags |= DamageFlags.ArmorBlocked;
                    damage *= armor.BluntTransfer;
                    penetration = 0f;
                    result.EffectiveWound = WoundType.Blunt;
                }
                else if (penetrating)
                {
                    result.Flags |= DamageFlags.ArmorPenetrated;
                    penetration -= stopping;
                    damage *= 1f - Mathf.Clamp01(armor.Absorption * armor.Effectiveness);
                }
                else
                {
                    damage *= 1f - Mathf.Clamp01(armor.Absorption * armor.Effectiveness * armor.DurabilityFraction);
                }
            }

            result.ZoneDamage = damage * zone.damageMultiplier;
            result.PenetrationDepth = Mathf.Min(penetration, zone.thickness);
            result.RemainingPenetration = Mathf.Max(0f, penetration - zone.thickness);
            if (result.RemainingPenetration > 0f) result.Flags |= DamageFlags.Overpenetrated;

            if (result.PenetrationDepth > 0f)
            {
                result.OrganReach = result.PenetrationDepth;
                result.OrganDamageScale = 1f;
            }
            else
            {
                var trauma = result.EffectiveWound == info.WoundType ? profile : traumaProfile;
                result.OrganReach = trauma.TraumaDepth;
                result.OrganDamageScale = trauma.TraumaOrganDamageFraction;
                if ((result.Flags & DamageFlags.ArmorBlocked) != 0)
                {
                    // Behind-armor trauma: shallow back-face deformation, already-reduced energy.
                    result.OrganReach *= 0.5f;
                    result.OrganDamageScale *= armor.BluntTransfer;
                }
            }
            return result;
        }

        /// <summary>cos of the angle between the incoming direction and the surface normal; 1 = head-on.</summary>
        public static float ImpactCos(Vector3 direction, Vector3 normal)
        {
            if (normal.sqrMagnitude < 1e-8f || direction.sqrMagnitude < 1e-8f) return 1f;
            return Mathf.Clamp01(Vector3.Dot(-direction.normalized, normal.normalized));
        }

        /// <summary>Collects organs crossed by segment a→b, sorted near to far. Returns the count written.</summary>
        public static int ResolveOrganHits(Vector3 a, Vector3 b, OrganVolume[] volumes, OrganHit[] buffer)
        {
            int count = 0;
            float length = Vector3.Distance(a, b);
            for (int i = 0; i < volumes.Length && count < buffer.Length; i++)
            {
                var volume = volumes[i];
                if (volume == null || !volume.Intersects(a, b, out float t)) continue;

                // Insertion sort: buffers hold a handful of organs at most.
                var hit = new OrganHit { Volume = volume, Distance = t * length };
                int j = count++;
                while (j > 0 && buffer[j - 1].Distance > hit.Distance) { buffer[j] = buffer[j - 1]; j--; }
                buffer[j] = hit;
            }
            return count;
        }

        public static bool SegmentIntersectsCapsule(Vector3 a, Vector3 b, Vector3 capStart, Vector3 capEnd, float radius, out float t)
        {
            float distSq = ClosestPointsSegmentSegment(a, b, capStart, capEnd, out t, out _);
            return distSq <= radius * radius;
        }

        /// <summary>Squared distance between segments p1q1 and p2q2 (Ericson, Real-Time Collision Detection §5.1.9).</summary>
        public static float ClosestPointsSegmentSegment(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out float s, out float t)
        {
            const float epsilon = 1e-8f;
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);

            if (a <= epsilon && e <= epsilon)
            {
                s = t = 0f;
                return r.sqrMagnitude;
            }
            if (a <= epsilon)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                if (e <= epsilon)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else
                {
                    float b = Vector3.Dot(d1, d2);
                    float denom = a * e - b * b;
                    s = denom > epsilon ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                    t = (b * s + f) / e;
                    if (t < 0f) { t = 0f; s = Mathf.Clamp01(-c / a); }
                    else if (t > 1f) { t = 1f; s = Mathf.Clamp01((b - c) / a); }
                }
            }
            Vector3 c1 = p1 + d1 * s, c2 = p2 + d2 * t;
            return (c1 - c2).sqrMagnitude;
        }
    }
}
