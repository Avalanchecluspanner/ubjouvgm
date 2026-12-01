using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Import rules for everything in Art/Characters and Art/Animations: Humanoid rig (so every body shares one
    /// animation set through retargeting), readable meshes (needed to paint blood on them), blend shapes kept,
    /// normal maps and masks typed correctly, and sensible loop and root settings on clips.
    /// The postprocessor applies them on first import; <see cref="EnsureApplied"/> repairs anything that was
    /// imported before these scripts existed.
    /// </summary>
    public static class ImportRules
    {
        static readonly string[] OneShotHints = { "death", "dying", "die", "hit", "react", "flinch", "fall", "stand", "get up", "getup" };

        public static bool IsCharacter(string path) => path.Replace('\\', '/').StartsWith(ProjectSetup.CharacterFolder + "/");
        public static bool IsAnimation(string path) => path.Replace('\\', '/').StartsWith(ProjectSetup.AnimationFolder + "/");
        public static bool IsNormalMap(string path) => Path.GetFileNameWithoutExtension(path).ToLowerInvariant().Contains("_normal");
        public static bool IsMask(string path) => Path.GetFileNameWithoutExtension(path).ToLowerInvariant().EndsWith("_mask");

        public static void ConfigureCharacter(ModelImporter importer)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.isReadable = true;
            importer.importBlendShapes = true;
            importer.optimizeGameObjects = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
        }

        public static void ConfigureAnimation(ModelImporter importer)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        public static void ConfigureClips(ModelImporter importer, string path)
        {
            var clips = importer.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;
            string file = Path.GetFileNameWithoutExtension(path);
            string lower = file.ToLowerInvariant();
            bool loop = true;
            foreach (var hint in OneShotHints)
                if (lower.Contains(hint)) loop = false;

            for (int i = 0; i < clips.Length; i++)
            {
                // Exporters name every clip "Take 001" or "mixamo.com"; the file name is the meaningful one.
                if (clips.Length == 1) clips[i].name = file;
                clips[i].loopTime = loop;
                clips[i].loopPose = loop;
                // Movement comes from the CharacterController, so clips play in place: keep rotation and
                // height in the pose and leave forward travel as (unused) root motion.
                clips[i].lockRootRotation = true;
                clips[i].keepOriginalOrientation = true;
                clips[i].lockRootHeightY = true;
                clips[i].keepOriginalPositionY = true;
                clips[i].lockRootPositionXZ = false;
            }
            importer.clipAnimations = clips;
        }

        public static void ConfigureTexture(TextureImporter importer, string path)
        {
            if (IsNormalMap(path))
            {
                importer.textureType = TextureImporterType.NormalMap;
                importer.convertToNormalmap = false;
            }
            else if (IsMask(path))
            {
                importer.sRGBTexture = false;
            }
        }

        /// <summary>Brings every character, texture and animation to the required settings, reimporting only what is wrong.</summary>
        public static void EnsureApplied()
        {
            if (AssetDatabase.IsValidFolder(ProjectSetup.CharacterFolder))
            {
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ProjectSetup.CharacterFolder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                    if (importer.animationType == ModelImporterAnimationType.Human && importer.isReadable) continue;
                    ConfigureCharacter(importer);
                    importer.SaveAndReimport();
                }
                foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ProjectSetup.CharacterFolder }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) continue;
                    bool wrong = (IsNormalMap(path) && importer.textureType != TextureImporterType.NormalMap) || (IsMask(path) && importer.sRGBTexture);
                    if (!wrong) continue;
                    ConfigureTexture(importer, path);
                    importer.SaveAndReimport();
                }
            }

            if (!AssetDatabase.IsValidFolder(ProjectSetup.AnimationFolder)) return;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ProjectSetup.AnimationFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                if (importer.animationType != ModelImporterAnimationType.Human)
                {
                    ConfigureAnimation(importer);
                    ConfigureClips(importer, path);
                    importer.SaveAndReimport();
                }
                ShareCharacterAvatar(importer, path);
            }
        }

        /// <summary>
        /// A mesh-less animation file on the same skeleton as one of the characters retargets most reliably
        /// through that character's avatar; fall back to the file's own avatar if that does not work.
        /// </summary>
        static void ShareCharacterAvatar(ModelImporter importer, string path)
        {
            if (importer.avatarSetup == ModelImporterAvatarSetup.CopyFromOther && HasHumanClip(path)) return;
            var avatar = FindMatchingCharacterAvatar(path);
            if (avatar == null)
            {
                if (!HasHumanClip(path)) Debug.LogError($"{path}: no Humanoid motion could be created. Open its Rig tab and fix the bone mapping.");
                return;
            }

            importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
            importer.sourceAvatar = avatar;
            importer.SaveAndReimport();
            if (HasHumanClip(path)) return;

            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.sourceAvatar = null;
            importer.SaveAndReimport();
            if (!HasHumanClip(path)) Debug.LogError($"{path}: no Humanoid motion could be created. Open its Rig tab and fix the bone mapping.");
        }

        static Avatar FindMatchingCharacterAvatar(string animationPath)
        {
            var animationRoot = AssetDatabase.LoadAssetAtPath<GameObject>(animationPath);
            if (animationRoot == null || !AssetDatabase.IsValidFolder(ProjectSetup.CharacterFolder)) return null;
            var transforms = animationRoot.GetComponentsInChildren<Transform>(true);

            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ProjectSetup.CharacterFolder }))
            {
                var character = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                if (character == null || !character.TryGetComponent<Animator>(out var animator)) continue;
                var avatar = animator.avatar;
                if (avatar == null || !avatar.isValid || !avatar.isHuman) continue;

                // Same skeleton when the animation file contains the bone this avatar uses as its hips.
                foreach (var bone in avatar.humanDescription.human)
                {
                    if (bone.humanName != "Hips") continue;
                    foreach (var t in transforms)
                        if (t.name == bone.boneName) return avatar;
                }
            }
            return null;
        }

        static bool HasHumanClip(string path)
        {
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is AnimationClip clip && !clip.name.StartsWith("__preview__") && clip.isHumanMotion) return true;
            return false;
        }

        [MenuItem("Game/Characters/Re-apply Import Settings", priority = 30)]
        static void Reapply()
        {
            int count = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ProjectSetup.CharacterFolder, ProjectSetup.AnimationFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!(AssetImporter.GetAtPath(path) is ModelImporter importer)) continue;
                if (IsCharacter(path)) ConfigureCharacter(importer);
                else { ConfigureAnimation(importer); ConfigureClips(importer, path); }
                importer.SaveAndReimport();
                count++;
            }
            EnsureApplied();
            Debug.Log($"Re-applied import settings to {count} models.");
        }
    }

    sealed class GameAssetPostprocessor : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            var importer = (ModelImporter)assetImporter;
            if (!importer.importSettingsMissing) return;
            if (ImportRules.IsCharacter(assetPath)) ImportRules.ConfigureCharacter(importer);
            else if (ImportRules.IsAnimation(assetPath)) ImportRules.ConfigureAnimation(importer);
        }

        void OnPreprocessAnimation()
        {
            var importer = (ModelImporter)assetImporter;
            if (!ImportRules.IsAnimation(assetPath) || !importer.importSettingsMissing) return;
            ImportRules.ConfigureClips(importer, assetPath);
        }

        void OnPreprocessTexture()
        {
            var importer = (TextureImporter)assetImporter;
            if (!ImportRules.IsCharacter(assetPath) || !importer.importSettingsMissing) return;
            ImportRules.ConfigureTexture(importer, assetPath);
        }
    }
}
