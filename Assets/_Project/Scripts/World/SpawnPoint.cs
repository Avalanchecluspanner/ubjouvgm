using System.Collections.Generic;
using UnityEngine;

namespace Game.World
{
    public enum SpawnKind : byte { Player, Npc, Corpse, Waypoint }

    /// <summary>Marks where things start. NPC spawns and waypoints double as patrol destinations.</summary>
    public sealed class SpawnPoint : MonoBehaviour
    {
        static readonly List<SpawnPoint> s_all = new List<SpawnPoint>();

        [SerializeField] SpawnKind kind = SpawnKind.Npc;

        public SpawnKind Kind => kind;
        public static IReadOnlyList<SpawnPoint> All => s_all;

        public void Configure(SpawnKind spawnKind) => kind = spawnKind;

        void OnEnable() => s_all.Add(this);
        void OnDisable() => s_all.Remove(this);

        public static void Collect(SpawnKind spawnKind, List<SpawnPoint> results)
        {
            results.Clear();
            foreach (var point in s_all)
                if (point.kind == spawnKind) results.Add(point);
        }

        /// <summary>Patrol destinations: NPC spawns and waypoints.</summary>
        public static void CollectPatrol(List<Vector3> results)
        {
            results.Clear();
            foreach (var point in s_all)
                if (point.kind == SpawnKind.Npc || point.kind == SpawnKind.Waypoint) results.Add(point.transform.position);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_all.Clear();

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            Gizmos.color = kind == SpawnKind.Player ? Color.green : kind == SpawnKind.Npc ? Color.red : kind == SpawnKind.Corpse ? new Color(0.5f, 0f, 0f) : Color.yellow;
            Gizmos.DrawWireSphere(transform.position + Vector3.up * 0.9f, 0.35f);
            Gizmos.DrawLine(transform.position, transform.position + Vector3.up * 1.8f);
            Gizmos.DrawLine(transform.position + Vector3.up * 1.2f, transform.position + Vector3.up * 1.2f + transform.forward * 0.8f);
        }
#endif
    }
}
