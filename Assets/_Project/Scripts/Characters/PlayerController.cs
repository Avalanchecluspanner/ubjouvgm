using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Third-person player. The same humanoid rig, damage model and ragdoll as every NPC: no invulnerability,
    /// no i-frames. Leg damage slows and limps, losing both legs means crawling, and incapacitation or death
    /// hands the body to physics.
    /// Controls: WASD move, mouse look, Shift sprint, RMB aim, LMB fire, 1-9 weapons.
    /// </summary>
    [RequireComponent(typeof(CharacterController), typeof(CharacterHealth), typeof(CharacterRig))]
    public sealed class PlayerController : MonoBehaviour
    {
        public static PlayerController Instance { get; private set; }

        [Header("Movement (m/s)")]
        [SerializeField] float jogSpeed = 3.6f;
        [SerializeField] float sprintSpeed = 6.2f;
        [SerializeField] float aimSpeed = 1.9f;
        [SerializeField] float crawlSpeed = 0.7f;
        [SerializeField] float acceleration = 14f;
        [SerializeField] float turnSpeed = 720f;
        [SerializeField] float gravity = -22f;

        static readonly int SpeedId = Animator.StringToHash("Speed");
        static readonly int MoveXId = Animator.StringToHash("MoveX");
        static readonly int MoveYId = Animator.StringToHash("MoveY");
        static readonly int LimpId = Animator.StringToHash("Limp");
        static readonly int AimingId = Animator.StringToHash("Aiming");
        static readonly int CrawlId = Animator.StringToHash("Crawl");

        CharacterController _controller;
        CharacterHealth _health;
        CharacterRig _rig;
        CharacterRagdoll _ragdoll;
        CharacterAimIK _aimIK;
        Animator _animator;
        Transform _camera;
        Vector3 _planarVelocity;
        float _verticalVelocity;
        int _aimLayer = -1;
        float _aimWeight;

        public CharacterHealth Health => _health;
        public CharacterRig Rig => _rig;
        public bool IsAiming { get; private set; }
        public bool IsDown => _ragdoll != null && (_ragdoll.IsRagdolled || _ragdoll.IsRecovering);
        public bool HasControl => _health.State == VitalState.Alive && !IsDown;
        /// <summary>0 = cannot walk, 1 = unhurt legs.</summary>
        public float Mobility => _health.Mobility01;

        void Awake()
        {
            Instance = this;
            _controller = GetComponent<CharacterController>();
            _health = GetComponent<CharacterHealth>();
            _rig = GetComponent<CharacterRig>();
            TryGetComponent(out _ragdoll);
            TryGetComponent(out _aimIK);
            _animator = _rig.Animator != null ? _rig.Animator : GetComponentInChildren<Animator>();
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _aimLayer = _animator.GetLayerIndex("Aim");
            }
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (_camera == null && Camera.main != null) _camera = Camera.main.transform;
            if (!HasControl || !_controller.enabled)
            {
                _planarVelocity = Vector3.zero;
                IsAiming = false;
                if (_aimIK != null) _aimIK.SetAim(false, default);
                return;
            }

            float left = _health.GetLimbFunction(LimbGroup.LeftLeg), right = _health.GetLimbFunction(LimbGroup.RightLeg);
            float worstLeg = Mathf.Min(left, right);
            bool crawling = left <= 0f && right <= 0f;
            bool canAim = !crawling && (_health.GetLimbFunction(LimbGroup.LeftArm) > 0f || _health.GetLimbFunction(LimbGroup.RightArm) > 0f);
            IsAiming = canAim && (GameInput.AimHeld || GameInput.FireHeld);
            if (_aimIK != null)
                _aimIK.SetAim(IsAiming, _camera != null ? _camera.position + _camera.forward * 40f : transform.position + transform.forward * 40f);

            // Camera-relative input.
            Vector2 input = GameInput.Move;
            if (input.sqrMagnitude > 1f) input.Normalize();
            Vector3 forward = _camera != null ? Vector3.ProjectOnPlane(_camera.forward, Vector3.up).normalized : transform.forward;
            Vector3 rightDir = Vector3.Cross(Vector3.up, forward);
            Vector3 wish = forward * input.y + rightDir * input.x;

            // One bad leg halves your pace and rules out sprinting; pain and blood loss drag it down further.
            bool sprint = GameInput.Sprint && !IsAiming && worstLeg > 0.6f && input.y > 0.1f;
            float top = crawling ? crawlSpeed : IsAiming ? aimSpeed : sprint ? sprintSpeed : jogSpeed;
            if (!crawling) top *= Mathf.Lerp(0.3f, 1f, worstLeg) * Mathf.Lerp(1f, 0.6f, _health.Pain01);
            top *= Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(0.7f, 0.95f, _health.BloodVolume01));

            _planarVelocity = Vector3.MoveTowards(_planarVelocity, wish * top, acceleration * Time.deltaTime);
            _verticalVelocity = _controller.isGrounded ? -2f : _verticalVelocity + gravity * Time.deltaTime;
            _controller.Move((_planarVelocity + Vector3.up * _verticalVelocity) * Time.deltaTime);

            // Face the camera while aiming, otherwise face where you are going.
            Vector3 face = IsAiming ? forward : _planarVelocity;
            face.y = 0f;
            if (face.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), turnSpeed * Time.deltaTime);

            Animate(1f - worstLeg, crawling);
        }

        void Animate(float limp, bool crawling)
        {
            if (_animator == null || !_animator.enabled || _animator.runtimeAnimatorController == null) return;
            Vector3 local = transform.InverseTransformDirection(_planarVelocity);
            _animator.SetFloat(SpeedId, _planarVelocity.magnitude, 0.1f, Time.deltaTime);
            _animator.SetFloat(MoveXId, local.x, 0.1f, Time.deltaTime);
            _animator.SetFloat(MoveYId, local.z, 0.1f, Time.deltaTime);
            _animator.SetFloat(LimpId, limp, 0.25f, Time.deltaTime);
            _animator.SetBool(AimingId, IsAiming);
            _animator.SetBool(CrawlId, crawling);
            if (_aimLayer >= 0)
            {
                _aimWeight = Mathf.MoveTowards(_aimWeight, IsAiming ? 1f : 0f, Time.deltaTime * 6f);
                _animator.SetLayerWeight(_aimLayer, _aimWeight);
            }
        }
    }
}
