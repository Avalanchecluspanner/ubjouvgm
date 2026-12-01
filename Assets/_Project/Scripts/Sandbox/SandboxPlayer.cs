using Game.Damage;
using Game.Weapons;
using UnityEngine;

namespace Game.Sandbox
{
    /// <summary>
    /// Test-range player: fly camera, weapon slots 1–9, hit readout HUD.
    /// LMB fire · WASD/QE move · Shift fast · R respawn NPCs · N spawn NPC · K kill all · Esc free cursor.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class SandboxPlayer : MonoBehaviour
    {
        [SerializeField] WeaponProfile[] weapons = new WeaponProfile[0];
        [SerializeField] LayerMask hitMask = ~0;
        [SerializeField] float moveSpeed = 4f;
        [SerializeField] float lookSensitivity = 2f;

        [Header("Tracers")]
        [SerializeField] Material tracerMaterial;
        [SerializeField] float tracerLifetime = 0.08f;

        [Header("Runtime NPC spawning (N)")]
        [SerializeField] BodyDefinition npcBody;
        [SerializeField] DamageSettings npcDamage;
        [SerializeField] DeathReactionTable npcReactions;
        [SerializeField] Material npcSkin;

        const int TracerPoolSize = 24;
        readonly ShotHit[] _hits = new ShotHit[8];
        LineRenderer[] _tracers;
        float[] _tracerAge;
        int _nextTracer;

        int _current;
        float _nextFireTime;
        float _yaw, _pitch;
        int _spawned;
        string _lastHit = "—";
        CharacterHealth _lastTarget;

        public void Configure(WeaponProfile[] weaponSet, Material tracer, BodyDefinition body, DamageSettings damage,
            DeathReactionTable reactions, Material skin)
        {
            weapons = weaponSet; tracerMaterial = tracer;
            npcBody = body; npcDamage = damage; npcReactions = reactions; npcSkin = skin;
        }

        void Awake()
        {
            var euler = transform.eulerAngles;
            _yaw = euler.y;
            _pitch = euler.x > 180f ? euler.x - 360f : euler.x;

            _tracers = new LineRenderer[TracerPoolSize];
            _tracerAge = new float[TracerPoolSize];
            for (int i = 0; i < TracerPoolSize; i++)
            {
                var line = new GameObject("Tracer").AddComponent<LineRenderer>();
                line.transform.SetParent(transform, false);
                line.useWorldSpace = true;
                line.positionCount = 2;
                line.widthMultiplier = 0.01f;
                line.sharedMaterial = tracerMaterial;
                line.enabled = false;
                _tracers[i] = line;
                _tracerAge[i] = float.MaxValue;
            }
        }

        void OnEnable() => Cursor.lockState = CursorLockMode.Locked;

        void Update()
        {
            if (SandboxInput.UnlockPressed)
                Cursor.lockState = Cursor.lockState == CursorLockMode.Locked ? CursorLockMode.None : CursorLockMode.Locked;
            if (Cursor.lockState != CursorLockMode.Locked && SandboxInput.FirePressed)
                Cursor.lockState = CursorLockMode.Locked;

            Look();
            Move();
            HandleWeaponSwitch();
            HandleFire();
            UpdateTracers();

            if (SandboxInput.ResetPressed)
                foreach (var ragdoll in FindObjectsByType<SandboxRagdoll>(FindObjectsSortMode.None)) ragdoll.Respawn();
            if (SandboxInput.SpawnPressed) SpawnNpc();
            if (SandboxInput.KillAllPressed) KillAll();
        }

        static void KillAll()
        {
            foreach (var health in FindObjectsByType<CharacterHealth>(FindObjectsSortMode.None))
                if (!health.IsDead) health.Kill(new DeathCause { Reason = DeathReason.Scripted, Region = BodyRegion.UpperTorso });
        }

        void Look()
        {
            if (Cursor.lockState != CursorLockMode.Locked) return;
            var look = SandboxInput.Look * lookSensitivity;
            _yaw += look.x;
            _pitch = Mathf.Clamp(_pitch - look.y, -85f, 85f);
            transform.rotation = Quaternion.Euler(_pitch, _yaw, 0f);
        }

        void Move()
        {
            var input = SandboxInput.Move;
            float speed = moveSpeed * (SandboxInput.Sprint ? 3f : 1f);
            var planarForward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var move = transform.right * input.x + Vector3.up * input.y + planarForward * input.z;
            transform.position += move * (speed * Time.unscaledDeltaTime);
        }

        void HandleWeaponSwitch()
        {
            int slot = SandboxInput.WeaponSlotPressed();
            if (slot >= 0 && slot < weapons.Length && weapons[slot] != null) _current = slot;
        }

        void HandleFire()
        {
            if (weapons.Length == 0 || Cursor.lockState != CursorLockMode.Locked) return;
            var weapon = weapons[_current];
            if (weapon == null) return;

            bool trigger = weapon.FireMode == FireMode.Auto ? SandboxInput.FireHeld : SandboxInput.FirePressed;
            if (!trigger || Time.time < _nextFireTime) return;
            _nextFireTime = Time.time + weapon.SecondsPerShot;

            for (int p = 0; p < weapon.ProjectilesPerShot; p++)
            {
                var dir = BallisticTrace.ApplySpread(transform.forward, weapon.SpreadDegrees);
                int count = BallisticTrace.Fire(weapon, transform.position, dir, gameObject, hitMask, _hits, out var end);
                if (!weapon.IsMelee) ShowTracer(transform.position + transform.forward * 0.3f - transform.up * 0.08f, end, weapon.TracerColor);
                if (p == 0) Describe(weapon, count);
            }
        }

        void Describe(WeaponProfile weapon, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!_hits[i].HitDamageable) continue;
                var r = _hits[i].Result;
                _lastTarget = _hits[i].Target;
                _lastHit = $"{weapon.DisplayName} → {r.Region}  dmg {r.DamageApplied:0.0}  depth {r.PenetrationDepth * 100f:0}cm\n" +
                           $"organs: {r.OrgansHit}   flags: {r.Flags}";
                return;
            }
            _lastHit = count > 0 ? $"{weapon.DisplayName} → surface" : $"{weapon.DisplayName} → miss";
        }

        string LiveTargetStatus()
        {
            var t = _lastTarget;
            if (t == null) return "";
            string status =
                $"{t.name}: {t.State}  blood {t.BloodVolume01:P0}  bleed {t.TotalBleedRate:0} ml/s  pain {t.Pain01:P0}" +
                (t.State == VitalState.Dying ? $"  dying {t.DyingTimeRemaining:0.0}s" : "") + "\n" +
                $"legs L {t.GetLimbFunction(LimbGroup.LeftLeg):0.00} R {t.GetLimbFunction(LimbGroup.RightLeg):0.00}  " +
                $"arms L {t.GetLimbFunction(LimbGroup.LeftArm):0.00} R {t.GetLimbFunction(LimbGroup.RightArm):0.00}";
            if (t.State >= VitalState.Dying)
                status += $"\ncause: {t.DeathCause.Reason} ({t.DeathCause.Region}, {t.DeathCause.Wound}, organ {t.DeathCause.Organ})";
            return status;
        }

        void SpawnNpc()
        {
            if (npcBody == null || npcDamage == null) return;
            var forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
            var right = Vector3.Cross(Vector3.up, forward);
            // 6-wide grid filled center-out (0, +1, -1, +2, ...) so the first spawn lands straight ahead.
            int index = _spawned++;
            int column = index % 6;
            float lateral = ((column + 1) / 2) * (column % 2 == 1 ? 1f : -1f);
            var position = transform.position + forward * (5f + (index / 6) * 1.2f) + right * lateral;
            position.y = 0f;
            var settings = new SandboxNpcBuilder.Settings { Body = npcBody, Damage = npcDamage, Reactions = npcReactions, Skin = npcSkin };
            SandboxNpcBuilder.Build($"NPC_Spawned_{_spawned}", position, Quaternion.LookRotation(-forward), settings);
        }

        void ShowTracer(Vector3 from, Vector3 to, Color color)
        {
            var line = _tracers[_nextTracer];
            _tracerAge[_nextTracer] = 0f;
            _nextTracer = (_nextTracer + 1) % _tracers.Length;
            line.SetPosition(0, from);
            line.SetPosition(1, to);
            line.startColor = color;
            line.endColor = color;
            line.enabled = true;
        }

        void UpdateTracers()
        {
            for (int i = 0; i < _tracers.Length; i++)
            {
                if (_tracerAge[i] > tracerLifetime) continue;
                _tracerAge[i] += Time.unscaledDeltaTime;
                if (_tracerAge[i] > tracerLifetime) _tracers[i].enabled = false;
            }
        }

        void OnGUI()
        {
            float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
            GUI.Label(new Rect(cx - 5f, cy - 11f, 20f, 20f), "+");

            var weapon = weapons.Length > 0 ? weapons[_current] : null;
            string slots = "";
            for (int i = 0; i < weapons.Length; i++)
                if (weapons[i] != null) slots += (i == _current ? $"[{i + 1} {weapons[i].DisplayName}] " : $"{i + 1} {weapons[i].DisplayName}  ");

            GUI.Box(new Rect(10f, 10f, 640f, 140f), GUIContent.none);
            GUI.Label(new Rect(18f, 14f, 630f, 20f), slots);
            GUI.Label(new Rect(18f, 34f, 630f, 40f), _lastHit);
            GUI.Label(new Rect(18f, 74f, 630f, 72f), LiveTargetStatus());
            GUI.Label(new Rect(10f, Screen.height - 26f, 900f, 22f),
                $"LMB fire · 1-9 weapons · WASD/QE move · Shift fast · R respawn · N spawn NPC · K kill all · Esc cursor   |   " +
                $"active health sims: {HealthTickSystem.ActiveCount}   weapon: {(weapon != null ? weapon.DisplayName : "none")}");
        }
    }
}
