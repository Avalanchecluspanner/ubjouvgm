using Game.Core;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Over-the-shoulder orbit camera. Follows the standing player, tightens when aiming, pulls in when a wall is
    /// in the way, and follows the body itself once the player is a ragdoll.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class ThirdPersonCamera : MonoBehaviour
    {
        [SerializeField] PlayerController target;
        [SerializeField] float distance = 3.1f;
        [SerializeField] float aimDistance = 1.7f;
        [Tooltip("x = right of the character, y = above the pivot.")]
        [SerializeField] Vector2 shoulderOffset = new Vector2(0.55f, 0.12f);
        [Tooltip("Pivot height as a fraction of the character's height.")]
        [SerializeField] float pivotHeight = 0.86f;
        [SerializeField] float sensitivity = 2.2f;
        [SerializeField] float minPitch = -40f;
        [SerializeField] float maxPitch = 70f;
        [SerializeField] float fieldOfView = 62f;
        [SerializeField] float aimFieldOfView = 46f;
        [SerializeField] float collisionRadius = 0.18f;
        [SerializeField] float followSharpness = 16f;

        Camera _camera;
        float _yaw, _pitch, _distance;
        Vector3 _pivot;
        bool _initialized;

        public float Yaw => _yaw;

        public void SetTarget(PlayerController player) => target = player;

        void Awake()
        {
            _camera = GetComponent<Camera>();
            _distance = distance;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        void OnDisable()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void LateUpdate()
        {
            if (target == null) target = PlayerController.Instance;
            if (target == null) return;

            if (Input.GetKeyDown(KeyCode.Escape))
            {
                bool locked = Cursor.lockState == CursorLockMode.Locked;
                Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
                Cursor.visible = locked;
            }
            if (Cursor.lockState == CursorLockMode.Locked)
            {
                _yaw += Input.GetAxisRaw("Mouse X") * sensitivity;
                _pitch = Mathf.Clamp(_pitch - Input.GetAxisRaw("Mouse Y") * sensitivity, minPitch, maxPitch);
            }

            // Follow the hips once the body is on the floor, the root while it is standing.
            bool down = target.IsDown || !target.HasControl;
            Vector3 wanted = down && target.Rig.Hips != null
                ? target.Rig.Hips.position + Vector3.up * 0.45f
                : target.transform.position + Vector3.up * (target.Rig.Height * pivotHeight);

            float dt = Time.unscaledDeltaTime;
            if (!_initialized)
            {
                _initialized = true;
                _pivot = wanted;
                _yaw = target.transform.eulerAngles.y;
            }
            _pivot = Vector3.Lerp(_pivot, wanted, 1f - Mathf.Exp(-followSharpness * dt));

            bool aiming = target.IsAiming;
            _distance = Mathf.Lerp(_distance, aiming ? aimDistance : distance, 1f - Mathf.Exp(-10f * dt));
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, aiming ? aimFieldOfView : fieldOfView, 1f - Mathf.Exp(-10f * dt));

            Quaternion rotation = Quaternion.Euler(_pitch, _yaw, 0f);
            Vector3 shoulder = _pivot + rotation * new Vector3(shoulderOffset.x, shoulderOffset.y, 0f);

            // Keep the shoulder point itself out of walls, then pull the camera in along its boom.
            Vector3 toShoulder = shoulder - _pivot;
            if (Physics.SphereCast(_pivot, collisionRadius, toShoulder.normalized, out var side, toShoulder.magnitude, GameLayers.WorldMask, QueryTriggerInteraction.Ignore))
                shoulder = _pivot + toShoulder.normalized * Mathf.Max(0f, side.distance - 0.02f);

            Vector3 back = rotation * Vector3.back;
            float boom = _distance;
            if (Physics.SphereCast(shoulder, collisionRadius, back, out var hit, _distance, GameLayers.WorldMask, QueryTriggerInteraction.Ignore))
                boom = Mathf.Max(0.25f, hit.distance - 0.02f);

            transform.SetPositionAndRotation(shoulder + back * boom, rotation);
        }

        /// <summary>World point under the crosshair, ignoring everything closer than the player.</summary>
        public Vector3 GetAimPoint(float maxDistance, Game.Damage.CharacterHealth ignore)
        {
            var ray = new Ray(transform.position, transform.forward);
            var hits = Physics.RaycastAll(ray, maxDistance, GameLayers.BulletMask, QueryTriggerInteraction.Ignore);
            float best = maxDistance;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].distance >= best) continue;
                if (ignore != null && hits[i].collider.TryGetComponent<Game.Damage.HitZone>(out var zone) && zone.Owner == ignore) continue;
                best = hits[i].distance;
            }
            return ray.GetPoint(best);
        }
    }
}
