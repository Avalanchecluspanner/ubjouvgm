using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// What <see cref="HumanoidRigBuilder"/> produced for one character: the bone behind every damage zone and the
    /// ragdoll bodies. The player and NPCs use the same component.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CharacterRig : MonoBehaviour
    {
        [SerializeField] Animator animator;
        [SerializeField] Transform[] regionBones = new Transform[DamageEnumUtil.RegionCount];
        [SerializeField] Rigidbody[] bodies = new Rigidbody[0];
        [SerializeField] float height = 1.8f;

        public Animator Animator => animator;
        public Rigidbody[] Bodies => bodies;
        public float Height => height;
        public Transform Hips => regionBones[(int)BodyRegion.Pelvis];
        public Transform Head => regionBones[(int)BodyRegion.Head];
        public Rigidbody HipsBody => bodies.Length > 0 ? bodies[0] : null;

        public void Configure(Animator characterAnimator, Transform[] bones, Rigidbody[] ragdollBodies, float characterHeight)
        {
            animator = characterAnimator;
            regionBones = bones;
            bodies = ragdollBodies;
            height = characterHeight;
        }

        /// <summary>The bone for a zone, or the nearest one toward the torso when the rig has no such bone.</summary>
        public Transform GetBone(BodyRegion region)
        {
            var bone = regionBones[(int)region];
            if (bone != null) return bone;
            switch (region)
            {
                case BodyRegion.Neck: return regionBones[(int)BodyRegion.Head] ?? GetBone(BodyRegion.UpperTorso);
                case BodyRegion.UpperTorso: return regionBones[(int)BodyRegion.LowerTorso] ?? Hips;
                case BodyRegion.LowerTorso: return regionBones[(int)BodyRegion.UpperTorso] ?? Hips;
                case BodyRegion.HandLeft: return GetBone(BodyRegion.LowerArmLeft);
                case BodyRegion.LowerArmLeft: return GetBone(BodyRegion.UpperArmLeft);
                case BodyRegion.UpperArmLeft: return GetBone(BodyRegion.UpperTorso);
                case BodyRegion.HandRight: return GetBone(BodyRegion.LowerArmRight);
                case BodyRegion.LowerArmRight: return GetBone(BodyRegion.UpperArmRight);
                case BodyRegion.UpperArmRight: return GetBone(BodyRegion.UpperTorso);
                case BodyRegion.FootLeft: return GetBone(BodyRegion.CalfLeft);
                case BodyRegion.CalfLeft: return GetBone(BodyRegion.ThighLeft);
                case BodyRegion.FootRight: return GetBone(BodyRegion.CalfRight);
                case BodyRegion.CalfRight: return GetBone(BodyRegion.ThighRight);
                default: return Hips != null ? Hips : transform;
            }
        }
    }
}
