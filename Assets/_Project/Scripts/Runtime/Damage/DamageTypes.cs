using Carl.Body;
using UnityEngine;

namespace Carl.Damage
{
    public enum LifeState
    {
        Alive,
        /// <summary>Unconscious or collapsed: ragdolled, still bleeding, cannot act.</summary>
        Downed,
        Dead,
    }

    public enum Mobility { Normal, Limping, Crawling }

    public enum DamageKind { Bullet, Explosion, Blunt, Fall, Bleeding, Suffocation, Debug }

    /// <summary>One bullet passing through one body part.</summary>
    public struct BulletHit
    {
        public BodyPart Part;
        public Collider Collider;
        public Vector3 Point;
        public Vector3 Normal;
        public Vector3 Direction;
        public float Damage;
        public float CaliberMm;
        public float Impulse;
        /// <summary>Where the bullet leaves the part, if it passed through.</summary>
        public bool HasExit;
        public Vector3 ExitPoint;
        public Vector3 ExitNormal;
        public GameObject Instigator;
        public int InstigatorFaction;
    }

    /// <summary>An open wound attached to a bone. Positions are bone-local so the wound follows the body.</summary>
    public struct Wound
    {
        public BodyPart Part;
        public Transform Bone;
        public Vector3 LocalPosition;
        public Vector3 LocalNormal;
        public float BleedRate;
        public bool Arterial;
        public bool Exit;
        public float Age;
        public float DripTimer;
        public float SpurtPhase;

        public Vector3 WorldPosition => Bone != null ? Bone.TransformPoint(LocalPosition) : Vector3.zero;
        public Vector3 WorldNormal => Bone != null ? Bone.TransformDirection(LocalNormal) : Vector3.up;
    }

    public struct CharacterHitEvent
    {
        public CarlHealth Victim;
        public BodyPart Part;
        public Vector3 Point;
        public Vector3 Normal;
        public Vector3 Direction;
        public float Damage;
        public float CaliberMm;
        public bool HasExit;
        public Vector3 ExitPoint;
        public Vector3 ExitNormal;
        /// <summary>Bit mask of <see cref="Organ"/> values hit by this bullet.</summary>
        public int OrganMask;
        public bool Arterial;
        public bool Killed;
        public bool VictimWasDead;
        public DamageKind Kind;
        public GameObject Instigator;
    }

    public struct CharacterDiedEvent
    {
        public CarlHealth Victim;
        public GameObject Instigator;
        public string Cause;
        public Vector3 Position;
    }

    public struct OrganDamagedEvent
    {
        public CarlHealth Victim;
        public Organ Organ;
        public bool Destroyed;
    }

    public struct LifeStateChangedEvent
    {
        public CarlHealth Character;
        public LifeState Previous;
        public LifeState Current;
    }
}
