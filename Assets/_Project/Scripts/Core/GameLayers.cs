using UnityEngine;

namespace Game.Core
{
    /// <summary>
    /// Fixed layer indices so code never depends on layer names being set up.
    /// Character = CharacterController capsules. Hitbox = per-bone ragdoll colliders. Gib = detached parts.
    /// </summary>
    public static class GameLayers
    {
        public const int Character = 8;
        public const int Hitbox = 9;
        public const int Gib = 10;

        const int BuiltinIgnored = (1 << 1) | (1 << 2) | (1 << 4) | (1 << 5); // TransparentFX, IgnoreRaycast, Water, UI

        /// <summary>Static world and props: what blood sticks to and cameras collide with.</summary>
        public const int WorldMask = ~(BuiltinIgnored | (1 << Character) | (1 << Hitbox) | (1 << Gib));

        /// <summary>What bullets and blades hit: world, hit zones and gibs, never the movement capsules.</summary>
        public const int BulletMask = ~(BuiltinIgnored | (1 << Character));

        public const int HitboxMask = 1 << Hitbox;

        public static readonly string[] Names = { "Character", "Hitbox", "Gib" };

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        public static void ApplyCollisionMatrix()
        {
            // Movement capsules must not push against bone colliders (their own or a corpse's).
            Physics.IgnoreLayerCollision(Character, Hitbox, true);
            Physics.IgnoreLayerCollision(Character, Gib, true);
            Physics.IgnoreLayerCollision(Hitbox, Hitbox, false);
            Physics.IgnoreLayerCollision(Hitbox, Gib, false);

            // 60 Hz physics keeps fast ragdoll impacts from tunnelling; enforced here so it never depends on
            // what the project's Time settings happen to be.
            if (Application.isPlaying)
            {
                Time.fixedDeltaTime = 1f / 60f;
                Time.maximumDeltaTime = 0.05f;
            }
        }
    }
}
