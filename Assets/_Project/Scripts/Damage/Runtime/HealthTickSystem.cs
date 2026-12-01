using System.Collections.Generic;
using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// Ticks every active CharacterHealth at a fixed low rate instead of N Update() calls.
    /// Physiology (bleeding, burns, pain) changes slowly, so 10 Hz is plenty and keeps
    /// 100 NPCs well under 0.05 ms per frame. Uses scaled time so slow-mo slows bleeding too.
    /// </summary>
    public static class HealthTickSystem
    {
        public static float TickInterval = 0.1f;

        static readonly List<CharacterHealth> s_active = new List<CharacterHealth>(64);
        static HealthTickRunner s_runner;

        public static int ActiveCount => s_active.Count;

        public static void Register(CharacterHealth health)
        {
            if (health == null || s_active.Contains(health)) return;
            s_active.Add(health);
            EnsureRunner();
        }

        public static void Unregister(CharacterHealth health) => s_active.Remove(health);

        public static void Tick(float dt)
        {
            // Backwards so a character dying/despawning mid-tick can unregister safely.
            for (int i = s_active.Count - 1; i >= 0; i--)
            {
                if (i >= s_active.Count) continue;
                var health = s_active[i];
                if (health == null) { s_active.RemoveAt(i); continue; }
                health.Simulate(dt);
            }
        }

        static void EnsureRunner()
        {
            if (s_runner != null || !Application.isPlaying) return;
            var go = new GameObject(nameof(HealthTickRunner)) { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            s_runner = go.AddComponent<HealthTickRunner>();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_active.Clear();
            s_runner = null;
            TickInterval = 0.1f;
        }
    }

    [AddComponentMenu("")]
    sealed class HealthTickRunner : MonoBehaviour
    {
        float _accumulator;

        void Update()
        {
            _accumulator += Time.deltaTime;
            float interval = Mathf.Max(0.001f, HealthTickSystem.TickInterval);
            if (_accumulator < interval) return;
            // Single catch-up tick: a hitch must not trigger a burst of simulation steps.
            HealthTickSystem.Tick(_accumulator);
            _accumulator = 0f;
        }
    }
}
