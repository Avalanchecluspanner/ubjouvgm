using System;
using Carl.Core;
using UnityEngine;

namespace Carl.Body
{
    /// <summary>
    /// Builds and drives the C.A.R.L. ragdoll: one rigidbody per body part with masses from <see cref="BodyParts.MassFraction"/>,
    /// colliders fitted to the mesh, and ConfigurableJoints with anatomical limits. Bodies stay kinematic (hitboxes) while the
    /// character is animated and become simulated on <see cref="Activate"/>.
    /// Joints are created at bind pose in Awake: joint limits are measured from the pose at creation.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarlRig))]
    public sealed class CarlRagdoll : MonoBehaviour
    {
        public sealed class PartBody
        {
            public BodyPart Part;
            public Transform Bone;
            public Rigidbody Body;
            public Collider Collider;
            public ConfigurableJoint Joint;
            public Rigidbody ParentBody;
            public Quaternion TargetRelative = Quaternion.identity;
            public Vector3 PrevPosition;
            public Quaternion PrevRotation;
        }

        [Tooltip("Spring per kg of segment mass for the muscle-tone drive.")]
        [SerializeField] float muscleSpringPerKg = 120f;
        [SerializeField] float muscleDamperPerKg = 8f;
        [Tooltip("Seconds over which muscle tone fades after death.")]
        [SerializeField] float deathFadeSeconds = 1.1f;
        [Tooltip("Speed (m/s) below which a dead ragdoll counts as settled.")]
        [SerializeField] float settleSpeed = 0.07f;
        [SerializeField] float settleSeconds = 1.6f;

        static PhysicMaterial fleshMaterial;

        readonly PartBody[] parts = new PartBody[BodyParts.Count];
        CarlRig rig;
        bool built;
        bool ragdolled;
        bool frozen;
        bool dead;
        float muscle;
        float muscleTarget;
        float writhe;
        float settleTimer;
        float lastSampleTime;
        float noiseSeed;

        public CarlRig Rig => rig;
        public bool IsRagdolled => ragdolled;
        public bool IsFrozen => frozen;
        public bool IsDead => dead;
        public float TotalMass { get; private set; }

        /// <summary>Raised once a dead ragdoll comes to rest (used for nav carving and freezing).</summary>
        public event Action Settled;

        public PartBody GetPart(BodyPart part) => parts[(int)part];

        /// <summary>Rigidbody that physically carries the part (the neck rides on the chest).</summary>
        public Rigidbody GetBody(BodyPart part)
        {
            var p = parts[(int)part];
            if (p != null && p.Body != null) return p.Body;
            return parts[(int)BodyPart.Chest]?.Body;
        }

        public Vector3 PelvisPosition => rig[CarlBone.Pelvis].position;

        void Awake()
        {
            rig = GetComponent<CarlRig>();
            Build();
            noiseSeed = UnityEngine.Random.value * 100f;
        }

        public void Build()
        {
            if (built) return;
            built = true;
            rig = GetComponent<CarlRig>();
            rig.CaptureBindPose();
            rig.ResetToBindPose(true);

            if (fleshMaterial == null)
            {
                fleshMaterial = new PhysicMaterial("Flesh")
                {
                    dynamicFriction = 0.65f,
                    staticFriction = 0.8f,
                    bounciness = 0.02f,
                    frictionCombine = PhysicMaterialCombine.Average,
                    bounceCombine = PhysicMaterialCombine.Minimum,
                };
            }

            TotalMass = 0f;
            for (int i = 0; i < BodyParts.Count; i++)
            {
                var info = BodyParts.Get((BodyPart)i);
                var bone = rig[info.Bone];
                if (bone == null) continue;
                var p = new PartBody { Part = info.Part, Bone = bone };
                parts[i] = p;
                p.Collider = CreateCollider(info, bone);
                if (!info.HasBody) continue;

                var body = bone.gameObject.GetComponent<Rigidbody>();
                if (body == null) body = bone.gameObject.AddComponent<Rigidbody>();
                body.mass = Mathf.Max(0.3f, rig.BodyMass * BodyParts.MassFraction(info.Part, rig.MassPreset));
                body.drag = 0.08f;
                body.angularDrag = 0.9f;
                body.isKinematic = true;
                body.useGravity = true;
                body.interpolation = RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                body.solverIterations = 12;
                body.solverVelocityIterations = 4;
                body.maxAngularVelocity = 25f;
                body.maxDepenetrationVelocity = 3f;
                p.Body = body;
                TotalMass += body.mass;
            }

            for (int i = 0; i < BodyParts.Count; i++)
            {
                var p = parts[i];
                if (p?.Body == null) continue;
                var info = BodyParts.Get((BodyPart)i);
                if (info.ParentPart < 0) continue;
                var parent = parts[info.ParentPart];
                if (parent?.Body == null) continue;
                p.ParentBody = parent.Body;
                p.Joint = CreateJoint(info, p, parent.Body);
            }

            foreach (var p in parts)
            {
                if (p?.Body == null) continue;
                p.PrevPosition = p.Bone.position;
                p.PrevRotation = p.Bone.rotation;
            }
        }

        Collider CreateCollider(BodyPartInfo info, Transform bone)
        {
            BodyShape shape;
            if (!rig.TryGetShape(info.Part, out shape)) shape = DefaultShape(info);

            var go = new GameObject(info.Part + "_Hitbox");
            go.layer = GameLayers.Hitbox;
            go.transform.SetParent(bone, false);
            go.transform.localPosition = shape.localPosition;
            go.transform.localRotation = shape.localRotation;
            var tag = go.AddComponent<HitboxPart>();
            tag.Part = info.Part;
            tag.Ragdoll = this;

            Collider col;
            switch (shape.kind)
            {
                case ShapeKind.Box:
                    var box = go.AddComponent<BoxCollider>();
                    box.size = shape.size;
                    col = box;
                    break;
                case ShapeKind.Sphere:
                    var sphere = go.AddComponent<SphereCollider>();
                    sphere.radius = shape.size.x;
                    col = sphere;
                    break;
                default:
                    var capsule = go.AddComponent<CapsuleCollider>();
                    capsule.direction = 1;
                    capsule.radius = shape.size.x;
                    capsule.height = Mathf.Max(shape.size.y, shape.size.x * 2f + 0.01f);
                    col = capsule;
                    break;
            }
            col.sharedMaterial = fleshMaterial;
            return col;
        }

        /// <summary>Fallback shape from the joint layout when the importer could not fit one to the mesh.</summary>
        BodyShape DefaultShape(BodyPartInfo info)
        {
            float s = rig.Scale;
            Vector3 a = rig.BindPosition(info.Bone);
            var shape = new BodyShape { part = info.Part, localRotation = Quaternion.identity };
            switch (info.Shape)
            {
                case ShapeKind.Sphere:
                    shape.kind = ShapeKind.Sphere;
                    shape.localPosition = new Vector3(0f, 0.07f * s, 0.02f * s);
                    shape.size = new Vector3(0.105f * s, 0f, 0f);
                    return shape;
                case ShapeKind.Box:
                {
                    Vector3 b = rig.BindPosition(info.EndBone);
                    Vector3 mid = (a + b) * 0.5f;
                    float len = Mathf.Max(0.06f * s, Vector3.Distance(a, b));
                    shape.kind = ShapeKind.Box;
                    if (BodyParts.IsTorso(info.Part))
                    {
                        shape.localPosition = mid - a;
                        shape.size = new Vector3(0.32f * s, len, 0.22f * s);
                    }
                    else
                    {
                        Vector3 dir = (b - a).normalized;
                        shape.localRotation = Quaternion.LookRotation(dir, Vector3.up);
                        shape.localPosition = (mid - a) + dir * len * 0.3f;
                        shape.size = new Vector3(0.08f * s, 0.05f * s, len * 1.6f);
                    }
                    return shape;
                }
                default:
                {
                    Vector3 b = rig.BindPosition(info.EndBone);
                    Vector3 dir = b - a;
                    float len = Mathf.Max(0.05f, dir.magnitude);
                    dir /= len;
                    Vector3 fwd = Vector3.ProjectOnPlane(Vector3.forward, dir);
                    if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.ProjectOnPlane(Vector3.right, dir);
                    shape.kind = ShapeKind.Capsule;
                    shape.localRotation = Quaternion.LookRotation(fwd.normalized, dir);
                    shape.localPosition = dir * len * 0.5f;
                    float r = BodyParts.DefaultRadius(info.Part) * s;
                    shape.size = new Vector3(r, len + r, 0f);
                    return shape;
                }
            }
        }

        ConfigurableJoint CreateJoint(BodyPartInfo info, PartBody p, Rigidbody parentBody)
        {
            // Axes are derived in character space at bind pose, which equals the bone's local space (see CarlRig).
            Vector3 a = rig.BindPosition(info.Bone);
            Vector3 d = info.EndBone != info.Bone ? (rig.BindPosition(info.EndBone) - a) : Vector3.up;
            if (d.sqrMagnitude < 1e-6f) d = Vector3.up;
            d.Normalize();

            Vector3 f;
            switch (info.Rule)
            {
                case FlexRule.Knee: f = Vector3.back; break;
                case FlexRule.Ankle: f = Vector3.up; break;
                case FlexRule.Wrist: f = info.Side == Side.Left ? Vector3.right : Vector3.left; break;
                default: f = Vector3.forward; break;
            }
            f = Vector3.ProjectOnPlane(f, d);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(Vector3.forward, d);
            if (f.sqrMagnitude < 1e-4f) f = Vector3.ProjectOnPlane(Vector3.up, d);
            f.Normalize();

            // Positive rotation about flexAxis swings the segment toward f (flexion).
            Vector3 flexAxis = Vector3.Cross(d, f).normalized;
            Vector3 secondary = Vector3.Cross(flexAxis, d).normalized;

            var joint = p.Bone.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parentBody;
            joint.autoConfigureConnectedAnchor = true;
            joint.anchor = Vector3.zero;
            joint.axis = flexAxis;
            joint.secondaryAxis = secondary;
            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = info.FlexMax - info.FlexMin > 0.5f ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
            joint.angularYMotion = info.Abduction > 0.5f ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
            joint.angularZMotion = info.Twist > 0.5f ? ConfigurableJointMotion.Limited : ConfigurableJointMotion.Locked;
            // Unity measures the X angle with the opposite sign to the child's rotation about the axis (the convention the
            // built-in Ragdoll Wizard relies on: knee -80..0, hip -20..70), so the anatomical range is negated and swapped.
            joint.lowAngularXLimit = new SoftJointLimit { limit = -info.FlexMax };
            joint.highAngularXLimit = new SoftJointLimit { limit = -info.FlexMin };
            joint.angularYLimit = new SoftJointLimit { limit = info.Abduction };
            joint.angularZLimit = new SoftJointLimit { limit = info.Twist };
            joint.angularXLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = 0f };
            joint.angularYZLimitSpring = new SoftJointLimitSpring { spring = 0f, damper = 0f };
            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.02f;
            joint.projectionAngle = 4f;
            joint.enablePreprocessing = false;
            joint.enableCollision = false;
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.slerpDrive = new JointDrive { positionSpring = 0f, positionDamper = 0f, maximumForce = float.MaxValue };
            return joint;
        }

        void LateUpdate()
        {
            if (!built) return;
            if (!ragdolled)
            {
                // Track the animated pose so activation can inherit its velocity.
                foreach (var p in parts)
                {
                    if (p?.Body == null) continue;
                    p.PrevPosition = p.Bone.position;
                    p.PrevRotation = p.Bone.rotation;
                }
                lastSampleTime = Time.time;
            }
        }

        void FixedUpdate()
        {
            if (!ragdolled || frozen) return;

            if (Mathf.Abs(muscle - muscleTarget) > 0.001f || writhe > 0f)
            {
                float rate = dead ? 1f / Mathf.Max(0.05f, deathFadeSeconds) : 2f;
                muscle = Mathf.MoveTowards(muscle, muscleTarget, rate * Time.fixedDeltaTime);
                ApplyMuscle();
            }

            if (!dead) { settleTimer = 0f; return; }

            float maxSpeed = 0f;
            foreach (var p in parts)
            {
                if (p?.Body == null) continue;
                maxSpeed = Mathf.Max(maxSpeed, p.Body.velocity.magnitude, p.Body.angularVelocity.magnitude * 0.15f);
            }
            if (maxSpeed < settleSpeed)
            {
                settleTimer += Time.fixedDeltaTime;
                if (settleTimer >= settleSeconds) Freeze();
            }
            else settleTimer = 0f;
        }

        void ApplyMuscle()
        {
            float t = Time.time;
            foreach (var p in parts)
            {
                if (p?.Joint == null) continue;
                float m = p.Body.mass;
                float strength = muscle;
                if (BodyParts.IsLeg(p.Part)) strength *= 0.8f;
                p.Joint.slerpDrive = new JointDrive
                {
                    positionSpring = muscleSpringPerKg * m * strength,
                    positionDamper = muscleDamperPerKg * m * Mathf.Max(strength, 0.15f),
                    maximumForce = float.MaxValue,
                };
                Quaternion target = p.TargetRelative;
                if (writhe > 0f)
                {
                    float n1 = Mathf.PerlinNoise(noiseSeed + (int)p.Part * 3.1f, t * 1.7f) - 0.5f;
                    float n2 = Mathf.PerlinNoise(noiseSeed + (int)p.Part * 5.7f, t * 1.3f + 11f) - 0.5f;
                    target = Quaternion.Euler(n1 * 70f * writhe, 0f, n2 * 50f * writhe) * target;
                }
                SetTargetRelative(p.Joint, target);
            }
        }

        /// <summary>Drives a joint toward a rotation of the child relative to its connected body (relative to bind = identity).</summary>
        static void SetTargetRelative(ConfigurableJoint joint, Quaternion targetRelative)
        {
            Vector3 right = joint.axis;
            Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
            Vector3 up = Vector3.Cross(forward, right).normalized;
            Quaternion jointSpace = Quaternion.LookRotation(forward, up);
            joint.targetRotation = Quaternion.Inverse(jointSpace) * Quaternion.Inverse(targetRelative) * jointSpace;
        }

        /// <summary>
        /// Switches from animation to simulation. <paramref name="muscleTone"/> 0..1 keeps the current pose briefly (death fade or
        /// conscious collapse); <paramref name="writheAmount"/> adds involuntary movement while the character is dying.
        /// </summary>
        public void Activate(Vector3 impulse, Vector3 point, BodyPart hitPart, float muscleTone, float writheAmount)
        {
            if (!built) Build();
            if (frozen) Unfreeze();
            if (!ragdolled)
            {
                ragdolled = true;
                float dt = Mathf.Max(Time.deltaTime, 0.008f);
                foreach (var p in parts)
                {
                    if (p?.Body == null) continue;
                    if (p.Joint != null)
                    {
                        p.Joint.autoConfigureConnectedAnchor = false;
                        p.Joint.connectedAnchor = p.ParentBody.transform.InverseTransformPoint(p.Bone.position);
                        p.TargetRelative = Quaternion.Inverse(p.ParentBody.rotation) * p.Bone.rotation;
                    }
                }
                foreach (var p in parts)
                {
                    if (p?.Body == null) continue;
                    var body = p.Body;
                    body.isKinematic = false;
                    body.interpolation = RigidbodyInterpolation.Interpolate;
                    body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                    Vector3 v = (p.Bone.position - p.PrevPosition) / dt;
                    body.velocity = Vector3.ClampMagnitude(v, 12f);
                    Quaternion dq = p.Bone.rotation * Quaternion.Inverse(p.PrevRotation);
                    dq.ToAngleAxis(out float angle, out Vector3 axis);
                    if (angle > 180f) angle -= 360f;
                    if (!float.IsNaN(axis.x) && Mathf.Abs(angle) > 0.01f)
                        body.angularVelocity = Vector3.ClampMagnitude(axis * (angle * Mathf.Deg2Rad / dt), 15f);
                    body.WakeUp();
                }
                muscle = Mathf.Clamp01(muscleTone);
            }
            muscleTarget = dead ? 0f : Mathf.Clamp01(muscleTone);
            writhe = dead ? 0f : writheAmount;
            ApplyMuscle();
            if (impulse.sqrMagnitude > 0f) AddImpulse(hitPart, impulse, point);
        }

        /// <summary>Marks the body dead: muscle tone fades to zero and the ragdoll may freeze once settled.</summary>
        public void MarkDead()
        {
            dead = true;
            muscleTarget = 0f;
            writhe = 0f;
            settleTimer = 0f;
        }

        /// <summary>Changes involuntary movement while dying/unconscious (0 = still).</summary>
        public void SetWrithe(float amount, float tone)
        {
            if (dead) return;
            writhe = Mathf.Clamp01(amount);
            muscleTarget = Mathf.Clamp01(tone);
        }

        public void AddImpulse(BodyPart part, Vector3 impulse, Vector3 point)
        {
            if (!ragdolled) return;
            if (frozen) Unfreeze();
            var body = GetBody(part);
            if (body == null) return;
            body.AddForceAtPosition(impulse, point, ForceMode.Impulse);
        }

        public void AddExplosionForce(float force, Vector3 position, float radius, float upwards)
        {
            if (!ragdolled) return;
            if (frozen) Unfreeze();
            foreach (var p in parts)
            {
                if (p?.Body == null) continue;
                p.Body.AddExplosionForce(force * p.Body.mass / Mathf.Max(1f, TotalMass) * 6f, position, radius, upwards, ForceMode.Impulse);
            }
        }

        void Freeze()
        {
            if (frozen) return;
            frozen = true;
            foreach (var p in parts)
            {
                if (p?.Body == null) continue;
                p.Body.interpolation = RigidbodyInterpolation.None;
                p.Body.collisionDetectionMode = CollisionDetectionMode.Discrete;
                p.Body.isKinematic = true;
            }
            Settled?.Invoke();
        }

        void Unfreeze()
        {
            if (!frozen) return;
            frozen = false;
            settleTimer = 0f;
            foreach (var p in parts)
            {
                if (p?.Body == null) continue;
                p.Body.isKinematic = false;
                p.Body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                p.Body.interpolation = RigidbodyInterpolation.Interpolate;
                p.Body.WakeUp();
            }
        }

        /// <summary>World-space bounds of all hitboxes.</summary>
        public Bounds GetBounds()
        {
            var b = new Bounds(PelvisPosition, Vector3.zero);
            foreach (var p in parts)
            {
                if (p?.Collider != null) b.Encapsulate(p.Collider.bounds);
            }
            return b;
        }

        public void SetCollidersEnabled(bool enabled)
        {
            foreach (var p in parts)
            {
                if (p?.Collider != null) p.Collider.enabled = enabled;
            }
        }
    }
}
