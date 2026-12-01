using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Weapons
{
    /// <summary>The visible weapon. Its origin is the right-hand grip; +Z points down the barrel (or blade).</summary>
    public sealed class WeaponModel : MonoBehaviour
    {
        [SerializeField] Transform muzzle;
        [Tooltip("Where the support hand goes, metres forward of the grip along the barrel.")]
        [SerializeField] float supportForward;
        [SerializeField] bool twoHanded;

        public Transform Muzzle => muzzle;
        public float SupportForward => supportForward;
        public bool TwoHanded => twoHanded;

        public void Configure(Transform muzzlePoint, float support, bool bothHands)
        {
            muzzle = muzzlePoint;
            supportForward = support;
            twoHanded = bothHands;
        }
    }

    /// <summary>
    /// Builds weapon models from parametric parts at real-world dimensions (a Glock-sized pistol, an M4-sized
    /// rifle, a pump shotgun, a scoped bolt-action, an MP5-style SMG, knife, axe and bat), each one mesh with a
    /// submesh per material (gunmetal, polymer, wood, steel, rubber, lens). Meshes are cached per weapon type.
    /// </summary>
    public static class WeaponModelFactory
    {
        enum Part { Gunmetal, Polymer, Wood, Steel, Rubber, Lens }

        sealed class Recipe
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Vector3 Muzzle;
            public float SupportForward;
            public bool TwoHanded;
        }

        static readonly Dictionary<string, Recipe> s_cache = new Dictionary<string, Recipe>();
        static Material[] s_materials;

        public static WeaponModel Create(WeaponProfile profile, int layer)
        {
            var recipe = GetRecipe(profile);
            var go = new GameObject(profile.DisplayName + " (model)", typeof(MeshFilter), typeof(MeshRenderer));
            go.layer = layer;
            go.GetComponent<MeshFilter>().sharedMesh = recipe.Mesh;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterials = recipe.Materials;
            renderer.shadowCastingMode = ShadowCastingMode.On;

            var muzzle = new GameObject("Muzzle").transform;
            muzzle.SetParent(go.transform, false);
            muzzle.localPosition = recipe.Muzzle;

            var model = go.AddComponent<WeaponModel>();
            model.Configure(muzzle, recipe.SupportForward, recipe.TwoHanded);
            return model;
        }

        static Recipe GetRecipe(WeaponProfile profile)
        {
            string key = KeyFor(profile);
            if (s_cache.TryGetValue(key, out var cached) && cached.Mesh != null) return cached;

            var kit = new MeshKit(6);
            var recipe = new Recipe();
            switch (key)
            {
                case "pistol": BuildPistol(kit, recipe); break;
                case "rifle": BuildRifle(kit, recipe); break;
                case "shotgun": BuildShotgun(kit, recipe); break;
                case "sniper": BuildSniper(kit, recipe); break;
                case "smg": BuildSmg(kit, recipe); break;
                case "axe": BuildAxe(kit, recipe); break;
                case "bat": BuildBat(kit, recipe); break;
                default: BuildKnife(kit, recipe); break;
            }
            recipe.Mesh = kit.Build(key, Materials(), out recipe.Materials);
            s_cache[key] = recipe;
            return recipe;
        }

        static string KeyFor(WeaponProfile profile)
        {
            switch (profile.WeaponClass)
            {
                case WeaponClass.Pistol: return "pistol";
                case WeaponClass.Rifle: return "rifle";
                case WeaponClass.Shotgun: return "shotgun";
                case WeaponClass.Sniper: return "sniper";
                case WeaponClass.SMG: return "smg";
            }
            string name = profile.DisplayName.ToLowerInvariant();
            if (name.Contains("axe")) return "axe";
            if (name.Contains("bat") || name.Contains("pipe") || name.Contains("crowbar")) return "bat";
            return "knife";
        }

        static Material[] Materials()
        {
            if (s_materials != null && s_materials[0] != null) return s_materials;
            s_materials = new[]
            {
                Lit("Gunmetal", new Color(0.11f, 0.115f, 0.12f), 0.85f, 0.55f),
                Lit("Polymer", new Color(0.055f, 0.055f, 0.06f), 0f, 0.32f),
                Lit("Walnut", new Color(0.33f, 0.17f, 0.08f), 0f, 0.5f),
                Lit("Steel", new Color(0.68f, 0.69f, 0.71f), 1f, 0.78f),
                Lit("Rubber", new Color(0.03f, 0.03f, 0.03f), 0f, 0.18f),
                Lit("Lens", new Color(0.05f, 0.08f, 0.12f), 0.2f, 0.97f),
            };
            return s_materials;
        }

        static Material Lit(string materialName, Color color, float metallic, float smoothness)
        {
            var shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { name = "Weapon " + materialName };
            material.SetColor("_BaseColor", color);
            material.SetColor("_Color", color);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Glossiness", smoothness);
            return material;
        }

        // ---------------------------------------------------------------- recipes (metres, grip at origin, +Z forward)

        static void BuildPistol(MeshKit k, Recipe r)
        {
            int metal = (int)Part.Gunmetal, poly = (int)Part.Polymer;
            k.Box(poly, new Vector3(0f, -0.012f, -0.008f), new Vector3(0.03f, 0.105f, 0.05f), new Vector3(17f, 0f, 0f));       // grip
            k.Box(poly, new Vector3(0f, -0.068f, -0.025f), new Vector3(0.032f, 0.012f, 0.056f), new Vector3(17f, 0f, 0f));     // magazine base
            k.Box(poly, new Vector3(0f, 0.043f, 0.042f), new Vector3(0.027f, 0.02f, 0.13f));                                   // frame / dust cover
            k.Box(metal, new Vector3(0f, 0.068f, 0.038f), new Vector3(0.029f, 0.032f, 0.186f));                                // slide
            k.Box(metal, new Vector3(0.0146f, 0.07f, 0.0f), new Vector3(0.002f, 0.02f, 0.05f));                                // slide serrations
            k.Box(metal, new Vector3(-0.0146f, 0.07f, 0.0f), new Vector3(0.002f, 0.02f, 0.05f));
            k.Box(poly, new Vector3(0f, 0.016f, 0.046f), new Vector3(0.02f, 0.006f, 0.05f));                                   // trigger guard
            k.Box(poly, new Vector3(0f, 0.028f, 0.07f), new Vector3(0.02f, 0.03f, 0.006f), new Vector3(-10f, 0f, 0f));
            k.Box(metal, new Vector3(0f, 0.03f, 0.04f), new Vector3(0.006f, 0.022f, 0.006f), new Vector3(15f, 0f, 0f));        // trigger
            k.Cylinder(metal, new Vector3(0f, 0.071f, 0.131f), new Vector3(0f, 0.071f, 0.136f), 0.0065f, 0.0065f, 12);          // muzzle
            k.Box(metal, new Vector3(0f, 0.087f, 0.122f), new Vector3(0.004f, 0.006f, 0.006f));                                // front sight
            k.Box(metal, new Vector3(0f, 0.087f, -0.046f), new Vector3(0.02f, 0.006f, 0.008f));                                // rear sight
            r.Muzzle = new Vector3(0f, 0.071f, 0.14f);
            r.SupportForward = 0.01f;
            r.TwoHanded = true;
        }

        static void BuildRifle(MeshKit k, Recipe r)
        {
            int metal = (int)Part.Gunmetal, poly = (int)Part.Polymer, rubber = (int)Part.Rubber;
            k.Box(poly, new Vector3(0f, -0.03f, -0.012f), new Vector3(0.03f, 0.085f, 0.036f), new Vector3(20f, 0f, 0f));       // pistol grip
            k.Box(metal, new Vector3(0f, 0.022f, 0.035f), new Vector3(0.04f, 0.05f, 0.2f));                                    // lower receiver
            k.Box(metal, new Vector3(0f, 0.062f, 0.045f), new Vector3(0.038f, 0.034f, 0.24f));                                 // upper receiver
            k.Box(metal, new Vector3(0f, 0.083f, 0.17f), new Vector3(0.022f, 0.008f, 0.5f));                                   // top rail
            k.Cylinder(poly, new Vector3(0f, 0.058f, 0.165f), new Vector3(0f, 0.058f, 0.44f), 0.025f, 0.024f, 8);              // handguard
            k.Cylinder(metal, new Vector3(0f, 0.058f, 0.44f), new Vector3(0f, 0.058f, 0.6f), 0.0085f, 0.0085f, 12);           // barrel
            k.Cylinder(metal, new Vector3(0f, 0.058f, 0.6f), new Vector3(0f, 0.058f, 0.655f), 0.012f, 0.011f, 10);            // muzzle brake
            k.Box(metal, new Vector3(0f, 0.095f, 0.415f), new Vector3(0.006f, 0.045f, 0.012f));                                // front sight post
            k.Box(metal, new Vector3(0f, 0.098f, -0.025f), new Vector3(0.022f, 0.022f, 0.03f));                                // rear sight
            k.Box(metal, new Vector3(0f, -0.065f, 0.082f), new Vector3(0.024f, 0.15f, 0.066f), new Vector3(-12f, 0f, 0f));     // magazine
            k.Box(metal, new Vector3(0f, -0.006f, 0.03f), new Vector3(0.018f, 0.005f, 0.06f));                                 // trigger guard
            k.Box(metal, new Vector3(0f, 0.008f, 0.035f), new Vector3(0.006f, 0.02f, 0.006f), new Vector3(12f, 0f, 0f));       // trigger
            k.Cylinder(metal, new Vector3(0f, 0.052f, -0.065f), new Vector3(0f, 0.052f, -0.24f), 0.015f, 0.015f, 12);         // buffer tube
            k.Box(poly, new Vector3(0f, 0.035f, -0.235f), new Vector3(0.042f, 0.085f, 0.15f), default, new Vector2(1f, 0.7f));  // stock
            k.Box(rubber, new Vector3(0f, 0.03f, -0.314f), new Vector3(0.043f, 0.105f, 0.012f));                              // butt pad
            k.Box(metal, new Vector3(0.022f, 0.062f, 0.06f), new Vector3(0.004f, 0.022f, 0.06f));                              // ejection port cover
            r.Muzzle = new Vector3(0f, 0.058f, 0.665f);
            r.SupportForward = 0.3f;
            r.TwoHanded = true;
        }

        static void BuildShotgun(MeshKit k, Recipe r)
        {
            int metal = (int)Part.Gunmetal, wood = (int)Part.Wood, rubber = (int)Part.Rubber;
            k.Box(metal, new Vector3(0f, 0.045f, 0.085f), new Vector3(0.046f, 0.07f, 0.2f));                                   // receiver
            k.Cylinder(metal, new Vector3(0f, 0.066f, 0.18f), new Vector3(0f, 0.066f, 0.72f), 0.0115f, 0.0115f, 14);          // barrel
            k.Cylinder(metal, new Vector3(0f, 0.033f, 0.18f), new Vector3(0f, 0.033f, 0.63f), 0.0125f, 0.0125f, 14);          // magazine tube
            k.Cylinder(wood, new Vector3(0f, 0.035f, 0.29f), new Vector3(0f, 0.035f, 0.48f), 0.024f, 0.024f, 10);              // pump forend
            k.Box(metal, new Vector3(0f, 0.05f, 0.6f), new Vector3(0.012f, 0.03f, 0.02f));                                     // barrel clamp
            k.Box(metal, new Vector3(0f, 0.08f, 0.715f), new Vector3(0.004f, 0.005f, 0.004f));                                 // bead sight
            k.Box(metal, new Vector3(0f, -0.002f, 0.04f), new Vector3(0.018f, 0.005f, 0.065f));                                // trigger guard
            k.Box(metal, new Vector3(0f, 0.012f, 0.045f), new Vector3(0.006f, 0.022f, 0.006f), new Vector3(12f, 0f, 0f));
            k.Box(wood, new Vector3(0f, 0.002f, -0.045f), new Vector3(0.036f, 0.05f, 0.13f), new Vector3(-10f, 0f, 0f));       // wrist
            k.Box(wood, new Vector3(0f, -0.018f, -0.235f), new Vector3(0.042f, 0.13f, 0.27f), new Vector3(-4f, 0f, 0f), new Vector2(1f, 0.5f)); // butt
            k.Box(rubber, new Vector3(0f, -0.03f, -0.373f), new Vector3(0.044f, 0.135f, 0.016f), new Vector3(-4f, 0f, 0f));
            r.Muzzle = new Vector3(0f, 0.066f, 0.73f);
            r.SupportForward = 0.38f;
            r.TwoHanded = true;
        }

        static void BuildSniper(MeshKit k, Recipe r)
        {
            int metal = (int)Part.Gunmetal, wood = (int)Part.Wood, rubber = (int)Part.Rubber, lens = (int)Part.Lens;
            k.Box(wood, new Vector3(0f, -0.025f, -0.01f), new Vector3(0.034f, 0.08f, 0.04f), new Vector3(18f, 0f, 0f));        // grip
            k.Box(wood, new Vector3(0f, 0.022f, 0.26f), new Vector3(0.05f, 0.05f, 0.5f), default, new Vector2(0.85f, 0.8f));     // forend
            k.Box(wood, new Vector3(0f, 0.0f, -0.24f), new Vector3(0.045f, 0.13f, 0.28f), new Vector3(-3f, 0f, 0f), new Vector2(1f, 0.55f)); // butt
            k.Box(rubber, new Vector3(0f, -0.006f, -0.385f), new Vector3(0.046f, 0.135f, 0.014f), new Vector3(-3f, 0f, 0f));
            k.Cylinder(metal, new Vector3(0f, 0.055f, -0.06f), new Vector3(0f, 0.055f, 0.2f), 0.017f, 0.017f, 14);            // receiver
            k.Cylinder(metal, new Vector3(0f, 0.055f, 0.2f), new Vector3(0f, 0.055f, 0.95f), 0.012f, 0.009f, 14);             // barrel
            k.Cylinder(metal, new Vector3(0f, 0.055f, 0.95f), new Vector3(0f, 0.055f, 1.0f), 0.014f, 0.013f, 10);             // muzzle brake
            k.Box(metal, new Vector3(0.028f, 0.05f, 0.005f), new Vector3(0.035f, 0.008f, 0.008f));                             // bolt handle
            k.Box(metal, new Vector3(0.046f, 0.05f, 0.005f), new Vector3(0.014f, 0.014f, 0.014f));                             // bolt knob
            k.Cylinder(metal, new Vector3(0f, 0.11f, -0.03f), new Vector3(0f, 0.11f, 0.26f), 0.017f, 0.017f, 16);             // scope tube
            k.Cylinder(metal, new Vector3(0f, 0.11f, 0.2f), new Vector3(0f, 0.11f, 0.3f), 0.017f, 0.026f, 16);                // objective bell
            k.Cylinder(metal, new Vector3(0f, 0.11f, -0.09f), new Vector3(0f, 0.11f, -0.03f), 0.021f, 0.018f, 16);            // eyepiece
            k.Cylinder(lens, new Vector3(0f, 0.11f, 0.298f), new Vector3(0f, 0.11f, 0.301f), 0.023f, 0.023f, 16);
            k.Cylinder(metal, new Vector3(0f, 0.11f, 0.05f), new Vector3(0f, 0.133f, 0.05f), 0.007f, 0.007f, 8);              // turret
            k.Box(metal, new Vector3(0f, 0.08f, 0.02f), new Vector3(0.026f, 0.03f, 0.022f));                                   // rings
            k.Box(metal, new Vector3(0f, 0.08f, 0.15f), new Vector3(0.026f, 0.03f, 0.022f));
            k.Box(metal, new Vector3(0f, -0.004f, 0.03f), new Vector3(0.018f, 0.005f, 0.06f));                                 // trigger guard
            k.Cylinder(metal, new Vector3(0.012f, 0.0f, 0.46f), new Vector3(0.012f, -0.02f, 0.25f), 0.005f, 0.005f, 6);       // folded bipod
            k.Cylinder(metal, new Vector3(-0.012f, 0.0f, 0.46f), new Vector3(-0.012f, -0.02f, 0.25f), 0.005f, 0.005f, 6);
            r.Muzzle = new Vector3(0f, 0.055f, 1.01f);
            r.SupportForward = 0.3f;
            r.TwoHanded = true;
        }

        static void BuildSmg(MeshKit k, Recipe r)
        {
            int metal = (int)Part.Gunmetal, poly = (int)Part.Polymer, rubber = (int)Part.Rubber;
            k.Box(poly, new Vector3(0f, -0.03f, -0.005f), new Vector3(0.03f, 0.085f, 0.036f), new Vector3(15f, 0f, 0f));       // grip
            k.Cylinder(metal, new Vector3(0f, 0.058f, -0.07f), new Vector3(0f, 0.058f, 0.24f), 0.022f, 0.022f, 14);           // receiver
            k.Box(metal, new Vector3(0f, 0.02f, 0.03f), new Vector3(0.034f, 0.035f, 0.14f));                                   // trigger group
            k.Box(metal, new Vector3(0f, -0.04f, 0.12f), new Vector3(0.022f, 0.14f, 0.034f), new Vector3(-16f, 0f, 0f));       // curved magazine
            k.Box(poly, new Vector3(0f, 0.045f, 0.255f), new Vector3(0.046f, 0.042f, 0.12f));                                  // handguard
            k.Cylinder(metal, new Vector3(0f, 0.058f, 0.24f), new Vector3(0f, 0.058f, 0.36f), 0.009f, 0.009f, 12);            // barrel
            k.Cylinder(metal, new Vector3(0f, 0.095f, 0.3f), new Vector3(0f, 0.095f, 0.312f), 0.012f, 0.012f, 10);            // front sight ring
            k.Box(metal, new Vector3(0f, 0.085f, 0.305f), new Vector3(0.006f, 0.02f, 0.008f));
            k.Cylinder(metal, new Vector3(0f, 0.093f, -0.05f), new Vector3(0f, 0.093f, -0.03f), 0.012f, 0.012f, 10);          // rear drum sight
            k.Cylinder(metal, new Vector3(0.016f, 0.05f, -0.07f), new Vector3(0.016f, 0.045f, -0.27f), 0.004f, 0.004f, 6);    // stock rails
            k.Cylinder(metal, new Vector3(-0.016f, 0.05f, -0.07f), new Vector3(-0.016f, 0.045f, -0.27f), 0.004f, 0.004f, 6);
            k.Box(rubber, new Vector3(0f, 0.03f, -0.275f), new Vector3(0.045f, 0.09f, 0.014f));                               // butt plate
            k.Box(metal, new Vector3(0f, -0.004f, 0.035f), new Vector3(0.018f, 0.005f, 0.05f));                                // trigger guard
            r.Muzzle = new Vector3(0f, 0.058f, 0.37f);
            r.SupportForward = 0.24f;
            r.TwoHanded = true;
        }

        static void BuildKnife(MeshKit k, Recipe r)
        {
            int steel = (int)Part.Steel, rubber = (int)Part.Rubber;
            k.Box(rubber, new Vector3(0f, 0f, -0.01f), new Vector3(0.024f, 0.03f, 0.115f), default, new Vector2(0.9f, 0.9f)); // handle
            k.Box(steel, new Vector3(0f, 0f, 0.052f), new Vector3(0.05f, 0.012f, 0.008f));                                     // guard
            k.Box(steel, new Vector3(0f, 0.004f, 0.145f), new Vector3(0.004f, 0.032f, 0.18f), default, new Vector2(0.6f, 0.08f)); // blade
            k.Box(steel, new Vector3(0f, 0f, -0.072f), new Vector3(0.026f, 0.032f, 0.01f));                                    // pommel
            r.Muzzle = new Vector3(0f, 0f, 0.24f);
            r.SupportForward = 0f;
            r.TwoHanded = false;
        }

        static void BuildAxe(MeshKit k, Recipe r)
        {
            int wood = (int)Part.Wood, steel = (int)Part.Steel, metal = (int)Part.Gunmetal;
            k.Cylinder(wood, new Vector3(0f, 0f, -0.14f), new Vector3(0f, 0f, 0.58f), 0.017f, 0.015f, 10);                    // handle
            k.Box(metal, new Vector3(0f, 0.025f, 0.53f), new Vector3(0.03f, 0.07f, 0.075f));                                   // eye
            k.Box(steel, new Vector3(0f, 0.105f, 0.53f), new Vector3(0.026f, 0.11f, 0.075f), new Vector3(-90f, 0f, 0f), new Vector2(0.15f, 1.6f)); // bit
            k.Box(metal, new Vector3(0f, -0.025f, 0.53f), new Vector3(0.03f, 0.035f, 0.06f));                                  // poll
            r.Muzzle = new Vector3(0f, 0.16f, 0.53f);
            r.SupportForward = 0f;
            r.TwoHanded = false;
        }

        static void BuildBat(MeshKit k, Recipe r)
        {
            int wood = (int)Part.Wood, rubber = (int)Part.Rubber;
            k.Cylinder(rubber, new Vector3(0f, 0f, -0.13f), new Vector3(0f, 0f, 0.12f), 0.0145f, 0.0145f, 12);                // taped handle
            k.Cylinder(wood, new Vector3(0f, 0f, 0.12f), new Vector3(0f, 0f, 0.42f), 0.0145f, 0.03f, 14);                     // taper
            k.Cylinder(wood, new Vector3(0f, 0f, 0.42f), new Vector3(0f, 0f, 0.72f), 0.03f, 0.034f, 14);                      // barrel
            k.Cylinder(wood, new Vector3(0f, 0f, -0.145f), new Vector3(0f, 0f, -0.13f), 0.022f, 0.022f, 12);                  // knob
            r.Muzzle = new Vector3(0f, 0f, 0.7f);
            r.SupportForward = 0f;
            r.TwoHanded = false;
        }

        // ---------------------------------------------------------------- mesh assembly

        sealed class MeshKit
        {
            readonly List<Vector3> _vertices = new List<Vector3>();
            readonly List<Vector3> _normals = new List<Vector3>();
            readonly List<Vector2> _uvs = new List<Vector2>();
            readonly List<int>[] _triangles;

            public MeshKit(int submeshes)
            {
                _triangles = new List<int>[submeshes];
                for (int i = 0; i < submeshes; i++) _triangles[i] = new List<int>();
            }

            /// <param name="taper">Scale of the +Z face relative to the -Z face (x, y). Zero = no taper.</param>
            public void Box(int sub, Vector3 center, Vector3 size, Vector3 euler = default, Vector2 taper = default)
            {
                Quaternion rotation = Quaternion.Euler(euler);
                Vector3 h = size * 0.5f;
                float tx = taper.x > 0f ? taper.x : 1f, ty = taper.y > 0f ? taper.y : 1f;
                Vector3 P(int ix, int iy, int iz)
                {
                    float sx = iz == 1 ? tx : 1f, sy = iz == 1 ? ty : 1f;
                    return center + rotation * new Vector3((ix * 2 - 1) * h.x * sx, (iy * 2 - 1) * h.y * sy, (iz * 2 - 1) * h.z);
                }
                Quad(sub, center, P(0, 0, 1), P(1, 0, 1), P(1, 1, 1), P(0, 1, 1));
                Quad(sub, center, P(0, 0, 0), P(0, 1, 0), P(1, 1, 0), P(1, 0, 0));
                Quad(sub, center, P(1, 0, 0), P(1, 1, 0), P(1, 1, 1), P(1, 0, 1));
                Quad(sub, center, P(0, 0, 0), P(0, 0, 1), P(0, 1, 1), P(0, 1, 0));
                Quad(sub, center, P(0, 1, 0), P(0, 1, 1), P(1, 1, 1), P(1, 1, 0));
                Quad(sub, center, P(0, 0, 0), P(1, 0, 0), P(1, 0, 1), P(0, 0, 1));
            }

            public void Cylinder(int sub, Vector3 a, Vector3 b, float radiusA, float radiusB, int segments)
            {
                Vector3 axis = (b - a).normalized;
                Vector3 u = Vector3.Cross(axis, Mathf.Abs(axis.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                Vector3 v = Vector3.Cross(axis, u);
                int start = _vertices.Count;
                for (int i = 0; i <= segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    Vector3 radial = u * Mathf.Cos(angle) + v * Mathf.Sin(angle);
                    // Normal tilts with the taper so cones shade correctly.
                    Vector3 normal = (radial + axis * ((radiusA - radiusB) / Mathf.Max(1e-4f, Vector3.Distance(a, b)))).normalized;
                    _vertices.Add(a + radial * radiusA); _normals.Add(normal); _uvs.Add(new Vector2(i / (float)segments, 0f));
                    _vertices.Add(b + radial * radiusB); _normals.Add(normal); _uvs.Add(new Vector2(i / (float)segments, 1f));
                }
                var tris = _triangles[sub];
                for (int i = 0; i < segments; i++)
                {
                    int i0 = start + i * 2, i1 = i0 + 1, i2 = i0 + 2, i3 = i0 + 3;
                    Vector3 faceNormal = Vector3.Cross(_vertices[i1] - _vertices[i0], _vertices[i2] - _vertices[i0]);
                    Vector3 outward = (_vertices[i0] + _vertices[i2]) * 0.5f - a;
                    outward -= axis * Vector3.Dot(outward, axis);
                    if (Vector3.Dot(faceNormal, outward) >= 0f) { tris.Add(i0); tris.Add(i1); tris.Add(i2); tris.Add(i2); tris.Add(i1); tris.Add(i3); }
                    else { tris.Add(i0); tris.Add(i2); tris.Add(i1); tris.Add(i2); tris.Add(i3); tris.Add(i1); }
                }
                Cap(sub, a, -axis, u, v, radiusA, segments);
                Cap(sub, b, axis, u, v, radiusB, segments);
            }

            void Cap(int sub, Vector3 center, Vector3 normal, Vector3 u, Vector3 v, float radius, int segments)
            {
                int centerIndex = _vertices.Count;
                _vertices.Add(center); _normals.Add(normal); _uvs.Add(new Vector2(0.5f, 0.5f));
                for (int i = 0; i <= segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    _vertices.Add(center + (u * Mathf.Cos(angle) + v * Mathf.Sin(angle)) * radius);
                    _normals.Add(normal);
                    _uvs.Add(new Vector2(0.5f + Mathf.Cos(angle) * 0.5f, 0.5f + Mathf.Sin(angle) * 0.5f));
                }
                var tris = _triangles[sub];
                for (int i = 0; i < segments; i++)
                {
                    int i1 = centerIndex + 1 + i, i2 = i1 + 1;
                    Vector3 faceNormal = Vector3.Cross(_vertices[i1] - center, _vertices[i2] - center);
                    if (Vector3.Dot(faceNormal, normal) >= 0f) { tris.Add(centerIndex); tris.Add(i1); tris.Add(i2); }
                    else { tris.Add(centerIndex); tris.Add(i2); tris.Add(i1); }
                }
            }

            void Quad(int sub, Vector3 bodyCenter, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (Vector3.Dot(normal, (a + b + c + d) * 0.25f - bodyCenter) < 0f)
                {
                    (b, d) = (d, b);
                    normal = -normal;
                }
                normal.Normalize();
                int start = _vertices.Count;
                _vertices.Add(a); _vertices.Add(b); _vertices.Add(c); _vertices.Add(d);
                for (int i = 0; i < 4; i++) _normals.Add(normal);
                _uvs.Add(new Vector2(0f, 0f)); _uvs.Add(new Vector2(1f, 0f)); _uvs.Add(new Vector2(1f, 1f)); _uvs.Add(new Vector2(0f, 1f));
                var tris = _triangles[sub];
                tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
                tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
            }

            /// <summary>Only submeshes with triangles are kept; <paramref name="used"/> lists their materials in order.</summary>
            public Mesh Build(string meshName, Material[] palette, out Material[] used)
            {
                var mesh = new Mesh { name = "Weapon_" + meshName };
                mesh.SetVertices(_vertices);
                mesh.SetNormals(_normals);
                mesh.SetUVs(0, _uvs);
                var materials = new List<Material>();
                var submeshes = new List<List<int>>();
                for (int i = 0; i < _triangles.Length; i++)
                {
                    if (_triangles[i].Count == 0) continue;
                    submeshes.Add(_triangles[i]);
                    materials.Add(palette[i]);
                }
                mesh.subMeshCount = submeshes.Count;
                for (int i = 0; i < submeshes.Count; i++) mesh.SetTriangles(submeshes[i], i);
                mesh.RecalculateBounds();
                used = materials.ToArray();
                return mesh;
            }
        }
    }
}
