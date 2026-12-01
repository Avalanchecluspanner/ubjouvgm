using UnityEngine;

namespace Game.Core
{
    /// <summary>
    /// Unity 6 renamed Rigidbody.velocity/drag/angularDrag. These wrappers use the Unity 6 names and keep the
    /// code compiling on older editors.
    /// </summary>
    public static class RigidbodyExtensions
    {
        public static Vector3 GetVelocity(this Rigidbody body)
        {
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        public static void SetVelocity(this Rigidbody body, Vector3 velocity)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = velocity;
#else
            body.velocity = velocity;
#endif
        }

        public static void SetDamping(this Rigidbody body, float linear, float angular)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearDamping = linear;
            body.angularDamping = angular;
#else
            body.drag = linear;
            body.angularDrag = angular;
#endif
        }
    }
}
