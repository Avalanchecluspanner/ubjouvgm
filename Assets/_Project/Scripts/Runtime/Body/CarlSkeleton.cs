using System;
using System.Collections.Generic;
using UnityEngine;

namespace Carl.Body
{
    /// <summary>
    /// The C.A.R.L. bone set. Names follow the convention given for Project C.A.R.L. (Spine_01, Spine_02, Neck_01, Head,
    /// UpperArm_L, LowerArm_L, Hand_L, ...). Order is parents-before-children so arrays can be processed top-down.
    /// </summary>
    public enum CarlBone
    {
        Root, Pelvis, Spine_01, Spine_02, Spine_03, Neck_01, Head,
        Clavicle_L, UpperArm_L, LowerArm_L, Hand_L,
        Clavicle_R, UpperArm_R, LowerArm_R, Hand_R,
        Thigh_L, Calf_L, Foot_L, Ball_L,
        Thigh_R, Calf_R, Foot_R, Ball_R,
        Thumb_01_L, Thumb_02_L, Thumb_03_L,
        Index_01_L, Index_02_L, Index_03_L,
        Middle_01_L, Middle_02_L, Middle_03_L,
        Ring_01_L, Ring_02_L, Ring_03_L,
        Pinky_01_L, Pinky_02_L, Pinky_03_L,
        Thumb_01_R, Thumb_02_R, Thumb_03_R,
        Index_01_R, Index_02_R, Index_03_R,
        Middle_01_R, Middle_02_R, Middle_03_R,
        Ring_01_R, Ring_02_R, Ring_03_R,
        Pinky_01_R, Pinky_02_R, Pinky_03_R,
    }

    public enum Side { Center, Left, Right }

    public enum FingerKind { Thumb, Index, Middle, Ring, Pinky }

    /// <summary>
    /// Hierarchy, naming and reference proportions of the C.A.R.L. skeleton.
    /// Project C.A.R.L. does not publish its rig, so proportions use the standard anthropometric segment fractions
    /// (Drillis &amp; Contini, as tabulated in Winter, "Biomechanics and Motor Control of Human Movement", 4th ed., fig. 4.1).
    /// </summary>
    public static class CarlSkeleton
    {
        public const int BoneCount = 53;
        public const int CoreBoneCount = 23;

        /// <summary>Reference stature (m) the proportions and organ sizes are expressed against. Approximation.</summary>
        public const float ReferenceStature = 1.78f;

        /// <summary>Reference body mass (kg). Approximation.</summary>
        public const float ReferenceMassKg = 80f;

        static readonly string[] names = Enum.GetNames(typeof(CarlBone));
        static readonly int[] parents = BuildParents();
        static readonly Dictionary<string, CarlBone> byName = BuildLookup();

        public static string Name(CarlBone bone) => names[(int)bone];

        public static int ParentIndex(CarlBone bone) => parents[(int)bone];

        public static bool TryParse(string boneName, out CarlBone bone) => byName.TryGetValue(boneName, out bone);

        public static bool IsFinger(CarlBone bone) => (int)bone >= (int)CarlBone.Thumb_01_L;

        public static Side SideOf(CarlBone bone)
        {
            string n = names[(int)bone];
            if (n.EndsWith("_L", StringComparison.Ordinal)) return Side.Left;
            if (n.EndsWith("_R", StringComparison.Ordinal)) return Side.Right;
            return Side.Center;
        }

        public static CarlBone Mirror(CarlBone bone)
        {
            string n = names[(int)bone];
            if (n.EndsWith("_L", StringComparison.Ordinal)) return byName[n.Substring(0, n.Length - 2) + "_R"];
            if (n.EndsWith("_R", StringComparison.Ordinal)) return byName[n.Substring(0, n.Length - 2) + "_L"];
            return bone;
        }

        public static CarlBone Finger(Side side, FingerKind finger, int segment)
        {
            int start = side == Side.Right ? (int)CarlBone.Thumb_01_R : (int)CarlBone.Thumb_01_L;
            return (CarlBone)(start + (int)finger * 3 + Mathf.Clamp(segment, 0, 2));
        }

        public static CarlBone Hand(Side side) => side == Side.Right ? CarlBone.Hand_R : CarlBone.Hand_L;
        public static CarlBone LowerArm(Side side) => side == Side.Right ? CarlBone.LowerArm_R : CarlBone.LowerArm_L;
        public static CarlBone UpperArm(Side side) => side == Side.Right ? CarlBone.UpperArm_R : CarlBone.UpperArm_L;
        public static CarlBone Clavicle(Side side) => side == Side.Right ? CarlBone.Clavicle_R : CarlBone.Clavicle_L;
        public static CarlBone Thigh(Side side) => side == Side.Right ? CarlBone.Thigh_R : CarlBone.Thigh_L;
        public static CarlBone Calf(Side side) => side == Side.Right ? CarlBone.Calf_R : CarlBone.Calf_L;
        public static CarlBone Foot(Side side) => side == Side.Right ? CarlBone.Foot_R : CarlBone.Foot_L;
        public static CarlBone Ball(Side side) => side == Side.Right ? CarlBone.Ball_R : CarlBone.Ball_L;

        static int[] BuildParents()
        {
            var p = new int[BoneCount];
            void Set(CarlBone child, CarlBone parent) => p[(int)child] = (int)parent;
            p[(int)CarlBone.Root] = -1;
            Set(CarlBone.Pelvis, CarlBone.Root);
            Set(CarlBone.Spine_01, CarlBone.Pelvis);
            Set(CarlBone.Spine_02, CarlBone.Spine_01);
            Set(CarlBone.Spine_03, CarlBone.Spine_02);
            Set(CarlBone.Neck_01, CarlBone.Spine_03);
            Set(CarlBone.Head, CarlBone.Neck_01);
            foreach (Side s in new[] { Side.Left, Side.Right })
            {
                Set(Clavicle(s), CarlBone.Spine_03);
                Set(UpperArm(s), Clavicle(s));
                Set(LowerArm(s), UpperArm(s));
                Set(Hand(s), LowerArm(s));
                Set(Thigh(s), CarlBone.Pelvis);
                Set(Calf(s), Thigh(s));
                Set(Foot(s), Calf(s));
                Set(Ball(s), Foot(s));
                for (int f = 0; f < 5; f++)
                {
                    Set(Finger(s, (FingerKind)f, 0), Hand(s));
                    Set(Finger(s, (FingerKind)f, 1), Finger(s, (FingerKind)f, 0));
                    Set(Finger(s, (FingerKind)f, 2), Finger(s, (FingerKind)f, 1));
                }
            }
            return p;
        }

        static Dictionary<string, CarlBone> BuildLookup()
        {
            var d = new Dictionary<string, CarlBone>(BoneCount, StringComparer.Ordinal);
            for (int i = 0; i < BoneCount; i++) d[names[i]] = (CarlBone)i;
            return d;
        }

        // ------------------------------------------------------------------------------------------------
        // Reference proportions (fractions of stature). Values marked "anthropometric" come from Winter's table;
        // values marked "convention" are rig-placement choices (where a joint sits along the spine).
        // ------------------------------------------------------------------------------------------------

        /// <summary>Hip-joint height (anthropometric, greater trochanter 0.530 H).</summary>
        public const float HipHeightFraction = 0.530f;
        /// <summary>Shoulder (acromion) height, anthropometric.</summary>
        public const float ShoulderHeightFraction = 0.818f;
        /// <summary>Eye height, anthropometric (0.936 H).</summary>
        public const float EyeHeightFraction = 0.936f;

        /// <summary>Upper arm, shoulder to elbow (anthropometric 0.186 H).</summary>
        public const float UpperArmFraction = 0.186f;
        /// <summary>Forearm, elbow to wrist (anthropometric 0.146 H).</summary>
        public const float ForearmFraction = 0.146f;
        /// <summary>Hand, wrist to fingertip (anthropometric 0.108 H).</summary>
        public const float HandFraction = 0.108f;
        /// <summary>Thigh, hip to knee (anthropometric 0.245 H).</summary>
        public const float ThighFraction = 0.245f;
        /// <summary>Shank, knee to ankle (anthropometric 0.246 H).</summary>
        public const float ShankFraction = 0.246f;
        /// <summary>Ankle to metatarsal heads; derived from foot length 0.152 H and ankle height 0.039 H.</summary>
        public const float FootToBallFraction = 0.086f;
        /// <summary>Clavicle length (acromion half-width 0.129 H minus sternal offset). Reported, not conformed.</summary>
        public const float ClavicleFraction = 0.090f;
        /// <summary>C7 to skull base. Reported, not conformed.</summary>
        public const float NeckFraction = 0.082f;

        /// <summary>Spine joint placement along the pelvis-to-neck line (convention, C.A.R.L.-style three-segment spine).</summary>
        public static readonly float[] SpineJointPlacement = { 0.155f, 0.465f, 0.736f };

        /// <summary>Bones whose distance to their parent joint is conformed to the reference (segment lengths that drive ragdoll feel).</summary>
        public static readonly CarlBone[] LengthConformedBones =
        {
            CarlBone.LowerArm_L, CarlBone.Hand_L, CarlBone.LowerArm_R, CarlBone.Hand_R,
            CarlBone.Calf_L, CarlBone.Foot_L, CarlBone.Ball_L, CarlBone.Calf_R, CarlBone.Foot_R, CarlBone.Ball_R,
        };

        /// <summary>Reference distance from the parent joint to this joint as a fraction of stature, or 0 if not defined.</summary>
        public static float ReferenceSegmentFraction(CarlBone bone)
        {
            switch (bone)
            {
                case CarlBone.UpperArm_L: case CarlBone.UpperArm_R: return ClavicleFraction;
                case CarlBone.LowerArm_L: case CarlBone.LowerArm_R: return UpperArmFraction;
                case CarlBone.Hand_L: case CarlBone.Hand_R: return ForearmFraction;
                case CarlBone.Calf_L: case CarlBone.Calf_R: return ThighFraction;
                case CarlBone.Foot_L: case CarlBone.Foot_R: return ShankFraction;
                case CarlBone.Ball_L: case CarlBone.Ball_R: return FootToBallFraction;
                case CarlBone.Head: return NeckFraction;
                default: return 0f;
            }
        }
    }
}
