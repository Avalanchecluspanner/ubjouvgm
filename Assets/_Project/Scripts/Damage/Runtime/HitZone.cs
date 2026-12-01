using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// Put on every ragdoll bone that has a collider. Routes hits to the owning CharacterHealth.
    /// Uses the ragdoll's own capsule/sphere colliders — no extra hitbox colliders are needed.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class HitZone : MonoBehaviour, IDamageable
    {
        [SerializeField] BodyRegion region;
        [SerializeField] CharacterHealth owner;

        Rigidbody _body;
        Collider _collider;

        public BodyRegion Region => region;
        public CharacterHealth Owner => owner;
        public Rigidbody Body => _body;
        public Collider Collider => _collider;

        void Awake() => Cache();

        void Reset() => owner = GetComponentInParent<CharacterHealth>();

        /// <summary>For rig builders and tests.</summary>
        public void Setup(BodyRegion zoneRegion, CharacterHealth zoneOwner)
        {
            region = zoneRegion;
            owner = zoneOwner;
            Cache();
        }

        void Cache()
        {
            if (owner == null) owner = GetComponentInParent<CharacterHealth>();
            TryGetComponent(out _body);
            TryGetComponent(out _collider);
        }

        public DamageResult ApplyDamage(in DamageInfo info) =>
            owner != null ? owner.ApplyDamage(info, this) : default;
    }
}
