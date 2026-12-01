using Game.Damage;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Characters
{
    /// <summary>
    /// Makes a body on the floor block the NavMesh: a carving obstacle sized and aligned to the lying body, active
    /// only while the character is a ragdoll and has come to rest, so NPCs path around corpses.
    /// </summary>
    [RequireComponent(typeof(CharacterRagdoll))]
    public sealed class RagdollNavObstacle : MonoBehaviour
    {
        [SerializeField] float updateInterval = 0.5f;
        [SerializeField] float settleSpeed = 0.3f;
        [SerializeField] float width = 0.6f;

        CharacterRagdoll _ragdoll;
        NavMeshObstacle _obstacle;
        Transform _head;
        float _timer;

        void Awake()
        {
            _ragdoll = GetComponent<CharacterRagdoll>();
            var go = new GameObject("Body NavMesh Obstacle");
            // Not under the bones: the obstacle is positioned in world space every update.
            go.transform.SetParent(transform, false);
            _obstacle = go.AddComponent<NavMeshObstacle>();
            _obstacle.shape = NavMeshObstacleShape.Box;
            _obstacle.carving = true;
            _obstacle.carveOnlyStationary = true;
            _obstacle.carvingMoveThreshold = 0.2f;
            _obstacle.carvingTimeToStationary = 0.4f;
            _obstacle.enabled = false;
        }

        void Start() => _head = _ragdoll.Rig.GetBone(BodyRegion.Head);

        void Update()
        {
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = updateInterval;

            var hips = _ragdoll.Rig.HipsBody;
            bool lying = _ragdoll.IsRagdolled && hips != null && _head != null &&
                         (_ragdoll.IsFrozen || hips.GetVelocity().magnitude < settleSpeed);
            if (!lying)
            {
                if (_obstacle.enabled) _obstacle.enabled = false;
                return;
            }

            Vector3 a = hips.position, b = _head.position;
            Vector3 axis = b - a;
            axis.y = 0f;
            float length = Mathf.Max(0.8f, axis.magnitude * 2.2f);
            Vector3 center = (a + b) * 0.5f;
            center.y = Mathf.Min(a.y, b.y);
            var t = _obstacle.transform;
            t.SetPositionAndRotation(center, axis.sqrMagnitude > 0.001f ? Quaternion.LookRotation(axis) : Quaternion.identity);
            t.localScale = Vector3.one;
            _obstacle.center = new Vector3(0f, 0.25f, 0f);
            _obstacle.size = new Vector3(width, 0.5f, length);
            _obstacle.enabled = true;
        }
    }
}
