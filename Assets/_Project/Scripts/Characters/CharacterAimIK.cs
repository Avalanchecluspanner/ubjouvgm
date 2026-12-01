using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Procedural weapon handling for any Humanoid: head and chest turn to the target, the weapon hand comes up along
    /// the line of fire (or to an explicit anchor, which first person uses to hold the gun in view and to aim down
    /// sights), and the support hand grips the handguard. A crippled arm hangs; with the right arm gone the left
    /// takes the weapon. Needs "IK Pass" on the base Animator layer (the animator builder enables it).
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public sealed class CharacterAimIK : MonoBehaviour
    {
        [Tooltip("How far the weapon hand is pushed out, as a fraction of the arm's length.")]
        [Range(0.4f, 1f)] [SerializeField] float reach = 0.8f;
        [SerializeField] float blendSpeed = 7f;
        [Tooltip("Aim is clamped to this angle from where the body faces.")]
        [SerializeField] float maxAngle = 75f;

        Animator _animator;
        CharacterRig _rig;
        CharacterHealth _health;
        Vector3 _target;
        bool _aiming;
        float _weight, _armLength, _shoulderWidth;
        bool _useAnchor;
        Vector3 _anchor;
        float _supportForward = 0.25f;
        bool _twoHanded = true;
        float _lowered;

        public float Weight => _weight;
        /// <summary>Direction the weapon should point this frame (includes lowering).</summary>
        public Vector3 AimDirection { get; private set; } = Vector3.forward;

        void Awake()
        {
            _animator = GetComponent<Animator>();
            TryGetComponent(out _rig);
            TryGetComponent(out _health);
            AimDirection = transform.forward;
            if (_rig == null) return;
            Transform upper = _rig.GetBone(BodyRegion.UpperArmRight), lower = _rig.GetBone(BodyRegion.LowerArmRight), hand = _rig.GetBone(BodyRegion.HandRight);
            _armLength = Vector3.Distance(upper.position, lower.position) + Vector3.Distance(lower.position, hand.position);
            _shoulderWidth = Vector3.Distance(upper.position, _rig.GetBone(BodyRegion.UpperArmLeft).position);
        }

        /// <summary>Call every frame while the character has someone or something in its sights.</summary>
        public void SetAim(bool aiming, Vector3 worldTarget)
        {
            _aiming = aiming;
            if (aiming) _target = worldTarget;
        }

        /// <summary>Put the weapon hand at an exact world point (first-person hold and aim-down-sights).</summary>
        public void SetHoldAnchor(bool useAnchor, Vector3 worldHandPosition)
        {
            _useAnchor = useAnchor;
            _anchor = worldHandPosition;
        }

        public void SetSupport(float forwardOfGrip, bool twoHanded)
        {
            _supportForward = forwardOfGrip;
            _twoHanded = twoHanded;
        }

        /// <summary>0 = on target, 1 = weapon pointed at the floor (sprinting, reloading, swapping).</summary>
        public void SetLowered(float amount) => _lowered = Mathf.Clamp01(amount);

        void Update() => _weight = Mathf.MoveTowards(_weight, _aiming ? 1f : 0f, Time.deltaTime * blendSpeed);

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || _rig == null) return;
            if (_weight <= 0.001f)
            {
                _animator.SetLookAtWeight(0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                AimDirection = Vector3.Slerp(transform.forward, Vector3.down, 0.5f).normalized;
                return;
            }

            Vector3 shoulder = _rig.GetBone(BodyRegion.UpperArmRight).position;
            Vector3 direction = _target - shoulder;
            if (direction.sqrMagnitude < 0.01f) direction = transform.forward;
            direction = Vector3.RotateTowards(transform.forward, direction.normalized, maxAngle * Mathf.Deg2Rad, 0f);
            Vector3 lookDirection = direction;
            if (_lowered > 0f)
            {
                Vector3 down = Vector3.Slerp(transform.forward, Vector3.down, 0.65f).normalized;
                direction = Vector3.Slerp(direction, down, _lowered).normalized;
            }
            AimDirection = direction;

            Vector3 side = Vector3.Cross(Vector3.up, direction);
            side = side.sqrMagnitude > 1e-4f ? side.normalized : transform.right;
            Vector3 weaponHand = _useAnchor
                ? _anchor
                : shoulder + direction * (_armLength * reach) - side * (_shoulderWidth * 0.3f);
            weaponHand += Vector3.down * (0.12f * _lowered) - side * (0.05f * _lowered);

            float right = _health != null ? Mathf.Clamp01(_health.GetLimbFunction(LimbGroup.RightArm) * 2f) : 1f;
            float left = _health != null ? Mathf.Clamp01(_health.GetLimbFunction(LimbGroup.LeftArm) * 2f) : 1f;

            _animator.SetLookAtWeight(_weight, 0.3f, 0.85f, 0f, 0.6f);
            _animator.SetLookAtPosition(shoulder + lookDirection * 10f);

            if (right > 0f)
            {
                _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, _weight * right);
                _animator.SetIKPosition(AvatarIKGoal.RightHand, weaponHand);
                Vector3 support = weaponHand + direction * _supportForward - side * (_shoulderWidth * 0.06f) + Vector3.down * 0.015f;
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, _twoHanded ? _weight * left : 0f);
                _animator.SetIKPosition(AvatarIKGoal.LeftHand, support);
            }
            else
            {
                // Right arm useless: it hangs and the left hand carries the weapon.
                _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, _weight * left);
                _animator.SetIKPosition(AvatarIKGoal.LeftHand, weaponHand + side * (_shoulderWidth * 0.25f));
            }
        }
    }
}
