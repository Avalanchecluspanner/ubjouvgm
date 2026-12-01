using System;
using System.Collections.Generic;
using UnityEngine;

namespace Carl.Core
{
    /// <summary>
    /// Main-thread typed event channel for struct events. Publishing does not allocate; subscription changes
    /// copy the handler array so handlers may (un)subscribe while an event is being dispatched.
    /// </summary>
    public static class EventBus<T> where T : struct
    {
        static Action<T>[] handlers = Array.Empty<Action<T>>();
        static bool registered;

        public static void Subscribe(Action<T> handler)
        {
            if (handler == null) return;
            if (!registered)
            {
                registered = true;
                EventBusRegistry.Register(Clear);
            }
            foreach (var h in handlers) if (h == handler) return;
            var next = new Action<T>[handlers.Length + 1];
            Array.Copy(handlers, next, handlers.Length);
            next[handlers.Length] = handler;
            handlers = next;
        }

        public static void Unsubscribe(Action<T> handler)
        {
            int index = Array.IndexOf(handlers, handler);
            if (index < 0) return;
            var next = new Action<T>[handlers.Length - 1];
            if (index > 0) Array.Copy(handlers, 0, next, 0, index);
            if (index < handlers.Length - 1) Array.Copy(handlers, index + 1, next, index, handlers.Length - index - 1);
            handlers = next;
        }

        public static void Publish(in T evt)
        {
            var current = handlers;
            for (int i = 0; i < current.Length; i++)
            {
                try { current[i](evt); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        static void Clear() => handlers = Array.Empty<Action<T>>();
    }

    static class EventBusRegistry
    {
        static readonly List<Action> clearActions = new List<Action>();

        public static void Register(Action clear) => clearActions.Add(clear);

        // With domain reload disabled, statics survive between play sessions; drop stale handlers.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetAll()
        {
            foreach (var clear in clearActions) clear();
        }
    }
}
