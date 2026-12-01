using System;

namespace Game.Damage
{
    /// <summary>Damage zones. Values are bit indices for <see cref="BodyRegionMask"/>; append only.</summary>
    public enum BodyRegion : byte
    {
        Head, Neck, UpperTorso, LowerTorso, Pelvis,
        UpperArmLeft, LowerArmLeft, HandLeft,
        UpperArmRight, LowerArmRight, HandRight,
        ThighLeft, CalfLeft, FootLeft,
        ThighRight, CalfRight, FootRight,
    }

    // int-backed so Unity's inspector draws them as mask fields.
    [Flags]
    public enum BodyRegionMask
    {
        None = 0,
        Head = 1 << 0, Neck = 1 << 1, UpperTorso = 1 << 2, LowerTorso = 1 << 3, Pelvis = 1 << 4,
        UpperArmLeft = 1 << 5, LowerArmLeft = 1 << 6, HandLeft = 1 << 7,
        UpperArmRight = 1 << 8, LowerArmRight = 1 << 9, HandRight = 1 << 10,
        ThighLeft = 1 << 11, CalfLeft = 1 << 12, FootLeft = 1 << 13,
        ThighRight = 1 << 14, CalfRight = 1 << 15, FootRight = 1 << 16,

        Torso = UpperTorso | LowerTorso | Pelvis,
        ArmLeft = UpperArmLeft | LowerArmLeft | HandLeft,
        ArmRight = UpperArmRight | LowerArmRight | HandRight,
        LegLeft = ThighLeft | CalfLeft | FootLeft,
        LegRight = ThighRight | CalfRight | FootRight,
        All = (1 << 17) - 1,
    }

    public enum LimbGroup : byte { LeftArm, RightArm, LeftLeg, RightLeg }

    public enum WoundType : byte { Incision, Puncture, Blunt, Explosive, Fire }

    [Flags]
    public enum WoundTypeMask
    {
        None = 0, Incision = 1, Puncture = 2, Blunt = 4, Explosive = 8, Fire = 16,
        All = 31,
    }

    /// <summary>Critical organs. Value doubles as the index into per-organ runtime arrays (slot 0 unused).</summary>
    public enum OrganType : byte
    {
        None, Brain, Heart, LungLeft, LungRight, Liver, SpineCervical, SpineThoracolumbar,
    }

    [Flags]
    public enum OrganMask
    {
        None = 0,
        Brain = 1 << 0, Heart = 1 << 1, LungLeft = 1 << 2, LungRight = 1 << 3, Liver = 1 << 4,
        SpineCervical = 1 << 5, SpineThoracolumbar = 1 << 6,
    }

    /// <summary>Ordered by severity; transitions only move forward, except Incapacitated → Alive.</summary>
    public enum VitalState : byte { Alive, Incapacitated, Dying, Dead }

    [Flags]
    public enum ZoneStatus : byte
    {
        None = 0, Crippled = 1, Destroyed = 2, Severed = 4, Burning = 8,
    }

    [Flags]
    public enum DamageFlags : ushort
    {
        None = 0,
        ArmorBlocked = 1 << 0,
        Ricochet = 1 << 1,
        ArmorPenetrated = 1 << 2,
        OrganHit = 1 << 3,
        Crippled = 1 << 4,
        Severed = 1 << 5,
        CausedDying = 1 << 6,
        Killed = 1 << 7,
        Headshot = 1 << 8,
        /// <summary>Hit landed on an already-dead body: no health change, but blood/ragdoll should still react.</summary>
        CorpseHit = 1 << 9,
        /// <summary>Projectile exits with penetration left; weapon system may continue the trace.</summary>
        Overpenetrated = 1 << 10,
    }

    public enum DeathReason : byte
    {
        None, BrainDestroyed, Decapitated, VitalZoneDestroyed, OrganFailure, BloodLoss, Scripted,
    }

    public enum OrganFailureEffect : byte { None, InstantDeath, Dying, Paralysis, Incapacitate }

    public static class DamageEnumUtil
    {
        public const int RegionCount = 17;
        public const int WoundTypeCount = 5;
        /// <summary>Includes the unused None slot so OrganType can index arrays directly.</summary>
        public const int OrganSlotCount = 8;

        public static BodyRegionMask ToMask(this BodyRegion region) => (BodyRegionMask)(1 << (int)region);
        public static bool Contains(this BodyRegionMask mask, BodyRegion region) => (mask & region.ToMask()) != 0;

        public static WoundTypeMask ToMask(this WoundType wound) => (WoundTypeMask)(1 << (int)wound);
        public static bool Contains(this WoundTypeMask mask, WoundType wound) => (mask & wound.ToMask()) != 0;

        public static OrganMask ToMask(this OrganType organ) =>
            organ == OrganType.None ? OrganMask.None : (OrganMask)(1 << ((int)organ - 1));

        /// <summary>The region plus everything attached distally (what comes off with it when severed).</summary>
        public static BodyRegionMask GetDistal(BodyRegion region)
        {
            switch (region)
            {
                case BodyRegion.Neck: return BodyRegionMask.Neck | BodyRegionMask.Head;
                case BodyRegion.UpperArmLeft: return BodyRegionMask.ArmLeft;
                case BodyRegion.LowerArmLeft: return BodyRegionMask.LowerArmLeft | BodyRegionMask.HandLeft;
                case BodyRegion.UpperArmRight: return BodyRegionMask.ArmRight;
                case BodyRegion.LowerArmRight: return BodyRegionMask.LowerArmRight | BodyRegionMask.HandRight;
                case BodyRegion.ThighLeft: return BodyRegionMask.LegLeft;
                case BodyRegion.CalfLeft: return BodyRegionMask.CalfLeft | BodyRegionMask.FootLeft;
                case BodyRegion.ThighRight: return BodyRegionMask.LegRight;
                case BodyRegion.CalfRight: return BodyRegionMask.CalfRight | BodyRegionMask.FootRight;
                default: return region.ToMask();
            }
        }

        public static BodyRegionMask GetLimbMask(LimbGroup limb)
        {
            switch (limb)
            {
                case LimbGroup.LeftArm: return BodyRegionMask.ArmLeft;
                case LimbGroup.RightArm: return BodyRegionMask.ArmRight;
                case LimbGroup.LeftLeg: return BodyRegionMask.LegLeft;
                default: return BodyRegionMask.LegRight;
            }
        }

        public static int CountBits(int value)
        {
            int count = 0;
            while (value != 0) { value &= value - 1; count++; }
            return count;
        }
    }
}
