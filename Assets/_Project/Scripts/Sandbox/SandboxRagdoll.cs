using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.Sandbox
{
    /// <summary>
    /// Placeholder ragdoll until system 2: bodies stay kinematic while standing, go fully physical
    /// on RagdollRequestEvent or when the character is incapacitated, and receive hit impulses once loose.
    /// No animated blend or get-up yet.
    /// </summary>
    [RequireComponent(typeof(CharacterHealth))]
    public sealed class SandboxRagdoll : MonoBehaviour
    {
        [SerializeField] Rigidbody[] bodies;
        [Tooltip("Collapse when Incapacitated/Dying, not only on death.")]
        [SerializeField] bool collapseWhenIncapacitated = true;

        CharacterHealth _health;
        DeathSequenceController _death;
        Vector3[] _localPositions;
        Quaternion[] _localRotations;
        Vector3 _rootPosition;
        Quaternion _rootRotation;
        bool _active;

        GameEventHandler<DamageEvent> _onDamaged;
        GameEventHandler<VitalStateChangedEvent> _onVital;
        GameEventHandler<RagdollRequestEvent> _onRequest;

        public bool IsRagdolled => _active;
        public CharacterHealth Health => _health;

        public void Configure(Rigidbody[] ragdollBodies) => bodies = ragdollBodies;

        void Awake()
        {
            _health = GetComponent<CharacterHealth>();
            TryGetComponent(out _death);
            if (bodies == null || bodies.Length == 0) bodies = GetComponentsInChildren<Rigidbody>();

            _localPositions = new Vector3[bodies.Length];
            _localRotations = new Quaternion[bodies.Length];
            for (int i = 0; i < bodies.Length; i++)
            {
                _localPositions[i] = bodies[i].transform.localPosition;
                _localRotations[i] = bodies[i].transform.localRotation;
            }
            _rootPosition = transform.position;
            _rootRotation = transform.rotation;

            _onDamaged = OnDamaged;
            _onVital = OnVitalStateChanged;
            _onRequest = OnRagdollRequested;
            SetPhysical(false);
        }

        void OnEnable()
        {
            _health.Damaged += _onDamaged;
            _health.VitalStateChanged += _onVital;
            if (_death != null) _death.RagdollRequested += _onRequest;
        }

        void OnDisable()
        {
            _health.Damaged -= _onDamaged;
            _health.VitalStateChanged -= _onVital;
            if (_death != null) _death.RagdollRequested -= _onRequest;
        }

        void OnDamaged(in DamageEvent e)
        {
            if (_active && e.HitBody != null)
                e.HitBody.AddForceAtPosition(e.Impulse, e.Point, ForceMode.Impulse);
        }

        void OnVitalStateChanged(in VitalStateChangedEvent e)
        {
            var threshold = collapseWhenIncapacitated ? VitalState.Incapacitated : VitalState.Dead;
            if (e.Current >= threshold) ActivateWithLastHit();
        }

        void OnRagdollRequested(in RagdollRequestEvent e) => Activate(e.Body, e.Point, e.Impulse);

        void ActivateWithLastHit()
        {
            if (_health.TryGetLastDamage(out var last)) Activate(last.HitBody, last.Point, last.Impulse);
            else Activate(null, default, default);
        }

        public void Activate(Rigidbody hitBody, Vector3 point, Vector3 impulse)
        {
            if (_active) return;
            SetPhysical(true);
            if (hitBody != null && impulse.sqrMagnitude > 0f) hitBody.AddForceAtPosition(impulse, point, ForceMode.Impulse);
        }

        /// <summary>Stand back up at the spawn pose with full health.</summary>
        public void Respawn()
        {
            SetPhysical(false);
            transform.SetPositionAndRotation(_rootPosition, _rootRotation);
            for (int i = 0; i < bodies.Length; i++)
                bodies[i].transform.SetLocalPositionAndRotation(_localPositions[i], _localRotations[i]);
            _health.ResetHealth();
            if (_death != null) _death.ResetSequence();
            if (TryGetComponent<ArmorLoadout>(out var armor)) armor.RestoreDurability();
        }

        void SetPhysical(bool physical)
        {
            _active = physical;
            foreach (var body in bodies)
            {
                if (body == null) continue;
                body.isKinematic = !physical;
                body.interpolation = physical ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            }
        }
    }
}
