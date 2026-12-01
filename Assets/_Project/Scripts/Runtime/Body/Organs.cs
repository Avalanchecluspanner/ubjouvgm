using System;
using UnityEngine;

namespace Carl.Body
{
    public enum Organ
    {
        Brain, BrainStem, SpinalCordCervical, CarotidL, CarotidR, Trachea,
        Heart, LungL, LungR, ThoracicAorta, SpinalCordThoracic,
        Liver, Stomach, Spleen, KidneyL, KidneyR, AbdominalAorta, SpinalCordLumbar,
        Intestines, Bladder,
        FemoralL, FemoralR, BrachialL, BrachialR,
    }

    [Flags]
    public enum OrganEffect
    {
        None = 0,
        /// <summary>Immediate death (brain, brain stem).</summary>
        InstantDeath = 1 << 0,
        /// <summary>Immediate loss of consciousness and collapse into ragdoll; death follows from blood loss.</summary>
        Collapse = 1 << 1,
        /// <summary>Pulsing arterial spray from the wound; does not clot.</summary>
        Arterial = 1 << 2,
        /// <summary>Breathing impaired: stamina and aim stability drop; both lungs or the trachea destroyed suffocates.</summary>
        Breathing = 1 << 3,
        /// <summary>Spinal injury below the neck: legs paralysed, the character can only crawl.</summary>
        ParalyzeLegs = 1 << 4,
        /// <summary>Cervical spinal injury: full paralysis, respiratory arrest after a few seconds.</summary>
        ParalyzeAll = 1 << 5,
        /// <summary>Blood from the mouth (airway/lung/stomach injury).</summary>
        CoughBlood = 1 << 6,
    }

    public enum OrganGeometry : byte { Ellipsoid, Vessel }

    /// <summary>
    /// Placement and effect of one organ. Coordinates are expressed relative to the fitted shape of <see cref="Part"/>:
    /// torso boxes use normalized box coordinates (-1..1 per axis; +X right, +Y up, +Z front); the head sphere uses
    /// normalized sphere coordinates; neck and limb capsules use X = lateral (neck) or medial (limbs) offset in metres,
    /// Z = anterior offset in metres, and Y0..Y1 as fractions along the segment. Sizes are metres at the reference stature.
    /// </summary>
    public readonly struct OrganDef
    {
        public readonly Organ Organ;
        public readonly BodyPart Part;
        public readonly OrganGeometry Geometry;
        public readonly Vector3 Center;
        public readonly Vector3 Radii;
        public readonly float Y0, Y1;
        public readonly OrganEffect Effects;
        public readonly float Health;
        /// <summary>Internal bleeding (ml/s) when fully destroyed; scaled by damage severity.</summary>
        public readonly float InternalBleed;
        /// <summary>Extra external bleeding (ml/s) added to the wound, e.g. arterial.</summary>
        public readonly float ExternalBleed;
        public readonly float Pain;
        public readonly string DisplayName;

        public OrganDef(Organ organ, BodyPart part, OrganGeometry geometry, Vector3 center, Vector3 radii, float y0, float y1,
            OrganEffect effects, float health, float internalBleed, float externalBleed, float pain, string displayName)
        {
            Organ = organ; Part = part; Geometry = geometry; Center = center; Radii = radii; Y0 = y0; Y1 = y1;
            Effects = effects; Health = health; InternalBleed = internalBleed; ExternalBleed = externalBleed; Pain = pain;
            DisplayName = displayName;
        }
    }

    /// <summary>
    /// C.A.R.L. organ layout. Project C.A.R.L. does not publish organ coordinates; positions are placed from standard adult
    /// anatomy (Gray's Anatomy surface landmarks) relative to the fitted torso, head, neck and limb volumes, so they follow
    /// each model's actual proportions. All values are approximations.
    /// </summary>
    public static class Organs
    {
        public const int Count = 24;

        static OrganDef E(Organ o, BodyPart p, float cx, float cy, float cz, float rx, float ry, float rz, OrganEffect fx,
            float hp, float internalBleed, float externalBleed, float pain, string name) =>
            new OrganDef(o, p, OrganGeometry.Ellipsoid, new Vector3(cx, cy, cz), new Vector3(rx, ry, rz), 0f, 0f, fx, hp, internalBleed, externalBleed, pain, name);

        static OrganDef V(Organ o, BodyPart p, float x, float z, float y0, float y1, float radius, OrganEffect fx,
            float hp, float internalBleed, float externalBleed, float pain, string name) =>
            new OrganDef(o, p, OrganGeometry.Vessel, new Vector3(x, 0f, z), new Vector3(radius, radius, radius), y0, y1, fx, hp, internalBleed, externalBleed, pain, name);

        static readonly OrganDef[] all =
        {
            // Head (normalized head-sphere coordinates).
            E(Organ.Brain, BodyPart.Head, 0f, 0.20f, 0.05f, 0.065f, 0.055f, 0.078f, OrganEffect.InstantDeath, 1f, 0f, 6f, 1f, "Brain"),
            E(Organ.BrainStem, BodyPart.Head, 0f, -0.35f, -0.20f, 0.016f, 0.030f, 0.016f, OrganEffect.InstantDeath, 1f, 0f, 4f, 1f, "Brain stem"),
            // Neck capsule (X lateral, Z anterior, metres).
            V(Organ.SpinalCordCervical, BodyPart.Neck, 0f, -0.022f, 0f, 1f, 0.010f, OrganEffect.ParalyzeAll, 1f, 0f, 2f, 1f, "Cervical spine"),
            V(Organ.CarotidL, BodyPart.Neck, -0.024f, 0.018f, 0.05f, 0.95f, 0.008f, OrganEffect.Arterial, 1f, 0f, 95f, 0.6f, "Left carotid artery"),
            V(Organ.CarotidR, BodyPart.Neck, 0.024f, 0.018f, 0.05f, 0.95f, 0.008f, OrganEffect.Arterial, 1f, 0f, 95f, 0.6f, "Right carotid artery"),
            V(Organ.Trachea, BodyPart.Neck, 0f, 0.032f, 0f, 1f, 0.011f, OrganEffect.Breathing | OrganEffect.CoughBlood, 30f, 4f, 3f, 0.6f, "Trachea"),
            // Chest box.
            E(Organ.Heart, BodyPart.Chest, -0.15f, -0.25f, 0.30f, 0.055f, 0.065f, 0.050f, OrganEffect.Collapse, 1f, 160f, 8f, 1f, "Heart"),
            E(Organ.LungL, BodyPart.Chest, -0.45f, 0.05f, 0.05f, 0.060f, 0.110f, 0.075f, OrganEffect.Breathing | OrganEffect.CoughBlood, 60f, 18f, 0f, 0.7f, "Left lung"),
            E(Organ.LungR, BodyPart.Chest, 0.45f, 0.05f, 0.05f, 0.065f, 0.110f, 0.075f, OrganEffect.Breathing | OrganEffect.CoughBlood, 60f, 18f, 0f, 0.7f, "Right lung"),
            V(Organ.ThoracicAorta, BodyPart.Chest, -0.10f, -0.45f, -1f, 0.35f, 0.014f, OrganEffect.Collapse, 1f, 220f, 10f, 1f, "Thoracic aorta"),
            V(Organ.SpinalCordThoracic, BodyPart.Chest, 0f, -0.85f, -1f, 1f, 0.010f, OrganEffect.ParalyzeLegs, 1f, 0f, 2f, 0.9f, "Thoracic spine"),
            // Abdomen box.
            E(Organ.Liver, BodyPart.Abdomen, 0.40f, 0.50f, 0.20f, 0.095f, 0.065f, 0.075f, OrganEffect.None, 50f, 40f, 4f, 0.8f, "Liver"),
            E(Organ.Stomach, BodyPart.Abdomen, -0.35f, 0.45f, 0.40f, 0.065f, 0.055f, 0.050f, OrganEffect.CoughBlood, 40f, 10f, 2f, 0.7f, "Stomach"),
            E(Organ.Spleen, BodyPart.Abdomen, -0.70f, 0.45f, -0.25f, 0.035f, 0.055f, 0.035f, OrganEffect.None, 30f, 30f, 2f, 0.6f, "Spleen"),
            E(Organ.KidneyL, BodyPart.Abdomen, -0.42f, -0.05f, -0.55f, 0.030f, 0.055f, 0.030f, OrganEffect.None, 30f, 20f, 2f, 0.9f, "Left kidney"),
            E(Organ.KidneyR, BodyPart.Abdomen, 0.42f, -0.20f, -0.55f, 0.030f, 0.055f, 0.030f, OrganEffect.None, 30f, 20f, 2f, 0.9f, "Right kidney"),
            V(Organ.AbdominalAorta, BodyPart.Abdomen, -0.08f, -0.40f, -1f, 1f, 0.012f, OrganEffect.Collapse, 1f, 200f, 10f, 1f, "Abdominal aorta"),
            V(Organ.SpinalCordLumbar, BodyPart.Abdomen, 0f, -0.85f, -1f, 1f, 0.010f, OrganEffect.ParalyzeLegs, 1f, 0f, 2f, 0.9f, "Lumbar spine"),
            // Pelvis box.
            E(Organ.Intestines, BodyPart.Pelvis, 0f, 0.30f, 0.35f, 0.120f, 0.080f, 0.070f, OrganEffect.None, 60f, 8f, 3f, 0.7f, "Intestines"),
            E(Organ.Bladder, BodyPart.Pelvis, 0f, -0.45f, 0.50f, 0.040f, 0.035f, 0.035f, OrganEffect.None, 25f, 4f, 2f, 0.6f, "Bladder"),
            // Limb capsules (X medial, Z anterior, metres; Y0..Y1 along the segment).
            V(Organ.FemoralL, BodyPart.Thigh_L, 0.025f, 0.020f, 0.02f, 0.65f, 0.008f, OrganEffect.Arterial, 1f, 0f, 75f, 0.6f, "Left femoral artery"),
            V(Organ.FemoralR, BodyPart.Thigh_R, 0.025f, 0.020f, 0.02f, 0.65f, 0.008f, OrganEffect.Arterial, 1f, 0f, 75f, 0.6f, "Right femoral artery"),
            V(Organ.BrachialL, BodyPart.UpperArm_L, 0.020f, 0.008f, 0.10f, 0.95f, 0.006f, OrganEffect.Arterial, 1f, 0f, 35f, 0.5f, "Left brachial artery"),
            V(Organ.BrachialR, BodyPart.UpperArm_R, 0.020f, 0.008f, 0.10f, 0.95f, 0.006f, OrganEffect.Arterial, 1f, 0f, 35f, 0.5f, "Right brachial artery"),
        };

        public static OrganDef Get(Organ organ) => all[(int)organ];

        public static bool IsSpinalCord(Organ o) => o == Organ.SpinalCordCervical || o == Organ.SpinalCordThoracic || o == Organ.SpinalCordLumbar;
    }
}
