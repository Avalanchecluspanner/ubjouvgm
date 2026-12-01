using Game.Core;
using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// Plays the dying/death animation chosen from a <see cref="DeathReactionTable"/>, then asks the
    /// ragdoll system to take over via <see cref="RagdollRequestEvent"/>.
    /// </summary>
    [RequireComponent(typeof(CharacterHealth))]
    public sealed class DeathSequenceController : MonoBehaviour
    {
        [SerializeField] DeathReactionTable reactions;
        [SerializeField] Animator animator;
        [Tooltip("Animator layer that holds the dying/death states (usually a full-body override layer).")]
        [SerializeField] int animatorLayer;
        [Tooltip("Ragdoll delay when no table entry matches or the Animator lacks the state.")]
        [Min(0f)] [SerializeField] float fallbackRagdollDelay;
        [SerializeField] bool broadcastGlobally = true;

        CharacterHealth _health;
        GameEventHandler<VitalStateChangedEvent> _onVitalStateChanged;
        DeathReactionTable.Entry _current;
        float _ragdollAt = -1f;
        bool _ragdollRequested;

        public event GameEventHandler<RagdollRequestEvent> RagdollRequested;

        public DeathReactionTable.Entry CurrentReaction => _current;
        public bool RagdollRequestedAlready => _ragdollRequested;

        /// <summary>For spawners and rig builders.</summary>
        public void Configure(DeathReactionTable table, Animator characterAnimator)
        {
            reactions = table;
            animator = characterAnimator;
        }

        void Awake()
        {
            _health = GetComponent<CharacterHealth>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            _onVitalStateChanged = OnVitalStateChanged;
        }

        void OnEnable() => _health.VitalStateChanged += _onVitalStateChanged;
        void OnDisable() => _health.VitalStateChanged -= _onVitalStateChanged;

        /// <summary>Call when the ragdoll recovers to animation (e.g. dying NPC gets back to crawling) or on pool reuse.</summary>
        public void ResetSequence()
        {
            _current = null;
            _ragdollAt = -1f;
            _ragdollRequested = false;
        }

        void OnVitalStateChanged(in VitalStateChangedEvent evt)
        {
            if (evt.Current < VitalState.Dying || _ragdollRequested) return;

            // Dying → Dead: keep the current animation unless it was waiting for death.
            if (evt.Current == VitalState.Dead && _current != null && _current.takeover != RagdollTakeover.OnDeath) return;

            Play(evt.Current, evt.Cause);
        }

        void Play(VitalState state, in DeathCause cause)
        {
            _current = reactions != null ? reactions.Select(state, cause.Region, cause.Wound) : null;

            if (_current == null)
            {
                if (state == VitalState.Dead) Schedule(fallbackRagdollDelay);
                return;
            }

            bool canAnimate = animator != null && _current.StateHash != 0 && animator.HasState(animatorLayer, _current.StateHash);
            if (_current.takeover == RagdollTakeover.Immediate || (!canAnimate && state == VitalState.Dead))
            {
                RequestRagdoll(RagdollRequestReason.DeathTakeover);
                return;
            }

            if (canAnimate) animator.CrossFadeInFixedTime(_current.StateHash, _current.crossFade, animatorLayer);

            if (_current.takeover == RagdollTakeover.AfterDelay) Schedule(_current.ragdollDelay);
            else _ragdollAt = -1f; // OnDeath: wait for the Dead transition.
        }

        void Schedule(float delay)
        {
            if (delay <= 0f) RequestRagdoll(RagdollRequestReason.DeathTakeover);
            else _ragdollAt = Time.time + delay;
        }

        void Update()
        {
            if (_ragdollAt >= 0f && Time.time >= _ragdollAt)
                RequestRagdoll(_health.IsDead ? RagdollRequestReason.DeathTakeover : RagdollRequestReason.Incapacitated);
        }

        void RequestRagdoll(RagdollRequestReason reason)
        {
            _ragdollAt = -1f;
            _ragdollRequested = true;

            var evt = new RagdollRequestEvent { Target = _health, Reason = reason };
            if (_health.TryGetLastDamage(out var last))
            {
                evt.Body = last.HitBody;
                evt.Point = last.Point;
                evt.Impulse = last.Impulse;
            }
            RagdollRequested?.Invoke(in evt);
            if (broadcastGlobally) EventBus<RagdollRequestEvent>.Raise(in evt);
        }
    }
}
