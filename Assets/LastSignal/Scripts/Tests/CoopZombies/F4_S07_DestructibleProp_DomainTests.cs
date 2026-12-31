using System;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class F4_S07_DestructibleProp_DomainTests
    {
        [Test]
        public void AllFourArchetypes_FollowExactHpStageFuseAndArcShortCircuitRules()
        {
            // 1. LightFixture: flickers at <= 15 HP, instant destroy on Arc energy hit
            var light = DestructiblePropState.Create(DestructiblePropArchetype.LightFixture);
            Assert.That(light.MaxHp, Is.EqualTo(25f));
            light.ApplyStructuralDamage(12f, isEnergyArc: false, out bool changed, out _);
            Assert.That(changed, Is.True);
            Assert.That(light.Stage, Is.EqualTo(DestructiblePropStage.DamagedOrIgnited));

            light.Reset();
            light.ApplyStructuralDamage(5f, isEnergyArc: true, out changed, out _);
            Assert.That(changed, Is.True);
            Assert.That(light.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(light.WasArcShortCircuit, Is.True);

            // 2. WoodenCrate: 90 HP -> shattered in 1 M870 close blast (144)
            var crate = DestructiblePropState.Create(DestructiblePropArchetype.WoodenCrate);
            crate.ApplyStructuralDamage(50f, isEnergyArc: false, out changed, out _);
            Assert.That(changed, Is.True);
            Assert.That(crate.Stage, Is.EqualTo(DestructiblePropStage.DamagedOrIgnited));
            crate.Reset();
            crate.ApplyStructuralDamage(144f, isEnergyArc: false, out changed, out _);
            Assert.That(changed, Is.True);
            Assert.That(crate.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));

            // 3. GlassPane: 15 HP -> destroys on any 1 bullet
            var glass = DestructiblePropState.Create(DestructiblePropArchetype.GlassPane);
            glass.ApplyStructuralDamage(22f, isEnergyArc: false, out changed, out _);
            Assert.That(changed, Is.True);
            Assert.That(glass.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));

            // 4. PressurizedExplosiveBarrel: ignites 1.80s fuse at <= 55 HP, detonates when fuse expires
            var barrel = DestructiblePropState.Create(DestructiblePropArchetype.PressurizedExplosiveBarrel);
            barrel.ApplyStructuralDamage(36f, isEnergyArc: false, out changed, out bool detonated);
            Assert.That(changed, Is.True);
            Assert.That(detonated, Is.False);
            Assert.That(barrel.Stage, Is.EqualTo(DestructiblePropStage.DamagedOrIgnited));
            Assert.That(barrel.IsFuseActive, Is.True);
            Assert.That(barrel.FuseRemainingSec, Is.EqualTo(1.80f).Within(0.001f));

            Assert.That(barrel.StepFuse(1.0f, out detonated), Is.False);
            Assert.That(detonated, Is.False);
            Assert.That(barrel.StepFuse(0.85f, out detonated), Is.True);
            Assert.That(detonated, Is.True);
            Assert.That(barrel.Stage, Is.EqualTo(DestructiblePropStage.Destroyed));
        }

        [Test]
        public void DestructiblePropStatePacket_RoundTripsInExactlyFourBytes_ZeroAlloc()
        {
            var original = new DestructiblePropStatePacket(
                propNetId: 41321,
                stage: DestructiblePropStage.Destroyed,
                isExplosionDetonation: true,
                isArcShortCircuit: false);

            Span<byte> wire = stackalloc byte[DestructiblePropStatePacket.WireByteSize];

            // Warmup & check exact 4-byte wire contract
            int written = DestructiblePropDomain.EncodePacket(in original, wire);
            Assert.That(written, Is.EqualTo(4));
            Assert.That(DestructiblePropDomain.TryDecodePacket(wire, out DestructiblePropStatePacket decoded), Is.True);
            Assert.That(decoded, Is.EqualTo(original));
            Assert.That(decoded.PropNetId, Is.EqualTo((ushort)41321));
            Assert.That(decoded.StageEnum, Is.EqualTo(DestructiblePropStage.Destroyed));
            Assert.That(decoded.IsExplosionDetonation, Is.True);
            Assert.That(decoded.IsArcShortCircuit, Is.False);

            long gcBefore = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 100; i++)
            {
                DestructiblePropDomain.EncodePacket(in original, wire);
                DestructiblePropDomain.TryDecodePacket(wire, out _);
            }
            long gcAfter = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(gcAfter - gcBefore, Is.EqualTo(0L));
        }
    }
}
