using System;

namespace Game.Damage
{
    /// <summary>JsonUtility-friendly health state for checkpoints.</summary>
    [Serializable]
    public sealed class HealthSnapshot
    {
        public float[] zoneHealth;
        public byte[] zoneStatus;
        public float[] externalBleed;
        public float[] burnTime;
        public float[] burnDps;
        public float[] organHealth;
        public float[] internalBleed;
        public int destroyedOrgans;
        public float bloodMl;
        public float pain;
        public float dyingTimer;
        public bool paralyzed;
        public VitalState state;
        public DeathReason deathReason;
        public BodyRegion deathRegion;
        public WoundType deathWound;
        public OrganType deathOrgan;
    }
}
