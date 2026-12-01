using NUnit.Framework;
using UnityEngine;

namespace Game.Damage.Tests
{
    public class DamageCalculatorTests
    {
        ZoneDefinition _torso;
        WoundProfile _puncture;
        WoundProfile _blunt;

        [SetUp]
        public void SetUp()
        {
            var body = BodyDefinition.CreateHumanDefault();
            _torso = body.GetZone(BodyRegion.UpperTorso);
            _puncture = WoundProfile.CreateDefault(WoundType.Puncture);
            _blunt = WoundProfile.CreateDefault(WoundType.Blunt);
            Object.DestroyImmediate(body);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_puncture);
            Object.DestroyImmediate(_blunt);
        }

        static DamageInfo Bullet(float amount = 40f, float penetration = 0.5f, Vector3 normal = default) =>
            new DamageInfo
            {
                Amount = amount, WoundType = WoundType.Puncture, Point = Vector3.zero,
                Direction = Vector3.forward, Normal = normal, PenetrationPower = penetration, BleedMultiplier = 1f,
            };

        [Test]
        public void HeadOnHit_FullDamage_AndOverpenetrates()
        {
            var hit = DamageCalculator.ComputeHit(Bullet(normal: Vector3.back), _torso, _puncture, _blunt, ArmorHit.None);

            Assert.AreEqual(40f, hit.ZoneDamage, 1e-3f);
            Assert.AreEqual(_torso.thickness, hit.PenetrationDepth, 1e-4f);
            Assert.AreEqual(0.5f - _torso.thickness, hit.RemainingPenetration, 1e-4f);
            Assert.IsTrue((hit.Flags & DamageFlags.Overpenetrated) != 0);
        }

        [Test]
        public void GlancingHit_ReducesDamage()
        {
            var glancing = (Vector3.back + Vector3.right * 2f).normalized;
            var hit = DamageCalculator.ComputeHit(Bullet(normal: glancing), _torso, _puncture, _blunt, ArmorHit.None);
            Assert.Less(hit.ZoneDamage, 40f);
        }

        [Test]
        public void DistanceFalloff_ReducesDamage()
        {
            var info = Bullet();
            info.Distance = 100f;
            info.EffectiveRange = 50f;
            var hit = DamageCalculator.ComputeHit(info, _torso, _puncture, _blunt, ArmorHit.None);
            Assert.AreEqual(40f * 0.4f, hit.ZoneDamage, 1e-3f);
        }

        [Test]
        public void Armor_StopsWeakRound_AndConvertsToBluntTrauma()
        {
            var armor = new ArmorHit
            {
                PieceIndex = 0, Rating = 0.6f, Effectiveness = 1f, DurabilityFraction = 1f,
                Absorption = 0.3f, BluntTransfer = 0.25f, RicochetCos = 0f,
            };
            var hit = DamageCalculator.ComputeHit(Bullet(penetration: 0.3f), _torso, _puncture, _blunt, armor);

            Assert.IsTrue((hit.Flags & DamageFlags.ArmorBlocked) != 0);
            Assert.AreEqual(WoundType.Blunt, hit.EffectiveWound);
            Assert.AreEqual(10f, hit.ZoneDamage, 1e-3f);
            Assert.AreEqual(0f, hit.PenetrationDepth);
            Assert.AreEqual(_blunt.TraumaDepth * 0.5f, hit.OrganReach, 1e-4f);
            Assert.AreEqual(_blunt.TraumaOrganDamageFraction * 0.25f, hit.OrganDamageScale, 1e-4f);
        }

        [Test]
        public void Armor_PenetratedByStrongRound_LosesDepth()
        {
            var armor = new ArmorHit
            {
                PieceIndex = 0, Rating = 0.2f, Effectiveness = 1f, DurabilityFraction = 1f,
                Absorption = 0.3f, BluntTransfer = 0.25f, RicochetCos = 0f,
            };
            var hit = DamageCalculator.ComputeHit(Bullet(penetration: 0.35f), _torso, _puncture, _blunt, armor);

            Assert.IsTrue((hit.Flags & DamageFlags.ArmorPenetrated) != 0);
            Assert.AreEqual(0.15f, hit.PenetrationDepth, 1e-4f);
            Assert.AreEqual(28f, hit.ZoneDamage, 1e-3f);
        }

        [Test]
        public void SegmentCapsule_HitAndMiss()
        {
            Assert.IsTrue(DamageCalculator.SegmentIntersectsCapsule(
                new Vector3(0f, 0f, -1f), new Vector3(0f, 0f, 1f), Vector3.zero, Vector3.zero, 0.1f, out float t));
            Assert.AreEqual(0.5f, t, 1e-4f);

            Assert.IsFalse(DamageCalculator.SegmentIntersectsCapsule(
                new Vector3(0.2f, 0f, -1f), new Vector3(0.2f, 0f, 1f), Vector3.zero, Vector3.up, 0.1f, out _));
        }
    }
}
