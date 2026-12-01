using Game.Damage;
using Game.Weapons;
using UnityEditor;
using UnityEngine;

namespace Game.Editor
{
    /// <summary>
    /// Creates every ScriptableObject the game needs, pre-filled with tuned starting values.
    /// Idempotent: existing assets are loaded, never overwritten (your tuning is safe).
    /// </summary>
    public static class DataAssetFactory
    {
        public const string DataRoot = "Assets/_Project/Data";
        public const string DamageFolder = DataRoot + "/Damage";
        public const string WoundFolder = DamageFolder + "/Wounds";
        public const string ArmorFolder = DamageFolder + "/Armor";
        public const string WeaponFolder = DataRoot + "/Weapons";

        public sealed class DataSet
        {
            public DamageSettings Damage;
            public BodyDefinition HumanBody;
            public DeathReactionTable DeathReactions;
            public ArmorDefinition SoftVest;
            public ArmorDefinition Helmet;
            public WeaponProfile[] Weapons;
        }

        [MenuItem("Game/Setup/1. Create Default Data Assets", priority = 1)]
        public static void CreateMenu()
        {
            var set = CreateAll();
            Selection.activeObject = set.Damage;
            EditorGUIUtility.PingObject(set.Damage);
            Debug.Log($"Data assets ready under {DataRoot}.");
        }

        public static DataSet CreateAll()
        {
            EnsureFolder(DataRoot);
            EnsureFolder(DamageFolder);
            EnsureFolder(WoundFolder);
            EnsureFolder(ArmorFolder);
            EnsureFolder(WeaponFolder);

            var profiles = new WoundProfile[DamageEnumUtil.WoundTypeCount];
            for (int i = 0; i < profiles.Length; i++)
            {
                var type = (WoundType)i;
                profiles[i] = LoadOrCreate<WoundProfile>($"{WoundFolder}/Wound_{type}.asset", p => p.ApplyDefaults(type));
            }

            var set = new DataSet
            {
                Damage = LoadOrCreate<DamageSettings>($"{DamageFolder}/DamageSettings.asset", s => s.SetProfiles(profiles)),
                HumanBody = LoadOrCreate<BodyDefinition>($"{DamageFolder}/Body_Human.asset", b => b.PopulateHumanDefaults()),
                DeathReactions = LoadOrCreate<DeathReactionTable>($"{DamageFolder}/DeathReactions.asset", t => t.PopulateDefaults()),
                SoftVest = LoadOrCreate<ArmorDefinition>($"{ArmorFolder}/Armor_SoftVest.asset",
                    a => a.Configure(BodyRegionMask.UpperTorso | BodyRegionMask.LowerTorso, 0.4f, 0.3f, 0.25f)),
                Helmet = LoadOrCreate<ArmorDefinition>($"{ArmorFolder}/Armor_Helmet.asset",
                    a => a.Configure(BodyRegionMask.Head, 0.5f, 0.35f, 0.3f)),
                Weapons = CreateWeapons(),
            };
            AssetDatabase.SaveAssets();
            return set;
        }

        static WeaponProfile[] CreateWeapons()
        {
            var yellow = new Color(1f, 0.85f, 0.4f);
            var orange = new Color(1f, 0.6f, 0.2f);
            return new[]
            {
                //                                       name        class                 mode            dmg   wound              imp   effR  maxR   vel    grav pel spread pen   rpm  mag reload bleed
                Weapon("Pistol",  w => w.Configure("Pistol 9mm",   WeaponClass.Pistol,  FireMode.Single, 35f, WoundType.Puncture,  40f,  50f, 250f,  370f, 1f, 1, 0.6f,  0.35f, 400f, 15, 1.6f, 1.0f, yellow)),
                Weapon("Rifle",   w => w.Configure("Rifle 5.56",   WeaponClass.Rifle,   FireMode.Auto,   45f, WoundType.Puncture,  70f, 300f, 800f,  940f, 1f, 1, 0.25f, 0.70f, 750f, 30, 2.2f, 1.0f, yellow)),
                Weapon("Shotgun", w => w.Configure("Shotgun 12ga", WeaponClass.Shotgun, FireMode.Single, 14f, WoundType.Puncture,  25f,  25f,  80f,  400f, 1f, 9, 4f,    0.20f,  70f,  6, 3.0f, 1.2f, orange)),
                Weapon("Sniper",  w => w.Configure("Sniper .308",  WeaponClass.Sniper,  FireMode.Single,110f, WoundType.Puncture, 150f, 800f,1200f,  820f, 1f, 1, 0.05f, 1.20f,  40f,  5, 2.8f, 1.0f, yellow)),
                Weapon("SMG",     w => w.Configure("SMG 9mm",      WeaponClass.SMG,     FireMode.Auto,   26f, WoundType.Puncture,  30f,  40f, 200f,  360f, 1f, 1, 1.2f,  0.30f, 900f, 30, 2.0f, 1.0f, yellow)),
                Weapon("Knife",   w => w.Configure("Knife",        WeaponClass.Melee,   FireMode.Melee,  30f, WoundType.Puncture,  10f,   0f, 1.8f, 1000f, 0f, 1, 0f,    0.15f, 120f,  1, 0f,   1.5f)),
                Weapon("Axe",     w => w.Configure("Axe",          WeaponClass.Melee,   FireMode.Melee,  60f, WoundType.Incision,  80f,   0f, 2.0f, 1000f, 0f, 1, 0f,    0.40f,  50f,  1, 0f,   1.3f)),
                Weapon("Bat",     w => w.Configure("Baseball Bat", WeaponClass.Melee,   FireMode.Melee,  40f, WoundType.Blunt,    120f,   0f, 2.0f, 1000f, 0f, 1, 0f,    0f,     70f,  1, 0f,   1.0f)),
            };
        }

        static WeaponProfile Weapon(string file, System.Action<WeaponProfile> init) =>
            LoadOrCreate($"{WeaponFolder}/Weapon_{file}.asset", init);

        static T LoadOrCreate<T>(string path, System.Action<T> init) where T : ScriptableObject
        {
            var existing = AssetDatabase.LoadAssetAtPath<T>(path);
            if (existing != null) return existing;
            var asset = ScriptableObject.CreateInstance<T>();
            init(asset);
            AssetDatabase.CreateAsset(asset, path);
            return asset;
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            int slash = path.LastIndexOf('/');
            string parent = path.Substring(0, slash);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, path.Substring(slash + 1));
        }
    }
}
