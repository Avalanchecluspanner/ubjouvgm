using System;
using System.Collections.Generic;
using Carl.Body;
using Carl.Core;
using UnityEngine;

namespace Carl.Damage
{
    /// <summary>
    /// Shared damage model for the player and NPCs: per-part health, fractures, organ damage with organ-specific effects,
    /// external wounds and internal bleeding against a blood volume, breathing/oxygen, pain and life states.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CarlRagdoll))]
    public sealed class CarlHealth : MonoBehaviour
    {
        public static readonly List<CarlHealth> All = new List<CarlHealth>(64);

        [Tooltip("Scales incoming damage (the player uses less than 1 so a test session lasts longer).")]
        [SerializeField] float damageTakenMultiplier = 1f;
        [SerializeField] float bleedMultiplier = 1f;
        [Tooltip("A single hit to a leg dealing at least this much damage breaks the leg and forces crawling.")]
        [SerializeField] float legCrippleDamage = 12f;
        [Tooltip("Fraction of blood volume lost at which the character passes out.")]
        [SerializeField, Range(0.2f, 0.5f)] float unconsciousBloodLoss = 0.36f;
        [Tooltip("Fraction of blood volume lost at which the character dies.")]
        [SerializeField, Range(0.3f, 0.7f)] float lethalBloodLoss = 0.5f;
        [SerializeField] bool invulnerable;

        public int Faction;
        public bool IsPlayer;
        public string DisplayName = "Subject";

        CarlRig rig;
        CarlRagdoll ragdoll;
        OrganMap organMap;
        readonly float[] partHealth = new float[BodyParts.Count];
        readonly bool[] fractured = new bool[BodyParts.Count];
        readonly float[] organHealth = new float[Organs.Count];
        readonly bool[] organDamaged = new bool[Organs.Count];
        readonly bool[] organDestroyed = new bool[Organs.Count];
        readonly List<Wound> wounds = new List<Wound>(32);
        readonly List<Organ> organScratch = new List<Organ>(8);

        float bloodMax;
        float blood;
        float internalBleed;
        float pain;
        float oxygen = 1f;
        float breathing = 1f;
        float coughTimer;
        bool legsParalyzed;
        bool fullyParalyzed;
        LifeState state = LifeState.Alive;
        string cause = string.Empty;
        float stateSince;
        float lastHitTime = -100f;
        GameObject lastInstigator;
        Vector3 lastImpulse;
        Vector3 lastImpulsePoint;
        BodyPart lastPart = BodyPart.Chest;
        bool initialised;

        /// <summary>Raised after any hit is applied (local listeners: animation flinch, face, HUD).</summary>
        public event Action<CharacterHitEvent> Damaged;
        public event Action<LifeState, LifeState> StateChanged;
        /// <summary>Raised when an organ is first damaged.</summary>
        public event Action<Organ, bool> OrganDamaged;

        public CarlRig Rig => rig;
        public CarlRagdoll Ragdoll => ragdoll;
        public OrganMap OrganMap => organMap;
        public LifeState State => state;
        public bool IsAlive => state != LifeState.Dead;
        public bool IsConscious => state == LifeState.Alive;
        public string CauseOfDeath => cause;
        public float StateTime => Time.time - stateSince;
        public float TimeSinceHit => Time.time - lastHitTime;
        public GameObject LastInstigator => lastInstigator;
        public float BloodVolume => blood;
        public float BloodMax => bloodMax;
        public float BloodLoss01 => 1f - blood / bloodMax;
        public float Pain => pain;
        public float Breathing => breathing;
        public float Oxygen => oxygen;
        public bool LegsParalyzed => legsParalyzed;
        public IReadOnlyList<Wound> Wounds => wounds;
        public float InternalBleedRate => internalBleed;
        public bool Invulnerable { get => invulnerable; set => invulnerable = value; }
        public float DamageTakenMultiplier { get => damageTakenMultiplier; set => damageTakenMultiplier = value; }

        public float ExternalBleedRate
        {
            get
            {
                float sum = 0f;
                foreach (var w in wounds) sum += w.BleedRate;
                return sum;
            }
        }

        public float TotalBleedRate => ExternalBleedRate + internalBleed;

        public float PartHealth01(BodyPart part) => Mathf.Clamp01(partHealth[(int)part] / BodyParts.Get(part).MaxHealth);
        public bool IsFractured(BodyPart part) => fractured[(int)part];
        public bool IsOrganDamaged(Organ organ) => organDamaged[(int)organ];
        public bool IsOrganDestroyed(Organ organ) => organDestroyed[(int)organ];
        public float OrganHealth01(Organ organ) => Mathf.Clamp01(organHealth[(int)organ] / Organs.Get(organ).Health);

        public bool IsPartBleeding(BodyPart part)
        {
            foreach (var w in wounds) if (w.Part == part && w.BleedRate > 0.3f) return true;
            return false;
        }

        public bool LegCrippled(Side side)
        {
            BodyPart thigh = side == Side.Left ? BodyPart.Thigh_L : BodyPart.Thigh_R;
            for (int i = 0; i < 3; i++)
            {
                int p = (int)thigh + i;
                if (fractured[p] || partHealth[p] <= 0f) return true;
            }
            return false;
        }

        /// <summary>Broken legs or a spinal injury: the character cannot stand and must crawl.</summary>
        public bool MustCrawl => legsParalyzed || LegCrippled(Side.Left) || LegCrippled(Side.Right);

        public float LimpAmount
        {
            get
            {
                float worst = 0f;
                for (int p = (int)BodyPart.Thigh_L; p <= (int)BodyPart.Foot_R; p++)
                    worst = Mathf.Max(worst, 1f - PartHealth01((BodyPart)p));
                return worst;
            }
        }

        public Mobility Mobility => MustCrawl ? Mobility.Crawling : (LimpAmount > 0.15f ? Mobility.Limping : Mobility.Normal);

        /// <summary>0 = healthy arm, 1 = unusable (fractured or destroyed).</summary>
        public float ArmImpairment(Side side)
        {
            BodyPart upper = side == Side.Left ? BodyPart.UpperArm_L : BodyPart.UpperArm_R;
            float worst = 0f;
            for (int i = 0; i < 3; i++)
            {
                int p = (int)upper + i;
                if (fractured[p] || partHealth[p] <= 0f) return 1f;
                worst = Mathf.Max(worst, 1f - PartHealth01((BodyPart)p));
            }
            return worst * 0.6f;
        }

        public bool CanUseWeapon => state == LifeState.Alive && !fullyParalyzed && (ArmImpairment(Side.Left) < 1f || ArmImpairment(Side.Right) < 1f);

        /// <summary>Aim sway/spread multiplier contribution from injuries (0 = steady).</summary>
        public float AimInstability =>
            pain * 0.9f + (1f - breathing) * 0.7f + Mathf.Clamp01(BloodLoss01 / unconsciousBloodLoss) * 0.8f +
            (ArmImpairment(Side.Left) + ArmImpairment(Side.Right)) * 0.6f;

        public float SpeedMultiplier =>
            Mathf.Lerp(1f, 0.55f, Mathf.Clamp01(BloodLoss01 / unconsciousBloodLoss)) * (1f - LimpAmount * 0.45f) * Mathf.Lerp(0.7f, 1f, breathing);

        public bool CanSprint => breathing > 0.6f && LimpAmount < 0.5f && BloodLoss01 < 0.2f;

        public Vector3 CenterOfMass => rig != null ? rig.ChestPosition : transform.position;

        void Awake() => Initialise();

        public void Initialise()
        {
            if (initialised) return;
            initialised = true;
            rig = GetComponent<CarlRig>();
            ragdoll = GetComponent<CarlRagdoll>();
            ragdoll.Build();
            organMap = new OrganMap(rig);
            for (int i = 0; i < BodyParts.Count; i++) partHealth[i] = BodyParts.Get((BodyPart)i).MaxHealth;
            for (int i = 0; i < Organs.Count; i++) organHealth[i] = Organs.Get((Organ)i).Health;
            bloodMax = 70f * rig.BodyMass;
            blood = bloodMax;
            stateSince = Time.time;
            HitboxPart.AssignOwner(ragdoll, this);
        }

        void OnEnable() { if (!All.Contains(this)) All.Add(this); }
        void OnDisable() => All.Remove(this);

        // ------------------------------------------------------------------------------------------------ hits

        public void ApplyBulletHit(BulletHit hit, float woundBleed)
        {
            if (!initialised) Initialise();
            bool wasDead = state == LifeState.Dead;
            float damage = invulnerable ? 0f : hit.Damage * (wasDead ? 1f : damageTakenMultiplier);
            int partIndex = (int)hit.Part;

            Vector3 entry = hit.Point;
            Vector3 end = hit.HasExit ? hit.ExitPoint : hit.Point + hit.Direction * 0.12f * rig.Scale;
            organMap.Intersect(entry, end, Mathf.Max(0.002f, hit.CaliberMm * 0.0005f), organScratch);

            int organMask = 0;
            bool arterial = false;
            float arterialRate = 0f;
            float extraExternal = 0f;
            string pendingDeath = null;
            bool collapse = false;

            foreach (var organ in organScratch)
            {
                organMask |= 1 << (int)organ;
                if (wasDead || invulnerable) continue;
                ApplyOrganDamage(organ, damage, ref arterial, ref arterialRate, ref extraExternal, ref pendingDeath, ref collapse);
            }

            if (!wasDead && !invulnerable)
            {
                partHealth[partIndex] -= damage;
                pain = Mathf.Clamp01(pain + damage / 55f);
                if (BodyParts.IsLeg(hit.Part))
                {
                    if (damage >= legCrippleDamage || partHealth[partIndex] <= 0f ||
                        OrganMap.HitsBoneAxis(rig, hit.Part, entry, end, 0.03f * rig.Scale))
                        fractured[partIndex] = true;
                }
                else if (BodyParts.IsArm(hit.Part))
                {
                    if (partHealth[partIndex] <= 0f || OrganMap.HitsBoneAxis(rig, hit.Part, entry, end, 0.022f * rig.Scale))
                        fractured[partIndex] = true;
                }
            }

            lastHitTime = Time.time;
            lastInstigator = hit.Instigator;
            lastImpulse = hit.Direction * hit.Impulse;
            lastImpulsePoint = hit.Point;
            lastPart = hit.Part;

            float bleed = woundBleed * bleedMultiplier * (wasDead ? 0.35f : 1f) + extraExternal;
            bool exitCarriesArtery = hit.HasExit;
            AddWound(hit.Part, hit.Point, hit.Normal, bleed + (arterial && !exitCarriesArtery ? arterialRate : 0f), arterial && !exitCarriesArtery, false);
            if (hit.HasExit)
                AddWound(hit.Part, hit.ExitPoint, hit.ExitNormal, bleed * 1.6f + (arterial ? arterialRate : 0f), arterial, true);

            bool killed = false;
            if (!wasDead && !invulnerable)
            {
                var info = BodyParts.Get(hit.Part);
                if (pendingDeath != null) killed = Die(pendingDeath, hit.Instigator);
                else if (partHealth[partIndex] <= 0f && BodyParts.IsVital(hit.Part))
                    killed = Die("Massive trauma: " + BodyParts.DisplayName(info.Part).ToLowerInvariant(), hit.Instigator);
                else if (collapse || fullyParalyzed) GoDown("Collapsed");
            }

            if (ragdoll.IsRagdolled) ragdoll.AddImpulse(hit.Part, lastImpulse, hit.Point);

            var evt = new CharacterHitEvent
            {
                Victim = this,
                Part = hit.Part,
                Point = hit.Point,
                Normal = hit.Normal,
                Direction = hit.Direction,
                Damage = damage,
                CaliberMm = hit.CaliberMm,
                HasExit = hit.HasExit,
                ExitPoint = hit.ExitPoint,
                ExitNormal = hit.ExitNormal,
                OrganMask = organMask,
                Arterial = arterial,
                Killed = killed,
                VictimWasDead = wasDead,
                Kind = DamageKind.Bullet,
                Instigator = hit.Instigator,
            };
            Damaged?.Invoke(evt);
            EventBus<CharacterHitEvent>.Publish(evt);
        }

        void ApplyOrganDamage(Organ organ, float damage, ref bool arterial, ref float arterialRate, ref float extraExternal,
            ref string pendingDeath, ref bool collapse)
        {
            var def = Organs.Get(organ);
            int i = (int)organ;
            organHealth[i] -= damage;
            float severity = Mathf.Clamp01(damage / def.Health);
            bool destroyedNow = organHealth[i] <= 0f && !organDestroyed[i];
            if (organHealth[i] <= 0f) organDestroyed[i] = true;
            bool first = !organDamaged[i];
            organDamaged[i] = true;

            internalBleed += def.InternalBleed * severity * bleedMultiplier;
            pain = Mathf.Clamp01(pain + def.Pain * 0.5f);
            var fx = def.Effects;
            if ((fx & OrganEffect.Arterial) != 0)
            {
                arterial = true;
                arterialRate += def.ExternalBleed * bleedMultiplier;
            }
            else extraExternal += def.ExternalBleed * severity * bleedMultiplier;

            if ((fx & OrganEffect.InstantDeath) != 0) pendingDeath = def.DisplayName + " destroyed";
            if ((fx & OrganEffect.Collapse) != 0) collapse = true;
            if ((fx & OrganEffect.Breathing) != 0)
            {
                float loss = organ == Organ.Trachea ? 0.6f : 0.45f;
                breathing = Mathf.Clamp01(breathing - loss * severity);
            }
            if ((fx & OrganEffect.ParalyzeLegs) != 0) legsParalyzed = true;
            if ((fx & OrganEffect.ParalyzeAll) != 0) { fullyParalyzed = true; legsParalyzed = true; }
            if ((fx & OrganEffect.CoughBlood) != 0) coughTimer = Mathf.Max(coughTimer, 25f);

            if (first || destroyedNow)
            {
                OrganDamaged?.Invoke(organ, organDestroyed[i]);
                EventBus<OrganDamagedEvent>.Publish(new OrganDamagedEvent { Victim = this, Organ = organ, Destroyed = organDestroyed[i] });
            }
        }

        void AddWound(BodyPart part, Vector3 worldPoint, Vector3 worldNormal, float bleedRate, bool arterial, bool exit)
        {
            var bone = rig[BodyParts.Get(part).Bone];
            if (bone == null) return;
            if (wounds.Count >= 28)
            {
                // Merge into the weakest existing wound so total flow is preserved.
                int weakest = 0;
                for (int i = 1; i < wounds.Count; i++) if (wounds[i].BleedRate < wounds[weakest].BleedRate) weakest = i;
                var w0 = wounds[weakest];
                bleedRate += w0.BleedRate;
                wounds.RemoveAt(weakest);
            }
            wounds.Add(new Wound
            {
                Part = part,
                Bone = bone,
                LocalPosition = bone.InverseTransformPoint(worldPoint),
                LocalNormal = bone.InverseTransformDirection(worldNormal.sqrMagnitude > 0f ? worldNormal.normalized : Vector3.up),
                BleedRate = bleedRate,
                Arterial = arterial,
                Exit = exit,
                Age = 0f,
                DripTimer = 0f,
                SpurtPhase = UnityEngine.Random.value,
            });
        }

        /// <summary>Blast damage, shrapnel wounds and knock-down.</summary>
        public void ApplyExplosion(Vector3 center, float radius, float damage, float force, GameObject instigator)
        {
            if (!initialised) Initialise();
            Vector3 com = rig[CarlBone.Spine_02] != null ? rig[CarlBone.Spine_02].position : transform.position;
            float dist = Vector3.Distance(center, com);
            if (dist > radius) return;
            float falloff = 1f - dist / radius;
            float dmg = invulnerable ? 0f : damage * falloff * falloff * (state == LifeState.Dead ? 1f : damageTakenMultiplier);
            Vector3 dir = (com - center).normalized;
            var rng = Rng.CreateRandom();
            int shrapnel = 2 + Mathf.RoundToInt(falloff * 5f);
            for (int i = 0; i < shrapnel; i++)
            {
                var part = (BodyPart)rng.Range(0, BodyParts.Count);
                var bone = rig[BodyParts.Get(part).Bone];
                if (bone == null) continue;
                Vector3 p = bone.position + rng.OnUnitSphere() * 0.06f * rig.Scale;
                if (state != LifeState.Dead) partHealth[(int)part] -= dmg / shrapnel;
                AddWound(part, p, (p - center).normalized * -1f, rng.Range(1.5f, 4.5f) * bleedMultiplier, false, false);
            }
            if (state != LifeState.Dead && !invulnerable)
            {
                partHealth[(int)BodyPart.Chest] -= dmg * 0.35f;
                pain = Mathf.Clamp01(pain + dmg / 40f);
                internalBleed += dmg * 0.25f;
                if (dist < radius * 0.3f && dmg > 90f) Die("Blast injuries", instigator);
                else if (partHealth[(int)BodyPart.Chest] <= 0f || partHealth[(int)BodyPart.Head] <= 0f) Die("Blast injuries", instigator);
                else if (dmg > 25f) GoDown("Knocked down by blast");
            }
            lastHitTime = Time.time;
            lastInstigator = instigator;
            if (ragdoll.IsRagdolled) ragdoll.AddExplosionForce(force, center, radius, 1.2f);

            var evt = new CharacterHitEvent
            {
                Victim = this, Part = BodyPart.Chest, Point = com, Normal = -dir, Direction = dir, Damage = dmg, CaliberMm = 12f,
                HasExit = false, Kind = DamageKind.Explosion, Instigator = instigator, Killed = state == LifeState.Dead,
            };
            Damaged?.Invoke(evt);
            EventBus<CharacterHitEvent>.Publish(evt);
        }

        /// <summary>Damage without a projectile path (falls, debug keys). Leg damage cripples like a bullet would.</summary>
        public void ApplyDirectDamage(BodyPart part, float damage, DamageKind kind, Vector3 worldPoint, Vector3 direction, GameObject instigator, float woundBleed)
        {
            if (!initialised) Initialise();
            var hit = new BulletHit
            {
                Part = part,
                Point = worldPoint,
                Normal = -direction.normalized,
                Direction = direction.normalized,
                Damage = damage,
                CaliberMm = 9f,
                Impulse = damage * 0.6f,
                Instigator = instigator,
            };
            ApplyBulletHit(hit, woundBleed);
        }

        // ------------------------------------------------------------------------------------------------ state

        public bool Die(string reason, GameObject instigator)
        {
            if (state == LifeState.Dead) return false;
            var previous = state;
            state = LifeState.Dead;
            cause = reason;
            stateSince = Time.time;
            ragdoll.Activate(lastImpulse, lastImpulsePoint, lastPart, previous == LifeState.Alive ? 1f : 0.2f, 0f);
            ragdoll.MarkDead();
            StateChanged?.Invoke(previous, state);
            EventBus<LifeStateChangedEvent>.Publish(new LifeStateChangedEvent { Character = this, Previous = previous, Current = state });
            EventBus<CharacterDiedEvent>.Publish(new CharacterDiedEvent
            {
                Victim = this, Instigator = instigator ?? lastInstigator, Cause = reason, Position = ragdoll.PelvisPosition,
            });
            return true;
        }

        void GoDown(string reason)
        {
            if (state != LifeState.Alive) return;
            state = LifeState.Downed;
            cause = reason;
            stateSince = Time.time;
            ragdoll.Activate(lastImpulse, lastImpulsePoint, lastPart, 0.35f, 0.55f);
            StateChanged?.Invoke(LifeState.Alive, state);
            EventBus<LifeStateChangedEvent>.Publish(new LifeStateChangedEvent { Character = this, Previous = LifeState.Alive, Current = state });
        }

        void Update()
        {
            if (!initialised) return;
            float dt = Time.deltaTime;
            bool dead = state == LifeState.Dead;

            float external = 0f;
            for (int i = wounds.Count - 1; i >= 0; i--)
            {
                var w = wounds[i];
                w.Age += dt;
                float tau = dead ? 22f : (w.Arterial ? 420f : 55f);
                w.BleedRate *= Mathf.Exp(-dt / tau);
                if (w.BleedRate < 0.03f && w.Age > 4f) { wounds.RemoveAt(i); continue; }
                wounds[i] = w;
                external += w.BleedRate;
            }

            if (dead)
            {
                blood = Mathf.Max(0f, blood - external * dt);
                internalBleed = 0f;
                return;
            }

            internalBleed *= Mathf.Exp(-dt / 400f);
            blood = Mathf.Max(0f, blood - (external + internalBleed) * dt);
            pain = Mathf.Max(0f, pain - 0.045f * dt);
            if (coughTimer > 0f) coughTimer -= dt;

            float oxygenRate = fullyParalyzed ? -1f / 7f : (breathing < 0.3f ? -1f / 22f : 0.25f);
            oxygen = Mathf.Clamp01(oxygen + oxygenRate * dt);

            float loss = BloodLoss01;
            if (loss >= lethalBloodLoss) { Die("Exsanguination", lastInstigator); return; }
            if (oxygen <= 0f) { Die(fullyParalyzed ? "Respiratory arrest (cervical spine)" : "Asphyxia", lastInstigator); return; }
            if (state == LifeState.Alive && (loss >= unconsciousBloodLoss || oxygen < 0.2f)) GoDown("Unconscious");

            if (state == LifeState.Downed)
            {
                float fade = Mathf.Clamp01((loss - unconsciousBloodLoss) / Mathf.Max(0.01f, lethalBloodLoss - unconsciousBloodLoss));
                ragdoll.SetWrithe(Mathf.Lerp(0.5f, 0.05f, fade), Mathf.Lerp(0.3f, 0.05f, fade));
            }
        }

        /// <summary>True while the character should visibly cough blood (lung, airway or stomach damage).</summary>
        public bool IsCoughingBlood => coughTimer > 0f && state != LifeState.Dead;

        public string Describe()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(DisplayName).Append(": ").Append(state);
            if (state == LifeState.Dead) sb.Append(" (").Append(cause).Append(')');
            sb.Append(", blood ").Append(Mathf.RoundToInt(blood)).Append(" ml");
            return sb.ToString();
        }
    }
}
