using System;
using System.Collections.Generic;
using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// The body plan every character is built from: canonical bone names, the mass of each ragdoll segment,
    /// collider sizes, joint limits and organ placement. Project C.A.R.L.'s own values are not public (closed
    /// source, modding disabled in the demo), so this replicates its approach from published human data:
    /// <list type="bullet">
    /// <item>Bone names follow the brief (Spine_01, Neck_01, UpperArm_L, ...), Unreal-mannequin style.</item>
    /// <item>Segment masses: Winter, Biomechanics and Motor Control of Human Movement (4th ed.), table 4.1 (Dempster):
    /// head + neck 8.1 %, trunk 49.7 % (thorax 21.6, abdomen 13.9, pelvis 14.2), arm 5.0 %, leg 16.1 %.
    /// The brief's "each limb 11 %" would total 102 %; 11 % is close to the arm/leg average (10.55 %), so real
    /// per-limb values are used instead. Splitting head (6.7 %) from neck (1.4 %) is our approximation.</item>
    /// <item>Reference lengths: Drillis &amp; Contini (1966) segment lengths as fractions of height H.</item>
    /// <item>Organ positions: placed from adult anatomy relative to the spine, scaled by height (approximation).</item>
    /// </list>
    /// </summary>
    [CreateAssetMenu(menuName = "Game/Characters/Body Rig Definition", fileName = "BodyRig")]
    public sealed class BodyRigDefinition : ScriptableObject
    {
        [Serializable]
        public struct Segment
        {
            [Tooltip("Canonical bone name (informational; the skeleton importer applies CanonicalSkeleton names).")]
            public string boneName;
            public HumanBodyBones bone;
            public BodyRegion region;
            [Tooltip("Fraction of total body mass.")]
            [Range(0f, 1f)] public float massFraction;
            [Tooltip("Collider radius as a fraction of standing height.")]
            public float radius;
            public float lowTwist;
            public float highTwist;
            public float swing1;
            public float swing2;
            [Tooltip("Damping at the joint limits: soft tissue instead of a hard mechanical stop.")]
            public float limitDamper;
            [Tooltip("Reference joint-to-joint length as a fraction of height (Drillis & Contini). 0 = not checked.")]
            public float referenceLength;
        }

        [Serializable]
        public struct OrganPlacement
        {
            public OrganType organ;
            public BodyRegion region;
            [Tooltip("Bone the organ lives on.")]
            public HumanBodyBones bone;
            [Tooltip("Second bone to interpolate toward (same as bone for a fixed point). Chest = the highest spine bone.")]
            public HumanBodyBones toward;
            [Range(0f, 1f)] public float startT;
            [Range(0f, 1f)] public float endT;
            [Tooltip("(right, up, forward) as fractions of height, in the character's frame.")]
            public Vector3 startOffset;
            public Vector3 endOffset;
            [Tooltip("Radius as a fraction of height.")]
            public float radius;
        }

        [SerializeField] Segment[] segments = Array.Empty<Segment>();
        [SerializeField] OrganPlacement[] organs = Array.Empty<OrganPlacement>();
        [Tooltip("Body mass (kg) used when the builder is not given one.")]
        [Min(20f)] [SerializeField] float defaultBodyMass = 76f;

        public IReadOnlyList<Segment> Segments => segments;
        public IReadOnlyList<OrganPlacement> Organs => organs;
        public float DefaultBodyMass => defaultBodyMass;

        public float TotalMassFraction
        {
            get
            {
                float sum = 0f;
                foreach (var s in segments) sum += s.massFraction;
                return sum;
            }
        }

        public Segment GetSegment(HumanBodyBones bone)
        {
            foreach (var s in segments)
                if (s.bone == bone) return s;
            Debug.LogWarning($"{name}: no segment for {bone}; using a generic one.", this);
            return new Segment { bone = bone, massFraction = 0.01f, radius = 0.03f, lowTwist = -20f, highTwist = 20f, swing1 = 20f, swing2 = 20f, limitDamper = 3f };
        }

        void Reset() => PopulateDefaults();

        public static BodyRigDefinition CreateDefault()
        {
            var definition = CreateInstance<BodyRigDefinition>();
            definition.name = "BodyRig_Human";
            definition.PopulateDefaults();
            return definition;
        }

        [ContextMenu("Populate Defaults")]
        public void PopulateDefaults()
        {
            defaultBodyMass = 76f;
            segments = new[]
            {
                //   name          bone                              region                    mass    radius  lowT  highT  sw1  sw2  damp  refLen
                Seg("Pelvis",     HumanBodyBones.Hips,          BodyRegion.Pelvis,        0.142f, 0.078f,   0f,   0f,  0f,  0f, 0f, 0f),
                Seg("Spine_01",   HumanBodyBones.Spine,         BodyRegion.LowerTorso,    0.139f, 0.074f, -25f,  25f, 15f, 12f, 4f, 0f),
                Seg("Spine_02",   HumanBodyBones.Chest,         BodyRegion.UpperTorso,    0.216f, 0.083f, -25f,  25f, 15f, 12f, 4f, 0f),
                Seg("Neck_01",    HumanBodyBones.Neck,          BodyRegion.Neck,          0.014f, 0.030f, -25f,  20f, 18f, 15f, 4f, 0f),
                Seg("Head",       HumanBodyBones.Head,          BodyRegion.Head,          0.067f, 0.058f, -35f,  25f, 25f, 25f, 4f, 0f),
                Seg("UpperArm_L", HumanBodyBones.LeftUpperArm,  BodyRegion.UpperArmLeft,  0.028f, 0.028f,-100f,  30f, 75f, 35f, 3f, 0.186f),
                Seg("LowerArm_L", HumanBodyBones.LeftLowerArm,  BodyRegion.LowerArmLeft,  0.016f, 0.023f,-145f,   0f,  4f,  4f, 3f, 0.146f),
                Seg("Hand_L",     HumanBodyBones.LeftHand,      BodyRegion.HandLeft,      0.006f, 0.021f, -45f,  45f, 35f, 25f, 2f, 0f),
                Seg("UpperArm_R", HumanBodyBones.RightUpperArm, BodyRegion.UpperArmRight, 0.028f, 0.028f,-100f,  30f, 75f, 35f, 3f, 0.186f),
                Seg("LowerArm_R", HumanBodyBones.RightLowerArm, BodyRegion.LowerArmRight, 0.016f, 0.023f,-145f,   0f,  4f,  4f, 3f, 0.146f),
                Seg("Hand_R",     HumanBodyBones.RightHand,     BodyRegion.HandRight,     0.006f, 0.021f, -45f,  45f, 35f, 25f, 2f, 0f),
                Seg("Thigh_L",    HumanBodyBones.LeftUpperLeg,  BodyRegion.ThighLeft,     0.100f, 0.047f, -25f, 105f, 35f, 20f, 4f, 0.245f),
                Seg("Calf_L",     HumanBodyBones.LeftLowerLeg,  BodyRegion.CalfLeft,      0.0465f,0.034f,-140f,   0f,  4f,  4f, 4f, 0.246f),
                Seg("Foot_L",     HumanBodyBones.LeftFoot,      BodyRegion.FootLeft,      0.0145f,0.024f, -35f,  45f, 15f, 10f, 3f, 0f),
                Seg("Thigh_R",    HumanBodyBones.RightUpperLeg, BodyRegion.ThighRight,    0.100f, 0.047f, -25f, 105f, 35f, 20f, 4f, 0.245f),
                Seg("Calf_R",     HumanBodyBones.RightLowerLeg, BodyRegion.CalfRight,     0.0465f,0.034f,-140f,   0f,  4f,  4f, 4f, 0.246f),
                Seg("Foot_R",     HumanBodyBones.RightFoot,     BodyRegion.FootRight,     0.0145f,0.024f, -35f,  45f, 15f, 10f, 3f, 0f),
            };

            organs = new[]
            {
                //     organ                          region                 bone                    toward                 t0    t1    start offset                 end offset                  radius
                Organ(OrganType.Brain,              BodyRegion.Head,       HumanBodyBones.Head,  HumanBodyBones.Head,  0f,   0f,   new Vector3(0f, 0.062f, 0.012f), new Vector3(0f, 0.062f, 0.012f), 0.043f),
                Organ(OrganType.SpineCervical,      BodyRegion.Neck,       HumanBodyBones.Neck,  HumanBodyBones.Head,  0f,   1f,   new Vector3(0f, 0f, -0.012f),    new Vector3(0f, 0f, -0.012f),    0.011f),
                Organ(OrganType.Heart,              BodyRegion.UpperTorso, HumanBodyBones.Chest, HumanBodyBones.Neck,  0.5f, 0.5f, new Vector3(-0.012f, 0f, 0.02f), new Vector3(-0.012f, 0f, 0.02f), 0.030f),
                Organ(OrganType.LungLeft,           BodyRegion.UpperTorso, HumanBodyBones.Chest, HumanBodyBones.Neck,  0.3f, 0.75f, new Vector3(-0.05f, 0f, 0f),    new Vector3(-0.045f, 0f, 0f),    0.032f),
                Organ(OrganType.LungRight,          BodyRegion.UpperTorso, HumanBodyBones.Chest, HumanBodyBones.Neck,  0.3f, 0.75f, new Vector3(0.05f, 0f, 0f),     new Vector3(0.045f, 0f, 0f),     0.032f),
                Organ(OrganType.SpineThoracolumbar, BodyRegion.UpperTorso, HumanBodyBones.Chest, HumanBodyBones.Neck,  0f,   1f,   new Vector3(0f, 0f, -0.045f),    new Vector3(0f, 0f, -0.04f),     0.013f),
                Organ(OrganType.SpineThoracolumbar, BodyRegion.LowerTorso, HumanBodyBones.Spine, HumanBodyBones.Chest, 0f,   1f,   new Vector3(0f, 0f, -0.04f),     new Vector3(0f, 0f, -0.045f),    0.013f),
                Organ(OrganType.Liver,              BodyRegion.LowerTorso, HumanBodyBones.Spine, HumanBodyBones.Chest, 0.7f, 0.7f, new Vector3(0.04f, 0f, 0.015f),  new Vector3(0.04f, 0f, 0.015f),  0.038f),
            };
        }

        static Segment Seg(string boneName, HumanBodyBones bone, BodyRegion region, float mass, float radius,
            float lowTwist, float highTwist, float swing1, float swing2, float damper, float referenceLength) =>
            new Segment
            {
                boneName = boneName, bone = bone, region = region, massFraction = mass, radius = radius,
                lowTwist = lowTwist, highTwist = highTwist, swing1 = swing1, swing2 = swing2,
                limitDamper = damper, referenceLength = referenceLength,
            };

        static OrganPlacement Organ(OrganType organ, BodyRegion region, HumanBodyBones bone, HumanBodyBones toward,
            float t0, float t1, Vector3 start, Vector3 end, float radius) =>
            new OrganPlacement
            {
                organ = organ, region = region, bone = bone, toward = toward,
                startT = t0, endT = t1, startOffset = start, endOffset = end, radius = radius,
            };
    }
}
