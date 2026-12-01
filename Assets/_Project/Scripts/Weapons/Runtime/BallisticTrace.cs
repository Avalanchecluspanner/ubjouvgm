using Game.Damage;
using UnityEngine;

namespace Game.Weapons
{
    public struct ShotHit
    {
        public bool HitSomething;
        public Vector3 Point;
        public Vector3 Normal;
        public DamageResult Result;
        /// <summary>Set when the round hit a character.</summary>
        public CharacterHealth Target;
        /// <summary>True for anything that reacted to the hit: characters, breakable or penetrable surfaces, vehicles.</summary>
        public bool HitDamageable;
    }

    /// <summary>
    /// Segment-marched projectile with gravity drop. Every <see cref="IDamageable"/> it meets decides how much
    /// penetration is left (flesh, drywall, glass, sheet metal...) and the round carries on through, losing damage
    /// with every layer. Anything that is not damageable stops it.
    /// </summary>
    public static class BallisticTrace
    {
        const float StepSeconds = 1f / 240f;
        const int MaxCandidates = 16;
        static readonly RaycastHit[] s_hits = new RaycastHit[MaxCandidates];

        /// <param name="owner">The shooter, whose own body the round passes through harmlessly.</param>
        /// <returns>Number of entries written to <paramref name="hits"/>. tracerEnd is where the round stopped.</returns>
        public static int Fire(WeaponProfile weapon, Vector3 origin, Vector3 direction, GameObject instigator,
            LayerMask mask, ShotHit[] hits, out Vector3 tracerEnd, CharacterHealth owner = null)
        {
            return Fire(weapon, origin, direction, instigator, mask, hits, out tracerEnd, owner, 1f, 0f);
        }

        /// <param name="damageScale">Multiplies weapon damage (pellet spread, wounded shooter...).</param>
        /// <param name="rangeOverride">Use instead of the weapon's max range when &gt; 0 (melee reach from the camera).</param>
        public static int Fire(WeaponProfile weapon, Vector3 origin, Vector3 direction, GameObject instigator,
            LayerMask mask, ShotHit[] hits, out Vector3 tracerEnd, CharacterHealth owner, float damageScale, float rangeOverride)
        {
            int count = 0;
            float maxRange = rangeOverride > 0f ? rangeOverride : weapon.MaxRange;
            Vector3 position = origin;
            Vector3 velocity = direction.normalized * weapon.MuzzleVelocity;
            Vector3 gravity = Physics.gravity * weapon.GravityScale;
            float travelled = 0f;
            float penetration = weapon.PenetrationPower;
            float damage = weapon.Damage * damageScale;
            int penetrationsLeft = weapon.MaxPenetrations;
            CharacterHealth skip = null;
            tracerEnd = origin + direction.normalized * maxRange;

            while (travelled < maxRange)
            {
                Vector3 next = position + velocity * StepSeconds;
                velocity += gravity * StepSeconds;
                Vector3 segment = next - position;
                float length = Mathf.Min(segment.magnitude, maxRange - travelled);
                if (length < 1e-5f) break;
                Vector3 dir = segment.normalized;

                if (!RaycastSkipping(position, dir, length, mask, owner, skip, out var hit))
                {
                    travelled += length;
                    position += dir * length;
                    continue;
                }

                travelled += hit.distance;
                tracerEnd = hit.point;

                if (!hit.collider.TryGetComponent<IDamageable>(out var damageable))
                {
                    if (count < hits.Length) hits[count++] = new ShotHit { HitSomething = true, Point = hit.point, Normal = hit.normal };
                    break;
                }

                var info = DamageInfo.Create(damage, weapon.WoundType, hit.point, dir, hit.normal);
                info.Impulse = weapon.Impulse * Mathf.Clamp01(damage / Mathf.Max(1f, weapon.Damage));
                info.PenetrationPower = penetration;
                info.Distance = travelled;
                info.EffectiveRange = weapon.EffectiveRange;
                info.BleedMultiplier = weapon.BleedMultiplier;
                info.Instigator = instigator;
                info.Source = weapon;
                info.HitCollider = hit.collider;
                var result = damageable.ApplyDamage(info);

                var zone = damageable as HitZone;
                if (count < hits.Length)
                    hits[count++] = new ShotHit
                    {
                        HitSomething = true, HitDamageable = true, Point = hit.point, Normal = hit.normal, Result = result,
                        Target = zone != null ? zone.Owner : null,
                    };

                if (result.RemainingPenetration <= 0f || --penetrationsLeft <= 0) break;

                // Energy left after the layer decides the damage of what comes next.
                damage *= Mathf.Sqrt(Mathf.Clamp01(result.RemainingPenetration / Mathf.Max(1e-4f, penetration)));
                penetration = result.RemainingPenetration;
                // Ignore the rest of this body so the round does not hit it again; rays starting inside a
                // wall's collider do not hit that collider, so surfaces need no special handling.
                skip = zone != null ? zone.Owner : skip;
                position = hit.point + dir * 0.02f;
            }
            return count;
        }

        static bool RaycastSkipping(Vector3 origin, Vector3 dir, float length, LayerMask mask, CharacterHealth owner, CharacterHealth skip, out RaycastHit best)
        {
            best = default;
            int n = Physics.RaycastNonAlloc(origin, dir, s_hits, length, mask, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            bool found = false;
            for (int i = 0; i < n; i++)
            {
                var h = s_hits[i];
                if (h.distance >= bestDistance) continue;
                if ((skip != null || owner != null) && h.collider.TryGetComponent<HitZone>(out var zone) && zone.Owner != null
                    && (zone.Owner == skip || zone.Owner == owner)) continue;
                best = h;
                bestDistance = h.distance;
                found = true;
            }
            return found;
        }

        public static Vector3 ApplySpread(Vector3 forward, float spreadDegrees)
        {
            if (spreadDegrees <= 0f) return forward;
            // Uniform within the cone's disc projection, biased to center like real dispersion.
            Vector2 offset = Random.insideUnitCircle * Mathf.Tan(spreadDegrees * Mathf.Deg2Rad);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            if (right.sqrMagnitude < 1e-4f) right = Vector3.right;
            right.Normalize();
            Vector3 up = Vector3.Cross(forward, right);
            return (forward + right * offset.x + up * offset.y).normalized;
        }
    }
}
