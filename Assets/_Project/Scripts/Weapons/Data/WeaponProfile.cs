using Game.Damage;
using UnityEngine;

namespace Game.Weapons
{
    public enum WeaponClass : byte { Melee, Pistol, SMG, Rifle, Shotgun, Sniper, Explosive, Improvised }

    public enum FireMode : byte { Single, Auto, Melee }

    /// <summary>
    /// Tunable stats for one weapon. Damage values are per projectile (per pellet for shotguns).
    /// System 4 adds animation sets, recoil and surface penetration tables on top of this.
    /// </summary>
    [CreateAssetMenu(menuName = "Game/Weapons/Weapon Profile", fileName = "Weapon")]
    public sealed class WeaponProfile : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] string displayName = "Pistol";
        [SerializeField] WeaponClass weaponClass = WeaponClass.Pistol;
        [SerializeField] FireMode fireMode = FireMode.Single;

        [Header("Damage (per projectile)")]
        [Min(0f)] [SerializeField] float damage = 35f;
        [SerializeField] WoundType woundType = WoundType.Puncture;
        [Tooltip("N·s delivered to the hit bone.")]
        [Min(0f)] [SerializeField] float impulse = 40f;
        [Tooltip("Scales bleed rate (hollow-point > 1, FMJ ≈ 1).")]
        [Min(0f)] [SerializeField] float bleedMultiplier = 1f;
        [Tooltip("Distance (m) mapped to x = 1 on the wound profile's falloff curve.")]
        [Min(0f)] [SerializeField] float effectiveRange = 50f;

        [Header("Ballistics")]
        [Min(0.1f)] [SerializeField] float maxRange = 250f;
        [Tooltip("m/s. Melee weapons use a high value with gravityScale 0 (instant reach).")]
        [Min(1f)] [SerializeField] float muzzleVelocity = 370f;
        [Min(0f)] [SerializeField] float gravityScale = 1f;
        [Min(1)] [SerializeField] int projectilesPerShot = 1;
        [Tooltip("Cone half-angle in degrees.")]
        [Range(0f, 15f)] [SerializeField] float spreadDegrees = 0.6f;
        [Tooltip("Meters of flesh-equivalent the round can pass through (armor subtracts its rating).")]
        [Min(0f)] [SerializeField] float penetrationPower = 0.35f;
        [Tooltip("Max bodies/zones one projectile can pass through.")]
        [Range(1, 8)] [SerializeField] int maxPenetrations = 3;

        [Header("Handling")]
        [Min(1f)] [SerializeField] float roundsPerMinute = 400f;
        [Min(1)] [SerializeField] int magazineSize = 15;
        [Min(0f)] [SerializeField] float reloadTime = 1.6f;

        [Header("Presentation")]
        [SerializeField] AudioClip fireSound;
        [SerializeField] Color tracerColor = new Color(1f, 0.85f, 0.4f, 1f);

        [Header("Feel")]
        [Tooltip("Camera kick per shot, degrees.")]
        [Min(0f)] [SerializeField] float recoilPitch = 1.2f;
        [Min(0f)] [SerializeField] float recoilYaw = 0.35f;
        [Range(20f, 90f)] [SerializeField] float adsFieldOfView = 55f;
        [Tooltip("How far away NPCs hear the shot, metres.")]
        [Min(0f)] [SerializeField] float noiseRadius = 45f;
        [Min(0)] [SerializeField] int reserveMagazines = 6;
        [Min(0.05f)] [SerializeField] float equipTime = 0.35f;

        public string DisplayName => displayName;
        public WeaponClass WeaponClass => weaponClass;
        public FireMode FireMode => fireMode;
        public float Damage => damage;
        public WoundType WoundType => woundType;
        public float Impulse => impulse;
        public float BleedMultiplier => bleedMultiplier;
        public float EffectiveRange => effectiveRange;
        public float MaxRange => maxRange;
        public float MuzzleVelocity => muzzleVelocity;
        public float GravityScale => gravityScale;
        public int ProjectilesPerShot => projectilesPerShot;
        public float SpreadDegrees => spreadDegrees;
        public float PenetrationPower => penetrationPower;
        public int MaxPenetrations => maxPenetrations;
        public float RoundsPerMinute => roundsPerMinute;
        public float SecondsPerShot => 60f / roundsPerMinute;
        public int MagazineSize => magazineSize;
        public float ReloadTime => reloadTime;
        public AudioClip FireSound => fireSound;
        public Color TracerColor => tracerColor;
        public bool IsMelee => fireMode == FireMode.Melee;
        public float RecoilPitch => recoilPitch;
        public float RecoilYaw => recoilYaw;
        public float AdsFieldOfView => adsFieldOfView;
        public float NoiseRadius => noiseRadius;
        public int ReserveMagazines => reserveMagazines;
        public float EquipTime => equipTime;

        public WeaponProfile ConfigureFeel(float kickPitch, float kickYaw, float adsFov, float noise, int spareMagazines, float equip)
        {
            recoilPitch = kickPitch; recoilYaw = kickYaw; adsFieldOfView = adsFov; noiseRadius = noise;
            reserveMagazines = spareMagazines; equipTime = equip;
            return this;
        }

        /// <summary>Programmatic setup used by the data-asset generator and tests.</summary>
        public WeaponProfile Configure(string name, WeaponClass cls, FireMode mode, float dmg, WoundType wound, float imp,
            float effRange, float range, float velocity, float gravity, int projectiles, float spread, float penetration,
            float rpm, int magazine, float reload, float bleed = 1f, Color? tracer = null)
        {
            displayName = name; weaponClass = cls; fireMode = mode; damage = dmg; woundType = wound; impulse = imp;
            effectiveRange = effRange; maxRange = range; muzzleVelocity = velocity; gravityScale = gravity;
            projectilesPerShot = projectiles; spreadDegrees = spread; penetrationPower = penetration;
            roundsPerMinute = rpm; magazineSize = magazine; reloadTime = reload; bleedMultiplier = bleed;
            if (tracer.HasValue) tracerColor = tracer.Value;
            return this;
        }
    }
}
