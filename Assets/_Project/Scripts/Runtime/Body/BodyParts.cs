using UnityEngine;

namespace Carl.Body
{
    /// <summary>Damage/physics zones. Every zone except Neck owns a ragdoll rigidbody; the neck collider is part of the chest body.</summary>
    public enum BodyPart
    {
        Head, Neck, Chest, Abdomen, Pelvis,
        UpperArm_L, LowerArm_L, Hand_L,
        UpperArm_R, LowerArm_R, Hand_R,
        Thigh_L, Calf_L, Foot_L,
        Thigh_R, Calf_R, Foot_R,
    }

    public enum ShapeKind : byte { Box, Capsule, Sphere }

    /// <summary>Mass distributions available to the ragdoll.</summary>
    public enum MassPreset
    {
        /// <summary>The distribution specified for C.A.R.L.: head 8 %, torso 50 %, limbs equal. See <see cref="BodyParts.MassFraction"/>.</summary>
        CarlSpec,
        /// <summary>Dempster (1955) cadaver segment fractions: head 8.1 %, trunk 49.7 %, arm 5.0 %, leg 16.1 %.</summary>
        Dempster,
    }

    /// <summary>How a joint's flexion axis is derived from the bind-pose geometry.</summary>
    public enum FlexRule : byte { Spine, Neck, Shoulder, Elbow, Wrist, Hip, Knee, Ankle }

    public readonly struct BodyPartInfo
    {
        public readonly BodyPart Part;
        /// <summary>Bone carrying the rigidbody (or the collider for the neck).</summary>
        public readonly CarlBone Bone;
        /// <summary>Joint at the far end of the segment (capsule axis end).</summary>
        public readonly CarlBone EndBone;
        /// <summary>Body this part's joint connects to; -1 for the pelvis.</summary>
        public readonly int ParentPart;
        public readonly bool HasBody;
        public readonly ShapeKind Shape;
        public readonly Side Side;
        public readonly float MaxHealth;
        public readonly FlexRule Rule;
        /// <summary>Joint range in anatomical convention (positive = flexion), degrees.</summary>
        public readonly float FlexMin, FlexMax, Abduction, Twist;

        public BodyPartInfo(BodyPart part, CarlBone bone, CarlBone endBone, int parentPart, bool hasBody, ShapeKind shape, Side side,
            float maxHealth, FlexRule rule, float flexMin, float flexMax, float abduction, float twist)
        {
            Part = part; Bone = bone; EndBone = endBone; ParentPart = parentPart; HasBody = hasBody; Shape = shape; Side = side;
            MaxHealth = maxHealth; Rule = rule; FlexMin = flexMin; FlexMax = flexMax; Abduction = abduction; Twist = twist;
        }
    }

    public static class BodyParts
    {
        public const int Count = 17;

        static readonly BodyPartInfo[] info =
        {
            //                 part                 bone               end bone           parent                    body   shape              side         hp    rule              flex range     abd  twist
            new BodyPartInfo(BodyPart.Head,       CarlBone.Head,       CarlBone.Head,     (int)BodyPart.Chest,      true,  ShapeKind.Sphere,  Side.Center, 45f,  FlexRule.Neck,     -45f, 55f,  30f, 60f),
            new BodyPartInfo(BodyPart.Neck,       CarlBone.Neck_01,    CarlBone.Head,     (int)BodyPart.Chest,      false, ShapeKind.Capsule, Side.Center, 40f,  FlexRule.Neck,     0f, 0f,     0f,  0f),
            new BodyPartInfo(BodyPart.Chest,      CarlBone.Spine_03,   CarlBone.Neck_01,  (int)BodyPart.Abdomen,    true,  ShapeKind.Box,     Side.Center, 140f, FlexRule.Spine,    -15f, 25f,  15f, 20f),
            new BodyPartInfo(BodyPart.Abdomen,    CarlBone.Spine_02,   CarlBone.Spine_03, (int)BodyPart.Pelvis,     true,  ShapeKind.Box,     Side.Center, 110f, FlexRule.Spine,    -20f, 35f,  15f, 20f),
            new BodyPartInfo(BodyPart.Pelvis,     CarlBone.Pelvis,     CarlBone.Spine_02, -1,                       true,  ShapeKind.Box,     Side.Center, 110f, FlexRule.Spine,    0f, 0f,     0f,  0f),
            new BodyPartInfo(BodyPart.UpperArm_L, CarlBone.UpperArm_L, CarlBone.LowerArm_L, (int)BodyPart.Chest,    true,  ShapeKind.Capsule, Side.Left,   65f,  FlexRule.Shoulder, -50f, 120f, 60f, 50f),
            new BodyPartInfo(BodyPart.LowerArm_L, CarlBone.LowerArm_L, CarlBone.Hand_L,   (int)BodyPart.UpperArm_L, true,  ShapeKind.Capsule, Side.Left,   50f,  FlexRule.Elbow,    -2f, 145f,  3f,  45f),
            new BodyPartInfo(BodyPart.Hand_L,     CarlBone.Hand_L,     CarlBone.Middle_01_L, (int)BodyPart.LowerArm_L, true, ShapeKind.Box,   Side.Left,   30f,  FlexRule.Wrist,    -60f, 70f,  25f, 10f),
            new BodyPartInfo(BodyPart.UpperArm_R, CarlBone.UpperArm_R, CarlBone.LowerArm_R, (int)BodyPart.Chest,    true,  ShapeKind.Capsule, Side.Right,  65f,  FlexRule.Shoulder, -50f, 120f, 60f, 50f),
            new BodyPartInfo(BodyPart.LowerArm_R, CarlBone.LowerArm_R, CarlBone.Hand_R,   (int)BodyPart.UpperArm_R, true,  ShapeKind.Capsule, Side.Right,  50f,  FlexRule.Elbow,    -2f, 145f,  3f,  45f),
            new BodyPartInfo(BodyPart.Hand_R,     CarlBone.Hand_R,     CarlBone.Middle_01_R, (int)BodyPart.LowerArm_R, true, ShapeKind.Box,   Side.Right,  30f,  FlexRule.Wrist,    -60f, 70f,  25f, 10f),
            new BodyPartInfo(BodyPart.Thigh_L,    CarlBone.Thigh_L,    CarlBone.Calf_L,   (int)BodyPart.Pelvis,     true,  ShapeKind.Capsule, Side.Left,   80f,  FlexRule.Hip,      -20f, 110f, 35f, 35f),
            new BodyPartInfo(BodyPart.Calf_L,     CarlBone.Calf_L,     CarlBone.Foot_L,   (int)BodyPart.Thigh_L,    true,  ShapeKind.Capsule, Side.Left,   60f,  FlexRule.Knee,     -2f, 140f,  2f,  8f),
            new BodyPartInfo(BodyPart.Foot_L,     CarlBone.Foot_L,     CarlBone.Ball_L,   (int)BodyPart.Calf_L,     true,  ShapeKind.Box,     Side.Left,   35f,  FlexRule.Ankle,    -45f, 20f,  15f, 10f),
            new BodyPartInfo(BodyPart.Thigh_R,    CarlBone.Thigh_R,    CarlBone.Calf_R,   (int)BodyPart.Pelvis,     true,  ShapeKind.Capsule, Side.Right,  80f,  FlexRule.Hip,      -20f, 110f, 35f, 35f),
            new BodyPartInfo(BodyPart.Calf_R,     CarlBone.Calf_R,     CarlBone.Foot_R,   (int)BodyPart.Thigh_R,    true,  ShapeKind.Capsule, Side.Right,  60f,  FlexRule.Knee,     -2f, 140f,  2f,  8f),
            new BodyPartInfo(BodyPart.Foot_R,     CarlBone.Foot_R,     CarlBone.Ball_R,   (int)BodyPart.Calf_R,     true,  ShapeKind.Box,     Side.Right,  35f,  FlexRule.Ankle,    -45f, 20f,  15f, 10f),
        };

        public static BodyPartInfo Get(BodyPart part) => info[(int)part];

        public static bool IsLeg(BodyPart p) => p >= BodyPart.Thigh_L;
        public static bool IsArm(BodyPart p) => p >= BodyPart.UpperArm_L && p <= BodyPart.Hand_R;
        public static bool IsTorso(BodyPart p) => p == BodyPart.Chest || p == BodyPart.Abdomen || p == BodyPart.Pelvis;
        public static bool IsVital(BodyPart p) => p <= BodyPart.Pelvis;

        public static string DisplayName(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.UpperArm_L: return "Left upper arm";
                case BodyPart.LowerArm_L: return "Left forearm";
                case BodyPart.Hand_L: return "Left hand";
                case BodyPart.UpperArm_R: return "Right upper arm";
                case BodyPart.LowerArm_R: return "Right forearm";
                case BodyPart.Hand_R: return "Right hand";
                case BodyPart.Thigh_L: return "Left thigh";
                case BodyPart.Calf_L: return "Left shin";
                case BodyPart.Foot_L: return "Left foot";
                case BodyPart.Thigh_R: return "Right thigh";
                case BodyPart.Calf_R: return "Right shin";
                case BodyPart.Foot_R: return "Right foot";
                default: return p.ToString();
            }
        }

        /// <summary>
        /// Fraction of total body mass carried by a part's rigidbody.
        /// CarlSpec: the stated C.A.R.L. split is head 8 %, torso 50 %, "each limb 11 %"; those sum to 102 %, so head and torso are
        /// kept exact and each limb gets the remaining 10.5 %. Torso and within-limb splits are not published for C.A.R.L. and use
        /// Dempster's ratios (thorax 40 % / abdomen 28 % / pelvis 32 % of trunk; upper arm 56 % / forearm 32 % / hand 12 %;
        /// thigh 62 % / shank 29 % / foot 9 %). The neck has no body of its own; its collider rides on the chest.
        /// </summary>
        public static float MassFraction(BodyPart part, MassPreset preset)
        {
            if (preset == MassPreset.Dempster)
            {
                switch (part)
                {
                    case BodyPart.Head: return 0.081f;
                    case BodyPart.Chest: return 0.216f;
                    case BodyPart.Abdomen: return 0.139f;
                    case BodyPart.Pelvis: return 0.142f;
                    case BodyPart.UpperArm_L: case BodyPart.UpperArm_R: return 0.028f;
                    case BodyPart.LowerArm_L: case BodyPart.LowerArm_R: return 0.016f;
                    case BodyPart.Hand_L: case BodyPart.Hand_R: return 0.006f;
                    case BodyPart.Thigh_L: case BodyPart.Thigh_R: return 0.100f;
                    case BodyPart.Calf_L: case BodyPart.Calf_R: return 0.0465f;
                    case BodyPart.Foot_L: case BodyPart.Foot_R: return 0.0145f;
                    default: return 0f;
                }
            }

            const float limb = 0.105f;
            switch (part)
            {
                case BodyPart.Head: return 0.08f;
                case BodyPart.Chest: return 0.20f;
                case BodyPart.Abdomen: return 0.14f;
                case BodyPart.Pelvis: return 0.16f;
                case BodyPart.UpperArm_L: case BodyPart.UpperArm_R: return limb * 0.56f;
                case BodyPart.LowerArm_L: case BodyPart.LowerArm_R: return limb * 0.32f;
                case BodyPart.Hand_L: case BodyPart.Hand_R: return limb * 0.12f;
                case BodyPart.Thigh_L: case BodyPart.Thigh_R: return limb * 0.62f;
                case BodyPart.Calf_L: case BodyPart.Calf_R: return limb * 0.29f;
                case BodyPart.Foot_L: case BodyPart.Foot_R: return limb * 0.09f;
                default: return 0f;
            }
        }

        /// <summary>The body part whose volume contains the given bone (fingers belong to the hand, clavicles to the chest, ...).</summary>
        public static BodyPart FromBone(CarlBone bone)
        {
            switch (bone)
            {
                case CarlBone.Root:
                case CarlBone.Pelvis:
                case CarlBone.Spine_01: return BodyPart.Pelvis;
                case CarlBone.Spine_02: return BodyPart.Abdomen;
                case CarlBone.Spine_03:
                case CarlBone.Clavicle_L:
                case CarlBone.Clavicle_R: return BodyPart.Chest;
                case CarlBone.Neck_01: return BodyPart.Neck;
                case CarlBone.Head: return BodyPart.Head;
                case CarlBone.UpperArm_L: return BodyPart.UpperArm_L;
                case CarlBone.LowerArm_L: return BodyPart.LowerArm_L;
                case CarlBone.Hand_L: return BodyPart.Hand_L;
                case CarlBone.UpperArm_R: return BodyPart.UpperArm_R;
                case CarlBone.LowerArm_R: return BodyPart.LowerArm_R;
                case CarlBone.Hand_R: return BodyPart.Hand_R;
                case CarlBone.Thigh_L: return BodyPart.Thigh_L;
                case CarlBone.Calf_L: return BodyPart.Calf_L;
                case CarlBone.Foot_L:
                case CarlBone.Ball_L: return BodyPart.Foot_L;
                case CarlBone.Thigh_R: return BodyPart.Thigh_R;
                case CarlBone.Calf_R: return BodyPart.Calf_R;
                case CarlBone.Foot_R:
                case CarlBone.Ball_R: return BodyPart.Foot_R;
                default:
                    return CarlSkeleton.SideOf(bone) == Side.Right ? BodyPart.Hand_R : BodyPart.Hand_L;
            }
        }

        /// <summary>Default capsule radius (m at reference stature) used when a part could not be fitted to a mesh.</summary>
        public static float DefaultRadius(BodyPart part)
        {
            switch (part)
            {
                case BodyPart.Head: return 0.105f;
                case BodyPart.Neck: return 0.055f;
                case BodyPart.UpperArm_L: case BodyPart.UpperArm_R: return 0.05f;
                case BodyPart.LowerArm_L: case BodyPart.LowerArm_R: return 0.04f;
                case BodyPart.Thigh_L: case BodyPart.Thigh_R: return 0.075f;
                case BodyPart.Calf_L: case BodyPart.Calf_R: return 0.055f;
                default: return 0.05f;
            }
        }
    }

    /// <summary>A fitted collider for one body part, expressed in the local space of the part's bone at bind pose.</summary>
    [System.Serializable]
    public struct BodyShape
    {
        public BodyPart part;
        public ShapeKind kind;
        public Vector3 localPosition;
        public Quaternion localRotation;
        /// <summary>Box: full size. Capsule: x = radius, y = height (Y axis of localRotation). Sphere: x = radius.</summary>
        public Vector3 size;
    }
}
