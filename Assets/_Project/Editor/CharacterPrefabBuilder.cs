using System.Collections.Generic;
using System.IO;
using Game.Characters;
using Game.Core;
using Game.Damage;
using Game.Gore;
using Game.Weapons;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Turns every Humanoid model in Art/Characters into game-ready prefabs: an NPC per model and one Player.
    /// Both get the identical stack (damage zones, organs, ragdoll, blood skin); only the driver differs.
    /// </summary>
    public static class CharacterPrefabBuilder
    {
        public const string PrefabFolder = ProjectSetup.GeneratedFolder + "/Prefabs";
        public const string PlayerPrefabPath = PrefabFolder + "/Player.prefab";

        public sealed class Result
        {
            public GameObject Player;
            public readonly List<GameObject> Npcs = new List<GameObject>();
        }

        public static readonly string ModelHelp =
            $"No Humanoid character models found in {ProjectSetup.CharacterFolder}.\n\n" +
            "Put at least one rigged, skinned humanoid FBX (or a prefab of one) in that folder. " +
            "It is imported as Humanoid automatically. A model whose file name contains 'player' becomes the player; " +
            "otherwise the first one is used. See README.md, section 'Character models'.";

        [MenuItem("Game/Setup/2. Build Character Prefabs", priority = 2)]
        public static void BuildMenu()
        {
            var result = BuildAll();
            if (result.Player == null) EditorUtility.DisplayDialog("Character models needed", ModelHelp, "OK");
            else Debug.Log($"Built Player and {result.Npcs.Count} NPC prefab(s) in {PrefabFolder}.");
        }

        public static Result BuildAll()
        {
            var result = new Result();
            var models = FindModels();
            if (models.Count == 0) return result;

            var data = DataAssetFactory.CreateAll();
            var controller = CharacterAnimatorBuilder.Build();
            if (controller == null)
                Debug.LogWarning($"Characters will not animate until clips are added to {ProjectSetup.AnimationFolder}. {CharacterAnimatorBuilder.RequiredClips}");
            var tracer = EnsureTracerMaterial();
            ProjectSetup.EnsureFolder(PrefabFolder);

            GameObject playerModel = models[0];
            foreach (var model in models)
                if (model.name.ToLowerInvariant().Contains("player")) { playerModel = model; break; }

            result.Player = BuildCharacter(playerModel, PlayerPrefabPath, controller, data, tracer, true, 0);
            for (int i = 0; i < models.Count; i++)
            {
                // With a single model it doubles as the NPC; otherwise the player's model stays unique.
                if (models[i] == playerModel && models.Count > 1) continue;
                var npc = BuildCharacter(models[i], $"{PrefabFolder}/NPC_{Sanitize(models[i].name)}.prefab", controller, data, tracer, false, i);
                if (npc != null) result.Npcs.Add(npc);
            }
            AssetDatabase.SaveAssets();
            return result;
        }

        static GameObject BuildCharacter(GameObject model, string path, RuntimeAnimatorController controller,
            DataAssetFactory.DataSet data, Material tracer, bool player, int index)
        {
            var instance = Object.Instantiate(model);
            try
            {
                instance.name = Path.GetFileNameWithoutExtension(path);
                instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                instance.layer = GameLayers.Character;

                var animator = instance.GetComponent<Animator>();
                animator.runtimeAnimatorController = controller;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

                var health = instance.AddComponent<CharacterHealth>();
                health.Configure(data.HumanBody, data.Damage);
                var rig = HumanoidRigBuilder.Build(instance, MassFor(model.name));
                instance.AddComponent<CharacterRagdoll>();
                instance.AddComponent<CharacterBloodSkin>().SetShader(Shader.Find("Game/Character"));

                var capsule = instance.AddComponent<CharacterController>();
                capsule.height = rig.Height;
                capsule.radius = rig.Height * 0.15f;
                capsule.center = new Vector3(0f, rig.Height * 0.5f, 0f);
                capsule.stepOffset = 0.3f;
                capsule.skinWidth = 0.03f;

                foreach (var renderer in instance.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    // Ragdolls and gore leave the animated bounds quickly; never cull a body that is on screen.
                    renderer.updateWhenOffscreen = true;
                }

                if (player)
                {
                    instance.AddComponent<PlayerController>();
                    instance.AddComponent<PlayerWeapons>().Configure(data.Weapons, null, tracer);
                }
                else
                {
                    // Spread the firearms across NPCs: pistol, rifle, shotgun, SMG.
                    int[] firearms = { 0, 1, 2, 4 };
                    instance.AddComponent<HostileGunner>().Configure(data.Weapons[firearms[index % firearms.Length]]);
                }

                return PrefabUtility.SaveAsPrefabAsset(instance, path);
            }
            catch (System.Exception e)
            {
                Debug.LogError($"Could not build a character from '{model.name}': {e.Message}", model);
                return null;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        static List<GameObject> FindModels()
        {
            var models = new List<GameObject>();
            if (!AssetDatabase.IsValidFolder(ProjectSetup.CharacterFolder)) return models;
            var seen = new HashSet<string>();
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { ProjectSetup.CharacterFolder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (!seen.Add(path)) continue;
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null || !go.TryGetComponent<Animator>(out var animator)) continue;
                if (animator.avatar == null || !animator.avatar.isValid || !animator.avatar.isHuman) continue;
                if (go.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) continue;
                models.Add(go);
            }
            models.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return models;
        }

        /// <summary>Body mass from the model's name, so heavier builds fall and get thrown differently.</summary>
        static float MassFor(string modelName)
        {
            string lower = modelName.ToLowerInvariant();
            if (lower.Contains("obese") || lower.Contains("heavy") || lower.Contains("fat")) return 115f;
            if (lower.Contains("muscular") || lower.Contains("muscle") || lower.Contains("strong")) return 92f;
            if (lower.Contains("thin") || lower.Contains("slim") || lower.Contains("skinny")) return 60f;
            if (lower.Contains("elder") || lower.Contains("old")) return 66f;
            return 76f;
        }

        static Material EnsureTracerMaterial()
        {
            string path = ProjectSetup.GeneratedFolder + "/Materials/Tracer.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            ProjectSetup.EnsureFolder(ProjectSetup.GeneratedFolder + "/Materials");
            // Unlit and vertex-coloured, so each weapon tints its own tracer.
            material = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static string Sanitize(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return name.Replace(' ', '_');
        }
    }
}
