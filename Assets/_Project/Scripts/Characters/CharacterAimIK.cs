using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Procedural aiming for any Humanoid: the head and chest turn to the target and both hands are brought up
    /// along the line of fire, so no aiming animation is needed. A crippled arm is left hanging.
    /// Must sit on the same GameObject as the Animator, and the Animator layer needs "IK Pass" enabled
    /// (the animator builder turns it on).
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

        public float Weight => _weight;

        void Awake()
        {
            _animator = GetComponent<Animator>();
            TryGetComponent(out _rig);
            TryGetComponent(out _health);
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

        void Update() => _weight = Mathf.MoveTowards(_weight, _aiming ? 1f : 0f, Time.deltaTime * blendSpeed);

        void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || _rig == null) return;
            if (_weight <= 0.001f)
            {
                _animator.SetLookAtWeight(0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, 0f);
                _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, 0f);
                return;
            }

            Vector3 shoulder = _rig.GetBone(BodyRegion.UpperArmRight).position;
            Vector3 direction = _target - shoulder;
            if (direction.sqrMagnitude < 0.01f) direction = transform.forward;
            direction = Vector3.RotateTowards(transform.forward, direction.normalized, maxAngle * Mathf.Deg2Rad, 0f);

            Vector3 side = Vector3.Cross(Vector3.up, direction);
            side = side.sqrMagnitude > 1e-4f ? side.normalized : transform.right;
            // The weapon hand comes in from the shoulder toward the centre line; the other hand supports it.
            Vector3 weaponHand = shoulder + direction * (_armLength * reach) - side * (_shoulderWidth * 0.3f);
            Vector3 supportHand = weaponHand - side * (_shoulderWidth * 0.18f) - Vector3.up * 0.03f;

            float right = _health != null ? Mathf.Clamp01(_health.GetLimbFunction(LimbGroup.RightArm) * 2f) : 1f;
            float left = _health != null ? Mathf.Clamp01(_health.GetLimbFunction(LimbGroup.LeftArm) * 2f) : 1f;
            // With the right arm gone the left one takes the weapon.
            if (right <= 0f) supportHand = weaponHand + side * (_shoulderWidth * 0.6f);

            _animator.SetLookAtWeight(_weight, 0.3f, 0.85f, 0f, 0.6f);
            _animator.SetLookAtPosition(shoulder + direction * 10f);
            _animator.SetIKPositionWeight(AvatarIKGoal.RightHand, _weight * right);
            _animator.SetIKPosition(AvatarIKGoal.RightHand, weaponHand);
            _animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, _weight * left);
            _animator.SetIKPosition(AvatarIKGoal.LeftHand, supportHand);
        }
    }
}
