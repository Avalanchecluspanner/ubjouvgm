using UnityEngine;

namespace Carl.Body
{
    /// <summary>Tags a ragdoll collider with the body part it represents. Lives on the collider's own GameObject.</summary>
    [DisallowMultipleComponent]
    public sealed class HitboxPart : MonoBehaviour
    {
        public BodyPart Part;
        public CarlRagdoll Ragdoll;

        /// <summary>The component that owns damage for this body (set by the health component when it initialises).</summary>
        public MonoBehaviour Owner { get; internal set; }

        internal static void AssignOwner(CarlRagdoll ragdoll, MonoBehaviour owner)
        {
            foreach (var hb in ragdoll.GetComponentsInChildren<HitboxPart>(true))
            {
                if (hb.Ragdoll == ragdoll) hb.Owner = owner;
            }
        }
    }
}
