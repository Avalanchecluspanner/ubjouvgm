using UnityEngine;

namespace Game.Damage
{
    /// <summary>One wearable armor piece (vest, helmet, plate carrier, riot shin guards...).</summary>
    [CreateAssetMenu(menuName = "Game/Damage/Armor Definition", fileName = "Armor")]
    public sealed class ArmorDefinition : ScriptableObject
    {
        [SerializeField] BodyRegionMask coverage = BodyRegionMask.UpperTorso | BodyRegionMask.LowerTorso;

        [Tooltip("Flesh-equivalent penetration (m) this armor stops at full durability. Soft vest ≈ 0.15, rifle plate ≈ 0.6.")]
        [Min(0f)] [SerializeField] float rating = 0.2f;

        [Header("Effectiveness by wound type (multiplies rating / absorption)")]
        [Range(0f, 2f)] [SerializeField] float vsIncision = 1f;
        [Range(0f, 2f)] [SerializeField] float vsPuncture = 1f;
        [Range(0f, 2f)] [SerializeField] float vsBlunt = 0.5f;
        [Range(0f, 2f)] [SerializeField] float vsExplosive = 0.7f;
        [Range(0f, 2f)] [SerializeField] float vsFire = 0.3f;

        [Header("Behaviour")]
        [Tooltip("Fraction of damage removed from hits that get through (or from non-penetrating hits).")]
        [Range(0f, 1f)] [SerializeField] float absorption = 0.3f;
        [Tooltip("Fraction of damage delivered as blunt trauma when the armor stops a penetrating hit.")]
        [Range(0f, 1f)] [SerializeField] float bluntTransfer = 0.25f;
        [Tooltip("Impact angle from the surface normal (deg) beyond which punctures glance off.")]
        [Range(0f, 90f)] [SerializeField] float ricochetAngle = 75f;

        [Header("Durability")]
        [Min(1f)] [SerializeField] float maxDurability = 100f;
        [Min(0f)] [SerializeField] float durabilityLossPerDamage = 0.5f;

        public BodyRegionMask Coverage => coverage;
        public float Rating => rating;
        public float Absorption => absorption;
        public float BluntTransfer => bluntTransfer;
        public float RicochetAngle => ricochetAngle;
        public float MaxDurability => maxDurability;
        public float DurabilityLossPerDamage => durabilityLossPerDamage;

        public float GetEffectiveness(WoundType wound)
        {
            switch (wound)
            {
                case WoundType.Incision: return vsIncision;
                case WoundType.Puncture: return vsPuncture;
                case WoundType.Blunt: return vsBlunt;
                case WoundType.Explosive: return vsExplosive;
                default: return vsFire;
            }
        }

        /// <summary>Programmatic setup for tests and runtime-generated loadouts.</summary>
        public void Configure(BodyRegionMask coverage, float rating, float absorption = 0.3f, float bluntTransfer = 0.25f)
        {
            this.coverage = coverage;
            this.rating = rating;
            this.absorption = absorption;
            this.bluntTransfer = bluntTransfer;
        }
    }
}
