using System;
using UnityEngine;

namespace Game.Damage
{
    public enum RagdollTakeover : byte
    {
        /// <summary>Animate, then hand over to physics after <c>ragdollDelay</c>.</summary>
        AfterDelay,
        /// <summary>Skip the animation (explosions, huge impulses).</summary>
        Immediate,
        /// <summary>Keep animating (crawl, writhe) until the character is actually Dead.</summary>
        OnDeath,
    }

    /// <summary>
    /// Maps (vital state, hit region, wound type) → death/dying animation and ragdoll hand-off timing.
    /// The most specific matching entry wins; ties are broken by weighted random for variety.
    /// </summary>
    [CreateAssetMenu(menuName = "Game/Damage/Death Reaction Table", fileName = "DeathReactions")]
    public sealed class DeathReactionTable : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string name;
            [Tooltip("Dying or Dead.")]
            public VitalState state = VitalState.Dead;
            public BodyRegionMask regions = BodyRegionMask.All;
            public WoundTypeMask wounds = WoundTypeMask.All;
            [Tooltip("Animator state name on the reaction layer.")]
            public string animatorState;
            [Min(0f)] public float crossFade = 0.1f;
            public RagdollTakeover takeover = RagdollTakeover.AfterDelay;
            [Min(0f)] public float ragdollDelay = 0.8f;
            [Min(0f)] public float weight = 1f;

            [NonSerialized] int _stateHash;
            public int StateHash
            {
                get
                {
                    if (_stateHash == 0 && !string.IsNullOrEmpty(animatorState)) _stateHash = Animator.StringToHash(animatorState);
                    return _stateHash;
                }
            }

            // Fewer set bits = narrower match = more specific.
            public int Breadth => DamageEnumUtil.CountBits((int)regions) + DamageEnumUtil.CountBits((int)wounds);

            public bool Matches(VitalState s, BodyRegion region, WoundType wound) =>
                state == s && regions.Contains(region) && wounds.Contains(wound);
        }

        [SerializeField] Entry[] entries = Array.Empty<Entry>();

        public Entry Select(VitalState state, BodyRegion region, WoundType wound)
        {
            int bestBreadth = int.MaxValue;
            float totalWeight = 0f;
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                if (e == null || !e.Matches(state, region, wound)) continue;
                int breadth = e.Breadth;
                if (breadth < bestBreadth) { bestBreadth = breadth; totalWeight = 0f; }
                if (breadth == bestBreadth) totalWeight += Mathf.Max(0.0001f, e.weight);
            }
            if (bestBreadth == int.MaxValue) return null;

            float pick = UnityEngine.Random.value * totalWeight;
            Entry last = null;
            for (int i = 0; i < entries.Length; i++)
            {
                var e = entries[i];
                if (e == null || e.Breadth != bestBreadth || !e.Matches(state, region, wound)) continue;
                last = e;
                pick -= Mathf.Max(0.0001f, e.weight);
                if (pick <= 0f) return e;
            }
            return last;
        }

        void Reset() => PopulateDefaults();

        [ContextMenu("Populate Defaults")]
        public void PopulateDefaults()
        {
            // Placeholder state names: create matching states on the Animator's reaction layer.
            entries = new[]
            {
                new Entry { name = "Headshot", regions = BodyRegionMask.Head | BodyRegionMask.Neck, wounds = WoundTypeMask.Puncture,
                            animatorState = "Death_Headshot", ragdollDelay = 0.25f },
                new Entry { name = "Blown apart", wounds = WoundTypeMask.Explosive, takeover = RagdollTakeover.Immediate },
                new Entry { name = "Clutch chest", state = VitalState.Dying, regions = BodyRegionMask.UpperTorso | BodyRegionMask.LowerTorso,
                            animatorState = "Dying_ClutchChest", takeover = RagdollTakeover.OnDeath },
                new Entry { name = "Crawl", state = VitalState.Dying, regions = BodyRegionMask.LegLeft | BodyRegionMask.LegRight | BodyRegionMask.Pelvis,
                            animatorState = "Dying_Crawl", takeover = RagdollTakeover.OnDeath },
                new Entry { name = "Burning", state = VitalState.Dying, wounds = WoundTypeMask.Fire,
                            animatorState = "Dying_Burning", ragdollDelay = 3f },
                new Entry { name = "Generic dying", state = VitalState.Dying, animatorState = "Dying_Generic", ragdollDelay = 1.5f },
                new Entry { name = "Generic death", animatorState = "Death_Generic", ragdollDelay = 0.9f },
            };
        }
    }
}
