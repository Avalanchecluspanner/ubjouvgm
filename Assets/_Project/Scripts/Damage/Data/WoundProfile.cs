using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// How one wound type behaves: falloff, penetration, bleeding, secondary effects, dismemberment.
    /// Weapons supply raw numbers (amount, penetration power, impulse); this asset shapes them.
    /// </summary>
    [CreateAssetMenu(menuName = "Game/Damage/Wound Profile", fileName = "WoundProfile")]
    public sealed class WoundProfile : ScriptableObject
    {
        [SerializeField] WoundType woundType;

        [Header("Damage")]
        [Tooltip("Damage multiplier over normalized distance (distance / weapon effective range, or blast radius).")]
        [SerializeField] AnimationCurve distanceFalloff = AnimationCurve.Linear(0f, 1f, 1f, 1f);
        [Tooltip("0 = impact angle irrelevant, 1 = damage and penetration scale fully with cos(angle to surface normal).")]
        [Range(0f, 1f)] [SerializeField] float angleSensitivity = 0.5f;

        [Header("Penetration")]
        [Tooltip("Multiplies the weapon's penetration power (meters of flesh). 0 = surface wound.")]
        [Min(0f)] [SerializeField] float penetrationScale = 1f;
        [Tooltip("For non-penetrating hits: depth (m) at which force still reaches organs (blunt trauma).")]
        [Min(0f)] [SerializeField] float traumaDepth;
        [Tooltip("Fraction of zone damage transferred to organs reached by trauma.")]
        [Range(0f, 1f)] [SerializeField] float traumaOrganDamageFraction;

        [Header("Bleeding")]
        [Tooltip("External bleed rate added per point of zone damage, in ml/s.")]
        [Min(0f)] [SerializeField] float externalBleedPerDamage = 0.5f;

        [Header("Secondary")]
        [Min(0f)] [SerializeField] float burnDuration;
        [Min(0f)] [SerializeField] float burnDamagePerSecond;
        [Tooltip("Explosive fragmentation: number of random organ-hit rolls per hit zone.")]
        [Min(0)] [SerializeField] int fragmentRolls;
        [Range(0f, 1f)] [SerializeField] float fragmentOrganHitChance;
        [Range(0f, 1f)] [SerializeField] float fragmentDamageFraction = 0.5f;

        [Header("Dismemberment")]
        [SerializeField] bool canSever;
        [Tooltip("A single hit must deal at least this fraction of the zone's max health (and destroy it) to sever.")]
        [Range(0f, 2f)] [SerializeField] float severDamageFraction = 0.8f;

        [Header("Reaction")]
        [Min(0f)] [SerializeField] float painMultiplier = 1f;
        [Tooltip("Scales the weapon impulse forwarded to ragdoll/animation.")]
        [Min(0f)] [SerializeField] float impulseMultiplier = 1f;

        public WoundType WoundType => woundType;
        public float AngleSensitivity => angleSensitivity;
        public float PenetrationScale => penetrationScale;
        public float TraumaDepth => traumaDepth;
        public float TraumaOrganDamageFraction => traumaOrganDamageFraction;
        public float ExternalBleedPerDamage => externalBleedPerDamage;
        public float BurnDuration => burnDuration;
        public float BurnDamagePerSecond => burnDamagePerSecond;
        public int FragmentRolls => fragmentRolls;
        public float FragmentOrganHitChance => fragmentOrganHitChance;
        public float FragmentDamageFraction => fragmentDamageFraction;
        public bool CanSever => canSever;
        public float SeverDamageFraction => severDamageFraction;
        public float PainMultiplier => painMultiplier;
        public float ImpulseMultiplier => impulseMultiplier;

        public float EvaluateFalloff(float distance, float effectiveRange)
        {
            if (effectiveRange <= 0f || distanceFalloff == null) return 1f;
            return Mathf.Max(0f, distanceFalloff.Evaluate(distance / effectiveRange));
        }

        public static WoundProfile CreateDefault(WoundType type)
        {
            var profile = CreateInstance<WoundProfile>();
            profile.name = type + "Wound";
            profile.ApplyDefaults(type);
            return profile;
        }

        [ContextMenu("Apply Defaults For Current Type")]
        void ApplyDefaultsForCurrentType() => ApplyDefaults(woundType);

        /// <summary>Starting values for tuning. Bleed rates assume ~5 L of blood per body.</summary>
        public void ApplyDefaults(WoundType type)
        {
            woundType = type;
            distanceFalloff = AnimationCurve.Linear(0f, 1f, 1f, 1f);
            traumaDepth = 0f; traumaOrganDamageFraction = 0f;
            burnDuration = 0f; burnDamagePerSecond = 0f;
            fragmentRolls = 0; fragmentOrganHitChance = 0f; fragmentDamageFraction = 0.5f;
            canSever = false; severDamageFraction = 0.8f;

            switch (type)
            {
                case WoundType.Puncture: // bullets, knife stabs
                    distanceFalloff = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.7f), new Keyframe(2f, 0.4f));
                    angleSensitivity = 0.5f; penetrationScale = 1f;
                    traumaDepth = 0.03f; traumaOrganDamageFraction = 0.1f;
                    externalBleedPerDamage = 0.6f; painMultiplier = 1f; impulseMultiplier = 1f;
                    break;
                case WoundType.Incision: // blades, axes
                    angleSensitivity = 0.3f; penetrationScale = 0.35f;
                    externalBleedPerDamage = 1f; painMultiplier = 1.2f; impulseMultiplier = 0.6f;
                    canSever = true; severDamageFraction = 0.8f;
                    break;
                case WoundType.Blunt: // bats, pipes, falls, armor-stopped rounds
                    angleSensitivity = 0.6f; penetrationScale = 0f;
                    traumaDepth = 0.07f; traumaOrganDamageFraction = 0.3f;
                    externalBleedPerDamage = 0.08f; painMultiplier = 1.4f; impulseMultiplier = 1.5f;
                    break;
                case WoundType.Explosive:
                    distanceFalloff = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
                    angleSensitivity = 0f; penetrationScale = 0f;
                    traumaDepth = 0.1f; traumaOrganDamageFraction = 0.2f;
                    externalBleedPerDamage = 0.8f; painMultiplier = 1.5f; impulseMultiplier = 2f;
                    fragmentRolls = 3; fragmentOrganHitChance = 0.2f; fragmentDamageFraction = 0.5f;
                    canSever = true; severDamageFraction = 0.5f;
                    break;
                case WoundType.Fire:
                    angleSensitivity = 0f; penetrationScale = 0f;
                    externalBleedPerDamage = 0f; // burns cauterize
                    burnDuration = 4f; burnDamagePerSecond = 5f;
                    painMultiplier = 2f; impulseMultiplier = 0f;
                    break;
            }
        }
    }
}
