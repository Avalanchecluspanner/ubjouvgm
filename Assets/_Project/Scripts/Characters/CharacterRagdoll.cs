using System;
using System.Collections.Generic;
using Game.Core;
using Game.Damage;
using UnityEngine;
using UnityEngine.AI;

namespace Game.Characters
{
    /// <summary>
    /// Switches a character between animation and full physics. Identical for the player and NPCs.
    /// Goes limp when incapacitated, dying or dead, when a single hit carries enough impulse, and when a leg can no
    /// longer carry weight (then <see cref="RagdollCrawl"/> takes over). Every hit on a limp body pushes the exact
    /// bone at the exact point. A character that can stand again gets up, blending from the ragdoll pose.
    /// Physics LOD: 4 solver iterations near the camera, 1 far away, frozen (kinematic) beyond 30 m once settled.
    /// </summary>
    [RequireComponent(typeof(CharacterRig), typeof(CharacterHealth))]
    public sealed class CharacterRagdoll : MonoBehaviour
    {
        [Tooltip("Impulse (N·s) from one hit that knocks a living character off their feet.")]
        [SerializeField] float knockdownImpulse = 160f;
        [Tooltip("Seconds a knocked-down character stays down before trying to stand.")]
        [SerializeField] float knockdownTime = 2.2f;
        [SerializeField] float recoverBlendTime = 0.7f;
        [Tooltip("A leg whose function drops below this cannot carry weight: the character falls and crawls.")]
        [Range(0f, 1f)] [SerializeField] float standLegFunction = 0.5f;

        [Header("Physics LOD")]
        [SerializeField] float nearDistance = 15f;
        [SerializeField] int nearSolverIterations = 4;
        [SerializeField] int farSolverIterations = 1;
        [SerializeField] float freezeDistance = 30f;

        static readonly List<CharacterRagdoll> s_ragdolled = new List<CharacterRagdoll>();

        CharacterRig _rig;
        CharacterHealth _health;
        Animator _animator;
        CharacterController _controller;
        NavMeshAgent _agent;
        Rigidbody[] _bodies;

        Quaternion[] _blendRotations;
        Vector3 _blendHipsPosition;
        float _blend;
        float _canRiseAt;
        float _lodTimer;
        int _solverIterations = -1;
        bool _frozen;

        GameEventHandler<DamageEvent> _onDamaged;
        GameEventHandler<VitalStateChangedEvent> _onVital;

        public bool IsRagdolled { get; private set; }
        public bool IsRecovering => _blend > 0f;
        public bool IsFrozen => _frozen;
        public CharacterRig Rig => _rig;
        public static int RagdolledCount => s_ragdolled.Count;

        /// <summary>Alive, not paralysed, and both legs above the stand threshold.</summary>
        public bool CanStand =>
            _health.State == VitalState.Alive && !_health.IsParalyzed &&
            Mathf.Min(_health.GetLimbFunction(LimbGroup.LeftLeg), _health.GetLimbFunction(LimbGroup.RightLeg)) >= standLegFunction;

        /// <summary>True = went limp, false = back on their feet.</summary>
        public event Action<bool> RagdollChanged;

        void Awake()
        {
            _rig = GetComponent<CharacterRig>();
            _health = GetComponent<CharacterHealth>();
            _animator = _rig.Animator != null ? _rig.Animator : GetComponentInChildren<Animator>();
            TryGetComponent(out _controller);
            TryGetComponent(out _agent);
            _bodies = _rig.Bodies;
            _blendRotations = new Quaternion[_bodies.Length];
            _onDamaged = OnDamaged;
            _onVital = OnVitalStateChanged;
            SetKinematic(true);
            _lodTimer = UnityEngine.Random.value * 0.5f;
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
            s_ragdolled.Remove(this);
        }

        void OnDamaged(in DamageEvent e)
        {
            if (IsRagdolled)
            {
                if (_frozen) Unfreeze();
                if (e.HitBody != null) e.HitBody.AddForceAtPosition(e.Impulse, e.Point, ForceMode.Impulse);
                return;
            }
            // Damage events arrive before the vital-state change, so a lethal hit too light to trip this still
            // drops the body through OnVitalStateChanged a moment later.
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
            Vector3 inherited = Vector3.zero;
            if (_controller != null && _controller.enabled) inherited = _controller.velocity;
            else if (_agent != null && _agent.enabled) inherited = _agent.velocity;
            if (_animator != null) _animator.enabled = false;
            if (_controller != null) _controller.enabled = false;
            if (_agent != null) _agent.enabled = false;

            SetKinematic(false);
            SetSolverIterations(nearSolverIterations);
            for (int i = 0; i < _bodies.Length; i++)
            {
                if (_bodies[i] == null) continue;
                _bodies[i].SetVelocity(inherited);
                _bodies[i].angularVelocity = Vector3.zero;
            }
            if (hitBody != null && impulse.sqrMagnitude > 0f) hitBody.AddForceAtPosition(impulse, point, ForceMode.Impulse);
            if (!s_ragdolled.Contains(this)) s_ragdolled.Add(this);
            RagdollChanged?.Invoke(true);
        }

        void Update()
        {
            if (!IsRagdolled)
            {
                if (_health.State == VitalState.Alive && !IsRecovering && !CanStand) Activate(null, default, default);
                return;
            }

            _lodTimer -= Time.deltaTime;
            if (_lodTimer <= 0f)
            {
                _lodTimer = 0.5f;
                UpdateLod();
            }

            if (!CanStand || Time.time < _canRiseAt) return;
            var hips = _rig.HipsBody;
            // Wait until the body has come to rest before standing.
            if (hips != null && !_frozen && hips.GetVelocity().sqrMagnitude > 0.25f) return;
            Recover();
        }

        void UpdateLod()
        {
            var camera = Camera.main;
            var hips = _rig.HipsBody;
            if (camera == null || hips == null) return;
            float distance = Vector3.Distance(camera.transform.position, hips.position);

            if (_frozen)
            {
                if (distance < freezeDistance - 2f) Unfreeze();
                return;
            }
            if (distance > freezeDistance && IsSettled())
            {
                Freeze();
                return;
            }
            SetSolverIterations(distance < nearDistance ? nearSolverIterations : farSolverIterations);
        }

        bool IsSettled()
        {
            for (int i = 0; i < _bodies.Length; i++)
                if (_bodies[i] != null && !_bodies[i].isKinematic && _bodies[i].GetVelocity().sqrMagnitude > 0.04f) return false;
            return true;
        }

        void Freeze()
        {
            _frozen = true;
            for (int i = 0; i < _bodies.Length; i++)
                if (_bodies[i] != null) _bodies[i].isKinematic = true;
        }

        void Unfreeze()
        {
            if (!_frozen) return;
            _frozen = false;
            if (!IsRagdolled) return;
            for (int i = 0; i < _bodies.Length; i++)
                if (_bodies[i] != null) _bodies[i].isKinematic = false;
        }

        void Recover()
        {
            _frozen = false;
            Transform hips = _rig.Hips;
            Vector3 hipsPosition = hips.position;
            Quaternion hipsRotation = hips.rotation;

            // Move the root under the body without moving the body.
            Vector3 ground = hipsPosition;
            if (Physics.Raycast(hipsPosition + Vector3.up * 0.3f, Vector3.down, out var hit, 3f, GameLayers.WorldMask, QueryTriggerInteraction.Ignore))
                ground = hit.point;
            Vector3 rootPosition = new Vector3(hipsPosition.x, ground.y, hipsPosition.z);
            if (_agent != null && NavMesh.SamplePosition(rootPosition, out var navHit, 2f, NavMesh.AllAreas)) rootPosition = navHit.position;
            transform.position = rootPosition;
            hips.SetPositionAndRotation(hipsPosition, hipsRotation);

            for (int i = 0; i < _bodies.Length; i++)
                _blendRotations[i] = _bodies[i] != null ? _bodies[i].transform.localRotation : Quaternion.identity;
            _blendHipsPosition = hipsPosition;

            SetKinematic(true);
            IsRagdolled = false;
            s_ragdolled.Remove(this);
            if (_controller != null) _controller.enabled = true;
            if (_agent != null)
            {
                _agent.enabled = true;
                _agent.Warp(rootPosition);
            }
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
            }
        }

        void SetSolverIterations(int iterations)
        {
            if (iterations == _solverIterations) return;
            _solverIterations = iterations;
            for (int i = 0; i < _bodies.Length; i++)
            {
                if (_bodies[i] == null) continue;
                _bodies[i].solverIterations = iterations;
                _bodies[i].solverVelocityIterations = Mathf.Max(1, iterations / 2);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => s_ragdolled.Clear();
    }
}
