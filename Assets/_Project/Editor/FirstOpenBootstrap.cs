using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Editor
{
    /// <summary>
    /// First time the project is opened: if the Arena scene does not exist yet and the character pack is present,
    /// build everything (prefabs, animator, blood assets, scene) and open it, so the next step is just Play.
    /// Never overwrites an existing scene; skipped in batch mode. The Game > Setup menu does the same on demand.
    /// </summary>
    [InitializeOnLoad]
    static class FirstOpenBootstrap
    {
        const string SessionKey = "Game.FirstOpenBootstrap.Done";

        static FirstOpenBootstrap()
        {
            if (Application.isBatchMode || SessionState.GetBool(SessionKey, false)) return;
            SessionState.SetBool(SessionKey, true);
            EditorApplication.delayCall += Run;
        }

        static void Run()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (File.Exists(TestSceneBuilder.ScenePath) || !CharacterPrefabBuilder.HasModelFiles()) return;
            if (GraphicsSettings.currentRenderPipeline == null)
            {
                Debug.LogWarning("Arena not built: no URP asset is active. Create the project from the 'Universal 3D' template, " +
                                 "then run Game > Setup > 3. Build Arena Scene.");
                return;
            }

            Debug.Log("First open: building character prefabs, blood assets and the Arena scene.");
            TestSceneBuilder.Build();
        }
    }
}
