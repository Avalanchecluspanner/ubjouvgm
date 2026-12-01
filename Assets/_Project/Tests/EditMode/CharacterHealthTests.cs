using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Game.Damage.Tests
{
    public class CharacterHealthTests
    {
        GameObject _root;
        CharacterHealth _health;
        BodyDefinition _body;
        DamageSettings _settings;
        readonly Dictionary<BodyRegion, HitZone> _zones = new Dictionary<BodyRegion, HitZone>();
        readonly List<VitalStateChangedEvent> _stateEvents = new List<VitalStateChangedEvent>();
        readonly List<DamageEvent> _damageEvents = new List<DamageEvent>();

        [SetUp]
        public void SetUp()
        {
            _root = new GameObject("NPC");
            _health = _root.AddComponent<CharacterHealth>();

            AddZone(BodyRegion.Head, new Vector3(0f, 1.7f, 0f), OrganType.Brain, 0.07f);
            AddZone(BodyRegion.UpperTorso, new Vector3(0f, 1.35f, 0f), OrganType.Heart, 0.05f);
            AddZone(BodyRegion.ThighLeft, new Vector3(-0.1f, 0.7f, 0f), OrganType.None, 0f);

            _body = BodyDefinition.CreateHumanDefault();
            _settings = DamageSettings.CreateDefault();
            _health.Configure(_body, _settings);

            _health.VitalStateChanged += (in VitalStateChangedEvent e) => _stateEvents.Add(e);
            _health.Damaged += (in DamageEvent e) => _damageEvents.Add(e);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_root);
            Object.DestroyImmediate(_body);
            Object.DestroyImmediate(_settings);
            _zones.Clear();
            _stateEvents.Clear();
            _damageEvents.Clear();
        }

        void AddZone(BodyRegion region, Vector3 position, OrganType organ, float organRadius)
        {
            var go = new GameObject(region.ToString());
            go.transform.SetParent(_root.transform, false);
            go.transform.localPosition = position;
            var zone = go.AddComponent<HitZone>();
            zone.Setup(region, _health);
            _zones[region] = zone;

            if (organ == OrganType.None) return;
            var volume = go.AddComponent<OrganVolume>();
            volume.Setup(organ, region, Vector3.zero, Vector3.zero, organRadius);
        }

        DamageResult Shoot(BodyRegion region, float amount, WoundType wound = WoundType.Puncture, float penetration = 0.5f)
        {
            var zone = _zones[region];
            var center = zone.transform.position;
            var info = DamageInfo.Create(amount, wound, center + Vector3.back * 0.1f, Vector3.forward, Vector3.back);
            info.PenetrationPower = penetration;
            info.Impulse = 50f;
            return zone.ApplyDamage(info);
        }

        void Simulate(float seconds, float step = 0.1f)
        {
            for (float t = 0f; t < seconds; t += step) _health.Simulate(step);
        }

        [Test]
        public void HeadshotThroughBrain_KillsInstantly()
        {
            var result = Shoot(BodyRegion.Head, 35f);

            Assert.AreEqual(VitalState.Dead, _health.State);
            Assert.AreEqual(DeathReason.BrainDestroyed, _health.DeathCause.Reason);
            Assert.IsTrue((result.OrgansHit & OrganMask.Brain) != 0);
            Assert.IsTrue((result.Flags & (DamageFlags.Killed | DamageFlags.Headshot)) == (DamageFlags.Killed | DamageFlags.Headshot));

            Assert.AreEqual(1, _damageEvents.Count);
            Assert.AreEqual(Vector3.forward * 50f, _damageEvents[0].Impulse);
            Assert.AreEqual(1, _stateEvents.Count, "Alive → Dead is reported as a single transition");
            Assert.AreEqual(VitalState.Alive, _stateEvents[0].Previous);
        }

        [Test]
        public void HeartShot_Dying_ThenDeadAfterTimer()
        {
            Shoot(BodyRegion.UpperTorso, 30f);
            Assert.AreEqual(VitalState.Dying, _health.State);
            Assert.AreEqual(OrganType.Heart, _health.DeathCause.Organ);

            Simulate(10f);
            Assert.AreEqual(VitalState.Dead, _health.State);
            Assert.AreEqual(DeathReason.OrganFailure, _health.DeathCause.Reason);
        }

        [Test]
        public void LegDestroyed_CripplesWithoutKilling()
        {
            Shoot(BodyRegion.ThighLeft, 70f, WoundType.Blunt, 0f);

            Assert.AreNotEqual(VitalState.Dead, _health.State);
            Assert.IsTrue(_health.HasStatus(BodyRegion.ThighLeft, ZoneStatus.Crippled));
            Assert.AreEqual(0f, _health.GetLimbFunction(LimbGroup.LeftLeg));
            Assert.AreEqual(1f, _health.GetLimbFunction(LimbGroup.RightLeg));
        }

        [Test]
        public void HeavyBleeding_IncapacitatesThenKills()
        {
            Shoot(BodyRegion.ThighLeft, 50f, WoundType.Incision, 0f);
            Assert.AreEqual(VitalState.Alive, _health.State);
            Assert.Greater(_health.GetExternalBleedRate(BodyRegion.ThighLeft), 0f);

            Simulate(120f);

            Assert.AreEqual(VitalState.Dead, _health.State);
            Assert.AreEqual(DeathReason.BloodLoss, _health.DeathCause.Reason);
            Assert.IsTrue(_stateEvents.Exists(e => e.Current == VitalState.Incapacitated));
        }

        [Test]
        public void ShootingCorpse_RaisesEventWithoutChangingState()
        {
            Shoot(BodyRegion.Head, 35f);
            _damageEvents.Clear();

            var result = Shoot(BodyRegion.UpperTorso, 30f);

            Assert.IsTrue((result.Flags & DamageFlags.CorpseHit) != 0);
            Assert.AreEqual(1, _damageEvents.Count);
            Assert.AreEqual(1, _stateEvents.Count);
        }

        [Test]
        public void Snapshot_RoundTrips()
        {
            Shoot(BodyRegion.UpperTorso, 30f);
            var json = JsonUtility.ToJson(_health.CaptureSnapshot());

            _health.ResetHealth();
            Assert.AreEqual(VitalState.Alive, _health.State);

            _health.RestoreSnapshot(JsonUtility.FromJson<HealthSnapshot>(json));
            Assert.AreEqual(VitalState.Dying, _health.State);
            Assert.AreEqual(0f, _health.GetOrganHealth01(OrganType.Heart));
        }
    }
}
