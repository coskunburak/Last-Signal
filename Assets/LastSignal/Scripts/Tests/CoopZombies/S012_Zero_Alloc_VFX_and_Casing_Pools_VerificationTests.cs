using System;
using System.Globalization;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    public sealed class S012_Zero_Alloc_VFX_and_Casing_Pools_VerificationTests
    {
        private sealed class DummyPooledFx
        {
            public readonly int Index;
            public int ReuseCount;
            public bool Visible;

            public DummyPooledFx(int index)
            {
                Index = index;
            }
        }

        [Test]
        public void BalanceCatalog_VfxPoolCaps_MatchExactS012ConstantsAndChecksum()
        {
            Assert.That(BalanceCatalog.VfxCasingPoolCap, Is.EqualTo(48));
            Assert.That(BalanceCatalog.VfxMuzzleTracerPoolCap, Is.EqualTo(24));
            Assert.That(BalanceCatalog.VfxSparkBurstPoolCap, Is.EqualTo(32));
            Assert.That(BalanceCatalog.VfxBloodBurstPoolCap, Is.EqualTo(32));
            Assert.That(BalanceCatalog.VfxBloodDecalPoolCap, Is.EqualTo(64));
            Assert.That(BalanceCatalog.VfxSeveredLimbPoolCap, Is.EqualTo(24));

            CultureInfo orig = CultureInfo.CurrentCulture;
            CultureInfo origUi = CultureInfo.CurrentUICulture;
            try
            {
                CultureInfo.CurrentCulture = new CultureInfo("tr-TR");
                CultureInfo.CurrentUICulture = new CultureInfo("tr-TR");
                CatalogChecksum tr = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                CultureInfo.CurrentCulture = new CultureInfo("en-US");
                CultureInfo.CurrentUICulture = new CultureInfo("en-US");
                CatalogChecksum en = BalanceCatalog.CreateDefaultV2().ComputeChecksum();

                Assert.That(tr, Is.EqualTo(en));
            }
            finally
            {
                CultureInfo.CurrentCulture = orig;
                CultureInfo.CurrentUICulture = origUi;
            }
        }

        [Test]
        public void CoopRingBufferPool_EnforcesFixedCap_AndEvictsOldestWhenExhausted()
        {
            var pool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxCasingPoolCap, i => new DummyPooledFx(i));
            Assert.That(pool.Capacity, Is.EqualTo(48));

            for (int i = 0; i < 48; i++)
            {
                DummyPooledFx item = pool.AcquireNext(i * 0.05f, 8.0f, out int slotIndex, out bool evicted);
                Assert.That(evicted, Is.False);
                Assert.That(slotIndex, Is.EqualTo(i));
                Assert.That(item.Index, Is.EqualTo(i));
                item.ReuseCount++;
                item.Visible = true;
            }

            Assert.That(pool.ActiveCount, Is.EqualTo(48));
            Assert.That(pool.EvictionCount, Is.EqualTo(0));

            DummyPooledFx wrap0 = pool.AcquireNext(3.0f, 8.0f, out int wrapSlot0, out bool evicted0);
            Assert.That(evicted0, Is.True);
            Assert.That(wrapSlot0, Is.EqualTo(0));
            Assert.That(wrap0.ReuseCount, Is.EqualTo(1));

            DummyPooledFx wrap1 = pool.AcquireNext(3.1f, 8.0f, out int wrapSlot1, out bool evicted1);
            Assert.That(evicted1, Is.True);
            Assert.That(wrapSlot1, Is.EqualTo(1));
            Assert.That(wrap1.ReuseCount, Is.EqualTo(1));

            Assert.That(pool.ActiveCount, Is.EqualTo(48));
            Assert.That(pool.TotalAcquired, Is.EqualTo(50));
            Assert.That(pool.EvictionCount, Is.EqualTo(2));
        }

        [Test]
        public void CoopRingBufferPool_TickExpirations_FreesExpiredSlotsWithoutEviction()
        {
            var pool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxMuzzleTracerPoolCap, i => new DummyPooledFx(i));

            for (int i = 0; i < 24; i++)
            {
                float lifetime = i < 8 ? 0.10f : 1.00f;
                DummyPooledFx item = pool.AcquireNext(0f, lifetime, out _);
                item.Visible = true;
            }

            int expiredCallbacks = 0;
            pool.TickExpirations(0.20f, item =>
            {
                item.Visible = false;
                expiredCallbacks++;
            });

            Assert.That(expiredCallbacks, Is.EqualTo(8));
            Assert.That(pool.ActiveCount, Is.EqualTo(16));

            for (int i = 0; i < 8; i++)
            {
                DummyPooledFx reused = pool.AcquireNext(0.25f, 1.00f, out int slotIndex, out bool evicted);
                Assert.That(evicted, Is.False);
                Assert.That(slotIndex, Is.InRange(0, 7));
                Assert.That(reused.Visible, Is.False);
                reused.Visible = true;
            }

            Assert.That(pool.ActiveCount, Is.EqualTo(24));
            Assert.That(pool.EvictionCount, Is.EqualTo(0));
        }

        [Test]
        public void CoopRingBufferPool_DeactivateSlotAndClearAll_MaintainConsistentState()
        {
            var pool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxSeveredLimbPoolCap, i => new DummyPooledFx(i));
            for (int i = 0; i < 10; i++)
            {
                DummyPooledFx item = pool.AcquireNext(1.0f, 12.0f, out _);
                item.Visible = true;
            }

            Assert.That(pool.IsSlotActive(3), Is.True);
            Assert.That(pool.GetExpiry(3), Is.EqualTo(13.0f).Within(0.0001f));
            Assert.That(pool.DeactivateSlot(3), Is.True);
            Assert.That(pool.DeactivateSlot(3), Is.False);
            Assert.That(pool.IsSlotActive(3), Is.False);
            Assert.That(pool.ActiveCount, Is.EqualTo(9));

            int deactivatedCount = 0;
            pool.ClearAll(item =>
            {
                item.Visible = false;
                deactivatedCount++;
            });

            Assert.That(deactivatedCount, Is.EqualTo(9));
            Assert.That(pool.ActiveCount, Is.EqualTo(0));
            Assert.That(pool.GetItem(0).Visible, Is.False);
        }

        [Test]
        public void CoopRingBufferPool_EvictsTrueOldestActiveSlot_AfterPartialExpirationsAndDeactivations()
        {
            var pool = new CoopRingBufferPool<DummyPooledFx>(4, i => new DummyPooledFx(i));

            // Acquire 4 slots: slot 1 expires early; slots 0, 2, 3 remain active.
            pool.AcquireNext(0.0f, 10.0f, out int s0, out bool ev0); // seq 1
            pool.AcquireNext(0.0f, 0.25f, out int s1, out bool ev1); // seq 2 (expires early)
            pool.AcquireNext(0.0f, 10.0f, out int s2, out bool ev2); // seq 3
            pool.AcquireNext(0.0f, 10.0f, out int s3, out bool ev3); // seq 4
            Assert.That(s0, Is.EqualTo(0));
            Assert.That(s1, Is.EqualTo(1));
            Assert.That(s2, Is.EqualTo(2));
            Assert.That(s3, Is.EqualTo(3));
            Assert.That(ev0 || ev1 || ev2 || ev3, Is.False);

            // Expire slot 1 and manually deactivate slot 2 (simulating ClearCrimsonBloodOnly).
            pool.TickExpirations(0.5f);
            Assert.That(pool.DeactivateSlot(2), Is.True);
            Assert.That(pool.ActiveCount, Is.EqualTo(2));

            // Re-acquire 2 slots to fill pool again without eviction:
            // Active order from oldest to newest is now: slot 0 (seq 1), slot 3 (seq 4), slot 1 (seq 5), slot 2 (seq 6).
            pool.AcquireNext(0.6f, 10.0f, out int refillA, out bool evRefillA); // seq 5
            pool.AcquireNext(0.6f, 10.0f, out int refillB, out bool evRefillB); // seq 6
            Assert.That(evRefillA, Is.False);
            Assert.That(evRefillB, Is.False);
            Assert.That(pool.ActiveCount, Is.EqualTo(4));
            Assert.That(pool.EvictionCount, Is.EqualTo(0));

            // Next 4 acquires when full MUST evict in strict FIFO order: 0 -> 3 -> refillA -> refillB.
            pool.AcquireNext(0.7f, 10.0f, out int evict1, out bool wasEvicted1);
            pool.AcquireNext(0.7f, 10.0f, out int evict2, out bool wasEvicted2);
            pool.AcquireNext(0.7f, 10.0f, out int evict3, out bool wasEvicted3);
            pool.AcquireNext(0.7f, 10.0f, out int evict4, out bool wasEvicted4);

            Assert.That(wasEvicted1, Is.True);
            Assert.That(wasEvicted2, Is.True);
            Assert.That(wasEvicted3, Is.True);
            Assert.That(wasEvicted4, Is.True);

            Assert.That(evict1, Is.EqualTo(0));
            Assert.That(evict2, Is.EqualTo(3));
            Assert.That(evict3, Is.EqualTo(refillA));
            Assert.That(evict4, Is.EqualTo(refillB));
            Assert.That(pool.EvictionCount, Is.EqualTo(4));

            // Manual DeactivateOldest also respects monotonic FIFO sequence.
            Assert.That(pool.DeactivateOldest(), Is.True);
            Assert.That(pool.IsSlotActive(evict1), Is.False);
            Assert.That(pool.ActiveCount, Is.EqualTo(3));
        }

        [Test]
        public void CoopRingBufferPool_SteadyStateAcquireAndTickExpirations_AllocatesZeroBytes()
        {
            var casingPool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxCasingPoolCap, i => new DummyPooledFx(i));
            var tracerPool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxMuzzleTracerPoolCap, i => new DummyPooledFx(i));
            var sparkPool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxSparkBurstPoolCap, i => new DummyPooledFx(i));
            var bloodPool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxBloodBurstPoolCap, i => new DummyPooledFx(i));
            var decalPool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxBloodDecalPoolCap, i => new DummyPooledFx(i));
            var limbPool = new CoopRingBufferPool<DummyPooledFx>(BalanceCatalog.VfxSeveredLimbPoolCap, i => new DummyPooledFx(i));

            Action<DummyPooledFx> hideCallback = fx => fx.Visible = false;

            // Warmup
            casingPool.AcquireNext(0f, 1f, out _).Visible = true;
            tracerPool.AcquireNext(0f, 0.1f, out _).Visible = true;
            sparkPool.AcquireNext(0f, 0.2f, out _).Visible = true;
            bloodPool.AcquireNext(0f, 0.2f, out _).Visible = true;
            decalPool.AcquireNext(0f, 2f, out _).Visible = true;
            limbPool.AcquireNext(0f, 2f, out _).Visible = true;
            casingPool.TickExpirations(0.01f, hideCallback);

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 1; i <= 1000; i++)
            {
                float t = i * 0.02f;
                casingPool.AcquireNext(t, 0.8f, out _).Visible = true;
                tracerPool.AcquireNext(t, 0.08f, out _).Visible = true;
                sparkPool.AcquireNext(t, 0.15f, out _).Visible = true;
                bloodPool.AcquireNext(t, 0.15f, out _).Visible = true;
                decalPool.AcquireNext(t, 1.5f, out _).Visible = true;
                limbPool.AcquireNext(t, 1.5f, out _).Visible = true;

                casingPool.TickExpirations(t, hideCallback);
                tracerPool.TickExpirations(t, hideCallback);
                sparkPool.TickExpirations(t, hideCallback);
                bloodPool.TickExpirations(t, hideCallback);
                decalPool.TickExpirations(t, hideCallback);
                limbPool.TickExpirations(t, hideCallback);
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L), $"Expected 0 allocated bytes, got {afterBytes - beforeBytes}.");
        }
    }
}
