using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Physics crawling for a body whose legs have failed. No animation: the ragdoll drags itself with forces on the
    /// chest and hips, keeps its head off the floor, claws forward with its free hand, and can keep its weapon hand
    /// raised in front of its face. Player input or AI sets <see cref="Direction"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterRagdoll))]
    public sealed class RagdollCrawl : MonoBehaviour
    {
        [SerializeField] float crawlSpeed = 0.75f;
        [Tooltip("Largest pulling force, newtons.")]
        [SerializeField] float pullForce = 650f;
        [Tooltip("Share of the head's weight held up so the face stays off the floor.")]
        [Range(0f, 1.2f)] [SerializeField] float headSupport = 0.7f;
        [Range(0f, 1f)] [SerializeField] float chestSupport = 0.3f;
        [SerializeField] float turnRate = 4f;
        [SerializeField] float reachInterval = 0.65f;

        CharacterRagdoll _ragdoll;
        CharacterHealth _health;
        CharacterRig _rig;
        Rigidbody _chest, _hips, _head, _handL, _handR, _foreR;
        float _reachClock;

        /// <summary>World-space crawl direction; zero = rest.</summary>
        public Vector3 Direction { get; set; }
        /// <summary>Keep the weapon hand up in front of the head, pointing along <see cref="HoldDirection"/>.</summary>
        public bool HoldWeaponHand { get; set; }
        public Vector3 HoldDirection { get; set; } = Vector3.forward;

        public bool IsCrawling => _ragdoll != null && _ragdoll.IsRagdolled && !_ragdoll.IsFrozen &&
                                  _health.State == VitalState.Alive && !_ragdoll.CanStand;

        void Awake()
        {
            _ragdoll = GetComponent<CharacterRagdoll>();
            _health = GetComponent<CharacterHealth>();
            _rig = GetComponent<CharacterRig>();
        }

        void Start()
        {
            _chest = BodyOf(BodyRegion.UpperTorso);
            _hips = BodyOf(BodyRegion.Pelvis);
            _head = BodyOf(BodyRegion.Head);
            _handL = BodyOf(BodyRegion.HandLeft);
            _handR = BodyOf(BodyRegion.HandRight);
            _foreR = BodyOf(BodyRegion.LowerArmRight);
        }

        Rigidbody BodyOf(BodyRegion region)
        {
            var bone = _rig.GetBone(region);
            return bone != null ? bone.GetComponent<Rigidbody>() : null;
        }

        void FixedUpdate()
        {
            if (!IsCrawling || _chest == null || _hips == null) return;
            float g = Physics.gravity.magnitude;
            float vigour = Mathf.Lerp(0.35f, 1f, Mathf.InverseLerp(0.6f, 0.95f, _health.BloodVolume01)) * Mathf.Lerp(1f, 0.6f, _health.Pain01);

            if (_head != null) _head.AddForce(Vector3.up * (_head.mass * g * headSupport), ForceMode.Force);
            _chest.AddForce(Vector3.up * (_chest.mass * g * chestSupport * vigour), ForceMode.Force);

            Vector3 direction = Direction;
            direction.y = 0f;
            bool moving = direction.sqrMagnitude > 0.01f;
            if (moving) direction.Normalize();

            // Pull toward the wanted velocity; ground friction does the rest.
            Vector3 velocity = _chest.GetVelocity();
            velocity.y = 0f;
            Vector3 wanted = moving ? direction * crawlSpeed * vigour : Vector3.zero;
            Vector3 force = Vector3.ClampMagnitude((wanted - velocity) * (_chest.mass + _hips.mass) * 6f, pullForce * vigour);
            if (moving || velocity.sqrMagnitude > 0.01f)
            {
                _chest.AddForce(force * 0.7f, ForceMode.Force);
                _hips.AddForce(force * 0.3f, ForceMode.Force);
            }

            // Turn the body to face the crawl direction (body axis = hips to head).
            if (moving && _head != null)
            {
                Vector3 axis = _head.position - _hips.position;
                axis.y = 0f;
                if (axis.sqrMagnitude > 0.01f)
                {
                    float angle = Vector3.SignedAngle(axis, direction, Vector3.up) * Mathf.Deg2Rad;
                    _chest.AddTorque(Vector3.up * (angle * turnRate - _chest.angularVelocity.y * 1.5f), ForceMode.Acceleration);
                }
            }

            // Claw forward with the free hand.
            _reachClock += Time.fixedDeltaTime;
            bool leftTurn = Mathf.Repeat(_reachClock, reachInterval * 2f) < reachInterval;
            Rigidbody reaching = HoldWeaponHand ? _handL : (leftTurn ? _handL : _handR);
            if (moving && reaching != null)
            {
                Vector3 target = _chest.position + direction * 0.55f + Vector3.down * 0.15f;
                Vector3 acceleration = (target - reaching.position) * 60f - reaching.GetVelocity() * 8f;
                reaching.AddForce(Vector3.ClampMagnitude(acceleration, 60f), ForceMode.Acceleration);
            }

            // Weapon hand: a stiff spring holding the gun out in front of the face.
            if (HoldWeaponHand && _handR != null && _head != null)
            {
                Vector3 aim = HoldDirection.sqrMagnitude > 0.01f ? HoldDirection.normalized : direction;
                Vector3 target = _head.position + aim * 0.45f + Vector3.down * 0.08f;
                Vector3 acceleration = (target - _handR.position) * 120f - _handR.GetVelocity() * 18f;
                _handR.AddForce(Vector3.ClampMagnitude(acceleration, 120f), ForceMode.Acceleration);
                if (_foreR != null) _foreR.AddForce(Vector3.ClampMagnitude(acceleration * 0.4f, 60f), ForceMode.Acceleration);
            }
        }
    }
}
