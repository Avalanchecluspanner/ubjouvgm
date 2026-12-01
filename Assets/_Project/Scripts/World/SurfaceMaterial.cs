using UnityEngine;

namespace Game.World
{
    public enum SurfaceMaterial : byte { Concrete, Drywall, Wood, Glass, Metal, Sandbag, Fabric }

    public readonly struct SurfaceProperties
    {
        /// <summary>Metres of flesh-equivalent penetration a round spends per metre of this material.</summary>
        public readonly float Resistance;
        /// <summary>Scales weapon damage into structural damage. 0 = indestructible.</summary>
        public readonly float StructuralFactor;
        public readonly Color DustColor;
        public readonly bool Sparks;

        public SurfaceProperties(float resistance, float structural, Color dust, bool sparks)
        {
            Resistance = resistance;
            StructuralFactor = structural;
            DustColor = dust;
            Sparks = sparks;
        }
    }

    /// <summary>
    /// Penetration and break-up rules per material. Tuned so that a 5.56 rifle round (0.7 penetration) passes
    /// drywall, wood and glass but never 30 cm of concrete, and a 1.1 m × 1.2 m concrete panel needs 5 rifle rounds.
    /// </summary>
    public static class SurfaceTable
    {
        static readonly SurfaceProperties[] s_table =
        {
            new SurfaceProperties(25f, 0.5f, new Color(0.56f, 0.55f, 0.52f), false), // Concrete
            new SurfaceProperties(1.2f, 1.0f, new Color(0.86f, 0.85f, 0.82f), false), // Drywall
            new SurfaceProperties(3f, 0.8f, new Color(0.46f, 0.31f, 0.18f), false),    // Wood
            new SurfaceProperties(1f, 5f, new Color(0.8f, 0.9f, 0.95f), false),        // Glass
            new SurfaceProperties(40f, 0.3f, new Color(0.35f, 0.35f, 0.36f), true),    // Metal
            new SurfaceProperties(6f, 0f, new Color(0.62f, 0.53f, 0.38f), false),      // Sandbag
            new SurfaceProperties(0.5f, 0f, new Color(0.3f, 0.3f, 0.34f), false),      // Fabric
        };

        public static SurfaceProperties Get(SurfaceMaterial material) => s_table[(int)material];

        /// <summary>Structural damage of one hit: punchier, more penetrating rounds wreck more material.</summary>
        public static float StructuralDamage(SurfaceMaterial material, float weaponDamage, float penetrationPower) =>
            weaponDamage * (0.4f + penetrationPower) * Get(material).StructuralFactor;
    }
}
