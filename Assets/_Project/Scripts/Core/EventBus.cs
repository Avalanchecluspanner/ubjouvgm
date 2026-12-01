using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.Core
{
    /// <summary>Handler signature for bus events. Events are structs passed by readonly reference (no copies, no GC).</summary>
    public delegate void GameEventHandler<T>(in T evt) where T : struct;

    /// <summary>
    /// Typed, allocation-free global event bus. One static channel per event struct type.
    /// Handlers live in a copy-on-write array: Raise never allocates, and handlers may
    /// subscribe/unsubscribe during dispatch without affecting the dispatch in progress.
    /// Main-thread only.
    /// </summary>
    /// <remarks>
    /// Cache the delegate you subscribe with (e.g. in Awake) so Subscribe/Unsubscribe don't
    /// allocate a new delegate per call. Per-entity listeners (e.g. a ragdoll reacting to its
    /// own CharacterHealth) should prefer that component's local C# events over global filtering.
    /// </remarks>
    public static class EventBus<T> where T : struct
    {
        static GameEventHandler<T>[] s_handlers = Array.Empty<GameEventHandler<T>>();

        static EventBus() => EventBusRegistry.RegisterReset(Clear);

        public static int SubscriberCount => s_handlers.Length;

        public static void Subscribe(GameEventHandler<T> handler)
        {
            if (handler == null) return;
            var current = s_handlers;
            if (Array.IndexOf(current, handler) >= 0) return;

            var next = new GameEventHandler<T>[current.Length + 1];
            Array.Copy(current, next, current.Length);
            next[current.Length] = handler;
            s_handlers = next;
        }

        public static void Unsubscribe(GameEventHandler<T> handler)
        {
            if (handler == null) return;
            var current = s_handlers;
            int index = Array.IndexOf(current, handler);
            if (index < 0) return;

            if (current.Length == 1)
            {
                s_handlers = Array.Empty<GameEventHandler<T>>();
                return;
            }

            var next = new GameEventHandler<T>[current.Length - 1];
            if (index > 0) Array.Copy(current, 0, next, 0, index);
            if (index < current.Length - 1) Array.Copy(current, index + 1, next, index, current.Length - index - 1);
            s_handlers = next;
        }

        public static void Raise(in T evt)
        {
            var handlers = s_handlers;
            for (int i = 0; i < handlers.Length; i++)
            {
                // One faulty listener must not break blood/audio/AI for everyone else.
                try { handlers[i](in evt); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        public static void Clear() => s_handlers = Array.Empty<GameEventHandler<T>>();
    }

    /// <summary>Clears every bus channel on play-mode entry so stale handlers survive neither
    /// "Enter Play Mode Options" (domain reload off) nor scene reloads in tests.</summary>
    public static class EventBusRegistry
    {
        static readonly List<Action> s_resets = new List<Action>();

        internal static void RegisterReset(Action reset) => s_resets.Add(reset);

        public static void ClearAll()
        {
            for (int i = 0; i < s_resets.Count; i++) s_resets[i]();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlayModeEnter() => ClearAll();
    }
}
