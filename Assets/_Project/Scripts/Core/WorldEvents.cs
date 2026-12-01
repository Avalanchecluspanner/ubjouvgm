using UnityEngine;

namespace Game.Core
{
    /// <summary>A wall panel, window or vehicle was destroyed. Blood on it must go with it.</summary>
    public struct SurfaceBrokenEvent
    {
        public Bounds Bounds;
        public GameObject Surface;
    }

    /// <summary>Something loud happened (gunshot, explosion). AI within <see cref="Radius"/> hears it.</summary>
    public struct NoiseEvent
    {
        public Vector3 Position;
        public float Radius;
        public GameObject Source;
    }
}
