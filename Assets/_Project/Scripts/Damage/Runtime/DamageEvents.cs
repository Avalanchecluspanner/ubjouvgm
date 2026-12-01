using UnityEngine;

namespace Game.Damage
{
    public struct DeathCause
    {
        public DeathReason Reason;
        public BodyRegion Region;
        public WoundType Wound;
        public OrganType Organ;
        public GameObject Instigator;
        public Vector3 Point;
        public Vector3 Direction;
    }

    /// <summary>
    /// Raised once per hit (not for damage-over-time). Consumers: blood (spray/decals), ragdoll
    /// (impulse at HitBody), audio (impact/pain), AI (pain response, threat), animation (flinch).
    /// </summary>
    public struct DamageEvent
    {
        public CharacterHealth Target;
        public HitZone Zone;
        /// <summary>Rigidbody of the hit bone, when the zone has one. Apply Impulse at Point.</summary>
        public Rigidbody HitBody;
        public GameObject Instigator;
        public Object Source;

        public BodyRegion Region;
        /// <summary>Wound after armor (an armor-stopped puncture becomes Blunt).</summary>
        public WoundType WoundType;
        public WoundType OriginalWoundType;
        public OrganMask OrgansHit;
        public DamageFlags Flags;

        public Vector3 Point;
        public Vector3 Normal;
        public Vector3 Direction;
        /// <summary>World-space impulse (N·s) already scaled by the wound profile.</summary>
        public Vector3 Impulse;

        public float Damage;
        public float PenetrationDepth;
        /// <summary>ml/s of new bleeding this hit caused (drives spray volume).</summary>
        public float BleedRateAdded;
        public float ZoneHealth01;
        public float BloodVolume01;
        public VitalState VitalState;
    }

    public struct VitalStateChangedEvent
    {
        public CharacterHealth Target;
        public VitalState Previous;
        public VitalState Current;
        public DeathCause Cause;
    }

    /// <summary>Zone crippled, destroyed, severed, or started/stopped burning.</summary>
    public struct ZoneStatusChangedEvent
    {
        public CharacterHealth Target;
        public BodyRegion Region;
        public ZoneStatus Previous;
        public ZoneStatus Current;
        public WoundType Wound;
        public Vector3 Point;
        public Vector3 Direction;

        public bool Became(ZoneStatus flag) => (Current & flag) != 0 && (Previous & flag) == 0;
    }

    public struct OrganDestroyedEvent
    {
        public CharacterHealth Target;
        public OrganType Organ;
        public BodyRegion Region;
        public WoundType Wound;
        public Vector3 Point;
    }

    public enum RagdollRequestReason : byte { DeathTakeover, Incapacitated, HeavyImpact }

    /// <summary>Asks the ragdoll system to take over this character. Carries the last hit so the
    /// first physics frame can apply it.</summary>
    public struct RagdollRequestEvent
    {
        public CharacterHealth Target;
        public RagdollRequestReason Reason;
        public Rigidbody Body;
        public Vector3 Point;
        public Vector3 Impulse;
    }
}
