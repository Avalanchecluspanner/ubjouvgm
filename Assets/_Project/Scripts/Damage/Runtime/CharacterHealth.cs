using System;
using System.Collections.Generic;
using Game.Core;
using UnityEngine;

namespace Game.Damage
{
    /// <summary>
    /// Per-character damage model: zone health, organs, blood volume, bleeding, burns, pain and the
    /// Alive → Incapacitated → Dying → Dead state machine. Hits arrive through <see cref="HitZone"/>s;
    /// physiology ticks at a fixed low rate via <see cref="HealthTickSystem"/>.
    /// </summary>
    /// <remarks>
    /// Event order per hit: DamageEvent → OrganDestroyedEvent(s) → ZoneStatusChangedEvent(s) → VitalStateChangedEvent.
    /// Each fires locally (C# event) then globally (EventBus) when broadcastGlobally is on.
    /// </remarks>
    [DisallowMultipleComponent]
    public sealed class CharacterHealth : MonoBehaviour
    {
        const int MaxOrganHits = 8;
        const int MaxPendingEvents = 16;
        const float MinBleedRate = 0.05f;

        [SerializeField] BodyDefinition body;
        [SerializeField] DamageSettings damageSettings;
        [Tooltip("Optional. Auto-found on this GameObject when empty.")]
        [SerializeField] ArmorLoadout armor;
        [Tooltip("Also raise events on the global EventBus (blood, audio, AI managers listen there).")]
        [SerializeField] bool broadcastGlobally = true;

        // Per-region state
        float[] _zoneHealth;
        ZoneStatus[] _zoneStatus;
        float[] _externalBleed;
        float[] _burnTime;
        float[] _burnDps;
        OrganVolume[][] _organsByRegion;

        // Per-organ state (indexed by OrganType)
        float[] _organHealth;
        float[] _internalBleed;
        OrganMask _destroyedOrgans;

        float _bloodMl;
        float _pain;
        float _dyingTimer;
        bool _paralyzed;
        VitalState _state;
        DeathCause _deathCause;
        GameObject _lastInstigator;
        WoundType _lastWound;
        HitZone[] _hitZones = Array.Empty<HitZone>();
        DamageEvent _lastDamage;
        bool _hasLastDamage;
        bool _initialized;

        readonly OrganHit[] _organHitBuffer = new OrganHit[MaxOrganHits];

        // Deferred events so listeners always observe a fully-updated character.
        bool _deferEvents;
        bool _hasPendingTransition;
        VitalState _pendingPrevious;
        DeathCause _pendingCause;
        readonly ZoneStatusChangedEvent[] _pendingZoneEvents = new ZoneStatusChangedEvent[MaxPendingEvents];
        int _pendingZoneCount;
        readonly OrganDestroyedEvent[] _pendingOrganEvents = new OrganDestroyedEvent[MaxPendingEvents];
        int _pendingOrganCount;

        public event GameEventHandler<DamageEvent> Damaged;
        public event GameEventHandler<VitalStateChangedEvent> VitalStateChanged;
        public event GameEventHandler<ZoneStatusChangedEvent> ZoneStatusChanged;
        public event GameEventHandler<OrganDestroyedEvent> OrganDestroyed;

        public BodyDefinition Body => body;
        public VitalState State => _state;
        public bool IsAlive => _state != VitalState.Dead;
        public bool IsDead => _state == VitalState.Dead;
        public bool IsParalyzed => _paralyzed;
        public OrganMask DestroyedOrgans => _destroyedOrgans;
        public DeathCause DeathCause => _deathCause;
        public float DyingTimeRemaining => _state == VitalState.Dying ? _dyingTimer : 0f;
        public float BloodMl => _bloodMl;
        public float BloodVolume01 => body != null ? _bloodMl / body.TotalBloodMl : 0f;
        public float Pain01 => body != null ? Mathf.Clamp01(_pain / body.PainIncapacitationThreshold) : 0f;
        public IReadOnlyList<HitZone> HitZones => _hitZones;

        // ---------------------------------------------------------------- lifecycle

        void Awake() => EnsureInitialized();

        void OnEnable()
        {
            EnsureInitialized();
            HealthTickSystem.Register(this);
        }

        void OnDisable() => HealthTickSystem.Unregister(this);

        /// <summary>Assign data at runtime (spawners, tests) and rebuild state.</summary>
        public void Configure(BodyDefinition bodyDefinition, DamageSettings settings)
        {
            body = bodyDefinition;
            damageSettings = settings;
            _initialized = false;
            EnsureInitialized();
        }

        public void EnsureInitialized()
        {
            if (_initialized) return;
            if (body == null || damageSettings == null)
            {
                Debug.LogError($"{name}: CharacterHealth needs a BodyDefinition and DamageSettings.", this);
                return;
            }
            if (armor == null) TryGetComponent(out armor);

            int regions = DamageEnumUtil.RegionCount;
            _zoneHealth = new float[regions];
            _zoneStatus = new ZoneStatus[regions];
            _externalBleed = new float[regions];
            _burnTime = new float[regions];
            _burnDps = new float[regions];
            _organHealth = new float[DamageEnumUtil.OrganSlotCount];
            _internalBleed = new float[DamageEnumUtil.OrganSlotCount];

            RebuildRigCache();
            _initialized = true;
            ResetHealth();
        }

        /// <summary>Re-scan HitZones and OrganVolumes (call after swapping body parts or building a rig at runtime).</summary>
        public void RebuildRigCache()
        {
            _hitZones = GetComponentsInChildren<HitZone>(true);
            foreach (var zone in _hitZones)
                if (zone.Owner == null) zone.Setup(zone.Region, this);

            var buckets = new List<OrganVolume>[DamageEnumUtil.RegionCount];
            foreach (var organ in GetComponentsInChildren<OrganVolume>(true))
                (buckets[(int)organ.Region] ??= new List<OrganVolume>()).Add(organ);

            _organsByRegion = new OrganVolume[DamageEnumUtil.RegionCount][];
            for (int i = 0; i < buckets.Length; i++)
                _organsByRegion[i] = buckets[i] != null ? buckets[i].ToArray() : Array.Empty<OrganVolume>();
        }

        /// <summary>Full heal. Use when returning a pooled NPC to service.</summary>
        public void ResetHealth()
        {
            if (!_initialized) { EnsureInitialized(); return; }

            for (int i = 0; i < DamageEnumUtil.RegionCount; i++)
            {
                _zoneHealth[i] = body.GetZone((BodyRegion)i).maxHealth;
                _zoneStatus[i] = ZoneStatus.None;
                _externalBleed[i] = 0f;
                _burnTime[i] = 0f;
                _burnDps[i] = 0f;
            }
            for (int i = 0; i < DamageEnumUtil.OrganSlotCount; i++)
            {
                _organHealth[i] = body.TryGetOrgan((OrganType)i, out var organ) ? organ.maxHealth : 0f;
                _internalBleed[i] = 0f;
            }
            _destroyedOrgans = OrganMask.None;
            _bloodMl = body.TotalBloodMl;
            _pain = 0f;
            _dyingTimer = 0f;
            _paralyzed = false;
            _state = VitalState.Alive;
            _deathCause = default;
            _lastInstigator = null;
            _hasLastDamage = false;
            _hasPendingTransition = false;
            _pendingZoneCount = _pendingOrganCount = 0;
        }

        // ---------------------------------------------------------------- queries

        public float GetZoneHealth(BodyRegion region) => _zoneHealth[(int)region];
        public float GetZoneHealth01(BodyRegion region) => _zoneHealth[(int)region] / body.GetZone(region).maxHealth;
        public ZoneStatus GetZoneStatus(BodyRegion region) => _zoneStatus[(int)region];
        public bool HasStatus(BodyRegion region, ZoneStatus status) => (_zoneStatus[(int)region] & status) != 0;
        public float GetExternalBleedRate(BodyRegion region) => _externalBleed[(int)region];

        public float GetOrganHealth01(OrganType organ) =>
            body.TryGetOrgan(organ, out var def) ? _organHealth[(int)organ] / def.maxHealth : 0f;

        public float TotalBleedRate
        {
            get
            {
                float rate = 0f;
                for (int i = 0; i < _externalBleed.Length; i++) rate += _externalBleed[i];
                for (int i = 0; i < _internalBleed.Length; i++) rate += _internalBleed[i];
                return rate;
            }
        }

        public bool TryGetLastDamage(out DamageEvent evt)
        {
            evt = _lastDamage;
            return _hasLastDamage;
        }

        /// <summary>0 = unusable (crippled, severed, paralysed), 1 = healthy. Drives limp/crawl blends, aim sway, weapon drop.</summary>
        public float GetLimbFunction(LimbGroup limb)
        {
            bool isLeg = limb == LimbGroup.LeftLeg || limb == LimbGroup.RightLeg;
            if (isLeg && (_paralyzed || HasStatus(BodyRegion.Pelvis, ZoneStatus.Crippled))) return 0f;

            var mask = DamageEnumUtil.GetLimbMask(limb);
            float function = 1f;
            for (int i = 0; i < DamageEnumUtil.RegionCount; i++)
            {
                if (!mask.Contains((BodyRegion)i)) continue;
                if ((_zoneStatus[i] & (ZoneStatus.Crippled | ZoneStatus.Severed)) != 0) return 0f;
                function = Mathf.Min(function, GetZoneHealth01((BodyRegion)i));
            }
            return function;
        }

        /// <summary>Average leg function; 0 means the character must crawl or stay down.</summary>
        public float Mobility01 => 0.5f * (GetLimbFunction(LimbGroup.LeftLeg) + GetLimbFunction(LimbGroup.RightLeg));

        // ---------------------------------------------------------------- damage

        public DamageResult ApplyDamage(in DamageInfo info, HitZone zone)
        {
            EnsureInitialized();
            if (!_initialized) return default;

            var region = zone != null ? zone.Region : BodyRegion.UpperTorso;
            ref readonly var zoneDef = ref body.GetZone(region);
            var profile = damageSettings.GetProfile(info.WoundType);
            var blunt = damageSettings.GetProfile(WoundType.Blunt);

            if (_state == VitalState.Dead)
                return HitCorpse(info, zone, region, zoneDef, profile, blunt);

            var armorHit = ArmorHit.None;
            if (armor != null) armor.TryGetArmor(region, info.WoundType, out armorHit);

            var hit = DamageCalculator.ComputeHit(info, zoneDef, profile, blunt, armorHit);
            if (armorHit.IsValid && hit.ArmorWear > 0f) armor.ApplyWear(armorHit.PieceIndex, hit.ArmorWear);

            var effective = hit.EffectiveWound == info.WoundType ? profile : blunt;
            var flags = hit.Flags;
            if (region == BodyRegion.Head) flags |= DamageFlags.Headshot;
            _lastInstigator = info.Instigator;
            _lastWound = hit.EffectiveWound;

            var cause = new DeathCause
            {
                Region = region, Wound = hit.EffectiveWound, Instigator = info.Instigator,
                Point = info.Point, Direction = info.Direction,
            };

            _deferEvents = true;
            var previousState = _state;
            float bleedAdded = 0f;

            var organsHit = ApplyOrganDamage(info, hit, effective, region, cause, ref flags, ref bleedAdded);
            ApplyZoneDamage(region, hit.ZoneDamage, effective, info.Point, info.Direction, true, cause, ref flags, ref bleedAdded);

            float externalBleed = hit.ZoneDamage * effective.ExternalBleedPerDamage * zoneDef.bleedMultiplier * Mathf.Max(0f, info.BleedMultiplier);
            if ((_zoneStatus[(int)region] & ZoneStatus.Severed) == 0)
            {
                _externalBleed[(int)region] += externalBleed;
                bleedAdded += externalBleed;
            }

            if (hit.EffectiveWound == WoundType.Fire && effective.BurnDuration > 0f)
                Ignite(region, effective.BurnDuration, effective.BurnDamagePerSecond, info.Point, info.Direction);

            _pain += hit.ZoneDamage * effective.PainMultiplier * zoneDef.painMultiplier;
            EvaluatePhysiology();

            if (_state >= VitalState.Dying && previousState < VitalState.Dying) flags |= DamageFlags.CausedDying;
            if (_state == VitalState.Dead) flags |= DamageFlags.Killed;

            var evt = BuildEvent(info, zone, region, hit.EffectiveWound, flags, hit.ZoneDamage, hit.PenetrationDepth,
                bleedAdded, organsHit, info.Direction * (info.Impulse * effective.ImpulseMultiplier));
            _deferEvents = false;
            Raise(evt);
            FlushEvents();

            return new DamageResult
            {
                Flags = flags, Region = region, OrgansHit = organsHit, DamageApplied = hit.ZoneDamage,
                PenetrationDepth = hit.PenetrationDepth, RemainingPenetration = hit.RemainingPenetration,
                ResultingState = _state,
            };
        }

        DamageResult HitCorpse(in DamageInfo info, HitZone zone, BodyRegion region, in ZoneDefinition zoneDef,
            WoundProfile profile, WoundProfile blunt)
        {
            var hit = DamageCalculator.ComputeHit(info, zoneDef, profile, blunt, ArmorHit.None);
            var flags = hit.Flags | DamageFlags.CorpseHit;
            var evt = BuildEvent(info, zone, region, info.WoundType, flags, hit.ZoneDamage, hit.PenetrationDepth, 0f,
                OrganMask.None, info.Direction * (info.Impulse * profile.ImpulseMultiplier));
            Raise(evt);
            return new DamageResult
            {
                Flags = flags, Region = region, DamageApplied = 0f, PenetrationDepth = hit.PenetrationDepth,
                RemainingPenetration = hit.RemainingPenetration, ResultingState = _state,
            };
        }

        OrganMask ApplyOrganDamage(in DamageInfo info, in HitComputation hit, WoundProfile profile, BodyRegion region,
            in DeathCause cause, ref DamageFlags flags, ref float bleedAdded)
        {
            var organs = _organsByRegion[(int)region];
            if (organs.Length == 0 || hit.ZoneDamage <= 0f) return OrganMask.None;

            var mask = OrganMask.None;

            if (hit.EffectiveWound == WoundType.Explosive)
            {
                for (int roll = 0; roll < profile.FragmentRolls; roll++)
                    for (int i = 0; i < organs.Length; i++)
                    {
                        if (UnityEngine.Random.value >= profile.FragmentOrganHitChance) continue;
                        DamageOrgan(organs[i].Organ, region, hit.ZoneDamage * profile.FragmentDamageFraction, cause, ref flags, ref bleedAdded);
                        mask |= organs[i].Organ.ToMask();
                    }
            }

            if (hit.OrganReach <= 0f || hit.OrganDamageScale <= 0f) return mask;

            Vector3 end = info.Point + info.Direction * hit.OrganReach;
            int count = DamageCalculator.ResolveOrganHits(info.Point, end, organs, _organHitBuffer);
            for (int i = 0; i < count; i++)
            {
                var organ = _organHitBuffer[i].Volume.Organ;
                // An organ split into several volumes is only hit once per shot.
                if ((mask & organ.ToMask()) != 0) continue;
                DamageOrgan(organ, region, hit.ZoneDamage * hit.OrganDamageScale, cause, ref flags, ref bleedAdded);
                mask |= organ.ToMask();
            }
            Array.Clear(_organHitBuffer, 0, count);
            return mask;
        }

        void DamageOrgan(OrganType organ, BodyRegion region, float damage, in DeathCause cause, ref DamageFlags flags, ref float bleedAdded)
        {
            if (!body.TryGetOrgan(organ, out var def)) return;
            int i = (int)organ;
            flags |= DamageFlags.OrganHit;
            if (_organHealth[i] <= 0f) return;

            float before = _organHealth[i];
            _organHealth[i] = Mathf.Max(0f, before - damage * def.damageMultiplier);

            float bleed = def.internalBleedRate * (before - _organHealth[i]) / def.maxHealth;
            _internalBleed[i] += bleed;
            bleedAdded += bleed;

            if (_organHealth[i] > 0f) return;

            _destroyedOrgans |= organ.ToMask();
            if (_pendingOrganCount < MaxPendingEvents)
                _pendingOrganEvents[_pendingOrganCount++] = new OrganDestroyedEvent
                {
                    Target = this, Organ = organ, Region = region, Wound = cause.Wound, Point = cause.Point,
                };

            var organCause = cause;
            organCause.Organ = organ;
            organCause.Region = region;
            switch (def.failureEffect)
            {
                case OrganFailureEffect.InstantDeath:
                    organCause.Reason = organ == OrganType.Brain ? DeathReason.BrainDestroyed : DeathReason.OrganFailure;
                    TransitionTo(VitalState.Dead, organCause);
                    break;
                case OrganFailureEffect.Dying:
                    organCause.Reason = DeathReason.OrganFailure;
                    EnterDying(organCause, def.dyingDuration);
                    break;
                case OrganFailureEffect.Paralysis:
                    _paralyzed = true;
                    TransitionTo(VitalState.Incapacitated, organCause);
                    break;
                case OrganFailureEffect.Incapacitate:
                    TransitionTo(VitalState.Incapacitated, organCause);
                    break;
            }
        }

        void ApplyZoneDamage(BodyRegion region, float amount, WoundProfile profile, Vector3 point, Vector3 direction,
            bool fromHit, in DeathCause cause, ref DamageFlags flags, ref float bleedAdded)
        {
            int r = (int)region;
            if (amount <= 0f || (_zoneStatus[r] & ZoneStatus.Severed) != 0) return;
            ref readonly var zoneDef = ref body.GetZone(region);

            _zoneHealth[r] = Mathf.Max(0f, _zoneHealth[r] - amount);
            var previous = _zoneStatus[r];
            var status = previous;

            if (zoneDef.cripplesWhenDamaged && _zoneHealth[r] <= zoneDef.maxHealth * zoneDef.crippleThreshold)
                status |= ZoneStatus.Crippled;
            if (_zoneHealth[r] <= 0f) status |= ZoneStatus.Destroyed;

            bool sever = fromHit && zoneDef.canBeSevered && profile.CanSever && _zoneHealth[r] <= 0f
                         && amount >= zoneDef.maxHealth * profile.SeverDamageFraction;

            if (sever)
            {
                Sever(region, profile.WoundType, point, direction);
                _externalBleed[r] = 0f;
                // Stump bleeds from the proximal zone; the severed part itself no longer belongs to the body.
                float stumpBleed = zoneDef.severBleedRate;
                bleedAdded += stumpBleed;
                AddStumpBleed(region, stumpBleed);
                flags |= DamageFlags.Severed;
            }
            else if (status != previous)
            {
                SetZoneStatus(region, status, profile.WoundType, point, direction);
            }

            if ((status & ZoneStatus.Crippled) != 0 && (previous & ZoneStatus.Crippled) == 0) flags |= DamageFlags.Crippled;

            bool newlyDestroyed = (status & ZoneStatus.Destroyed) != 0 && (previous & ZoneStatus.Destroyed) == 0;
            if (!newlyDestroyed) return;

            var zoneCause = cause;
            zoneCause.Region = region;
            if (sever && (region == BodyRegion.Neck || region == BodyRegion.Head))
            {
                zoneCause.Reason = DeathReason.Decapitated;
                TransitionTo(VitalState.Dead, zoneCause);
            }
            else if (zoneDef.instantKillOnDestroy)
            {
                zoneCause.Reason = DeathReason.VitalZoneDestroyed;
                TransitionTo(VitalState.Dead, zoneCause);
            }
            else if (zoneDef.vital)
            {
                zoneCause.Reason = DeathReason.VitalZoneDestroyed;
                var range = body.VitalZoneDyingDuration;
                EnterDying(zoneCause, UnityEngine.Random.Range(range.x, range.y));
            }
        }

        void Sever(BodyRegion root, WoundType wound, Vector3 point, Vector3 direction)
        {
            var distal = DamageEnumUtil.GetDistal(root);
            for (int i = 0; i < DamageEnumUtil.RegionCount; i++)
            {
                var region = (BodyRegion)i;
                if (!distal.Contains(region)) continue;
                _zoneHealth[i] = 0f;
                _externalBleed[i] = 0f;
                _burnTime[i] = 0f;
                SetZoneStatus(region, ZoneStatus.Crippled | ZoneStatus.Destroyed | ZoneStatus.Severed, wound, point, direction);
            }
        }

        void AddStumpBleed(BodyRegion severed, float rate)
        {
            // Attribute stump bleeding to the parent zone so blood VFX emit from the body side.
            BodyRegion parent;
            switch (severed)
            {
                case BodyRegion.Neck: case BodyRegion.Head: parent = BodyRegion.UpperTorso; break;
                case BodyRegion.UpperArmLeft: case BodyRegion.UpperArmRight: parent = BodyRegion.UpperTorso; break;
                case BodyRegion.LowerArmLeft: parent = BodyRegion.UpperArmLeft; break;
                case BodyRegion.LowerArmRight: parent = BodyRegion.UpperArmRight; break;
                case BodyRegion.HandLeft: parent = BodyRegion.LowerArmLeft; break;
                case BodyRegion.HandRight: parent = BodyRegion.LowerArmRight; break;
                case BodyRegion.ThighLeft: case BodyRegion.ThighRight: parent = BodyRegion.Pelvis; break;
                case BodyRegion.CalfLeft: parent = BodyRegion.ThighLeft; break;
                case BodyRegion.CalfRight: parent = BodyRegion.ThighRight; break;
                case BodyRegion.FootLeft: parent = BodyRegion.CalfLeft; break;
                case BodyRegion.FootRight: parent = BodyRegion.CalfRight; break;
                default: parent = severed; break;
            }
            _externalBleed[(int)parent] += rate;
        }

        void Ignite(BodyRegion region, float duration, float dps, Vector3 point, Vector3 direction)
        {
            int r = (int)region;
            if ((_zoneStatus[r] & ZoneStatus.Severed) != 0) return;
            _burnTime[r] = Mathf.Max(_burnTime[r], duration);
            _burnDps[r] = Mathf.Max(_burnDps[r], dps);
            if ((_zoneStatus[r] & ZoneStatus.Burning) == 0)
                SetZoneStatus(region, _zoneStatus[r] | ZoneStatus.Burning, WoundType.Fire, point, direction);
        }

        void SetZoneStatus(BodyRegion region, ZoneStatus status, WoundType wound, Vector3 point, Vector3 direction)
        {
            int r = (int)region;
            var previous = _zoneStatus[r];
            if (previous == status) return;
            _zoneStatus[r] = status;
            if (_pendingZoneCount < MaxPendingEvents)
                _pendingZoneEvents[_pendingZoneCount++] = new ZoneStatusChangedEvent
                {
                    Target = this, Region = region, Previous = previous, Current = status,
                    Wound = wound, Point = point, Direction = direction,
                };
            if (!_deferEvents) FlushEvents();
        }

        // ---------------------------------------------------------------- state machine

        void EnterDying(in DeathCause cause, float duration)
        {
            if (_state == VitalState.Dead) return;
            _dyingTimer = _state == VitalState.Dying ? Mathf.Min(_dyingTimer, duration) : duration;
            TransitionTo(VitalState.Dying, cause);
        }

        void TransitionTo(VitalState next, in DeathCause cause)
        {
            if (next == _state) return;
            bool recovering = _state == VitalState.Incapacitated && next == VitalState.Alive;
            if (next < _state && !recovering) return;

            if (!_hasPendingTransition)
            {
                _pendingPrevious = _state;
                _hasPendingTransition = true;
            }
            _state = next;
            _pendingCause = cause;
            if (next >= VitalState.Dying) _deathCause = cause;
            if (next == VitalState.Dead) _dyingTimer = 0f;

            if (!_deferEvents) FlushEvents();
        }

        void EvaluatePhysiology()
        {
            if (_state == VitalState.Dead) return;

            float bloodLoss = 1f - BloodVolume01;
            if (bloodLoss >= body.LethalBloodLoss)
            {
                TransitionTo(VitalState.Dead, MakeCause(DeathReason.BloodLoss, WorstBleedingRegion()));
                return;
            }

            bool incapacitating = _paralyzed
                                  || bloodLoss >= body.IncapacitatedBloodLoss
                                  || _pain >= body.PainIncapacitationThreshold;

            if (_state == VitalState.Alive && incapacitating)
            {
                TransitionTo(VitalState.Incapacitated, MakeCause(DeathReason.None, WorstBleedingRegion()));
            }
            else if (_state == VitalState.Incapacitated && !_paralyzed
                     && bloodLoss < body.IncapacitatedBloodLoss
                     && _pain <= body.PainIncapacitationThreshold * body.PainRecoveryFraction)
            {
                TransitionTo(VitalState.Alive, default);
            }
        }

        DeathCause MakeCause(DeathReason reason, BodyRegion region) =>
            new DeathCause { Reason = reason, Region = region, Wound = _lastWound, Instigator = _lastInstigator };

        BodyRegion WorstBleedingRegion()
        {
            int worst = (int)BodyRegion.UpperTorso;
            float max = 0f;
            for (int i = 0; i < _externalBleed.Length; i++)
                if (_externalBleed[i] > max) { max = _externalBleed[i]; worst = i; }
            return (BodyRegion)worst;
        }

        /// <summary>Scripted kill (fall damage, executions, cutscenes).</summary>
        public void Kill(DeathCause cause)
        {
            EnsureInitialized();
            if (cause.Reason == DeathReason.None) cause.Reason = DeathReason.Scripted;
            TransitionTo(VitalState.Dead, cause);
        }

        /// <summary>Stops all bleeding and burning (medkit, tourniquet, extinguisher).</summary>
        public void Stabilize()
        {
            for (int i = 0; i < _externalBleed.Length; i++) _externalBleed[i] = 0f;
            for (int i = 0; i < _internalBleed.Length; i++) _internalBleed[i] = 0f;
            for (int i = 0; i < _burnTime.Length; i++)
            {
                _burnTime[i] = 0f;
                if ((_zoneStatus[i] & ZoneStatus.Burning) != 0)
                    SetZoneStatus((BodyRegion)i, _zoneStatus[i] & ~ZoneStatus.Burning, WoundType.Fire, transform.position, Vector3.zero);
            }
        }

        // ---------------------------------------------------------------- simulation

        /// <summary>Advances bleeding, burns, pain and dying timers. Called by HealthTickSystem (~10 Hz).</summary>
        public void Simulate(float dt)
        {
            if (!_initialized || dt <= 0f) return;

            // Corpses keep draining so blood pools can grow from the remaining volume.
            float rate = 0f;
            float externalDecay = Mathf.Max(0f, 1f - body.ClotRatePerSecond * dt);
            float internalDecay = Mathf.Max(0f, 1f - body.InternalClotRatePerSecond * dt);
            for (int i = 0; i < _externalBleed.Length; i++)
            {
                rate += _externalBleed[i];
                _externalBleed[i] = _externalBleed[i] * externalDecay < MinBleedRate ? 0f : _externalBleed[i] * externalDecay;
            }
            for (int i = 0; i < _internalBleed.Length; i++)
            {
                rate += _internalBleed[i];
                _internalBleed[i] *= internalDecay;
            }
            _bloodMl = Mathf.Max(0f, _bloodMl - rate * dt);

            if (_state == VitalState.Dead) return;

            _deferEvents = true;
            TickBurns(dt);
            _pain = Mathf.Max(0f, _pain - body.PainDecayPerSecond * dt);

            if (_state == VitalState.Dying)
            {
                _dyingTimer -= dt;
                if (_dyingTimer <= 0f) TransitionTo(VitalState.Dead, _deathCause);
            }
            EvaluatePhysiology();
            _deferEvents = false;
            FlushEvents();
        }

        void TickBurns(float dt)
        {
            var fire = damageSettings.GetProfile(WoundType.Fire);
            for (int i = 0; i < _burnTime.Length; i++)
            {
                if (_burnTime[i] <= 0f) continue;
                var region = (BodyRegion)i;
                _burnTime[i] -= dt;

                float damage = _burnDps[i] * dt * body.GetZone(region).damageMultiplier;
                var cause = new DeathCause { Region = region, Wound = WoundType.Fire, Instigator = _lastInstigator };
                var flags = DamageFlags.None;
                float bleed = 0f;
                ApplyZoneDamage(region, damage, fire, transform.position, Vector3.up, false, cause, ref flags, ref bleed);
                _pain += damage * fire.PainMultiplier;

                if (_burnTime[i] <= 0f)
                {
                    _burnTime[i] = 0f;
                    _burnDps[i] = 0f;
                    SetZoneStatus(region, _zoneStatus[i] & ~ZoneStatus.Burning, WoundType.Fire, transform.position, Vector3.zero);
                }
            }
        }

        // ---------------------------------------------------------------- events

        DamageEvent BuildEvent(in DamageInfo info, HitZone zone, BodyRegion region, WoundType wound, DamageFlags flags,
            float damage, float depth, float bleed, OrganMask organs, Vector3 impulse)
        {
            return new DamageEvent
            {
                Target = this, Zone = zone, HitBody = zone != null ? zone.Body : null,
                Instigator = info.Instigator, Source = info.Source,
                Region = region, WoundType = wound, OriginalWoundType = info.WoundType,
                OrgansHit = organs, Flags = flags,
                Point = info.Point, Normal = info.Normal, Direction = info.Direction, Impulse = impulse,
                Damage = damage, PenetrationDepth = depth, BleedRateAdded = bleed,
                ZoneHealth01 = GetZoneHealth01(region), BloodVolume01 = BloodVolume01, VitalState = _state,
            };
        }

        void Raise(in DamageEvent evt)
        {
            _lastDamage = evt;
            _hasLastDamage = true;
            Damaged?.Invoke(in evt);
            if (broadcastGlobally) EventBus<DamageEvent>.Raise(in evt);
        }

        void FlushEvents()
        {
            for (int i = 0; i < _pendingOrganCount; i++)
            {
                OrganDestroyed?.Invoke(in _pendingOrganEvents[i]);
                if (broadcastGlobally) EventBus<OrganDestroyedEvent>.Raise(in _pendingOrganEvents[i]);
            }
            _pendingOrganCount = 0;

            for (int i = 0; i < _pendingZoneCount; i++)
            {
                ZoneStatusChanged?.Invoke(in _pendingZoneEvents[i]);
                if (broadcastGlobally) EventBus<ZoneStatusChangedEvent>.Raise(in _pendingZoneEvents[i]);
            }
            _pendingZoneCount = 0;

            if (_hasPendingTransition)
            {
                _hasPendingTransition = false;
                if (_pendingPrevious != _state)
                {
                    var evt = new VitalStateChangedEvent { Target = this, Previous = _pendingPrevious, Current = _state, Cause = _pendingCause };
                    VitalStateChanged?.Invoke(in evt);
                    if (broadcastGlobally) EventBus<VitalStateChangedEvent>.Raise(in evt);
                }
            }
        }

        // ---------------------------------------------------------------- save / load

        public HealthSnapshot CaptureSnapshot()
        {
            EnsureInitialized();
            var zoneStatus = new byte[_zoneStatus.Length];
            for (int i = 0; i < zoneStatus.Length; i++) zoneStatus[i] = (byte)_zoneStatus[i];
            return new HealthSnapshot
            {
                zoneHealth = (float[])_zoneHealth.Clone(),
                zoneStatus = zoneStatus,
                externalBleed = (float[])_externalBleed.Clone(),
                burnTime = (float[])_burnTime.Clone(),
                burnDps = (float[])_burnDps.Clone(),
                organHealth = (float[])_organHealth.Clone(),
                internalBleed = (float[])_internalBleed.Clone(),
                destroyedOrgans = (int)_destroyedOrgans,
                bloodMl = _bloodMl,
                pain = _pain,
                dyingTimer = _dyingTimer,
                paralyzed = _paralyzed,
                state = _state,
                deathReason = _deathCause.Reason,
                deathRegion = _deathCause.Region,
                deathWound = _deathCause.Wound,
                deathOrgan = _deathCause.Organ,
            };
        }

        /// <summary>Restores silently (no events). The save system restores ragdoll/animation state itself.</summary>
        public void RestoreSnapshot(HealthSnapshot snapshot)
        {
            EnsureInitialized();
            if (snapshot == null) return;
            CopyInto(snapshot.zoneHealth, _zoneHealth);
            CopyInto(snapshot.externalBleed, _externalBleed);
            CopyInto(snapshot.burnTime, _burnTime);
            CopyInto(snapshot.burnDps, _burnDps);
            CopyInto(snapshot.organHealth, _organHealth);
            CopyInto(snapshot.internalBleed, _internalBleed);
            if (snapshot.zoneStatus != null)
                for (int i = 0; i < Mathf.Min(snapshot.zoneStatus.Length, _zoneStatus.Length); i++)
                    _zoneStatus[i] = (ZoneStatus)snapshot.zoneStatus[i];

            _destroyedOrgans = (OrganMask)snapshot.destroyedOrgans;
            _bloodMl = snapshot.bloodMl;
            _pain = snapshot.pain;
            _dyingTimer = snapshot.dyingTimer;
            _paralyzed = snapshot.paralyzed;
            _state = snapshot.state;
            _deathCause = new DeathCause
            {
                Reason = snapshot.deathReason, Region = snapshot.deathRegion,
                Wound = snapshot.deathWound, Organ = snapshot.deathOrgan,
            };
            _hasPendingTransition = false;
            _pendingZoneCount = _pendingOrganCount = 0;
        }

        static void CopyInto(float[] source, float[] destination)
        {
            if (source == null) return;
            Array.Copy(source, destination, Mathf.Min(source.Length, destination.Length));
        }
    }
}
