using Game.Core;
using Game.Damage;
using Game.Weapons;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// An armed NPC that shoots back, so the player can actually be wounded and killed. It turns to face the
    /// player when it has a line of sight and fires bursts. Its own injuries count: hurt arms wreck its aim,
    /// pain adds error, and a downed NPC stops shooting.
    /// </summary>
    [RequireComponent(typeof(CharacterHealth), typeof(CharacterRig))]
    public sealed class HostileGunner : MonoBehaviour
    {
        [SerializeField] WeaponProfile weapon;
        [SerializeField] float sightRange = 45f;
        [SerializeField] float turnSpeed = 220f;
        [Tooltip("Aim error in degrees when unhurt.")]
        [SerializeField] float inaccuracy = 2.5f;
        [SerializeField] Vector2 burstSize = new Vector2(2f, 5f);
        [SerializeField] Vector2 burstPause = new Vector2(1.2f, 2.8f);
        [Tooltip("Seconds after first seeing the player before the first shot.")]
        [SerializeField] float reactionTime = 0.8f;

        static readonly int AimingId = Animator.StringToHash("Aiming");

        readonly ShotHit[] _hits = new ShotHit[4];
        CharacterHealth _health;
        CharacterRig _rig;
        CharacterRagdoll _ragdoll;
        CharacterAimIK _aimIK;
        Animator _animator;
        int _aimLayer = -1;
        int _shotsLeft;
        float _nextShot, _seenSince = -1f, _aimWeight;

        public void Configure(WeaponProfile profile) => weapon = profile;

        void Awake()
        {
            _health = GetComponent<CharacterHealth>();
            _rig = GetComponent<CharacterRig>();
            TryGetComponent(out _ragdoll);
            TryGetComponent(out _aimIK);
            _animator = _rig.Animator;
            if (_animator != null)
            {
                _animator.applyRootMotion = false;
                _aimLayer = _animator.GetLayerIndex("Aim");
            }
            _nextShot = Random.Range(0f, 1f);
        }

        void Update()
        {
            var player = PlayerController.Instance;
            bool able = weapon != null && _health.State == VitalState.Alive && (_ragdoll == null || (!_ragdoll.IsRagdolled && !_ragdoll.IsRecovering));
            Vector3 sightPoint = default;
            bool engaged = able && player != null && !player.Health.IsDead && CanSee(player, out sightPoint);
            if (_aimIK != null) _aimIK.SetAim(engaged, sightPoint);

            if (_animator != null && _animator.enabled && _animator.runtimeAnimatorController != null)
            {
                _animator.SetBool(AimingId, engaged);
                if (_aimLayer >= 0)
                {
                    _aimWeight = Mathf.MoveTowards(_aimWeight, engaged ? 1f : 0f, Time.deltaTime * 4f);
                    _animator.SetLayerWeight(_aimLayer, _aimWeight);
                }
            }
            if (!engaged) { _seenSince = -1f; return; }
            if (_seenSince < 0f) _seenSince = Time.time;

            Vector3 flat = player.transform.position - transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(flat), turnSpeed * Time.deltaTime);

            float arms = Mathf.Max(_health.GetLimbFunction(LimbGroup.RightArm), _health.GetLimbFunction(LimbGroup.LeftArm) * 0.7f);
            if (arms <= 0f || Time.time < _nextShot || Time.time - _seenSince < reactionTime) return;
            if (Vector3.Angle(transform.forward, flat) > 20f) return;

            if (_shotsLeft <= 0) _shotsLeft = Mathf.RoundToInt(Random.Range(burstSize.x, burstSize.y));
            Shoot(player, arms);
            _shotsLeft--;
            _nextShot = Time.time + (_shotsLeft > 0 ? Mathf.Max(weapon.SecondsPerShot, 0.12f) : Random.Range(burstPause.x, burstPause.y));
        }

        bool CanSee(PlayerController player, out Vector3 targetPoint)
        {
            targetPoint = player.Rig.GetBone(BodyRegion.UpperTorso).position;
            Vector3 eyes = _rig.Head != null ? _rig.Head.position : transform.position + Vector3.up * 1.6f;
            Vector3 to = targetPoint - eyes;
            float distance = to.magnitude;
            if (distance > sightRange) return false;
            return !Physics.Raycast(eyes, to / distance, distance, GameLayers.WorldMask, QueryTriggerInteraction.Ignore);
        }

        void Shoot(PlayerController player, float arms)
        {
            Transform hand = _rig.GetBone(_health.GetLimbFunction(LimbGroup.RightArm) > 0f ? BodyRegion.HandRight : BodyRegion.HandLeft);
            Vector3 origin = hand.position + transform.forward * 0.25f;
            // Mostly centre mass, sometimes drifting to the head or legs.
            float roll = Random.value;
            BodyRegion region = roll < 0.12f ? BodyRegion.Head : roll < 0.3f ? (Random.value < 0.5f ? BodyRegion.ThighLeft : BodyRegion.ThighRight) : BodyRegion.UpperTorso;
            Vector3 aim = (player.Rig.GetBone(region).position - origin).normalized;
            float error = inaccuracy + (1f - arms) * 8f + _health.Pain01 * 5f;
            for (int p = 0; p < weapon.ProjectilesPerShot; p++)
            {
                Vector3 dir = BallisticTrace.ApplySpread(aim, weapon.SpreadDegrees + error);
                BallisticTrace.Fire(weapon, origin, dir, gameObject, GameLayers.BulletMask, _hits, out _, _health);
            }
        }
    }
}
