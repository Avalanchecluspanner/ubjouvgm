using Game.Core;
using Game.Damage;
using Game.Weapons;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// The weapon a character holds. Sits in the working hand's palm and points where <see cref="CharacterAimIK"/>
    /// aims; follows the hand when the body goes limp; falls to the floor as a physics object on death, or when
    /// no arm can hold it (NPCs also drop it when the weapon arm is crippled).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WeaponHolder : MonoBehaviour
    {
        const int IgnoreRaycastLayer = 2;

        [Tooltip("Drop the weapon as soon as the weapon arm is crippled (NPCs). Otherwise only when no arm works.")]
        [SerializeField] bool dropOnWeaponArmLoss;

        CharacterRig _rig;
        CharacterAimIK _ik;
        CharacterHealth _health;
        CharacterRagdoll _ragdoll;
        WeaponModel _model;
        WeaponProfile _profile;
        Transform _attachedTo;
        bool _dropped;
        GameEventHandler<VitalStateChangedEvent> _onVital;
        GameEventHandler<ZoneStatusChangedEvent> _onZone;

        public WeaponModel Model => _model;
        public WeaponProfile Profile => _profile;
        public bool HasWeapon => _model != null && !_dropped;
        public Vector3 MuzzlePosition => _model != null && _model.Muzzle != null ? _model.Muzzle.position : HandPosition();
        public Vector3 MuzzleForward => _model != null ? _model.transform.forward : transform.forward;

        public void Configure(bool dropWhenWeaponArmLost) => dropOnWeaponArmLoss = dropWhenWeaponArmLost;

        void Awake()
        {
            _rig = GetComponent<CharacterRig>();
            TryGetComponent(out _ik);
            TryGetComponent(out _health);
            TryGetComponent(out _ragdoll);
            _onVital = OnVitalStateChanged;
            _onZone = OnZoneStatusChanged;
        }

        void OnEnable()
        {
            if (_health == null) return;
            _health.VitalStateChanged += _onVital;
            _health.ZoneStatusChanged += _onZone;
        }

        void OnDisable()
        {
            if (_health == null) return;
            _health.VitalStateChanged -= _onVital;
            _health.ZoneStatusChanged -= _onZone;
        }

        public void Equip(WeaponProfile profile)
        {
            if (_model != null && !_dropped) Destroy(_model.gameObject);
            _profile = profile;
            _dropped = false;
            _attachedTo = null;
            if (profile == null) { _model = null; return; }
            _model = WeaponModelFactory.Create(profile, IgnoreRaycastLayer);
            _model.transform.SetParent(transform, false);
            if (_ik != null) _ik.SetSupport(_model.SupportForward, _model.TwoHanded);
        }

        public void SetVisible(bool visible)
        {
            if (_model != null && !_dropped) _model.gameObject.SetActive(visible);
        }

        /// <summary>Lets go of the weapon: it becomes a loose physics object.</summary>
        public void Drop(Vector3 velocity)
        {
            if (_model == null || _dropped) return;
            _dropped = true;
            var go = _model.gameObject;
            go.SetActive(true);
            go.transform.SetParent(null, true);
            go.layer = GameLayers.Gib;
            var filter = go.GetComponent<MeshFilter>();
            var box = go.AddComponent<BoxCollider>();
            if (filter != null && filter.sharedMesh != null)
            {
                box.center = filter.sharedMesh.bounds.center;
                box.size = filter.sharedMesh.bounds.size;
            }
            var body = go.AddComponent<Rigidbody>();
            body.mass = _profile != null && (_profile.WeaponClass == WeaponClass.Rifle || _profile.WeaponClass == WeaponClass.Sniper) ? 3.5f : 1.2f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.SetVelocity(velocity);
            body.angularVelocity = Random.insideUnitSphere * 4f;
            _model = null;
        }

        void OnVitalStateChanged(in VitalStateChangedEvent e)
        {
            if (e.Current == VitalState.Dead) Drop(HandVelocity() + Random.insideUnitSphere);
        }

        void OnZoneStatusChanged(in ZoneStatusChangedEvent e)
        {
            if ((e.Current & (ZoneStatus.Crippled | ZoneStatus.Severed)) == 0) return;
            bool rightGone = _health.GetLimbFunction(LimbGroup.RightArm) <= 0f;
            bool leftGone = _health.GetLimbFunction(LimbGroup.LeftArm) <= 0f;
            if ((rightGone && leftGone) || (dropOnWeaponArmLoss && rightGone)) Drop(HandVelocity());
        }

        void LateUpdate()
        {
            if (_model == null || _dropped) return;

            bool limp = _ragdoll != null && _ragdoll.IsRagdolled;
            if (limp)
            {
                // Hand the weapon to the hand bone so it flops with the body.
                if (_attachedTo == null)
                {
                    _attachedTo = HoldingHand();
                    _model.transform.SetParent(_attachedTo, true);
                }
                return;
            }
            if (_attachedTo != null)
            {
                _attachedTo = null;
                _model.transform.SetParent(transform, true);
            }

            Vector3 aim = _ik != null ? _ik.AimDirection : transform.forward;
            Vector3 idle = Vector3.Slerp(transform.forward, Vector3.down, 0.55f).normalized;
            Vector3 forward = _ik != null ? Vector3.Slerp(idle, aim, _ik.Weight).normalized : idle;
            Vector3 up = Vector3.ProjectOnPlane(Vector3.up, forward);
            if (up.sqrMagnitude < 1e-4f) up = transform.forward;
            _model.transform.SetPositionAndRotation(HandPosition(), Quaternion.LookRotation(forward, up));
        }

        Transform HoldingHand()
        {
            bool right = _health == null || _health.GetLimbFunction(LimbGroup.RightArm) > 0f;
            return _rig.GetBone(right ? BodyRegion.HandRight : BodyRegion.HandLeft);
        }

        /// <summary>Palm of the holding hand: wrist pushed halfway toward the knuckles.</summary>
        Vector3 HandPosition()
        {
            var hand = HoldingHand();
            if (hand == null) return transform.position + Vector3.up;
            var animator = _rig.Animator;
            bool right = hand == _rig.GetBone(BodyRegion.HandRight);
            Transform knuckle = animator != null ? animator.GetBoneTransform(right ? HumanBodyBones.RightMiddleProximal : HumanBodyBones.LeftMiddleProximal) : null;
            return knuckle != null ? Vector3.Lerp(hand.position, knuckle.position, 0.5f) : hand.position;
        }

        Vector3 HandVelocity()
        {
            var hand = HoldingHand();
            var body = hand != null ? hand.GetComponent<Rigidbody>() : null;
            return body != null && !body.isKinematic ? body.GetVelocity() : Vector3.zero;
        }
    }
}
