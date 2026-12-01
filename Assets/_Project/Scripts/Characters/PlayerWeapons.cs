using System;
using Game.Core;
using Game.Damage;
using Game.Weapons;
using UnityEngine;

namespace Game.Characters
{
    /// <summary>
    /// The player's guns and blades. Rounds leave from the weapon hand toward the point under the crosshair.
    /// Arm damage is not cosmetic: a hurt arm opens the spread, and with both arms gone nothing fires.
    /// </summary>
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerWeapons : MonoBehaviour
    {
        [SerializeField] WeaponProfile[] weapons = new WeaponProfile[0];
        [SerializeField] ThirdPersonCamera aimCamera;
        [SerializeField] Material tracerMaterial;
        [SerializeField] float tracerLifetime = 0.07f;

        const int TracerCount = 24;
        readonly ShotHit[] _hits = new ShotHit[8];
        LineRenderer[] _tracers;
        float[] _tracerAge;
        int _nextTracer, _current;
        float _nextFireTime;
        PlayerController _player;

        public WeaponProfile Current => weapons.Length > 0 ? weapons[_current] : null;
        /// <summary>Weapon, and whether the first projectile hit a character.</summary>
        public event Action<WeaponProfile, bool> Fired;
        /// <summary>Raised when a shot from this player kills.</summary>
        public event Action<CharacterHealth> Killed;

        public void Configure(WeaponProfile[] loadout, ThirdPersonCamera camera, Material tracer)
        {
            weapons = loadout;
            aimCamera = camera;
            tracerMaterial = tracer;
        }

        void Awake()
        {
            _player = GetComponent<PlayerController>();
            _tracers = new LineRenderer[TracerCount];
            _tracerAge = new float[TracerCount];
            var holder = new GameObject("Tracers").transform;
            for (int i = 0; i < TracerCount; i++)
            {
                var line = new GameObject("Tracer").AddComponent<LineRenderer>();
                line.transform.SetParent(holder, false);
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.widthMultiplier = 0.012f;
                line.sharedMaterial = tracerMaterial;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                line.enabled = false;
                _tracers[i] = line;
                _tracerAge[i] = float.MaxValue;
            }
        }

        void Update()
        {
            UpdateTracers();
            if (!_player.HasControl) return;
            if (aimCamera == null && Camera.main != null) aimCamera = Camera.main.GetComponent<ThirdPersonCamera>();

            for (int i = 0; i < weapons.Length && i < 9; i++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + i) && weapons[i] != null) _current = i;

            var weapon = Current;
            if (weapon == null || aimCamera == null) return;
            bool trigger = weapon.FireMode == FireMode.Auto ? Input.GetMouseButton(0) : Input.GetMouseButtonDown(0);
            if (!trigger || Time.time < _nextFireTime || Cursor.lockState != CursorLockMode.Locked) return;

            var health = _player.Health;
            float rightArm = health.GetLimbFunction(LimbGroup.RightArm), leftArm = health.GetLimbFunction(LimbGroup.LeftArm);
            float grip = Mathf.Max(rightArm, leftArm * 0.7f);
            if (grip <= 0f) return;

            _nextFireTime = Time.time + weapon.SecondsPerShot;
            Fire(weapon, health, grip);
        }

        void Fire(WeaponProfile weapon, CharacterHealth health, float grip)
        {
            Transform hand = _player.Rig.GetBone(health.GetLimbFunction(LimbGroup.RightArm) > 0f ? BodyRegion.HandRight : BodyRegion.HandLeft);
            Vector3 origin = hand.position + transform.forward * 0.25f;
            Vector3 target = aimCamera.GetAimPoint(weapon.MaxRange, health);
            Vector3 aim = target - origin;
            // Target is closer than the hand (hugging a wall): shoot straight where the camera looks.
            if (aim.sqrMagnitude < 0.25f) aim = aimCamera.transform.forward;
            aim.Normalize();

            // A shaking, bleeding arm cannot hold a group.
            float spread = weapon.SpreadDegrees + (1f - grip) * 5f + health.Pain01 * 2f;
            bool hitCharacter = false;
            for (int p = 0; p < weapon.ProjectilesPerShot; p++)
            {
                Vector3 dir = BallisticTrace.ApplySpread(aim, spread);
                int count = BallisticTrace.Fire(weapon, origin, dir, gameObject, GameLayers.BulletMask, _hits, out var end, health);
                if (!weapon.IsMelee) ShowTracer(origin, end, weapon.TracerColor);
                for (int i = 0; i < count; i++)
                {
                    if (!_hits[i].HitDamageable || _hits[i].Target == null) continue;
                    hitCharacter = true;
                    if ((_hits[i].Result.Flags & DamageFlags.Killed) != 0) Killed?.Invoke(_hits[i].Target);
                }
            }
            Fired?.Invoke(weapon, hitCharacter);
        }

        void ShowTracer(Vector3 from, Vector3 to, Color color)
        {
            var line = _tracers[_nextTracer];
            _tracerAge[_nextTracer] = 0f;
            _nextTracer = (_nextTracer + 1) % TracerCount;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startColor = color;
            line.endColor = color;
            line.enabled = true;
        }

        void UpdateTracers()
        {
            for (int i = 0; i < TracerCount; i++)
            {
                if (_tracerAge[i] > tracerLifetime) continue;
                _tracerAge[i] += Time.unscaledDeltaTime;
                if (_tracerAge[i] > tracerLifetime) _tracers[i].enabled = false;
            }
        }
    }
}
