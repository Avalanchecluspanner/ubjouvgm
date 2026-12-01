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
    /// Both get the identical stack (damage zones, organs, ragdoll, aim IK, blood skin); only the driver differs.
    /// </summary>
    public static class CharacterPrefabBuilder
    {
        public const string PrefabFolder = ProjectSetup.GeneratedFolder + "/Prefabs";
        public const string PlayerPrefabPath = PrefabFolder + "/Player.prefab";
        const string MaterialFolder = ProjectSetup.GeneratedFolder + "/Materials/Characters";
        static readonly Dictionary<string, Material> s_builtMaterials = new Dictionary<string, Material>();

        public sealed class Result
        {
            public GameObject Player;
            public readonly List<GameObject> Npcs = new List<GameObject>();
        }

        public static readonly string ModelHelp =
            $"No usable Humanoid character models in {ProjectSetup.CharacterFolder}.\n\n" +
            "The project ships with six characters in that folder. If they are there, check the Console for the " +
            "reason they were rejected (usually a failed Humanoid bone mapping: select the model, Rig tab, Configure).";

        [MenuItem("Game/Setup/2. Build Character Prefabs", priority = 2)]
        public static void BuildMenu()
        {
            var result = BuildAll();
            if (result.Player == null) EditorUtility.DisplayDialog("Character models needed", ModelHelp, "OK");
            else Debug.Log($"Built Player and {result.Npcs.Count} NPC prefab(s) in {PrefabFolder}.");
        }

        public static bool HasModelFiles()
        {
            return AssetDatabase.IsValidFolder(ProjectSetup.CharacterFolder)
                   && AssetDatabase.FindAssets("t:Model", new[] { ProjectSetup.CharacterFolder }).Length > 0;
        }

        public static Result BuildAll()
        {
            var result = new Result();
            ImportRules.EnsureApplied();
            s_builtMaterials.Clear();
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

                var characterShader = Shader.Find("Game/Character");
                ApplyTextureSetMaterials(instance, model, characterShader);

                var health = instance.AddComponent<CharacterHealth>();
                health.Configure(data.HumanBody, data.Damage);
                var rig = HumanoidRigBuilder.Build(instance, MassFor(model.name));
                instance.AddComponent<CharacterRagdoll>().SetCanCrawl(CharacterAnimatorBuilder.HasCrawlClip);
                instance.AddComponent<CharacterAimIK>();
                instance.AddComponent<CharacterBloodSkin>().SetShader(characterShader);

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
                Debug.LogError($"Could not build a character from '{model.name}': {e.Message}\n{e.StackTrace}", model);
                return null;
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        // ---------------------------------------------------------------- materials

        /// <summary>
        /// For models that ship as texture sets named after their materials (&lt;material&gt;_color, _normal, _mask),
        /// builds proper materials instead of relying on whatever the FBX importer guessed. Slots without a
        /// matching colour texture keep their imported material.
        /// </summary>
        static void ApplyTextureSetMaterials(GameObject instance, GameObject model, Shader characterShader)
        {
            string folder = Path.GetDirectoryName(AssetDatabase.GetAssetPath(model)).Replace('\\', '/');
            var textures = new List<Texture2D>();
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { folder }))
            {
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(guid));
                if (texture != null) textures.Add(texture);
            }
            if (textures.Count == 0 || characterShader == null) return;

            foreach (var renderer in instance.GetComponentsInChildren<Renderer>(true))
            {
                var materials = renderer.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < materials.Length; i++)
                {
                    if (materials[i] == null) continue;
                    string slot = materials[i].name.Replace(" (Instance)", "");
                    var color = FindTexture(textures, slot + "_color");
                    if (color == null) continue;
                    materials[i] = BuildMaterial(model.name, slot, color, FindTexture(textures, slot + "_normal"),
                        FindTexture(textures, slot + "_mask"), characterShader);
                    changed = true;
                }
                if (changed) renderer.sharedMaterials = materials;
            }
        }

        static Texture2D FindTexture(List<Texture2D> textures, string prefix)
        {
            foreach (var texture in textures)
                if (texture.name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase)) return texture;
            return null;
        }

        static Material BuildMaterial(string modelName, string slot, Texture2D color, Texture2D normal, Texture2D mask, Shader characterShader)
        {
            string folder = $"{MaterialFolder}/{Sanitize(modelName)}";
            string path = $"{folder}/{Sanitize(slot)}.mat";
            ProjectSetup.EnsureFolder(folder);
            // One material per slot per build, shared by every prefab made from this model.
            if (s_builtMaterials.TryGetValue(path, out var built) && built != null) return built;
            AssetDatabase.DeleteAsset(path);

            string lower = slot.ToLowerInvariant();
            Material material;
            if (lower.Contains("opacity"))
            {
                // Hair cards, lashes and other cut-out parts: alpha-clipped, double-sided, no blood painting.
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                material.SetTexture("_BaseMap", color);
                material.SetColor("_BaseColor", Color.white);
                material.SetFloat("_AlphaClip", 1f);
                material.SetFloat("_Cutoff", 0.35f);
                material.SetFloat("_Cull", 0f);
                material.SetFloat("_Smoothness", 0.15f);
                material.EnableKeyword("_ALPHATEST_ON");
                material.SetOverrideTag("RenderType", "TransparentCutout");
                material.renderQueue = 2450;
                if (normal != null)
                {
                    material.SetTexture("_BumpMap", normal);
                    material.EnableKeyword("_NORMALMAP");
                }
            }
            else
            {
                material = new Material(characterShader);
                material.SetTexture("_BaseMap", color);
                material.SetColor("_BaseColor", Color.white);
                if (normal != null) material.SetTexture("_BumpMap", normal);
                if (mask != null)
                {
                    material.SetTexture("_MetallicGlossMap", mask);
                    material.SetFloat("_UseMetallicMap", 1f);
                    material.SetFloat("_Smoothness", 0.75f);
                }
                // Full scattering on the face, a little on the clothed body (bare arms and neck), none on gear.
                material.SetFloat("_SSSStrength", lower.Contains("head") ? 1f : lower.Contains("body") ? 0.35f : 0f);
            }
            AssetDatabase.CreateAsset(material, path);
            s_builtMaterials[path] = material;
            return material;
        }

        // ---------------------------------------------------------------- discovery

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
                if (go == null || go.GetComponentInChildren<SkinnedMeshRenderer>(true) == null) continue;
                if (!go.TryGetComponent<Animator>(out var animator) || animator.avatar == null)
                {
                    Debug.LogError($"{path}: skipped, it has no avatar. Set Rig > Animation Type to Humanoid and Apply.", go);
                    continue;
                }
                if (!animator.avatar.isValid || !animator.avatar.isHuman)
                {
                    Debug.LogError($"{path}: skipped, its Humanoid avatar is not valid. Select the model, Rig tab, Configure, and fix the bones shown in red.", go);
                    continue;
                }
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
            if (lower.Contains("muscular") || lower.Contains("muscle") || lower.Contains("strong") || lower.Contains("military")) return 92f;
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
