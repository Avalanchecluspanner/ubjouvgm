using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Import rules for everything dropped into Art/Characters and Art/Animations: Humanoid rig (so every body
    /// type shares one animation set through retargeting), readable meshes (needed to paint blood on them),
    /// blend shapes kept, and sensible loop and root settings on clips. Applied on first import only, so manual
    /// tweaks afterwards are kept; the menu re-applies them on demand.
    /// </summary>
    sealed class GameModelPostprocessor : AssetPostprocessor
    {
        static readonly string[] OneShotHints = { "death", "dying", "die", "hit", "react", "flinch", "fall", "stand", "get up", "getup" };

        void OnPreprocessModel()
        {
            var importer = (ModelImporter)assetImporter;
            if (!importer.importSettingsMissing) return;
            if (IsCharacter(assetPath)) ConfigureCharacter(importer);
            else if (IsAnimation(assetPath)) ConfigureAnimation(importer);
        }

        void OnPreprocessAnimation()
        {
            var importer = (ModelImporter)assetImporter;
            if (!IsAnimation(assetPath) || !importer.importSettingsMissing) return;
            ConfigureClips(importer, assetPath);
        }

        static bool IsCharacter(string path) => path.Replace('\\', '/').StartsWith(ProjectSetup.CharacterFolder + "/");
        static bool IsAnimation(string path) => path.Replace('\\', '/').StartsWith(ProjectSetup.AnimationFolder + "/");

        static void ConfigureCharacter(ModelImporter importer)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.isReadable = true;
            importer.importBlendShapes = true;
            importer.optimizeGameObjects = false;
            importer.meshCompression = ModelImporterMeshCompression.Off;
        }

        static void ConfigureAnimation(ModelImporter importer)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            importer.importAnimation = true;
            importer.materialImportMode = ModelImporterMaterialImportMode.None;
        }

        static void ConfigureClips(ModelImporter importer, string path)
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
                // Mixamo names every clip "mixamo.com"; the file name is the meaningful one.
                if (clips.Length == 1) clips[i].name = file;
                clips[i].loopTime = loop;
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
            Debug.Log($"Re-applied import settings to {count} models.");
        }
    }
}
