using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Renames any Humanoid skeleton to the canonical bone names from the brief (Pelvis, Spine_01..03, Neck_01, Head,
    /// Clavicle_L, UpperArm_L, LowerArm_L, Hand_L, Thigh_L, Calf_L, Foot_L, Ball_L, fingers, Eye_L, Jaw...), keeping the
    /// hierarchy, and rebuilds the Humanoid avatar so animation still binds. Bones the Humanoid avatar does not map
    /// (facial rig, helpers) keep their names. If the rebuilt avatar fails validation every name is restored.
    /// </summary>
    public static class CanonicalSkeleton
    {
        public const string RootName = "Root";

        static readonly (HumanBodyBones bone, string name)[] s_names =
        {
            (HumanBodyBones.Hips, "Pelvis"), (HumanBodyBones.Spine, "Spine_01"), (HumanBodyBones.Chest, "Spine_02"),
            (HumanBodyBones.UpperChest, "Spine_03"), (HumanBodyBones.Neck, "Neck_01"), (HumanBodyBones.Head, "Head"),
            (HumanBodyBones.LeftEye, "Eye_L"), (HumanBodyBones.RightEye, "Eye_R"), (HumanBodyBones.Jaw, "Jaw"),

            (HumanBodyBones.LeftShoulder, "Clavicle_L"), (HumanBodyBones.LeftUpperArm, "UpperArm_L"),
            (HumanBodyBones.LeftLowerArm, "LowerArm_L"), (HumanBodyBones.LeftHand, "Hand_L"),
            (HumanBodyBones.RightShoulder, "Clavicle_R"), (HumanBodyBones.RightUpperArm, "UpperArm_R"),
            (HumanBodyBones.RightLowerArm, "LowerArm_R"), (HumanBodyBones.RightHand, "Hand_R"),

            (HumanBodyBones.LeftUpperLeg, "Thigh_L"), (HumanBodyBones.LeftLowerLeg, "Calf_L"),
            (HumanBodyBones.LeftFoot, "Foot_L"), (HumanBodyBones.LeftToes, "Ball_L"),
            (HumanBodyBones.RightUpperLeg, "Thigh_R"), (HumanBodyBones.RightLowerLeg, "Calf_R"),
            (HumanBodyBones.RightFoot, "Foot_R"), (HumanBodyBones.RightToes, "Ball_R"),

            (HumanBodyBones.LeftThumbProximal, "Thumb_01_L"), (HumanBodyBones.LeftThumbIntermediate, "Thumb_02_L"), (HumanBodyBones.LeftThumbDistal, "Thumb_03_L"),
            (HumanBodyBones.LeftIndexProximal, "Index_01_L"), (HumanBodyBones.LeftIndexIntermediate, "Index_02_L"), (HumanBodyBones.LeftIndexDistal, "Index_03_L"),
            (HumanBodyBones.LeftMiddleProximal, "Middle_01_L"), (HumanBodyBones.LeftMiddleIntermediate, "Middle_02_L"), (HumanBodyBones.LeftMiddleDistal, "Middle_03_L"),
            (HumanBodyBones.LeftRingProximal, "Ring_01_L"), (HumanBodyBones.LeftRingIntermediate, "Ring_02_L"), (HumanBodyBones.LeftRingDistal, "Ring_03_L"),
            (HumanBodyBones.LeftLittleProximal, "Pinky_01_L"), (HumanBodyBones.LeftLittleIntermediate, "Pinky_02_L"), (HumanBodyBones.LeftLittleDistal, "Pinky_03_L"),
            (HumanBodyBones.RightThumbProximal, "Thumb_01_R"), (HumanBodyBones.RightThumbIntermediate, "Thumb_02_R"), (HumanBodyBones.RightThumbDistal, "Thumb_03_R"),
            (HumanBodyBones.RightIndexProximal, "Index_01_R"), (HumanBodyBones.RightIndexIntermediate, "Index_02_R"), (HumanBodyBones.RightIndexDistal, "Index_03_R"),
            (HumanBodyBones.RightMiddleProximal, "Middle_01_R"), (HumanBodyBones.RightMiddleIntermediate, "Middle_02_R"), (HumanBodyBones.RightMiddleDistal, "Middle_03_R"),
            (HumanBodyBones.RightRingProximal, "Ring_01_R"), (HumanBodyBones.RightRingIntermediate, "Ring_02_R"), (HumanBodyBones.RightRingDistal, "Ring_03_R"),
            (HumanBodyBones.RightLittleProximal, "Pinky_01_R"), (HumanBodyBones.RightLittleIntermediate, "Pinky_02_R"), (HumanBodyBones.RightLittleDistal, "Pinky_03_R"),
        };

        public static string NameOf(HumanBodyBones bone)
        {
            foreach (var entry in s_names)
                if (entry.bone == bone) return entry.name;
            return bone.ToString();
        }

        /// <param name="root">Character root carrying the Animator, in its bind pose.</param>
        /// <param name="sourceRootName">Name of the model's root in the original avatar (the model asset's name).</param>
        /// <param name="avatar">The rebuilt avatar; save it as an asset before saving the prefab.</param>
        public static bool TryApply(GameObject root, string sourceRootName, out Avatar avatar, out string report)
        {
            avatar = null;
            var animator = root.GetComponent<Animator>();
            var source = animator != null ? animator.avatar : null;
            if (source == null || !source.isValid || !source.isHuman)
            {
                report = "no valid Humanoid avatar";
                return false;
            }

            var renames = new Dictionary<Transform, string>();
            foreach (var (bone, canonical) in s_names)
            {
                var t = animator.GetBoneTransform(bone);
                if (t != null && t != root.transform) renames[t] = canonical;
            }
            var hips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (hips != null && hips.parent != null && hips.parent != root.transform && !renames.ContainsKey(hips.parent))
                renames[hips.parent] = RootName;

            // A canonical name may already belong to an unmapped bone (for example a facial "Jaw" helper).
            var taken = new HashSet<string>(renames.Values);
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                if (renames.ContainsKey(t) || !taken.Contains(t.name)) continue;
                renames[t] = t.name + "_Extra";
            }

            var byOldName = new Dictionary<string, string>();
            foreach (var pair in renames) byOldName[pair.Key.name] = pair.Value;

            var description = source.humanDescription;
            var human = description.human;
            for (int i = 0; i < human.Length; i++)
                if (byOldName.TryGetValue(human[i].boneName, out var renamed)) human[i].boneName = renamed;
            var skeleton = description.skeleton;
            for (int i = 0; i < skeleton.Length; i++)
            {
                if (skeleton[i].name == sourceRootName) skeleton[i].name = root.name;
                else if (byOldName.TryGetValue(skeleton[i].name, out var renamed)) skeleton[i].name = renamed;
            }
            description.human = human;
            description.skeleton = skeleton;

            var originals = new List<(Transform transform, string name)>(renames.Count);
            foreach (var pair in renames)
            {
                originals.Add((pair.Key, pair.Key.name));
                pair.Key.name = pair.Value;
            }

            var built = AvatarBuilder.BuildHumanAvatar(root, description);
            if (built == null || !built.isValid || !built.isHuman)
            {
                Restore(originals);
                if (built != null) Object.DestroyImmediate(built);
                report = "the rebuilt avatar was not valid; original bone names kept";
                return false;
            }

            built.name = root.name + "_Canonical";
            animator.avatar = built;
            animator.Rebind();
            var mappedHips = animator.GetBoneTransform(HumanBodyBones.Hips);
            if (mappedHips == null || mappedHips.name != "Pelvis")
            {
                animator.avatar = source;
                Restore(originals);
                animator.Rebind();
                Object.DestroyImmediate(built);
                report = "the rebuilt avatar did not bind; original bone names kept";
                return false;
            }

            avatar = built;
            var sb = new StringBuilder();
            sb.Append(renames.Count).Append(" bones renamed: ");
            int shown = 0;
            foreach (var (t, oldName) in originals)
            {
                if (shown++ > 0) sb.Append(", ");
                sb.Append(oldName).Append(" → ").Append(t.name);
                if (shown >= 25) { sb.Append(", …"); break; }
            }
            report = sb.ToString();
            return true;
        }

        static void Restore(List<(Transform transform, string name)> originals)
        {
            foreach (var (t, name) in originals) t.name = name;
        }
    }
}
