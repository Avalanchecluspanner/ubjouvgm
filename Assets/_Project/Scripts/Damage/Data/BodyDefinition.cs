using System;
using UnityEngine;

namespace Game.Damage
{
    [Serializable]
    public struct ZoneDefinition
    {
        public BodyRegion region;
        [Min(1f)] public float maxHealth;
        [Min(0f)] public float damageMultiplier;
        [Tooltip("Flesh along a typical shot line (m). Penetration beyond this exits the body.")]
        [Min(0f)] public float thickness;
        [Min(0f)] public float bleedMultiplier;
        [Min(0f)] public float painMultiplier;
        [Tooltip("Destroying this zone starts the Dying state.")]
        public bool vital;
        [Tooltip("Destroying this zone kills instantly.")]
        public bool instantKillOnDestroy;
        public bool cripplesWhenDamaged;
        [Tooltip("Health fraction at or below which the zone counts as crippled.")]
        [Range(0f, 1f)] public float crippleThreshold;
        public bool canBeSevered;
        [Tooltip("Bleed rate (ml/s) at the stump when this zone is severed.")]
        [Min(0f)] public float severBleedRate;
    }

    [Serializable]
    public struct OrganDefinition
    {
        public OrganType organ;
        [Min(1f)] public float maxHealth;
        [Min(0f)] public float damageMultiplier;
        [Tooltip("Internal bleed (ml/s) when fully destroyed; partial damage scales linearly.")]
        [Min(0f)] public float internalBleedRate;
        public OrganFailureEffect failureEffect;
        [Tooltip("Seconds in the Dying state when failureEffect is Dying.")]
        [Min(0f)] public float dyingDuration;
    }

    /// <summary>
    /// Anatomy for one body type: zone health/armorless modifiers, organs, blood and pain physiology.
    /// Share one asset across every NPC of the same build; per-instance state lives in CharacterHealth.
    /// </summary>
    [CreateAssetMenu(menuName = "Game/Damage/Body Definition", fileName = "BodyDefinition")]
    public sealed class BodyDefinition : ScriptableObject
    {
        [SerializeField] ZoneDefinition[] zones = Array.Empty<ZoneDefinition>();
        [SerializeField] OrganDefinition[] organs = Array.Empty<OrganDefinition>();

        [Header("Blood")]
        [Min(100f)] [SerializeField] float totalBloodMl = 5000f;
        [Tooltip("Fraction of blood lost that incapacitates (class III haemorrhage ≈ 0.3).")]
        [Range(0f, 1f)] [SerializeField] float incapacitatedBloodLoss = 0.3f;
        [Tooltip("Fraction of blood lost that kills (class IV ≈ 0.4+).")]
        [Range(0f, 1f)] [SerializeField] float lethalBloodLoss = 0.45f;
        [Tooltip("Exponential decay of external bleed rates per second (clotting).")]
        [Range(0f, 1f)] [SerializeField] float clotRatePerSecond = 0.02f;
        [Range(0f, 1f)] [SerializeField] float internalClotRatePerSecond;

        [Header("Pain")]
        [Min(1f)] [SerializeField] float painIncapacitationThreshold = 120f;
        [Tooltip("Pain must fall below threshold × this to recover from pain-induced incapacitation.")]
        [Range(0f, 1f)] [SerializeField] float painRecoveryFraction = 0.5f;
        [Min(0f)] [SerializeField] float painDecayPerSecond = 10f;

        [Header("Dying")]
        [Tooltip("Random Dying duration (s) when a vital zone is destroyed.")]
        [SerializeField] Vector2 vitalZoneDyingDuration = new Vector2(6f, 14f);

        [NonSerialized] ZoneDefinition[] _zoneLookup;
        [NonSerialized] OrganDefinition[] _organLookup;
        [NonSerialized] bool[] _hasOrgan;

        public float TotalBloodMl => totalBloodMl;
        public float IncapacitatedBloodLoss => incapacitatedBloodLoss;
        public float LethalBloodLoss => lethalBloodLoss;
        public float ClotRatePerSecond => clotRatePerSecond;
        public float InternalClotRatePerSecond => internalClotRatePerSecond;
        public float PainIncapacitationThreshold => painIncapacitationThreshold;
        public float PainRecoveryFraction => painRecoveryFraction;
        public float PainDecayPerSecond => painDecayPerSecond;
        public Vector2 VitalZoneDyingDuration => vitalZoneDyingDuration;

        public ref readonly ZoneDefinition GetZone(BodyRegion region)
        {
            if (_zoneLookup == null) BuildLookup();
            return ref _zoneLookup[(int)region];
        }

        public bool TryGetOrgan(OrganType organ, out OrganDefinition definition)
        {
            if (_zoneLookup == null) BuildLookup();
            definition = _organLookup[(int)organ];
            return _hasOrgan[(int)organ];
        }

        void BuildLookup()
        {
            _zoneLookup = new ZoneDefinition[DamageEnumUtil.RegionCount];
            var defined = new bool[DamageEnumUtil.RegionCount];
            if (zones != null)
                foreach (var zone in zones) { _zoneLookup[(int)zone.region] = zone; defined[(int)zone.region] = true; }

            for (int i = 0; i < defined.Length; i++)
            {
                if (defined[i]) continue;
                Debug.LogWarning($"{name}: no zone for {(BodyRegion)i}; using a generic 50 HP zone.", this);
                _zoneLookup[i] = Zone((BodyRegion)i, 50f, 1f, 0.12f, 1f, 1f);
            }

            _organLookup = new OrganDefinition[DamageEnumUtil.OrganSlotCount];
            _hasOrgan = new bool[DamageEnumUtil.OrganSlotCount];
            if (organs != null)
                foreach (var organ in organs)
                {
                    if (organ.organ == OrganType.None) continue;
                    _organLookup[(int)organ.organ] = organ;
                    _hasOrgan[(int)organ.organ] = true;
                }
        }

        void OnEnable() => _zoneLookup = null;
        void OnValidate() => _zoneLookup = null;
        void Reset() => PopulateHumanDefaults();

        public static BodyDefinition CreateHumanDefault()
        {
            var body = CreateInstance<BodyDefinition>();
            body.name = "HumanBody";
            body.PopulateHumanDefaults();
            return body;
        }

        /// <summary>Adult human baseline. Tune per body type (armored brute, child-sized, etc.).</summary>
        [ContextMenu("Populate Human Defaults")]
        public void PopulateHumanDefaults()
        {
            zones = new[]
            {
                //    region                   hp   mult  thick  bleed pain
                Zone(BodyRegion.Head,          40f, 1.0f, 0.18f, 1.2f, 1.5f, vital: true, instantKill: true),
                Zone(BodyRegion.Neck,          35f, 1.0f, 0.12f, 2.0f, 1.2f, vital: true, sever: true, severBleed: 250f),
                Zone(BodyRegion.UpperTorso,   120f, 1.0f, 0.25f, 1.0f, 1.0f, vital: true),
                Zone(BodyRegion.LowerTorso,   100f, 1.0f, 0.22f, 1.0f, 1.1f, vital: true),
                Zone(BodyRegion.Pelvis,        90f, 0.9f, 0.22f, 1.2f, 1.2f, cripple: 0.2f),
                Zone(BodyRegion.UpperArmLeft,  50f, 0.8f, 0.10f, 0.8f, 0.9f, cripple: 0.25f, sever: true, severBleed: 90f),
                Zone(BodyRegion.LowerArmLeft,  40f, 0.7f, 0.08f, 0.7f, 0.9f, cripple: 0.25f, sever: true, severBleed: 60f),
                Zone(BodyRegion.HandLeft,      25f, 0.6f, 0.05f, 0.5f, 1.0f, cripple: 0.25f, sever: true, severBleed: 30f),
                Zone(BodyRegion.UpperArmRight, 50f, 0.8f, 0.10f, 0.8f, 0.9f, cripple: 0.25f, sever: true, severBleed: 90f),
                Zone(BodyRegion.LowerArmRight, 40f, 0.7f, 0.08f, 0.7f, 0.9f, cripple: 0.25f, sever: true, severBleed: 60f),
                Zone(BodyRegion.HandRight,     25f, 0.6f, 0.05f, 0.5f, 1.0f, cripple: 0.25f, sever: true, severBleed: 30f),
                Zone(BodyRegion.ThighLeft,     60f, 0.8f, 0.15f, 1.4f, 1.0f, cripple: 0.25f, sever: true, severBleed: 150f),
                Zone(BodyRegion.CalfLeft,      45f, 0.7f, 0.10f, 0.9f, 1.0f, cripple: 0.25f, sever: true, severBleed: 80f),
                Zone(BodyRegion.FootLeft,      30f, 0.6f, 0.08f, 0.6f, 1.0f, cripple: 0.25f, sever: true, severBleed: 40f),
                Zone(BodyRegion.ThighRight,    60f, 0.8f, 0.15f, 1.4f, 1.0f, cripple: 0.25f, sever: true, severBleed: 150f),
                Zone(BodyRegion.CalfRight,     45f, 0.7f, 0.10f, 0.9f, 1.0f, cripple: 0.25f, sever: true, severBleed: 80f),
                Zone(BodyRegion.FootRight,     30f, 0.6f, 0.08f, 0.6f, 1.0f, cripple: 0.25f, sever: true, severBleed: 40f),
            };

            organs = new[]
            {
                //     organ                          hp   mult  bleed  effect                            dying(s)
                Organ(OrganType.Brain,                10f, 5.0f,  0f,   OrganFailureEffect.InstantDeath,  0f),
                Organ(OrganType.Heart,                20f, 3.0f, 80f,   OrganFailureEffect.Dying,         8f),
                Organ(OrganType.LungLeft,             30f, 1.5f, 15f,   OrganFailureEffect.None,          0f),
                Organ(OrganType.LungRight,            30f, 1.5f, 15f,   OrganFailureEffect.None,          0f),
                Organ(OrganType.Liver,                30f, 2.0f, 35f,   OrganFailureEffect.None,          0f),
                Organ(OrganType.SpineCervical,        20f, 2.0f,  5f,   OrganFailureEffect.InstantDeath,  0f),
                Organ(OrganType.SpineThoracolumbar,   25f, 2.0f,  5f,   OrganFailureEffect.Paralysis,     0f),
            };
            _zoneLookup = null;
        }

        static ZoneDefinition Zone(BodyRegion region, float hp, float mult, float thickness, float bleed, float pain,
            bool vital = false, bool instantKill = false, float cripple = -1f, bool sever = false, float severBleed = 0f)
        {
            return new ZoneDefinition
            {
                region = region, maxHealth = hp, damageMultiplier = mult, thickness = thickness,
                bleedMultiplier = bleed, painMultiplier = pain, vital = vital, instantKillOnDestroy = instantKill,
                cripplesWhenDamaged = cripple >= 0f, crippleThreshold = Mathf.Max(0f, cripple),
                canBeSevered = sever, severBleedRate = severBleed,
            };
        }

        static OrganDefinition Organ(OrganType organ, float hp, float mult, float bleed, OrganFailureEffect effect, float dying) =>
            new OrganDefinition
            {
                organ = organ, maxHealth = hp, damageMultiplier = mult, internalBleedRate = bleed,
                failureEffect = effect, dyingDuration = dying,
            };
    }
}
