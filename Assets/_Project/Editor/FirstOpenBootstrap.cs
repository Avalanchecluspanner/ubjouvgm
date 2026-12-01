using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// On the first open of a fresh checkout/ZIP, generates the data assets and test scene if they
    /// are missing, then opens the scene — so "unzip → open → Play" works with no manual steps.
    /// Never overwrites existing assets; skipped in batch mode.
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
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (File.Exists(TestSceneBuilder.ScenePath)) return;

            Debug.Log("First open: generating data assets and the TestRange scene (Game/Setup menu does the same).");
            TestSceneBuilder.Build();
            EditorSceneManager.OpenScene(TestSceneBuilder.ScenePath);
        }
    }
}
