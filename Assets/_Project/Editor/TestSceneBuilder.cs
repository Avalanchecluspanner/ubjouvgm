using System.Collections.Generic;
using Game.Characters;
using Game.Gore;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Editor
{
    /// <summary>
    /// Builds Assets/_Project/Scenes/Arena.unity: a walled arena with cover, the blood system, the third-person
    /// player and a dozen armed NPCs built from whatever character models are in Art/Characters.
    /// Refuses to build without real character models: there is no stand-in geometry.
    /// </summary>
    public static class TestSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/Arena.unity";
        const string MaterialFolder = ProjectSetup.GeneratedFolder + "/Materials";
        const int NpcCount = 12;

        [MenuItem("Game/Setup/3. Build Arena Scene", priority = 3)]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static bool Build()
        {
            if (!ProjectSetup.CheckRenderPipeline()) return false;
            ProjectSetup.Apply();
            var characters = CharacterPrefabBuilder.BuildAll();
            if (characters.Player == null || characters.Npcs.Count == 0)
            {
                EditorUtility.DisplayDialog("Character models needed", CharacterPrefabBuilder.ModelHelp, "OK");
                return false;
            }
            var blood = GoreAssetBuilder.Ensure();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();
            BuildArena();

            var bloodSystem = new GameObject("Blood System").AddComponent<BloodSystem>();
            var bloodFields = new SerializedObject(bloodSystem);
            bloodFields.FindProperty("atlas").objectReferenceValue = blood.Atlas;
            bloodFields.FindProperty("decalMaterial").objectReferenceValue = blood.Decals;
            bloodFields.FindProperty("poolMaterial").objectReferenceValue = blood.Pools;
            bloodFields.FindProperty("dropletMaterial").objectReferenceValue = blood.Droplets;
            bloodFields.FindProperty("mistMaterial").objectReferenceValue = blood.Mist;
            bloodFields.ApplyModifiedPropertiesWithoutUndo();

            var player = (GameObject)PrefabUtility.InstantiatePrefab(characters.Player);
            player.name = "Player";
            player.transform.SetPositionAndRotation(new Vector3(0f, 0f, -9f), Quaternion.identity);

            var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = cameraObject.AddComponent<Camera>();
            camera.nearClipPlane = 0.08f;
            camera.farClipPlane = 300f;
            camera.allowHDR = true;
            cameraObject.AddComponent<AudioListener>();
            var follow = cameraObject.AddComponent<ThirdPersonCamera>();
            follow.SetTarget(player.GetComponent<PlayerController>());
            cameraObject.transform.SetPositionAndRotation(new Vector3(0.5f, 1.7f, -12f), Quaternion.identity);
            EditorUtility.SetDirty(follow);

            var weapons = new SerializedObject(player.GetComponent<PlayerWeapons>());
            weapons.FindProperty("aimCamera").objectReferenceValue = follow;
            weapons.ApplyModifiedPropertiesWithoutUndo();

            var npcRoot = new GameObject("NPCs").transform;
            for (int i = 0; i < NpcCount; i++)
            {
                var prefab = characters.Npcs[i % characters.Npcs.Count];
                var npc = (GameObject)PrefabUtility.InstantiatePrefab(prefab, npcRoot);
                // Three staggered ranks across the far half of the arena, all facing the player's start.
                int rank = i % 3;
                float x = Mathf.Lerp(-11f, 11f, (i / 3 + 0.5f) / (NpcCount / 3f)) + (rank - 1) * 1.1f;
                float z = 2f + rank * 4.5f;
                Vector3 position = new Vector3(x, 0f, z);
                Vector3 toPlayer = player.transform.position - position;
                toPlayer.y = 0f;
                npc.transform.SetPositionAndRotation(position, Quaternion.LookRotation(toPlayer));
                npc.name = $"{prefab.name}_{i + 1:00}";
            }

            var ui = new GameObject("Game Over Screen");
            ui.AddComponent<GameOverScreen>();

            ProjectSetup.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            Debug.Log($"Arena saved to {ScenePath} with {NpcCount} NPCs from {characters.Npcs.Count} model(s). Press Play.");
            return true;
        }

        static void BuildLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.93f, 0.82f);
            sun.intensity = 1.25f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.9f;
            // Low, raking light: wet blood throws long highlights across the floor.
            sun.transform.rotation = Quaternion.Euler(32f, -40f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.46f, 0.55f);
            RenderSettings.ambientEquatorColor = new Color(0.3f, 0.29f, 0.28f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.1f, 0.09f);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Skybox;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.33f, 0.33f, 0.36f);
            RenderSettings.fogDensity = 0.008f;

            // A warm interior lamp so blood picks up a second highlight away from the sun.
            var lamp = new GameObject("Lamp").AddComponent<Light>();
            lamp.type = LightType.Point;
            lamp.color = new Color(1f, 0.72f, 0.45f);
            lamp.intensity = 2.2f;
            lamp.range = 16f;
            lamp.shadows = LightShadows.None;
            lamp.transform.position = new Vector3(0f, 3.4f, 6f);
        }

        static void BuildArena()
        {
            ProjectSetup.EnsureFolder(MaterialFolder);
            // Pale, slightly glossy surfaces show blood best.
            var floor = Surface("Floor", new Color(0.62f, 0.61f, 0.58f), 0.45f);
            var wall = Surface("Wall", new Color(0.74f, 0.72f, 0.68f), 0.2f);
            var cover = Surface("Cover", new Color(0.5f, 0.47f, 0.42f), 0.25f);

            var root = new GameObject("Arena").transform;
            Box(root, "Floor", new Vector3(0f, -0.25f, 2f), new Vector3(34f, 0.5f, 34f), floor);
            Box(root, "Wall North", new Vector3(0f, 2.25f, 19f), new Vector3(34f, 4.5f, 0.5f), wall);
            Box(root, "Wall South", new Vector3(0f, 2.25f, -15f), new Vector3(34f, 4.5f, 0.5f), wall);
            Box(root, "Wall East", new Vector3(17f, 2.25f, 2f), new Vector3(0.5f, 4.5f, 34f), wall);
            Box(root, "Wall West", new Vector3(-17f, 2.25f, 2f), new Vector3(0.5f, 4.5f, 34f), wall);

            // Backdrops close behind the NPC ranks so exit sprays have something to paint.
            Box(root, "Backdrop A", new Vector3(-7f, 1.5f, 14f), new Vector3(8f, 3f, 0.4f), wall);
            Box(root, "Backdrop B", new Vector3(7f, 1.5f, 14f), new Vector3(8f, 3f, 0.4f), wall);
            Box(root, "Backdrop C", new Vector3(0f, 1.5f, 9f), new Vector3(5f, 3f, 0.4f), wall);

            // Cover for the player.
            Box(root, "Low Wall A", new Vector3(-4f, 0.6f, -5f), new Vector3(3.5f, 1.2f, 0.5f), cover);
            Box(root, "Low Wall B", new Vector3(4f, 0.6f, -5f), new Vector3(3.5f, 1.2f, 0.5f), cover);
            Box(root, "Pillar A", new Vector3(-9f, 2.25f, -1f), new Vector3(1f, 4.5f, 1f), cover);
            Box(root, "Pillar B", new Vector3(9f, 2.25f, -1f), new Vector3(1f, 4.5f, 1f), cover);
            Box(root, "Crate A", new Vector3(-1.5f, 0.5f, 0.5f), new Vector3(1f, 1f, 1f), cover);
            Box(root, "Crate B", new Vector3(2.2f, 0.4f, 1.5f), new Vector3(1.4f, 0.8f, 0.8f), cover);
        }

        static Material Surface(string name, Color color, float smoothness)
        {
            string path = $"{MaterialFolder}/Arena_{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", smoothness);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var box = GameObject.CreatePrimitive(PrimitiveType.Cube);
            box.name = name;
            box.transform.SetParent(parent, false);
            box.transform.localPosition = position;
            box.transform.localScale = size;
            box.GetComponent<Renderer>().sharedMaterial = material;
            box.isStatic = true;
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            scenes.RemoveAll(s => s.path == path);
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
