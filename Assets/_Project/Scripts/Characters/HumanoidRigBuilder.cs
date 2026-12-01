using System;
using System.Collections.Generic;
using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Fits a full ragdoll, the 17 damage zones and the organ volumes to any Humanoid model, sized from the
    /// model's own proportions. Run it with the character in its bind pose (T or A pose), facing its root's +Z.
    /// Thin, obese or tall bodies all work: every size derives from bone positions and the measured height.
    /// </summary>
    public static class HumanoidRigBuilder
    {
        struct Frame
        {
            public Vector3 Up, Right, Forward;
            public float Height;
        }

        public static CharacterRig Build(GameObject root, float totalMass = 75f)
        {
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
            if (hips == null || spine == null || head == null || armL == null || legL == null || footL == null)
                throw new InvalidOperationException($"{root.name}: the Humanoid avatar is missing required bones.");

            // Without a chest bone the single spine bone carries the whole upper torso.
            Transform upperTorso = chest != null && chest != spine ? chest : spine;
            Transform lowerTorso = upperTorso != spine ? spine : null;

            var f = new Frame { Up = root.transform.up, Right = root.transform.right, Forward = root.transform.forward };
            if (Vector3.Dot(f.Right, armR.position - armL.position) < 0f) { f.Right = -f.Right; f.Forward = -f.Forward; }
            float feetY = Mathf.Min(Vector3.Dot(footL.position, f.Up), Vector3.Dot(footR.position, f.Up));
            // The head joint sits at roughly 88% of standing height; the ankle a few centimetres above the sole.
            f.Height = Mathf.Max(0.5f, (Vector3.Dot(head.position, f.Up) - feetY) / 0.84f);
            float h = f.Height;

            Strip(root);

            var bones = new Transform[DamageEnumUtil.RegionCount];
            var bodies = new List<Rigidbody>(DamageEnumUtil.RegionCount);
            var health = root.GetComponent<CharacterHealth>();

            Rigidbody Body(Transform bone, BodyRegion region, float massFraction)
            {
                bones[(int)region] = bone;
                bone.gameObject.layer = GameLayers.Hitbox;
                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = totalMass * massFraction;
                body.drag = 0.05f;
                body.angularDrag = 0.8f;
                body.isKinematic = true;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.maxAngularVelocity = 25f;
                bone.gameObject.AddComponent<HitZone>().Setup(region, health);
                bodies.Add(body);
                return body;
            }

            Vector3 neckBase = neck != null ? neck.position : head.position;
            Vector3 shoulderMid = (armL.position + armR.position) * 0.5f;
            float shoulderWidth = Vector3.Distance(armL.position, armR.position);
            float hipWidth = Vector3.Distance(legL.position, legR.position);

            // ---- torso
            var hipsBody = Body(hips, BodyRegion.Pelvis, lowerTorso != null ? 0.14f : 0.2f);
            Vector3 pelvisCentre = (legL.position + legR.position) * 0.5f + f.Up * (0.02f * h);
            Capsule(hips, pelvisCentre - f.Right * (hipWidth * 0.5f), pelvisCentre + f.Right * (hipWidth * 0.5f), 0.078f * h);

            Rigidbody lowerBody = hipsBody;
            if (lowerTorso != null)
            {
                lowerBody = Body(lowerTorso, BodyRegion.LowerTorso, 0.14f);
                Vector3 c = (lowerTorso.position + upperTorso.position) * 0.5f;
                Capsule(lowerTorso, c - f.Right * (hipWidth * 0.55f), c + f.Right * (hipWidth * 0.55f), 0.074f * h);
                Joint(lowerTorso, hipsBody, f.Right, f.Forward, -25f, 25f, 15f, 12f);
            }

            var chestBody = Body(upperTorso, BodyRegion.UpperTorso, lowerTorso != null ? 0.19f : 0.27f);
            Vector3 chestCentre = Vector3.Lerp(upperTorso.position, shoulderMid, 0.6f);
            Capsule(upperTorso, chestCentre - f.Right * (shoulderWidth * 0.36f), chestCentre + f.Right * (shoulderWidth * 0.36f), 0.083f * h);
            Joint(upperTorso, lowerBody, f.Right, f.Forward, -25f, 25f, 15f, 12f);

            // ---- neck and head
            Rigidbody headParent = chestBody;
            if (neck != null)
            {
                headParent = Body(neck, BodyRegion.Neck, 0.02f);
                Capsule(neck, neck.position, head.position, 0.03f * h);
                Joint(neck, chestBody, f.Right, f.Forward, -25f, 20f, 18f, 15f);
            }
            Body(head, BodyRegion.Head, 0.07f);
            Vector3 headCentre = head.position + f.Up * (0.062f * h) + f.Forward * (0.012f * h);
            Sphere(head, headCentre, 0.058f * h);
            Joint(head, headParent, f.Right, f.Forward, -35f, 25f, 25f, 25f);

            // ---- arms: the right side mirrors the twist axis so "forward" is the same sign on both
            BuildArm(BodyRegion.UpperArmLeft, armL, foreL, handL, B(HumanBodyBones.LeftMiddleProximal), chestBody, f, f.Up, Body);
            BuildArm(BodyRegion.UpperArmRight, armR, foreR, handR, B(HumanBodyBones.RightMiddleProximal), chestBody, f, -f.Up, Body);

            // ---- legs
            BuildLeg(BodyRegion.ThighLeft, legL, calfL, footL, B(HumanBodyBones.LeftToes), hipsBody, f, Body);
            BuildLeg(BodyRegion.ThighRight, legR, calfR, footR, B(HumanBodyBones.RightToes), hipsBody, f, Body);

            // ---- organs (pure math volumes, no physics cost)
            Vector3 back = -f.Forward;
            Organ(head, OrganType.Brain, BodyRegion.Head, headCentre, headCentre, 0.043f * h);
            Transform neckBone = neck != null ? neck : head;
            BodyRegion neckRegion = neck != null ? BodyRegion.Neck : BodyRegion.Head;
            Organ(neckBone, OrganType.SpineCervical, neckRegion, neckBase + back * (0.012f * h), head.position + back * (0.012f * h), 0.011f * h);

            Vector3 chestLow = upperTorso.position, chestHigh = neckBase;
            Vector3 heart = Vector3.Lerp(chestLow, chestHigh, 0.5f) - f.Right * (0.012f * h) + f.Forward * (0.02f * h);
            Organ(upperTorso, OrganType.Heart, BodyRegion.UpperTorso, heart, heart, 0.03f * h);
            Organ(upperTorso, OrganType.LungLeft, BodyRegion.UpperTorso,
                Vector3.Lerp(chestLow, chestHigh, 0.3f) - f.Right * (0.05f * h), Vector3.Lerp(chestLow, chestHigh, 0.75f) - f.Right * (0.045f * h), 0.032f * h);
            Organ(upperTorso, OrganType.LungRight, BodyRegion.UpperTorso,
                Vector3.Lerp(chestLow, chestHigh, 0.3f) + f.Right * (0.05f * h), Vector3.Lerp(chestLow, chestHigh, 0.75f) + f.Right * (0.045f * h), 0.032f * h);
            Organ(upperTorso, OrganType.SpineThoracolumbar, BodyRegion.UpperTorso, chestLow + back * (0.045f * h), chestHigh + back * (0.04f * h), 0.013f * h);

            Transform bellyBone = lowerTorso != null ? lowerTorso : hips;
            BodyRegion bellyRegion = lowerTorso != null ? BodyRegion.LowerTorso : BodyRegion.Pelvis;
            Vector3 bellyLow = lowerTorso != null ? lowerTorso.position : hips.position;
            Organ(bellyBone, OrganType.SpineThoracolumbar, bellyRegion, bellyLow + back * (0.04f * h), chestLow + back * (0.045f * h), 0.013f * h);
            Vector3 liver = Vector3.Lerp(bellyLow, chestLow, 0.7f) + f.Right * (0.04f * h) + f.Forward * (0.015f * h);
            Organ(bellyBone, OrganType.Liver, bellyRegion, liver, liver, 0.038f * h);

            var rig = root.GetComponent<CharacterRig>();
            if (rig == null) rig = root.AddComponent<CharacterRig>();
            rig.Configure(animator, bones, bodies.ToArray(), h);
            if (health != null) health.RebuildRigCache();
            return rig;
        }

        static void BuildArm(BodyRegion upperRegion, Transform upper, Transform lower, Transform hand, Transform finger,
            Rigidbody chest, Frame f, Vector3 twistAxis, Func<Transform, BodyRegion, float, Rigidbody> body)
        {
            float h = f.Height;
            if (upper == null || lower == null || hand == null) return;
            // Hinge axis from the arm's own direction, so T-pose and A-pose models both fold the elbow forward.
            Vector3 hinge = Vector3.Cross((hand.position - upper.position).normalized, f.Forward);
            twistAxis = hinge.sqrMagnitude > 0.01f ? hinge.normalized : twistAxis;
            var upperBody = body(upper, upperRegion, 0.03f);
            Capsule(upper, upper.position, lower.position, 0.028f * h);
            // Twist about the vertical: far forward across the chest, a little behind. Swing: raise and lower.
            Joint(upper, chest, twistAxis, f.Forward, -100f, 30f, 75f, 35f);

            var lowerBody = body(lower, upperRegion + 1, 0.017f);
            Capsule(lower, lower.position, hand.position, 0.023f * h);
            // Elbow: a hinge that only folds forward.
            Joint(lower, upperBody, twistAxis, f.Forward, -145f, 0f, 4f, 4f);

            body(hand, upperRegion + 2, 0.007f);
            Vector3 along = (hand.position - lower.position).normalized;
            Vector3 tip = finger != null ? Vector3.Lerp(hand.position, finger.position, 1.6f) : hand.position + along * (0.09f * h);
            Capsule(hand, hand.position, tip, 0.021f * h);
            Joint(hand, lowerBody, twistAxis, f.Forward, -45f, 45f, 35f, 25f);
        }

        static void BuildLeg(BodyRegion thighRegion, Transform thigh, Transform calf, Transform foot, Transform toes,
            Rigidbody hips, Frame f, Func<Transform, BodyRegion, float, Rigidbody> body)
        {
            float h = f.Height;
            if (thigh == null || calf == null || foot == null) return;
            var thighBody = body(thigh, thighRegion, 0.1f);
            Capsule(thigh, thigh.position, calf.position, 0.047f * h);
            // Hip: joint angle is measured parent-relative-to-child, so flexing the thigh forward is positive.
            Joint(thigh, hips, f.Right, f.Forward, -25f, 105f, 35f, 20f);

            var calfBody = body(calf, thighRegion + 1, 0.047f);
            Capsule(calf, calf.position, foot.position, 0.034f * h);
            // Knee: folds backward only.
            Joint(calf, thighBody, f.Right, f.Forward, -140f, 0f, 4f, 4f);

            body(foot, thighRegion + 2, 0.015f);
            Vector3 sole = foot.position - f.Up * (0.02f * h);
            Vector3 toe = toes != null ? toes.position + f.Forward * (0.03f * h) : sole + f.Forward * (0.11f * h);
            Capsule(foot, sole - f.Forward * (0.02f * h), toe, 0.024f * h);
            Joint(foot, calfBody, f.Right, f.Forward, -35f, 45f, 15f, 10f);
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

        static void Joint(Transform bone, Rigidbody parent, Vector3 worldTwistAxis, Vector3 worldSwingAxis,
            float lowTwist, float highTwist, float swing1, float swing2)
        {
            var joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parent;
            joint.anchor = Vector3.zero;
            joint.axis = bone.InverseTransformDirection(worldTwistAxis);
            joint.swingAxis = bone.InverseTransformDirection(worldSwingAxis);
            joint.lowTwistLimit = new SoftJointLimit { limit = lowTwist, contactDistance = 5f };
            joint.highTwistLimit = new SoftJointLimit { limit = highTwist, contactDistance = 5f };
            joint.swing1Limit = new SoftJointLimit { limit = swing1, contactDistance = 5f };
            joint.swing2Limit = new SoftJointLimit { limit = swing2, contactDistance = 5f };
            // Light damping at the limits reads as soft tissue instead of a hard mechanical stop.
            joint.twistLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = 4f };
            joint.swingLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = 4f };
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
            foreach (var joint in root.GetComponentsInChildren<Joint>(true)) Kill(joint);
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
