using System;
using System.Collections.Generic;
using UnityEngine;

namespace Carl.Body
{
    /// <summary>
    /// Bone table and bind-pose data of a character imported onto the C.A.R.L. skeleton. The importer saves prefabs in bind
    /// pose with every bone's rotation equal to the character root's, so bone-local axes are character axes at bind
    /// (+X right, +Y up, +Z forward). Gameplay components rely on that convention.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarlRig : MonoBehaviour
    {
        [SerializeField] Transform[] bones = new Transform[CarlSkeleton.BoneCount];
        [SerializeField] Vector3[] bindPositions = new Vector3[CarlSkeleton.BoneCount];
        [SerializeField] BodyShape[] shapes = Array.Empty<BodyShape>();
        [SerializeField] float stature = CarlSkeleton.ReferenceStature;
        [SerializeField] float bodyMass = CarlSkeleton.ReferenceMassKg;
        [SerializeField] MassPreset massPreset = MassPreset.CarlSpec;
        [SerializeField] SkinnedMeshRenderer[] renderers = Array.Empty<SkinnedMeshRenderer>();
        [SerializeField] Vector3 eyeOffset = new Vector3(0f, 0.09f, 0.09f);
        [SerializeField] string sourceModel = string.Empty;
        [TextArea(3, 30)]
        [SerializeField] string importReport = string.Empty;

        Quaternion[] bindLocalRotations;
        Vector3[] bindLocalPositions;
        Transform[] extraBones = Array.Empty<Transform>();
        Quaternion[] extraBindRotations = Array.Empty<Quaternion>();
        bool captured;

        public Transform this[CarlBone bone] => bones[(int)bone];
        public bool Has(CarlBone bone) => bones[(int)bone] != null;
        public float Stature => stature;
        /// <summary>Stature relative to the C.A.R.L. reference; multiply reference sizes by this.</summary>
        public float Scale => stature / CarlSkeleton.ReferenceStature;
        public float BodyMass { get => bodyMass; set => bodyMass = Mathf.Max(20f, value); }
        public MassPreset MassPreset { get => massPreset; set => massPreset = value; }
        public IReadOnlyList<SkinnedMeshRenderer> Renderers => renderers;
        public Vector3 EyeOffset => eyeOffset;
        public string SourceModel => sourceModel;
        public string ImportReport => importReport;

        /// <summary>Bind-pose joint position in character space (relative to the rig root).</summary>
        public Vector3 BindPosition(CarlBone bone) => bindPositions[(int)bone];

        public bool TryGetShape(BodyPart part, out BodyShape shape)
        {
            foreach (var s in shapes)
            {
                if (s.part == part) { shape = s; return true; }
            }
            shape = default;
            return false;
        }

        public void Configure(Transform[] boneTable, Vector3[] bindPositionsCharacterSpace, BodyShape[] fittedShapes, float statureMeters,
            float massKg, SkinnedMeshRenderer[] meshRenderers, Vector3 eyeOffsetHeadSpace, string source, string report)
        {
            bones = boneTable;
            bindPositions = bindPositionsCharacterSpace;
            shapes = fittedShapes;
            stature = statureMeters;
            bodyMass = massKg;
            renderers = meshRenderers;
            eyeOffset = eyeOffsetHeadSpace;
            sourceModel = source;
            importReport = report;
        }

        void Awake() => CaptureBindPose();

        /// <summary>Records local bind transforms. Called automatically; safe to call again before the first animated frame.</summary>
        public void CaptureBindPose()
        {
            if (captured) return;
            captured = true;
            bindLocalRotations = new Quaternion[CarlSkeleton.BoneCount];
            bindLocalPositions = new Vector3[CarlSkeleton.BoneCount];
            for (int i = 0; i < CarlSkeleton.BoneCount; i++)
            {
                var b = bones[i];
                if (b == null) continue;
                bindLocalRotations[i] = b.localRotation;
                bindLocalPositions[i] = b.localPosition;
            }

            var extras = new List<Transform>();
            var known = new HashSet<Transform>(bones);
            if (bones[(int)CarlBone.Root] != null)
            {
                foreach (var t in bones[(int)CarlBone.Root].GetComponentsInChildren<Transform>(true))
                {
                    if (!known.Contains(t) && t.GetComponent<Collider>() == null) extras.Add(t);
                }
            }
            extraBones = extras.ToArray();
            extraBindRotations = new Quaternion[extraBones.Length];
            for (int i = 0; i < extraBones.Length; i++) extraBindRotations[i] = extraBones[i].localRotation;
        }

        public Quaternion BindLocalRotation(CarlBone bone) => bindLocalRotations[(int)bone];
        public Vector3 BindLocalPosition(CarlBone bone) => bindLocalPositions[(int)bone];

        /// <summary>Restores bind-pose local transforms on the core bones (and optionally fingers/face bones).</summary>
        public void ResetToBindPose(bool includeFingersAndExtras)
        {
            int count = includeFingersAndExtras ? CarlSkeleton.BoneCount : CarlSkeleton.CoreBoneCount;
            for (int i = 0; i < count; i++)
            {
                var b = bones[i];
                if (b == null) continue;
                b.localRotation = bindLocalRotations[i];
                b.localPosition = bindLocalPositions[i];
            }
            if (!includeFingersAndExtras) return;
            for (int i = 0; i < extraBones.Length; i++)
            {
                if (extraBones[i] != null) extraBones[i].localRotation = extraBindRotations[i];
            }
        }

        /// <summary>Distance between two joints at bind pose (character space).</summary>
        public float BindLength(CarlBone a, CarlBone b) => Vector3.Distance(bindPositions[(int)a], bindPositions[(int)b]);

        /// <summary>World position of the eyes for the current pose.</summary>
        public Vector3 EyePosition
        {
            get
            {
                var head = bones[(int)CarlBone.Head];
                return head != null ? head.TransformPoint(eyeOffset) : transform.position + Vector3.up * stature * CarlSkeleton.EyeHeightFraction;
            }
        }

        public Transform Root => bones[(int)CarlBone.Root];

        /// <summary>Approximate world centre of mass of the torso (used for aiming and AI).</summary>
        public Vector3 ChestPosition
        {
            get
            {
                var chest = bones[(int)CarlBone.Spine_03];
                return chest != null ? chest.position : transform.position + Vector3.up * stature * 0.72f;
            }
        }
    }
}
