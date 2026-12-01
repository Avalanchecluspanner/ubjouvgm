using UnityEngine;

namespace Carl.Core
{
    /// <summary>A destructible surface broke; anything attached to its volume (decals, nav mesh) should update.</summary>
    public struct SurfaceBrokenEvent
    {
        public Bounds Bounds;
        public GameObject Surface;
    }

    /// <summary>A loud event (gunshot, explosion, breaking glass) that AI can hear.</summary>
    public struct NoiseEvent
    {
        public Vector3 Position;
        public float Radius;
        public GameObject Source;
        public int Faction;
    }
}
