using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// A capsule (or sphere when start == end) marking an organ inside a bone, in the bone's local space.
    /// Pure math volume — not a physics collider — so organs add zero physics cost.
    /// Parent it to (or place it on) the bone that carries the matching HitZone.
    /// </summary>
    public sealed class OrganVolume : MonoBehaviour
    {
        [SerializeField] OrganType organ = OrganType.Heart;
        [Tooltip("Hit zone this organ can be reached through.")]
        [SerializeField] BodyRegion region = BodyRegion.UpperTorso;
        [SerializeField] Vector3 localStart;
        [SerializeField] Vector3 localEnd;
        [Min(0.005f)] [SerializeField] float radius = 0.05f;

        public OrganType Organ => organ;
        public BodyRegion Region => region;

        public Vector3 WorldStart => transform.TransformPoint(localStart);
        public Vector3 WorldEnd => transform.TransformPoint(localEnd);
        // Assumes uniform bone scale, which Humanoid rigs should have.
        public float WorldRadius => radius * transform.lossyScale.x;

        public void Setup(OrganType organType, BodyRegion zone, Vector3 start, Vector3 end, float organRadius)
        {
            organ = organType;
            region = zone;
            localStart = start;
            localEnd = end;
            radius = organRadius;
        }

        /// <summary>True when the segment a→b passes through this organ; t = normalized entry along a→b.</summary>
        public bool Intersects(Vector3 a, Vector3 b, out float t) =>
            DamageCalculator.SegmentIntersectsCapsule(a, b, WorldStart, WorldEnd, WorldRadius, out t);

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.8f, 0.1f, 0.1f, 0.6f);
            Vector3 a = WorldStart, b = WorldEnd;
            float r = WorldRadius;
            Gizmos.DrawWireSphere(a, r);
            Gizmos.DrawWireSphere(b, r);
            Gizmos.DrawLine(a, b);
        }
#endif
    }
}
