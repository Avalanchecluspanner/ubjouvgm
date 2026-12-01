using UnityEngine;

namespace Carl.Core
{
    /// <summary>
    /// Layer indices and masks used across the project. The editor setup writes the names into the TagManager;
    /// the collision rules below are applied at runtime so they hold even if the TagManager was never edited.
    /// </summary>
    public static class GameLayers
    {
        public const int Default = 0;
        public const int TransparentFX = 1;
        public const int IgnoreRaycast = 2;
        public const int Water = 4;
        public const int UI = 5;
        /// <summary>Living characters' movement capsules (CharacterController / NavMeshAgent).</summary>
        public const int Character = 8;
        /// <summary>Ragdoll body colliders. Kinematic hitboxes while alive, simulated bodies when ragdolled.</summary>
        public const int Hitbox = 9;
        /// <summary>Glass shards, wood chips, concrete chunks, casings.</summary>
        public const int Debris = 10;
        /// <summary>Glass panes and chain-link: block movement and navigation but not vision.</summary>
        public const int SeeThrough = 11;

        public static readonly (int index, string name)[] CustomLayers =
        {
            (Character, "Character"),
            (Hitbox, "Hitbox"),
            (Debris, "Debris"),
            (SeeThrough, "SeeThrough"),
        };

        public const int BulletMask = (1 << Default) | (1 << Hitbox) | (1 << SeeThrough);
        public const int VisionMask = 1 << Default;
        public const int WorldMask = (1 << Default) | (1 << SeeThrough);
        public const int DecalMask = 1 << Default;
        public const int NavMeshMask = (1 << Default) | (1 << SeeThrough);
        public const int GroundMask = 1 << Default;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void ConfigurePhysics()
        {
            Physics.IgnoreLayerCollision(Character, Hitbox, true);
            Physics.IgnoreLayerCollision(Debris, Character, true);
            Physics.IgnoreLayerCollision(Debris, Hitbox, true);
            Physics.IgnoreLayerCollision(Debris, Debris, true);
            Physics.IgnoreLayerCollision(Character, Debris, true);

            // 60 Hz keeps 30+ ragdolls stable without the cost of a higher rate.
            Time.fixedDeltaTime = 1f / 60f;
            Time.maximumDeltaTime = 1f / 12f;
            Physics.defaultSolverIterations = 8;
            Physics.defaultSolverVelocityIterations = 2;
            Physics.sleepThreshold = 0.015f;
            Physics.bounceThreshold = 1.5f;
            Physics.defaultMaxDepenetrationVelocity = 4f;
        }
    }
}
