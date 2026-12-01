using System.Collections.Generic;
using UnityEngine;

namespace Game.Damage
{
    /// <summary>Armor that covers the hit region, resolved for one wound type.</summary>
    public struct ArmorHit
    {
        public int PieceIndex;
        public float Rating;
        public float Effectiveness;
        public float Absorption;
        public float BluntTransfer;
        public float RicochetCos;
        public float DurabilityFraction;
        public float DurabilityLossPerDamage;

        public bool IsValid => PieceIndex >= 0;
        public static ArmorHit None => new ArmorHit { PieceIndex = -1 };
    }

    /// <summary>Worn armor with per-instance durability. Optional on a character.</summary>
    [DisallowMultipleComponent]
    public sealed class ArmorLoadout : MonoBehaviour
    {
        [SerializeField] List<ArmorDefinition> pieces = new List<ArmorDefinition>();

        readonly List<float> _durability = new List<float>();

        public IReadOnlyList<ArmorDefinition> Pieces => pieces;

        void Awake() => SyncDurability();

        public void Equip(ArmorDefinition piece)
        {
            if (piece == null) return;
            SyncDurability();
            pieces.Add(piece);
            _durability.Add(piece.MaxDurability);
        }

        public void Unequip(ArmorDefinition piece)
        {
            SyncDurability();
            int index = pieces.IndexOf(piece);
            if (index < 0) return;
            pieces.RemoveAt(index);
            _durability.RemoveAt(index);
        }

        public float GetDurability01(int index)
        {
            SyncDurability();
            return _durability[index] / pieces[index].MaxDurability;
        }

        public void RestoreDurability()
        {
            for (int i = 0; i < _durability.Count; i++) _durability[i] = pieces[i] != null ? pieces[i].MaxDurability : 0f;
        }

        /// <summary>Picks the covering piece with the highest effective stopping power.</summary>
        public bool TryGetArmor(BodyRegion region, WoundType wound, out ArmorHit hit)
        {
            SyncDurability();
            hit = ArmorHit.None;
            float best = 0f;
            for (int i = 0; i < pieces.Count; i++)
            {
                var piece = pieces[i];
                if (piece == null || !piece.Coverage.Contains(region)) continue;

                float durability01 = _durability[i] / piece.MaxDurability;
                if (durability01 <= 0f) continue;

                float effectiveness = piece.GetEffectiveness(wound);
                float score = Mathf.Max(piece.Rating, 0.0001f) * effectiveness * durability01;
                if (score <= best) continue;

                best = score;
                hit = new ArmorHit
                {
                    PieceIndex = i,
                    Rating = piece.Rating,
                    Effectiveness = effectiveness,
                    Absorption = piece.Absorption,
                    BluntTransfer = piece.BluntTransfer,
                    RicochetCos = Mathf.Cos(piece.RicochetAngle * Mathf.Deg2Rad),
                    DurabilityFraction = durability01,
                    DurabilityLossPerDamage = piece.DurabilityLossPerDamage,
                };
            }
            return hit.IsValid;
        }

        public void ApplyWear(int index, float amount)
        {
            SyncDurability();
            if (index < 0 || index >= _durability.Count) return;
            _durability[index] = Mathf.Max(0f, _durability[index] - amount);
        }

        // Inspector edits can change the piece list outside Equip/Unequip.
        void SyncDurability()
        {
            while (_durability.Count < pieces.Count)
            {
                var piece = pieces[_durability.Count];
                _durability.Add(piece != null ? piece.MaxDurability : 0f);
            }
            if (_durability.Count > pieces.Count) _durability.RemoveRange(pieces.Count, _durability.Count - pieces.Count);
        }
    }
}
