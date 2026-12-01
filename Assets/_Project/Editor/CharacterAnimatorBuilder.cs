using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Builds the one Animator Controller every character shares (Humanoid retargeting does the rest).
    /// Clips are found in Art/Animations by name, so any pack works as long as file or clip names say what they are.
    /// Base layer: Limp blends healthy locomotion into injured locomotion; Crawl takes over when both legs are gone.
    /// Aim layer: upper-body override, weight driven from code.
    /// </summary>
    public static class CharacterAnimatorBuilder
    {
        public const string ControllerPath = ProjectSetup.GeneratedFolder + "/Animation/Character.controller";
        const string MaskPath = ProjectSetup.GeneratedFolder + "/Animation/UpperBody.mask";

        /// <summary>Whether the last build found a crawl clip (without one, legless characters stay down).</summary>
        public static bool HasCrawlClip { get; private set; }

        public static readonly string RequiredClips =
            "Required: an idle and a walk or run.\n" +
            "Used when present: injured/limp walk, crawl, aim (otherwise aiming is procedural).";

        [MenuItem("Game/Characters/Build Animator Controller", priority = 31)]
        public static RuntimeAnimatorController Build()
        {
            var clips = FindClips();
            string[] moving = { "walk", "run", "jog", "sprint", "strafe" };
            var idle = Pick(clips, new[] { "idle" }, new[] { "aim", "crouch", "injured", "crawl", "hurt", "rifle", "pistol" })
                       ?? Pick(clips, new[] { "idle" }, new[] { "crawl" });
            var walk = Pick(clips, new[] { "walk" }, new[] { "injured", "limp", "hurt", "back", "strafe", "crouch", "left", "right", "aim", "crawl" });
            var run = Pick(clips, new[] { "run", "jog", "sprint" }, new[] { "back", "strafe", "left", "right", "injured", "aim" });
            var limp = Pick(clips, new[] { "injured", "limp", "hurt" }, new[] { "idle", "crawl", "run" });
            var crawl = Pick(clips, new[] { "crawl" }, new[] { "idle" });
            var aim = Pick(clips, new[] { "aim" }, moving);

            if (idle == null || (walk == null && run == null))
            {
                Debug.LogError($"Animator not built: no usable clips in {ProjectSetup.AnimationFolder}. {RequiredClips}");
                return AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            }

            ProjectSetup.EnsureFolder(Path.GetDirectoryName(ControllerPath).Replace('\\', '/'));
            AssetDatabase.DeleteAsset(ControllerPath);
            var controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            // CharacterAimIK needs the IK pass on the base layer.
            var baseLayers = controller.layers;
            baseLayers[0].iKPass = true;
            controller.layers = baseLayers;
            HasCrawlClip = crawl != null;
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            controller.AddParameter("MoveY", AnimatorControllerParameterType.Float);
            controller.AddParameter("Limp", AnimatorControllerParameterType.Float);
            controller.AddParameter("Aiming", AnimatorControllerParameterType.Bool);
            controller.AddParameter("Crawl", AnimatorControllerParameterType.Bool);

            // ---- base layer
            var locomotion = controller.CreateBlendTreeInController("Locomotion", out BlendTree root, 0);
            root.blendType = BlendTreeType.Simple1D;
            root.blendParameter = "Limp";
            root.useAutomaticThresholds = false;

            var healthy = root.CreateBlendTreeChild(0f);
            healthy.name = "Healthy";
            healthy.blendType = BlendTreeType.Simple1D;
            healthy.blendParameter = "Speed";
            healthy.useAutomaticThresholds = false;
            healthy.AddChild(idle, 0f);
            healthy.AddChild(walk != null ? walk : run, 1.8f);
            healthy.AddChild(run != null ? run : walk, 4.5f);

            var injured = root.CreateBlendTreeChild(1f);
            injured.name = "Injured";
            injured.blendType = BlendTreeType.Simple1D;
            injured.blendParameter = "Speed";
            injured.useAutomaticThresholds = false;
            injured.AddChild(idle, 0f);
            injured.AddChild(limp != null ? limp : (walk != null ? walk : run), 1.1f);

            var machine = controller.layers[0].stateMachine;
            var crawlState = machine.AddState("Crawl");
            crawlState.motion = crawl != null ? crawl : (limp != null ? limp : idle);
            Transition(locomotion, crawlState, "Crawl", true);
            Transition(crawlState, locomotion, "Crawl", false);

            // ---- aim layer
            if (aim != null)
            {
                AssetDatabase.DeleteAsset(MaskPath);
                var mask = new AvatarMask();
                for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                    mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Body, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.Head, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftArm, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightArm, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.LeftFingers, true);
                mask.SetHumanoidBodyPartActive(AvatarMaskBodyPart.RightFingers, true);
                AssetDatabase.CreateAsset(mask, MaskPath);

                controller.AddLayer("Aim");
                var layers = controller.layers;
                layers[1].avatarMask = mask;
                layers[1].defaultWeight = 0f;
                layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
                controller.layers = layers;
                var aimState = layers[1].stateMachine.AddState("Aim");
                aimState.motion = aim;
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            Debug.Log($"Animator built: idle '{Name(idle)}', walk '{Name(walk)}', run '{Name(run)}', limp '{Name(limp)}', crawl '{Name(crawl)}', aim '{Name(aim)}'.");
            return controller;
        }

        static string Name(AnimationClip clip) => clip != null ? clip.name : "none";

        static void Transition(AnimatorState from, AnimatorState to, string parameter, bool value)
        {
            var t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = 0.3f;
            t.AddCondition(value ? AnimatorConditionMode.If : AnimatorConditionMode.IfNot, 0f, parameter);
        }

        /// <summary>Every clip in the animation folder, keyed by "file name + clip name" in lower case.</summary>
        static Dictionary<string, AnimationClip> FindClips()
        {
            var result = new Dictionary<string, AnimationClip>();
            if (!AssetDatabase.IsValidFolder(ProjectSetup.AnimationFolder)) return result;
            var seen = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { ProjectSetup.AnimationFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!seen.Add(path)) continue;
                string file = Path.GetFileNameWithoutExtension(path).ToLowerInvariant();
                foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (!(asset is AnimationClip clip) || clip.name.StartsWith("__preview__")) continue;
                    string clipName = clip.name.ToLowerInvariant();
                    string key = clipName == file || clipName.Contains("mixamo") ? file : file + " " + clipName;
                    if (!result.ContainsKey(key)) result[key] = clip;
                }
            }
            return result;
        }

        static AnimationClip Pick(Dictionary<string, AnimationClip> clips, string[] include, string[] exclude)
        {
            AnimationClip best = null;
            int bestLength = int.MaxValue;
            foreach (var pair in clips)
            {
                bool match = false;
                foreach (var word in include) if (pair.Key.Contains(word)) { match = true; break; }
                if (!match) continue;
                bool rejected = false;
                foreach (var word in exclude) if (pair.Key.Contains(word)) { rejected = true; break; }
                if (rejected) continue;
                // The shortest name is the most generic clip ("walking" beats "walking with a heavy bag").
                if (pair.Key.Length < bestLength) { best = pair.Value; bestLength = pair.Key.Length; }
            }
            return best;
        }
    }
}
