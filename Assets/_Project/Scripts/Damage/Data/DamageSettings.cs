using System;
using UnityEngine;

namespace Game.Damage
{
    /// <summary>Project-wide damage rules: the wound profile used for each wound type.</summary>
    [CreateAssetMenu(menuName = "Game/Damage/Damage Settings", fileName = "DamageSettings")]
    public sealed class DamageSettings : ScriptableObject
    {
        [SerializeField] WoundProfile[] woundProfiles = Array.Empty<WoundProfile>();

        [NonSerialized] WoundProfile[] _byType;

        public WoundProfile GetProfile(WoundType type)
        {
            if (_byType == null) BuildLookup();
            var profile = _byType[(int)type];
            if (profile == null)
            {
                // Keep the game running with sane values rather than throwing mid-combat.
                Debug.LogWarning($"{name}: no WoundProfile for {type}; using built-in defaults.", this);
                profile = WoundProfile.CreateDefault(type);
                _byType[(int)type] = profile;
            }
            return profile;
        }

        public void SetProfiles(params WoundProfile[] profiles)
        {
            woundProfiles = profiles;
            _byType = null;
        }

        public static DamageSettings CreateDefault()
        {
            var settings = CreateInstance<DamageSettings>();
            settings.name = "DefaultDamageSettings";
            var profiles = new WoundProfile[DamageEnumUtil.WoundTypeCount];
            for (int i = 0; i < profiles.Length; i++) profiles[i] = WoundProfile.CreateDefault((WoundType)i);
            settings.SetProfiles(profiles);
            return settings;
        }

        void BuildLookup()
        {
            _byType = new WoundProfile[DamageEnumUtil.WoundTypeCount];
            if (woundProfiles == null) return;
            foreach (var profile in woundProfiles)
                if (profile != null) _byType[(int)profile.WoundType] = profile;
        }

        void OnEnable() => _byType = null;
        void OnValidate() => _byType = null;
    }
}
