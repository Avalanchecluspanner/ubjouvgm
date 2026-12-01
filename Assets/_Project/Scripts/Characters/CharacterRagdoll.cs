using System;
using Game.Core;
using Game.Damage;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// Switches a character between animation and full physics. Identical for the player and NPCs.
    /// Goes limp when incapacitated, dying or dead, and when a single hit carries enough impulse to floor a living
    /// character. Every hit on a limp body pushes the exact bone at the exact point. A character that is still
    /// alive gets back up: the ragdoll pose is blended into the animation instead of snapping.
    /// </summary>
    [RequireComponent(typeof(CharacterRig), typeof(CharacterHealth))]
    public sealed class CharacterRagdoll : MonoBehaviour
    {
        [Tooltip("Impulse (N·s) from one hit that knocks a living character off their feet.")]
        [SerializeField] float knockdownImpulse = 160f;
        [Tooltip("Seconds a knocked-down but still able character stays down.")]
        [SerializeField] float knockdownTime = 2.2f;
        [SerializeField] float recoverBlendTime = 0.7f;
        [Tooltip("Physics solver iterations for this body while it is a ragdoll.")]
        [SerializeField] int solverIterations = 4;
        [Tooltip("Set by the prefab builder when the animation set has a crawl clip.")]
        [SerializeField] bool canCrawl;

        CharacterRig _rig;
        CharacterHealth _health;
        Animator _animator;
        CharacterController _controller;
        Rigidbody[] _bodies;

        Quaternion[] _blendRotations;
        Vector3 _blendHipsPosition;
        float _blend;
        float _canRiseAt;

        GameEventHandler<DamageEvent> _onDamaged;
        GameEventHandler<VitalStateChangedEvent> _onVital;

        public bool IsRagdolled { get; private set; }
        public bool IsRecovering => _blend > 0f;
        public CharacterRig Rig => _rig;
        public void SetCanCrawl(bool value) => canCrawl = value;
        /// <summary>True = went limp, false = back on their feet.</summary>
        public event Action<bool> RagdollChanged;

        void Awake()
        {
            _rig = GetComponent<CharacterRig>();
            _health = GetComponent<CharacterHealth>();
            _animator = _rig.Animator != null ? _rig.Animator : GetComponentInChildren<Animator>();
            TryGetComponent(out _controller);
            _bodies = _rig.Bodies;
            _blendRotations = new Quaternion[_bodies.Length];
            _onDamaged = OnDamaged;
            _onVital = OnVitalStateChanged;
            SetKinematic(true);
        }

        void OnEnable()
        {
            _health.Damaged += _onDamaged;
            _health.VitalStateChanged += _onVital;
        }

        void OnDisable()
        {
            _health.Damaged -= _onDamaged;
            _health.VitalStateChanged -= _onVital;
        }

        void OnDamaged(in DamageEvent e)
        {
            if (IsRagdolled)
            {
                if (e.HitBody != null) e.HitBody.AddForceAtPosition(e.Impulse, e.Point, ForceMode.Impulse);
                return;
            }
            // Damage events arrive before the vital-state change, so a lethal hit that is too light to trip this
            // still drops the body through OnVitalStateChanged a moment later.
            if (e.Impulse.magnitude >= knockdownImpulse) Activate(e.HitBody, e.Point, e.Impulse);
        }

        void OnVitalStateChanged(in VitalStateChangedEvent e)
        {
            if (e.Current < VitalState.Incapacitated || IsRagdolled) return;
            if (_health.TryGetLastDamage(out var last)) Activate(last.HitBody, last.Point, last.Impulse);
            else Activate(null, default, default);
        }

        public void Activate(Rigidbody hitBody, Vector3 point, Vector3 impulse)
        {
            if (IsRagdolled) return;
            IsRagdolled = true;
            _blend = 0f;
            _canRiseAt = Time.time + knockdownTime;

            // Carry the running speed into the fall.
            Vector3 inherited = _controller != null && _controller.enabled ? _controller.velocity : Vector3.zero;
            if (_animator != null) _animator.enabled = false;
            if (_controller != null) _controller.enabled = false;

            SetKinematic(false);
            for (int i = 0; i < _bodies.Length; i++)
            {
                if (_bodies[i] == null) continue;
                _bodies[i].SetVelocity(inherited);
                _bodies[i].angularVelocity = Vector3.zero;
            }
            if (hitBody != null && impulse.sqrMagnitude > 0f) hitBody.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            RagdollChanged?.Invoke(true);
        }

        void Update()
        {
            // Without a crawl animation, a character whose legs are both gone cannot stay upright.
            bool legless = !canCrawl && _health.Mobility01 <= 0f;
            if (!IsRagdolled)
            {
                if (legless && _health.State == VitalState.Alive && !IsRecovering) Activate(null, default, default);
                return;
            }
            if (legless || _health.State != VitalState.Alive || Time.time < _canRiseAt) return;
            var hips = _rig.HipsBody;
            // Wait until the body has come to rest before standing.
            if (hips != null && hips.GetVelocity().sqrMagnitude > 0.25f) return;
            Recover();
        }

        void Recover()
        {
            Transform hips = _rig.Hips;
            Vector3 hipsPosition = hips.position;
            Quaternion hipsRotation = hips.rotation;

            // Move the root under the body without moving the body.
            Vector3 ground = hipsPosition;
            if (Physics.Raycast(hipsPosition + Vector3.up * 0.3f, Vector3.down, out var hit, 3f, GameLayers.WorldMask, QueryTriggerInteraction.Ignore))
                ground = hit.point;
            transform.position = new Vector3(hipsPosition.x, ground.y, hipsPosition.z);
            hips.SetPositionAndRotation(hipsPosition, hipsRotation);

            for (int i = 0; i < _bodies.Length; i++)
                _blendRotations[i] = _bodies[i] != null ? _bodies[i].transform.localRotation : Quaternion.identity;
            _blendHipsPosition = hipsPosition;

            SetKinematic(true);
            IsRagdolled = false;
            if (_controller != null) _controller.enabled = true;
            if (_animator != null) _animator.enabled = true;
            _blend = 1f;
            RagdollChanged?.Invoke(false);
        }

        void LateUpdate()
        {
            if (_blend <= 0f) return;
            // The Animator has just written this frame's pose; pull it back toward where the ragdoll left the body.
            _blend = Mathf.Max(0f, _blend - Time.deltaTime / Mathf.Max(0.01f, recoverBlendTime));
            float t = _blend * _blend * (3f - 2f * _blend);
            for (int i = 0; i < _bodies.Length; i++)
            {
                if (_bodies[i] == null) continue;
                var bone = _bodies[i].transform;
                bone.localRotation = Quaternion.Slerp(bone.localRotation, _blendRotations[i], t);
            }
            Transform hips = _rig.Hips;
            hips.position = Vector3.Lerp(hips.position, _blendHipsPosition, t);
        }

        void SetKinematic(bool kinematic)
        {
            for (int i = 0; i < _bodies.Length; i++)
            {
                var body = _bodies[i];
                if (body == null) continue;
                body.isKinematic = kinematic;
                body.interpolation = kinematic ? RigidbodyInterpolation.None : RigidbodyInterpolation.Interpolate;
                body.solverIterations = solverIterations;
                body.solverVelocityIterations = 2;
            }
        }
    }
}
