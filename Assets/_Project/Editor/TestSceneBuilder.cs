using System.Collections.Generic;
using Game.Damage;
using Game.Sandbox;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Editor
{
    /// <summary>Generates Assets/_Project/Scenes/TestRange.unity: lit range, two NPC ragdolls, weapon camera, blood emitter.</summary>
    public static class TestSceneBuilder
    {
        public const string ScenePath = "Assets/_Project/Scenes/TestRange.unity";
        const string MaterialFolder = DataAssetFactory.DataRoot + "/Materials";

        [MenuItem("Game/Setup/2. Build Test Scene", priority = 2)]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
        }

        public static void Build()
        {
            var data = DataAssetFactory.CreateAll();
            var materials = CreateMaterials();

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            BuildLighting();
            BuildEnvironment(materials);

            var npcRoot = new GameObject("NPCs").transform;
            var settings = new SandboxNpcBuilder.Settings
            {
                Body = data.HumanBody, Damage = data.Damage, Reactions = data.DeathReactions, Skin = materials.Skin,
            };
            var facingPlayer = Quaternion.Euler(0f, 180f, 0f);
            SandboxNpcBuilder.Build("NPC_Unarmored", new Vector3(-1.2f, 0f, 8f), facingPlayer, settings, npcRoot);

            var armored = settings;
            armored.Skin = materials.ArmoredSkin;
            armored.Armor = new[] { data.SoftVest, data.Helmet };
            SandboxNpcBuilder.Build("NPC_Armored (vest + helmet)", new Vector3(1.2f, 0f, 8f), facingPlayer, armored, npcRoot);

            BuildBloodEmitter(materials.Blood);
            BuildPlayer(data, materials);

            DataAssetFactory.EnsureFolder("Assets/_Project/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            Debug.Log($"Test scene saved to {ScenePath}. Press Play.");
        }

        struct MaterialSet { public Material Skin, ArmoredSkin, Ground, Wood, Metal, Blood, Tracer; }

        static MaterialSet CreateMaterials()
        {
            DataAssetFactory.EnsureFolder(MaterialFolder);
            bool srp = GraphicsSettings.currentRenderPipeline != null;
            if (!srp)
                Debug.LogWarning("No Scriptable Render Pipeline is active. Materials fall back to the Built-in Standard shader. " +
                                 "Create the project from the 'Universal 3D' template (see docs/SETUP.md) for URP.");
            var lit = Shader.Find(srp ? "Universal Render Pipeline/Lit" : "Standard") ?? Shader.Find("Standard");
            // Sprites/Default renders in both pipelines and supports vertex colors (particles, tracers).
            var unlit = Shader.Find("Sprites/Default");
            var soft = SoftCircleTexture();

            return new MaterialSet
            {
                Skin = Mat("M_NPC_Skin", lit, new Color(0.78f, 0.6f, 0.5f)),
                ArmoredSkin = Mat("M_NPC_Armored", lit, new Color(0.35f, 0.4f, 0.3f)),
                Ground = Mat("M_Ground", lit, new Color(0.42f, 0.42f, 0.4f)),
                Wood = Mat("M_Wood", lit, new Color(0.5f, 0.33f, 0.18f)),
                Metal = Mat("M_Metal", lit, new Color(0.55f, 0.57f, 0.6f)),
                Blood = Mat("M_BloodParticle", unlit, Color.white, soft),
                Tracer = Mat("M_Tracer", unlit, Color.white),
            };
        }

        static Material Mat(string name, Shader shader, Color color, Texture texture = null)
        {
            string path = $"{MaterialFolder}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat != null) return mat;
            mat = new Material(shader) { color = color };
            if (texture != null) mat.mainTexture = texture;
            AssetDatabase.CreateAsset(mat, path);
            return mat;
        }

        static Texture2D SoftCircleTexture()
        {
            string path = $"{MaterialFolder}/T_SoftCircle.asset";
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (tex != null) return tex;

            const int size = 64;
            tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2f - 1f, dy = (y + 0.5f) / size * 2f - 1f;
                float a = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                pixels[y * size + x] = new Color(1f, 1f, 1f, a * a * (3f - 2f * a));
            }
            tex.SetPixels(pixels);
            tex.Apply();
            AssetDatabase.CreateAsset(tex, path);
            return tex;
        }

        static void BuildLighting()
        {
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = new Color(1f, 0.96f, 0.88f);
            sun.intensity = 1.3f;
            sun.shadows = LightShadows.Soft;
            sun.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.sun = sun;

            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.72f);
            RenderSettings.ambientEquatorColor = new Color(0.42f, 0.42f, 0.4f);
            RenderSettings.ambientGroundColor = new Color(0.2f, 0.18f, 0.16f);
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.fog = false;
        }

        static void BuildEnvironment(MaterialSet m)
        {
            var env = new GameObject("Environment").transform;

            var ground = GameObject.CreatePrimitive(PrimitiveType.Plane);
            ground.name = "Ground (50 m)";
            ground.transform.SetParent(env, false);
            ground.transform.localScale = new Vector3(5f, 1f, 5f);
            ground.GetComponent<Renderer>().sharedMaterial = m.Ground;
            ground.isStatic = true;

            Box(env, "Backstop Wall", new Vector3(0f, 2f, 16f), new Vector3(14f, 4f, 0.5f), m.Ground);
            Box(env, "Wood Crate", new Vector3(-4f, 0.5f, 6f), new Vector3(1f, 1f, 1f), m.Wood);
            Box(env, "Metal Plate", new Vector3(4f, 1f, 6f), new Vector3(1.5f, 2f, 0.05f), m.Metal);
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

        static void BuildBloodEmitter(Material blood)
        {
            var go = new GameObject("Blood Emitter (sandbox)");
            go.AddComponent<ParticleSystem>();
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = blood;
            go.AddComponent<SandboxBloodEmitter>();
        }

        static void BuildPlayer(DataAssetFactory.DataSet data, MaterialSet m)
        {
            var go = new GameObject("Player Camera");
            go.tag = "MainCamera";
            go.transform.SetPositionAndRotation(new Vector3(0f, 1.65f, 0f), Quaternion.identity);
            var camera = go.AddComponent<Camera>();
            camera.nearClipPlane = 0.05f;
            camera.fieldOfView = 70f;
            go.AddComponent<AudioListener>();
            go.AddComponent<SandboxPlayer>().Configure(data.Weapons, m.Tracer, data.HumanBody, data.Damage, data.DeathReactions, m.Skin);
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (scenes.Exists(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        [MenuItem("Game/Setup/3. Open Test Scene", priority = 3)]
        static void OpenScene()
        {
            if (!System.IO.File.Exists(ScenePath)) { Build(); return; }
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(ScenePath);
        }
    }
}
