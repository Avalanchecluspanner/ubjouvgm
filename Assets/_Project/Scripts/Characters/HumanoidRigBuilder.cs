using System;
using System.Collections.Generic;
using System.Text;
using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Fits a full ragdoll, the 17 damage zones and the organ volumes to any Humanoid model, driven by a
    /// <see cref="BodyRigDefinition"/> (mass distribution, collider radii, joint limits, organ placement).
    /// Collider geometry follows the model's own bones, so the ragdoll always sits inside the mesh; the build report
    /// compares the model's segment lengths with the reference proportions. Run it in the bind pose (T or A pose),
    /// with the character facing its root's +Z.
    /// </summary>
    public static class HumanoidRigBuilder
    {
        struct Frame
        {
            public Vector3 Up, Right, Forward;
            public float Height;
        }

        public static CharacterRig Build(GameObject root, BodyRigDefinition definition, float totalMass) =>
            Build(root, definition, totalMass, out _);

        public static CharacterRig Build(GameObject root, BodyRigDefinition definition, float totalMass, out string report)
        {
            if (definition == null) throw new ArgumentNullException(nameof(definition));
            var animator = root.GetComponentInChildren<Animator>();
            if (animator == null || animator.avatar == null || !animator.isHuman)
                throw new InvalidOperationException($"{root.name}: needs an Animator with a Humanoid avatar (model Rig > Animation Type > Humanoid).");

            Transform B(HumanBodyBones bone) => animator.GetBoneTransform(bone);

            Transform hips = B(HumanBodyBones.Hips), spine = B(HumanBodyBones.Spine), head = B(HumanBodyBones.Head);
            Transform chest = B(HumanBodyBones.UpperChest) ?? B(HumanBodyBones.Chest);
            Transform neck = B(HumanBodyBones.Neck);
            Transform armL = B(HumanBodyBones.LeftUpperArm), foreL = B(HumanBodyBones.LeftLowerArm), handL = B(HumanBodyBones.LeftHand);
            Transform armR = B(HumanBodyBones.RightUpperArm), foreR = B(HumanBodyBones.RightLowerArm), handR = B(HumanBodyBones.RightHand);
            Transform legL = B(HumanBodyBones.LeftUpperLeg), calfL = B(HumanBodyBones.LeftLowerLeg), footL = B(HumanBodyBones.LeftFoot);
            Transform legR = B(HumanBodyBones.RightUpperLeg), calfR = B(HumanBodyBones.RightLowerLeg), footR = B(HumanBodyBones.RightFoot);
            if (hips == null || spine == null || head == null || armL == null || armR == null || legL == null || legR == null || footL == null || footR == null)
                throw new InvalidOperationException($"{root.name}: the Humanoid avatar is missing required bones.");

            // The upper torso body sits on the highest spine bone (Spine_03 when present); without a separate chest
            // bone the single spine bone carries the whole upper torso.
            Transform upperTorso = chest != null && chest != spine ? chest : spine;
            Transform lowerTorso = upperTorso != spine ? spine : null;

            var f = new Frame { Up = root.transform.up, Right = root.transform.right, Forward = root.transform.forward };
            if (Vector3.Dot(f.Right, armR.position - armL.position) < 0f) { f.Right = -f.Right; f.Forward = -f.Forward; }
            float feetY = Mathf.Min(Vector3.Dot(footL.position, f.Up), Vector3.Dot(footR.position, f.Up));
            // The head joint sits at roughly 84 % of standing height above the ankles' level.
            f.Height = Mathf.Max(0.5f, (Vector3.Dot(head.position, f.Up) - feetY) / 0.84f);
            float h = f.Height;

            Strip(root);

            var bones = new Transform[DamageEnumUtil.RegionCount];
            var bodies = new List<Rigidbody>(DamageEnumUtil.RegionCount);
            var health = root.GetComponent<CharacterHealth>();
            var massLines = new StringBuilder();
            float assigned = 0f;

            Rigidbody Body(Transform bone, BodyRegion region, float massFraction)
            {
                bones[(int)region] = bone;
                bone.gameObject.layer = GameLayers.Hitbox;
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = totalMass * massFraction;
                body.SetDamping(0.05f, 0.8f);
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.maxAngularVelocity = 25f;
                bone.gameObject.AddComponent<HitZone>().Setup(region, health);
                bodies.Add(body);
                assigned += body.mass;
                massLines.Append($"  {bone.name,-12} {region,-14} {massFraction * 100f,5:0.0}%  {body.mass,5:0.0} kg\n");
                return body;
            }

            var sPelvis = definition.GetSegment(HumanBodyBones.Hips);
            var sSpine = definition.GetSegment(HumanBodyBones.Spine);
            var sChest = definition.GetSegment(HumanBodyBones.Chest);
            var sNeck = definition.GetSegment(HumanBodyBones.Neck);
            var sHead = definition.GetSegment(HumanBodyBones.Head);

            Vector3 neckBase = neck != null ? neck.position : head.position;
            Vector3 shoulderMid = (armL.position + armR.position) * 0.5f;
            float shoulderWidth = Vector3.Distance(armL.position, armR.position);
            float hipWidth = Vector3.Distance(legL.position, legR.position);

            // ---- torso
            var hipsBody = Body(hips, BodyRegion.Pelvis, sPelvis.massFraction + (lowerTorso == null ? sSpine.massFraction : 0f));
            Vector3 pelvisCentre = (legL.position + legR.position) * 0.5f + f.Up * (0.02f * h);
            Capsule(hips, pelvisCentre - f.Right * (hipWidth * 0.5f), pelvisCentre + f.Right * (hipWidth * 0.5f), sPelvis.radius * h);

            Rigidbody lowerBody = hipsBody;
            if (lowerTorso != null)
            {
                lowerBody = Body(lowerTorso, BodyRegion.LowerTorso, sSpine.massFraction);
                Vector3 c = (lowerTorso.position + upperTorso.position) * 0.5f;
                Capsule(lowerTorso, c - f.Right * (hipWidth * 0.55f), c + f.Right * (hipWidth * 0.55f), sSpine.radius * h);
                Joint(lowerTorso, hipsBody, f.Right, f.Forward, sSpine);
            }

            var chestBody = Body(upperTorso, BodyRegion.UpperTorso, sChest.massFraction);
            Vector3 chestCentre = Vector3.Lerp(upperTorso.position, shoulderMid, 0.6f);
            Capsule(upperTorso, chestCentre - f.Right * (shoulderWidth * 0.36f), chestCentre + f.Right * (shoulderWidth * 0.36f), sChest.radius * h);
            Joint(upperTorso, lowerBody, f.Right, f.Forward, sChest);

            // ---- neck and head
            Rigidbody headParent = chestBody;
            if (neck != null)
            {
                headParent = Body(neck, BodyRegion.Neck, sNeck.massFraction);
                Capsule(neck, neck.position, head.position, sNeck.radius * h);
                Joint(neck, chestBody, f.Right, f.Forward, sNeck);
            }
            Body(head, BodyRegion.Head, sHead.massFraction + (neck == null ? sNeck.massFraction : 0f));
            Vector3 headCentre = head.position + f.Up * (0.062f * h) + f.Forward * (0.012f * h);
            Sphere(head, headCentre, sHead.radius * h);
            Joint(head, headParent, f.Right, f.Forward, sHead);

            // ---- limbs
            BuildArm(BodyRegion.UpperArmLeft, armL, foreL, handL, B(HumanBodyBones.LeftMiddleProximal), chestBody, f, f.Up, definition,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand, Body);
            BuildArm(BodyRegion.UpperArmRight, armR, foreR, handR, B(HumanBodyBones.RightMiddleProximal), chestBody, f, -f.Up, definition,
                HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand, Body);
            BuildLeg(BodyRegion.ThighLeft, legL, calfL, footL, B(HumanBodyBones.LeftToes), hipsBody, f, definition,
                HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot, Body);
            BuildLeg(BodyRegion.ThighRight, legR, calfR, footR, B(HumanBodyBones.RightToes), hipsBody, f, definition,
                HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot, Body);

            // ---- organs
            Transform Resolve(HumanBodyBones bone)
            {
                switch (bone)
                {
                    case HumanBodyBones.Chest:
                    case HumanBodyBones.UpperChest: return upperTorso;
                    case HumanBodyBones.Spine: return lowerTorso != null ? lowerTorso : hips;
                    case HumanBodyBones.Neck: return neck != null ? neck : head;
                    default: return B(bone);
                }
            }
            BodyRegion ResolveRegion(BodyRegion region)
            {
                if (region == BodyRegion.LowerTorso && lowerTorso == null) return BodyRegion.Pelvis;
                if (region == BodyRegion.Neck && neck == null) return BodyRegion.Head;
                return region;
            }
            Vector3 Offset(Vector3 o) => (f.Right * o.x + f.Up * o.y + f.Forward * o.z) * h;

            foreach (var p in definition.Organs)
            {
                Transform bone = Resolve(p.bone), toward = Resolve(p.toward);
                if (bone == null) continue;
                Vector3 towardPosition = toward == neck && toward != null ? neckBase : toward != null ? toward.position : bone.position;
                Vector3 start = Vector3.Lerp(bone.position, towardPosition, p.startT) + Offset(p.startOffset);
                Vector3 end = Vector3.Lerp(bone.position, towardPosition, p.endT) + Offset(p.endOffset);
                Organ(bone, p.organ, ResolveRegion(p.region), start, end, p.radius * h);
            }

            var rig = root.GetComponent<CharacterRig>();
            if (rig == null) rig = root.AddComponent<CharacterRig>();
            rig.Configure(animator, bones, bodies.ToArray(), h);
            if (health != null) health.RebuildRigCache();

            report = $"{root.name}: height {h:0.00} m, mass {assigned:0.0} kg in {bodies.Count} bodies " +
                     $"(definition total {definition.TotalMassFraction * 100f:0.0}%)\n{massLines}{ProportionReport(animator, definition, h)}";
            return rig;
        }

        static string ProportionReport(Animator animator, BodyRigDefinition definition, float height)
        {
            var sb = new StringBuilder("  Segment lengths vs Drillis & Contini (fraction of height):\n");
            void Line(HumanBodyBones from, HumanBodyBones to)
            {
                var seg = definition.GetSegment(from);
                Transform a = animator.GetBoneTransform(from), b = animator.GetBoneTransform(to);
                if (seg.referenceLength <= 0f || a == null || b == null) return;
                float measured = Vector3.Distance(a.position, b.position) / height;
                sb.Append($"  {CanonicalSkeleton.NameOf(from),-12} model {measured:0.000}  reference {seg.referenceLength:0.000}  ({(measured / seg.referenceLength - 1f) * 100f:+0;-0}%)\n");
            }
            Line(HumanBodyBones.LeftUpperArm, HumanBodyBones.LeftLowerArm);
            Line(HumanBodyBones.LeftLowerArm, HumanBodyBones.LeftHand);
            Line(HumanBodyBones.RightUpperArm, HumanBodyBones.RightLowerArm);
            Line(HumanBodyBones.RightLowerArm, HumanBodyBones.RightHand);
            Line(HumanBodyBones.LeftUpperLeg, HumanBodyBones.LeftLowerLeg);
            Line(HumanBodyBones.LeftLowerLeg, HumanBodyBones.LeftFoot);
            Line(HumanBodyBones.RightUpperLeg, HumanBodyBones.RightLowerLeg);
            Line(HumanBodyBones.RightLowerLeg, HumanBodyBones.RightFoot);
            return sb.ToString();
        }

        static void BuildArm(BodyRegion upperRegion, Transform upper, Transform lower, Transform hand, Transform finger,
            Rigidbody chest, Frame f, Vector3 twistAxis, BodyRigDefinition definition,
            HumanBodyBones upperBone, HumanBodyBones lowerBone, HumanBodyBones handBone,
            Func<Transform, BodyRegion, float, Rigidbody> body)
        {
            float h = f.Height;
            if (upper == null || lower == null || hand == null) return;
            var sUpper = definition.GetSegment(upperBone);
            var sLower = definition.GetSegment(lowerBone);
            var sHand = definition.GetSegment(handBone);

            // Hinge axis from the arm's own direction, so T-pose and A-pose models both fold the elbow forward.
            Vector3 hinge = Vector3.Cross((hand.position - upper.position).normalized, f.Forward);
            twistAxis = hinge.sqrMagnitude > 0.01f ? hinge.normalized : twistAxis;

            var upperBody = body(upper, upperRegion, sUpper.massFraction);
            Capsule(upper, upper.position, lower.position, sUpper.radius * h);
            Joint(upper, chest, twistAxis, f.Forward, sUpper);

            var lowerBody = body(lower, upperRegion + 1, sLower.massFraction);
            Capsule(lower, lower.position, hand.position, sLower.radius * h);
            Joint(lower, upperBody, twistAxis, f.Forward, sLower);

            body(hand, upperRegion + 2, sHand.massFraction);
            Vector3 along = (hand.position - lower.position).normalized;
            Vector3 tip = finger != null ? Vector3.Lerp(hand.position, finger.position, 1.6f) : hand.position + along * (0.09f * h);
            Capsule(hand, hand.position, tip, sHand.radius * h);
            Joint(hand, lowerBody, twistAxis, f.Forward, sHand);
        }

        static void BuildLeg(BodyRegion thighRegion, Transform thigh, Transform calf, Transform foot, Transform toes,
            Rigidbody hips, Frame f, BodyRigDefinition definition,
            HumanBodyBones thighBone, HumanBodyBones calfBone, HumanBodyBones footBone,
            Func<Transform, BodyRegion, float, Rigidbody> body)
        {
            float h = f.Height;
            if (thigh == null || calf == null || foot == null) return;
            var sThigh = definition.GetSegment(thighBone);
            var sCalf = definition.GetSegment(calfBone);
            var sFoot = definition.GetSegment(footBone);

            var thighBody = body(thigh, thighRegion, sThigh.massFraction);
            Capsule(thigh, thigh.position, calf.position, sThigh.radius * h);
            // Hip: joint angle is measured parent-relative-to-child, so flexing the thigh forward is positive.
            Joint(thigh, hips, f.Right, f.Forward, sThigh);

            var calfBody = body(calf, thighRegion + 1, sCalf.massFraction);
            Capsule(calf, calf.position, foot.position, sCalf.radius * h);
            // Knee: folds backward only.
            Joint(calf, thighBody, f.Right, f.Forward, sCalf);

            body(foot, thighRegion + 2, sFoot.massFraction);
            Vector3 sole = foot.position - f.Up * (0.02f * h);
            Vector3 toe = toes != null ? toes.position + f.Forward * (0.03f * h) : sole + f.Forward * (0.11f * h);
            Capsule(foot, sole - f.Forward * (0.02f * h), toe, sFoot.radius * h);
            Joint(foot, calfBody, f.Right, f.Forward, sFoot);
        }

        // ---------------------------------------------------------------- primitives

        static float Scale(Transform bone) => Mathf.Max(1e-4f, Mathf.Abs(bone.lossyScale.x));

        static void Capsule(Transform bone, Vector3 worldA, Vector3 worldB, float worldRadius)
        {
            Vector3 a = bone.InverseTransformPoint(worldA), b = bone.InverseTransformPoint(worldB);
            Vector3 d = b - a;
            Vector3 abs = new Vector3(Mathf.Abs(d.x), Mathf.Abs(d.y), Mathf.Abs(d.z));
            var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
            capsule.direction = abs.x >= abs.y && abs.x >= abs.z ? 0 : (abs.y >= abs.z ? 1 : 2);
            capsule.radius = worldRadius / Scale(bone);
            capsule.center = (a + b) * 0.5f;
            // Caps reach a little past each joint so neighbouring segments overlap and nothing slips between them.
            capsule.height = d.magnitude + capsule.radius * 1.2f;
        }

        static void Sphere(Transform bone, Vector3 worldCentre, float worldRadius)
        {
            var sphere = bone.gameObject.AddComponent<SphereCollider>();
            sphere.center = bone.InverseTransformPoint(worldCentre);
            sphere.radius = worldRadius / Scale(bone);
        }

        static void Joint(Transform bone, Rigidbody parent, Vector3 worldTwistAxis, Vector3 worldSwingAxis, BodyRigDefinition.Segment segment)
        {
            var joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            joint.axis = bone.InverseTransformDirection(worldTwistAxis);
            joint.swingAxis = bone.InverseTransformDirection(worldSwingAxis);
            joint.lowTwistLimit = new SoftJointLimit { limit = segment.lowTwist, contactDistance = 5f };
            joint.highTwistLimit = new SoftJointLimit { limit = segment.highTwist, contactDistance = 5f };
            joint.swing1Limit = new SoftJointLimit { limit = segment.swing1, contactDistance = 5f };
            joint.swing2Limit = new SoftJointLimit { limit = segment.swing2, contactDistance = 5f };
            joint.twistLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = segment.limitDamper };
            joint.swingLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = segment.limitDamper };
            joint.enableProjection = true;
            joint.projectionDistance = 0.03f;
            joint.projectionAngle = 25f;
            joint.enablePreprocessing = false;
            joint.enableCollision = false;
        }

        static void Organ(Transform bone, OrganType organ, BodyRegion region, Vector3 worldStart, Vector3 worldEnd, float worldRadius)
        {
            var go = new GameObject("Organ_" + organ);
            go.transform.SetParent(bone, false);
            go.layer = GameLayers.Hitbox;
            go.AddComponent<OrganVolume>().Setup(organ, region,
                bone.InverseTransformPoint(worldStart), bone.InverseTransformPoint(worldEnd), worldRadius / Scale(bone));
        }

        /// <summary>Removes a previous build so the tool can be re-run on the same character.</summary>
        static void Strip(GameObject root)
        {
            foreach (var joint in root.GetComponentsInChildren<UnityEngine.Joint>(true)) Kill(joint);
            foreach (var organ in root.GetComponentsInChildren<OrganVolume>(true)) Kill(organ.gameObject);
            foreach (var zone in root.GetComponentsInChildren<HitZone>(true))
            {
                var go = zone.gameObject;
                Kill(zone);
                foreach (var collider in go.GetComponents<Collider>()) Kill(collider);
                if (go.TryGetComponent<Rigidbody>(out var body)) Kill(body);
            }
        }

        static void Kill(UnityEngine.Object target)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(target);
            else UnityEngine.Object.DestroyImmediate(target);
        }
    }
}
