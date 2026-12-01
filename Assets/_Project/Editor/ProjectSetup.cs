using System.IO;
using Game.Core;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Project-wide settings the game depends on: named layers, linear colour, 60 Hz physics.</summary>
    [InitializeOnLoad]
    public static class ProjectSetup
    {
        public const string CharacterFolder = "Assets/_Project/Art/Characters";
        public const string AnimationFolder = "Assets/_Project/Art/Animations";
        public const string GeneratedFolder = "Assets/_Project/Generated";

        static ProjectSetup()
        {
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlayingOrWillChangePlaymode) return;
                EnsureLayers();
                EnsureFolder(CharacterFolder);
                EnsureFolder(AnimationFolder);
            };
        }

        [MenuItem("Game/Setup/1. Apply Project Settings", priority = 1)]
        public static void Apply()
        {
            EnsureLayers();
            EnsureFolder(CharacterFolder);
            EnsureFolder(AnimationFolder);
            EnsureFolder(GeneratedFolder);

            PlayerSettings.colorSpace = ColorSpace.Linear;
            SetSetting("ProjectSettings/TimeManager.asset", "Fixed Timestep", 1f / 60f);
            SetSetting("ProjectSettings/TimeManager.asset", "Maximum Allowed Timestep", 0.05f);
            Physics.defaultSolverIterations = 6;
            Physics.defaultSolverVelocityIterations = 2;
            Physics.bounceThreshold = 1f;
            GameLayers.ApplyCollisionMatrix();
            AssetDatabase.SaveAssets();
            Debug.Log("Project settings applied: layers 8-10, linear colour space, 60 Hz physics.");
        }

        public static void EnsureLayers()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0) return;
            var tagManager = new SerializedObject(assets[0]);
            var layers = tagManager.FindProperty("layers");
            if (layers == null) return;

            bool changed = false;
            int[] indices = { GameLayers.Character, GameLayers.Hitbox, GameLayers.Gib };
            for (int i = 0; i < indices.Length; i++)
            {
                var slot = layers.GetArrayElementAtIndex(indices[i]);
                if (slot.stringValue == GameLayers.Names[i]) continue;
                if (!string.IsNullOrEmpty(slot.stringValue))
                    Debug.LogWarning($"Layer {indices[i]} was '{slot.stringValue}'; the game needs it as '{GameLayers.Names[i]}'.");
                slot.stringValue = GameLayers.Names[i];
                changed = true;
            }
            if (changed) tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetSetting(string assetPath, string property, float value)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            if (assets == null || assets.Length == 0) return;
            var settings = new SerializedObject(assets[0]);
            var prop = settings.FindProperty(property);
            if (prop == null) return;
            prop.floatValue = value;
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
