using System.IO;
using Game.Gore;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>Bakes the 4096 blood atlas to disk and creates the four blood materials.</summary>
    public static class GoreAssetBuilder
    {
        const string Folder = ProjectSetup.GeneratedFolder + "/Blood";
        const string AtlasPath = Folder + "/BloodAtlas.png";

        public sealed class Assets
        {
            public Texture2D Atlas;
            public Material Decals, Pools, Droplets, Mist;
        }

        [MenuItem("Game/Gore/Rebuild Blood Atlas And Materials", priority = 40)]
        static void Rebuild()
        {
            AssetDatabase.DeleteAsset(AtlasPath);
            Ensure();
        }

        public static Assets Ensure()
        {
            ProjectSetup.EnsureFolder(Folder);
            var assets = new Assets { Atlas = EnsureAtlas() };

            var surface = Shader.Find("Game/Blood Surface");
            var particle = Shader.Find("Game/Blood Particle");
            assets.Decals = EnsureMaterial("BloodDecals", surface, m =>
            {
                m.mainTexture = assets.Atlas;
                m.renderQueue = 2900;
            });
            assets.Pools = EnsureMaterial("BloodPools", surface, m =>
            {
                m.mainTexture = assets.Atlas;
                m.renderQueue = 2899;
                // Pools stay glossy for a quarter of an hour: a room full of them reads as a red mirror.
                m.SetFloat("_DryTime", 900f);
                m.SetFloat("_WetSmoothness", 0.97f);
                m.SetFloat("_Opacity", 0.97f);
            });
            assets.Droplets = EnsureMaterial("BloodDroplets", particle, m => m.mainTexture = EnsureDot("BloodDot", 64, 0.6f));
            assets.Mist = EnsureMaterial("BloodMist", particle, m => m.mainTexture = EnsureDot("BloodMistPuff", 128, 0f));
            AssetDatabase.SaveAssets();
            return assets;
        }

        static Texture2D EnsureAtlas()
        {
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
            if (existing != null) return existing;

            var generated = BloodAtlas.Generate(4096);
            File.WriteAllBytes(AtlasPath, generated.EncodeToPNG());
            Object.DestroyImmediate(generated);
            AssetDatabase.ImportAsset(AtlasPath);

            var importer = (TextureImporter)AssetImporter.GetAtPath(AtlasPath);
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = false;
            importer.alphaSource = TextureImporterAlphaSource.FromInput;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 4;
            importer.maxTextureSize = 4096;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(AtlasPath);
        }

        static Texture2D EnsureDot(string name, int size, float hardness)
        {
            string path = $"{Folder}/{name}.asset";
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (texture != null) return texture;
            texture = BloodAtlas.GenerateSoftDot(size, hardness);
            AssetDatabase.CreateAsset(texture, path);
            return texture;
        }

        static Material EnsureMaterial(string name, Shader shader, System.Action<Material> configure)
        {
            string path = $"{Folder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            if (shader == null)
            {
                Debug.LogError($"Shader for {name} not found; check Assets/_Project/Shaders for compile errors.");
                return null;
            }
            material = new Material(shader);
            configure(material);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
