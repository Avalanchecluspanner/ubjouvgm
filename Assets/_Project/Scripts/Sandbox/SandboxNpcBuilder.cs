using System.Collections.Generic;
using Game.Damage;
using UnityEngine;

namespace Game.Sandbox
{
    /// <summary>
    /// Builds a 13-bone, ~75 kg capsule ragdoll with joints, hit zones and organ volumes.
    /// Stand-in for a real rigged character (system 5); works in edit mode and at runtime.
    /// Character faces +Z, left is -X; origin at the feet.
    /// </summary>
    public static class SandboxNpcBuilder
    {
        public struct Settings
        {
            public BodyDefinition Body;
            public DamageSettings Damage;
            public DeathReactionTable Reactions;
            public Material Skin;
            public ArmorDefinition[] Armor;
        }

        enum Axis { X = 0, Y = 1 }

        struct BoneSpec
        {
            public string Name;
            public int Parent;
            public BodyRegion Region;
            public Vector3 Center;      // character space
            public Vector3 Joint;       // character space, where it attaches to its parent
            public Axis Axis;
            public float Radius, Height, Mass;
            public float LowTwist, HighTwist, Swing1, Swing2;
        }

        // Twist axis is +X (flexion). Positive rotation tips +Y toward +Z (forward).
        static readonly BoneSpec[] Bones =
        {
            new BoneSpec { Name = "Pelvis",     Parent = -1, Region = BodyRegion.Pelvis,     Center = new Vector3(0f, 1.00f, 0f), Axis = Axis.X, Radius = 0.13f, Height = 0.34f, Mass = 12f },
            new BoneSpec { Name = "Abdomen",    Parent = 0,  Region = BodyRegion.LowerTorso, Center = new Vector3(0f, 1.15f, 0f), Joint = new Vector3(0f, 1.08f, 0f), Axis = Axis.X, Radius = 0.12f, Height = 0.30f, Mass = 10f, LowTwist = -15f, HighTwist = 35f, Swing1 = 15f, Swing2 = 15f },
            new BoneSpec { Name = "Chest",      Parent = 1,  Region = BodyRegion.UpperTorso, Center = new Vector3(0f, 1.38f, 0f), Joint = new Vector3(0f, 1.27f, 0f), Axis = Axis.X, Radius = 0.14f, Height = 0.38f, Mass = 15f, LowTwist = -15f, HighTwist = 30f, Swing1 = 15f, Swing2 = 15f },
            new BoneSpec { Name = "Neck",       Parent = 2,  Region = BodyRegion.Neck,       Center = new Vector3(0f, 1.57f, 0f), Joint = new Vector3(0f, 1.50f, 0f), Axis = Axis.Y, Radius = 0.05f, Height = 0.14f, Mass = 1.5f, LowTwist = -30f, HighTwist = 40f, Swing1 = 25f, Swing2 = 25f },
            new BoneSpec { Name = "Head",       Parent = 3,  Region = BodyRegion.Head,       Center = new Vector3(0f, 1.75f, 0f), Joint = new Vector3(0f, 1.64f, 0f), Axis = Axis.Y, Radius = 0.10f, Height = 0.24f, Mass = 5f,   LowTwist = -30f, HighTwist = 40f, Swing1 = 25f, Swing2 = 30f },
            new BoneSpec { Name = "UpperArm_L", Parent = 2,  Region = BodyRegion.UpperArmLeft,  Center = new Vector3(-0.26f, 1.32f, 0f), Joint = new Vector3(-0.26f, 1.47f, 0f), Axis = Axis.Y, Radius = 0.055f, Height = 0.30f, Mass = 2.5f, LowTwist = -70f, HighTwist = 100f, Swing1 = 80f, Swing2 = 30f },
            new BoneSpec { Name = "LowerArm_L", Parent = 5,  Region = BodyRegion.LowerArmLeft,  Center = new Vector3(-0.26f, 1.03f, 0f), Joint = new Vector3(-0.26f, 1.17f, 0f), Axis = Axis.Y, Radius = 0.045f, Height = 0.28f, Mass = 1.5f, LowTwist = -140f, HighTwist = 0f, Swing1 = 5f, Swing2 = 5f },
            new BoneSpec { Name = "UpperArm_R", Parent = 2,  Region = BodyRegion.UpperArmRight, Center = new Vector3(0.26f, 1.32f, 0f),  Joint = new Vector3(0.26f, 1.47f, 0f),  Axis = Axis.Y, Radius = 0.055f, Height = 0.30f, Mass = 2.5f, LowTwist = -70f, HighTwist = 100f, Swing1 = 80f, Swing2 = 30f },
            new BoneSpec { Name = "LowerArm_R", Parent = 7,  Region = BodyRegion.LowerArmRight, Center = new Vector3(0.26f, 1.03f, 0f),  Joint = new Vector3(0.26f, 1.17f, 0f),  Axis = Axis.Y, Radius = 0.045f, Height = 0.28f, Mass = 1.5f, LowTwist = -140f, HighTwist = 0f, Swing1 = 5f, Swing2 = 5f },
            new BoneSpec { Name = "Thigh_L",    Parent = 0,  Region = BodyRegion.ThighLeft,  Center = new Vector3(-0.1f, 0.725f, 0f), Joint = new Vector3(-0.1f, 0.95f, 0f), Axis = Axis.Y, Radius = 0.075f, Height = 0.45f, Mass = 8f, LowTwist = -100f, HighTwist = 25f, Swing1 = 30f, Swing2 = 15f },
            new BoneSpec { Name = "Calf_L",     Parent = 9,  Region = BodyRegion.CalfLeft,   Center = new Vector3(-0.1f, 0.26f, 0f),  Joint = new Vector3(-0.1f, 0.50f, 0f), Axis = Axis.Y, Radius = 0.055f, Height = 0.50f, Mass = 4f, LowTwist = 0f, HighTwist = 130f, Swing1 = 5f, Swing2 = 5f },
            new BoneSpec { Name = "Thigh_R",    Parent = 0,  Region = BodyRegion.ThighRight, Center = new Vector3(0.1f, 0.725f, 0f),  Joint = new Vector3(0.1f, 0.95f, 0f),  Axis = Axis.Y, Radius = 0.075f, Height = 0.45f, Mass = 8f, LowTwist = -100f, HighTwist = 25f, Swing1 = 30f, Swing2 = 15f },
            new BoneSpec { Name = "Calf_R",     Parent = 11, Region = BodyRegion.CalfRight,  Center = new Vector3(0.1f, 0.26f, 0f),   Joint = new Vector3(0.1f, 0.50f, 0f),  Axis = Axis.Y, Radius = 0.055f, Height = 0.50f, Mass = 4f, LowTwist = 0f, HighTwist = 130f, Swing1 = 5f, Swing2 = 5f },
        };

        public static GameObject Build(string name, Vector3 position, Quaternion rotation, in Settings settings, Transform parent = null)
        {
            var root = new GameObject(name);
            // Inactive while assembling so Awake runs once everything is configured.
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(position, rotation);

            var health = root.AddComponent<CharacterHealth>();
            var transforms = new Transform[Bones.Length];
            var bodies = new Rigidbody[Bones.Length];

            for (int i = 0; i < Bones.Length; i++)
            {
                var spec = Bones[i];
                var bone = new GameObject(spec.Name).transform;
                var parentTransform = spec.Parent >= 0 ? transforms[spec.Parent] : root.transform;
                Vector3 parentCenter = spec.Parent >= 0 ? Bones[spec.Parent].Center : Vector3.zero;
                bone.SetParent(parentTransform, false);
                bone.localPosition = spec.Center - parentCenter;
                transforms[i] = bone;

                var capsule = bone.gameObject.AddComponent<CapsuleCollider>();
                capsule.direction = (int)spec.Axis;
                capsule.radius = spec.Radius;
                capsule.height = spec.Height;

                var body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = spec.Mass;
                body.isKinematic = true;
                bodies[i] = body;

                bone.gameObject.AddComponent<HitZone>().Setup(spec.Region, health);
                AddVisual(bone, spec, settings.Skin);

                if (spec.Parent >= 0)
                {
                    var joint = bone.gameObject.AddComponent<CharacterJoint>();
                    joint.connectedBody = bodies[spec.Parent];
                    joint.anchor = spec.Joint - spec.Center;
                    joint.axis = Vector3.right;
                    joint.swingAxis = Vector3.forward;
                    joint.lowTwistLimit = new SoftJointLimit { limit = spec.LowTwist };
                    joint.highTwistLimit = new SoftJointLimit { limit = spec.HighTwist };
                    joint.swing1Limit = new SoftJointLimit { limit = spec.Swing1 };
                    joint.swing2Limit = new SoftJointLimit { limit = spec.Swing2 };
                    joint.enableProjection = true;
                    joint.projectionDistance = 0.05f;
                    joint.enablePreprocessing = false;
                }
            }

            AddOrgans(transforms);

            if (settings.Armor != null && settings.Armor.Length > 0)
            {
                var loadout = root.AddComponent<ArmorLoadout>();
                foreach (var piece in settings.Armor) loadout.Equip(piece);
            }

            var death = root.AddComponent<DeathSequenceController>();
            death.Configure(settings.Reactions, null);
            root.AddComponent<SandboxRagdoll>().Configure(bodies);

            health.Configure(settings.Body, settings.Damage);
            root.SetActive(true);
            return root;
        }

        static void AddVisual(Transform bone, in BoneSpec spec, Material skin)
        {
            var visual = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            visual.name = "Visual";
            DestroyObject(visual.GetComponent<Collider>());
            visual.transform.SetParent(bone, false);
            // Primitive capsule: radius 0.5, height 2, along Y.
            visual.transform.localScale = new Vector3(spec.Radius * 2f, spec.Height * 0.5f, spec.Radius * 2f);
            if (spec.Axis == Axis.X) visual.transform.localRotation = Quaternion.Euler(0f, 0f, 90f);
            if (skin != null) visual.GetComponent<Renderer>().sharedMaterial = skin;
        }

        static void AddOrgans(Transform[] t)
        {
            // Indices into Bones: 1 abdomen, 2 chest, 3 neck, 4 head.
            Organ(t[4], OrganType.Brain, BodyRegion.Head, new Vector3(0f, 0.03f, 0f), new Vector3(0f, 0.03f, 0f), 0.07f);
            Organ(t[3], OrganType.SpineCervical, BodyRegion.Neck, new Vector3(0f, -0.06f, -0.02f), new Vector3(0f, 0.06f, -0.02f), 0.02f);
            Organ(t[2], OrganType.Heart, BodyRegion.UpperTorso, new Vector3(-0.03f, 0f, 0.03f), new Vector3(-0.03f, 0f, 0.03f), 0.05f);
            Organ(t[2], OrganType.LungLeft, BodyRegion.UpperTorso, new Vector3(-0.09f, -0.04f, 0f), new Vector3(-0.09f, 0.08f, 0f), 0.055f);
            Organ(t[2], OrganType.LungRight, BodyRegion.UpperTorso, new Vector3(0.09f, -0.04f, 0f), new Vector3(0.09f, 0.08f, 0f), 0.055f);
            Organ(t[2], OrganType.SpineThoracolumbar, BodyRegion.UpperTorso, new Vector3(0f, -0.12f, -0.1f), new Vector3(0f, 0.12f, -0.1f), 0.025f);
            Organ(t[1], OrganType.SpineThoracolumbar, BodyRegion.LowerTorso, new Vector3(0f, -0.12f, -0.1f), new Vector3(0f, 0.12f, -0.1f), 0.025f);
            Organ(t[1], OrganType.Liver, BodyRegion.LowerTorso, new Vector3(0.06f, 0.03f, 0.03f), new Vector3(0.06f, 0.03f, 0.03f), 0.07f);
        }

        static void Organ(Transform bone, OrganType organ, BodyRegion region, Vector3 start, Vector3 end, float radius)
        {
            var go = new GameObject("Organ_" + organ);
            go.transform.SetParent(bone, false);
            go.AddComponent<OrganVolume>().Setup(organ, region, start, end, radius);
        }

        static void DestroyObject(Object o)
        {
            if (Application.isPlaying) Object.Destroy(o);
            else Object.DestroyImmediate(o);
        }

        /// <summary>Rigidbodies created by Build, in bone order (useful for perf tooling).</summary>
        public static int BoneCount => Bones.Length;

        public static List<string> BoneNames()
        {
            var names = new List<string>(Bones.Length);
            foreach (var b in Bones) names.Add(b.Name);
            return names;
        }
    }
}
