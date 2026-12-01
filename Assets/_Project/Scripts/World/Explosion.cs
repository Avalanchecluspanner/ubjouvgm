using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.World
{
    /// <summary>Radius damage, shockwave and fire flash. Used by exploding cars; grenades and C4 will reuse it.</summary>
    public static class Explosion
    {
        static readonly Collider[] s_hits = new Collider[256];
        static readonly System.Collections.Generic.HashSet<Object> s_done = new System.Collections.Generic.HashSet<Object>();

        public static void Detonate(Vector3 center, float radius, float damage, float impulse, GameObject instigator)
        {
            ImpactEffects.Explode(center, radius);
            EventBus<NoiseEvent>.Raise(new NoiseEvent { Position = center, Radius = radius * 12f, Source = instigator });

            int count = Physics.OverlapSphereNonAlloc(center, radius, s_hits, ~0, QueryTriggerInteraction.Ignore);
            s_done.Clear();
            for (int i = 0; i < count; i++)
            {
                var collider = s_hits[i];
                Vector3 closest = collider.ClosestPoint(center);
                Vector3 offset = closest - center;
                float distance = offset.magnitude;
                float falloff = 1f - Mathf.Clamp01(distance / radius);
                if (falloff <= 0f) continue;
                Vector3 direction = distance > 0.01f ? offset / distance : Vector3.up;

                // Walls in between soak most of the blast.
                if (Physics.Raycast(center, direction, Mathf.Max(0f, distance - 0.05f), GameLayers.WorldMask, QueryTriggerInteraction.Ignore))
                    falloff *= 0.25f;

                if (collider.TryGetComponent<HitZone>(out var zone))
                {
                    // Every body part in range takes its share, so a close blast wrecks the whole body.
                    var info = DamageInfo.Create(damage * falloff * falloff, WoundType.Explosive, closest, (direction + Vector3.up * 0.4f).normalized);
                    info.Impulse = impulse * falloff * 0.25f;
                    info.Distance = distance;
                    info.EffectiveRange = radius;
                    info.Instigator = instigator;
                    zone.ApplyDamage(info);
                }
                else if (collider.TryGetComponent<IDamageable>(out var damageable) && s_done.Add(collider))
                {
                    var info = DamageInfo.Create(damage * falloff, WoundType.Explosive, closest, direction);
                    info.Impulse = impulse * falloff;
                    info.Instigator = instigator;
                    damageable.ApplyDamage(info);
                }

                var body = collider.attachedRigidbody;
                if (body != null && !body.isKinematic && s_done.Add(body))
                    body.AddExplosionForce(impulse * 0.6f, center, radius, 1.2f, ForceMode.Impulse);
            }
        }
    }
}
