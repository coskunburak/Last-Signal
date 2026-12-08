using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class LagCompensationBufferTests
    {
        [Test]
        public void ValidateShot_Rewinds120msToConfirmHeadshotOnMovingRunner()
        {
            var buffer = new LagCompensationBuffer(16);
            const float tickDelta = 1f / 30f; // ~33.33ms per tick

            // Runner moves along +X at 6 m/s (0.2m per tick) from tick 100 to tick 105
            for (int tick = 100; tick <= 105; tick++)
            {
                float x = (tick - 100) * 0.2f;
                var frames = new List<ZombieHitboxFrame>
                {
                    new ZombieHitboxFrame(7, new Vec3(x, 0.9f, 10f), 0.35f, new Vec3(x, 1.65f, 10f), 0.18f)
                };
                buffer.RecordTick(tick, frames);
            }

            // At server tick 105, a 133ms-ping client fires aiming at where the zombie's head was at tick 101 (x = 0.2f)
            // Without rewind (at tick 105, x = 1.0f), this shot would miss completely!
            LagCompHitResult result = buffer.ValidateShot(
                clientTick: 101,
                currentServerTick: 105,
                tickDeltaSeconds: tickDelta,
                rayOrigin: new Vec3(0.2f, 1.65f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(result.Hit, Is.True);
            Assert.That(result.EntityId, Is.EqualTo(7));
            Assert.That(result.IsHeadshot, Is.True);
            Assert.That(result.RewoundServerTick, Is.EqualTo(101));
        }

        [Test]
        public void ValidateShot_ClampsRewindTo200msCeiling()
        {
            var buffer = new LagCompensationBuffer(24);
            const float tickDelta = 1f / 30f; // 6 ticks = 200ms

            for (int tick = 100; tick <= 112; tick++)
            {
                float x = (tick - 100) * 0.5f;
                buffer.RecordTick(tick, new List<ZombieHitboxFrame>
                {
                    new ZombieHitboxFrame(9, new Vec3(x, 0.9f, 10f), 0.35f, new Vec3(x, 1.65f, 10f), 0.18f)
                });
            }

            // Client claims tick 100 (400ms old) at server tick 112 -> must clamp to tick 106 (minAllowed = 112 - 6)
            LagCompHitResult clampedMiss = buffer.ValidateShot(
                clientTick: 100,
                currentServerTick: 112,
                tickDeltaSeconds: tickDelta,
                rayOrigin: new Vec3(0f, 1.65f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(clampedMiss.Hit, Is.False);
            Assert.That(clampedMiss.RewoundServerTick, Is.EqualTo(106));

            // 60Hz float precision check: 0.200f / (1f / 60f) must clamp to 12 ticks (220 - 12 = 208)
            var buffer60Hz = new LagCompensationBuffer(24);
            const float tickDelta60Hz = 1f / 60f;
            for (int tick = 200; tick <= 220; tick++)
            {
                float x = (tick - 200) * 0.25f;
                buffer60Hz.RecordTick(tick, new List<ZombieHitboxFrame>
                {
                    new ZombieHitboxFrame(11, new Vec3(x, 0.9f, 10f), 0.35f, new Vec3(x, 1.65f, 10f), 0.18f)
                });
            }

            LagCompHitResult clamped60Hz = buffer60Hz.ValidateShot(
                clientTick: 200,
                currentServerTick: 220,
                tickDeltaSeconds: tickDelta60Hz,
                rayOrigin: new Vec3(0f, 1.65f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(clamped60Hz.Hit, Is.False);
            Assert.That(clamped60Hz.RewoundServerTick, Is.EqualTo(208));
        }

        [Test]
        public void RecordTick_Supports40StandingAndCrawlerZombiesAcross16TickWraparound()
        {
            var buffer = new LagCompensationBuffer(capacityTicks: 16);
            var scratch = new ZombieHitboxFrame[40];

            for (int tick = 1; tick <= 48; tick++)
            {
                for (int i = 0; i < 40; i++)
                {
                    bool crawler = (i % 4) == 0;
                    scratch[i] = ZombieHitboxFrame.CreateFromTransform(
                        entityId: 1000 + i,
                        archetype: crawler ? ZombieArchetype.Shambler : ZombieArchetype.Runner,
                        rootPosition: new Vec3(i * 1.5f, 0f, 12f + tick * 0.1f),
                        yawDeg: 0f,
                        isCrawler: crawler,
                        dismemberMask: crawler ? DismemberFlags.LLeg : DismemberFlags.None);
                }

                buffer.RecordTick(tick, new ReadOnlySpan<ZombieHitboxFrame>(scratch, 0, 40));
            }

            Assert.That(buffer.RecordedTickCount, Is.EqualTo(16));
            Assert.That(buffer.LatestRecordedTick, Is.EqualTo(48));
            Assert.That(buffer.TryGetTickCount(32, out _), Is.False, "Ticks older than 16 slots must be evicted.");
            Assert.That(buffer.TryGetTickCount(33, out int count33), Is.True);
            Assert.That(count33, Is.EqualTo(40));
            Assert.That(buffer.TryGetTickCount(48, out int count48), Is.True);
            Assert.That(count48, Is.EqualTo(40));
        }

        [Test]
        public void ComputeRewindWindow_ClampsStrictlyAt200ms_AndHandlesFractional150msRtt()
        {
            const float dt = CoopSnapshotCodec.FixedTickStepSeconds;

            LagCompRewindWindow w150 = LagCompensationBuffer.ComputeRewindWindow(
                currentServerTick: 120,
                clientTick: 0,
                clientRttMs: 150f,
                tickDeltaSeconds: dt);
            Assert.That(w150.WasClamped, Is.False);
            Assert.That(w150.ClampedRewindSeconds, Is.EqualTo(0.150f).Within(0.0001f));
            Assert.That(w150.TickA, Is.EqualTo(115));
            Assert.That(w150.TickB, Is.EqualTo(116));
            Assert.That(w150.Alpha, Is.EqualTo(0.5f).Within(0.01f));

            LagCompRewindWindow w350 = LagCompensationBuffer.ComputeRewindWindow(
                currentServerTick: 120,
                clientTick: 0,
                clientRttMs: 350f,
                tickDeltaSeconds: dt);
            Assert.That(w350.WasClamped, Is.True);
            Assert.That(w350.ClampedRewindSeconds, Is.EqualTo(0.200f).Within(0.0001f));
            Assert.That(w350.TickA, Is.EqualTo(114));
            Assert.That(w350.TickB, Is.EqualTo(114));
            Assert.That(w350.Alpha, Is.EqualTo(0f).Within(0.0001f));

            LagCompRewindWindow wNan = LagCompensationBuffer.ComputeRewindWindow(
                currentServerTick: 120,
                clientTick: 125,
                clientRttMs: float.NaN,
                tickDeltaSeconds: dt);
            Assert.That(wNan.WasClamped, Is.False);
            Assert.That(wNan.ClampedRewindSeconds, Is.EqualTo(0f));
            Assert.That(wNan.TickA, Is.EqualTo(120));
        }

        [Test]
        public void ValidateShotInterpolated_InterpolatesAnatomicalHeadTorsoLegsAndCrawler()
        {
            var buffer = new LagCompensationBuffer(16);
            const float dt = CoopSnapshotCodec.FixedTickStepSeconds;

            // Standing Runner moves along +X at 0.40 m/tick (12 m/s test exaggeration) across ticks 100..110.
            // At 150ms RTT (4.5 ticks back from tick 110 -> tick 105.5), X = 5.5 * 0.40 = 2.20m.
            for (int tick = 100; tick <= 110; tick++)
            {
                float x = (tick - 100) * 0.40f;
                var frame = ZombieHitboxFrame.CreateFromTransform(
                    entityId: 42,
                    archetype: ZombieArchetype.Runner,
                    rootPosition: new Vec3(x, 0f, 10f),
                    yawDeg: 0f,
                    isCrawler: false,
                    dismemberMask: DismemberFlags.None);
                buffer.RecordTick(tick, new[] { frame });
            }

            // Headshot at interpolated x = 2.20m (halfway between tick 105 @ 2.00m and tick 106 @ 2.40m).
            LagCompHitResult headHit = buffer.ValidateShotInterpolated(
                clientTick: 0,
                currentServerTick: 110,
                clientRttMs: 150f,
                tickDeltaSeconds: dt,
                rayOrigin: new Vec3(2.20f, 1.62f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(headHit.Hit, Is.True);
            Assert.That(headHit.EntityId, Is.EqualTo(42));
            Assert.That(headHit.IsHeadshot, Is.True);
            Assert.That(headHit.HitZone, Is.EqualTo(HitZoneKind.Head));
            Assert.That(headHit.InterpolationAlpha, Is.EqualTo(0.5f).Within(0.02f));

            // LeftLeg shot at interpolated x = 2.20 - 0.17 = 2.03m, y = 0.34m.
            LagCompHitResult legHit = buffer.ValidateShotInterpolated(
                clientTick: 0,
                currentServerTick: 110,
                clientRttMs: 150f,
                tickDeltaSeconds: dt,
                rayOrigin: new Vec3(2.03f, 0.34f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);

            Assert.That(legHit.Hit, Is.True);
            Assert.That(legHit.IsHeadshot, Is.False);
            Assert.That(legHit.HitZone, Is.EqualTo(HitZoneKind.LeftLeg));

            // Severed LeftLeg at tick 111 + Crawler conversion (facing shooter at z=0) -> ray at old standing head height misses, crawler head (y=0.42) hits!
            var crawlerFrame = ZombieHitboxFrame.CreateFromTransform(
                entityId: 42,
                archetype: ZombieArchetype.Runner,
                rootPosition: new Vec3(4.0f, 0f, 10f),
                yawDeg: 180f,
                isCrawler: true,
                dismemberMask: DismemberFlags.LLeg);
            buffer.RecordTick(111, new[] { crawlerFrame });

            LagCompHitResult standingHeadMiss = buffer.ValidateShotInterpolated(
                clientTick: 111,
                currentServerTick: 111,
                clientRttMs: 0f,
                tickDeltaSeconds: dt,
                rayOrigin: new Vec3(4.0f, 1.62f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);
            Assert.That(standingHeadMiss.Hit, Is.False);

            LagCompHitResult crawlerHeadHit = buffer.ValidateShotInterpolated(
                clientTick: 111,
                currentServerTick: 111,
                clientRttMs: 0f,
                tickDeltaSeconds: dt,
                rayOrigin: new Vec3(4.0f, 0.42f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);
            Assert.That(crawlerHeadHit.Hit, Is.True);
            Assert.That(crawlerHeadHit.HitZone, Is.EqualTo(HitZoneKind.Head));

            // Severed LeftLeg hitbox is disabled and must not register again.
            var severedStandingFrame = ZombieHitboxFrame.CreateFromTransform(
                entityId: 42,
                archetype: ZombieArchetype.Runner,
                rootPosition: new Vec3(4.0f, 0f, 10f),
                yawDeg: 0f,
                isCrawler: false,
                dismemberMask: DismemberFlags.LLeg);
            buffer.RecordTick(112, new[] { severedStandingFrame });

            LagCompHitResult severedLegMiss = buffer.ValidateShotInterpolated(
                clientTick: 112,
                currentServerTick: 112,
                clientRttMs: 0f,
                tickDeltaSeconds: dt,
                rayOrigin: new Vec3(3.83f, 0.34f, 0f),
                rayDir: new Vec3(0f, 0f, 1f),
                maxRange: 50f);
            Assert.That(severedLegMiss.Hit, Is.False);
        }

        [Test]
        public void CombatPackets_BinaryRoundTripAndMalformedRejection()
        {
            var fire = new FireCommandPacket(
                shotId: 77,
                playerSlot: 2,
                clientTick: 145,
                origin: new Vec3(1.5f, 1.65f, -4.25f),
                direction: new Vec3(0.1f, -0.05f, 0.99f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine")),
                overclockTier: OverclockTier.Tier2,
                ammoMod: AmmoModType.ArmorShred,
                flags: FireCommandPacket.FlagAiming | FireCommandPacket.FlagHollowPoint,
                maxRangeMeters: 95f,
                subTickAlpha: 0.5f);

            var fireBuf = new byte[CoopTransportFrameCodec.FireCommandBodyBytes];
            CoopTransportFrameCodec.EncodeFireCommandBody(in fire, fireBuf, out int fireWritten);
            Assert.That(fireWritten, Is.EqualTo(CoopTransportFrameCodec.FireCommandBodyBytes));
            Assert.That(CoopTransportFrameCodec.TryDecodeFireCommandBody(fireBuf, out FireCommandPacket decodedFire), Is.True);
            Assert.That(decodedFire.ShotId, Is.EqualTo(77));
            Assert.That(decodedFire.PlayerSlot, Is.EqualTo(2));
            Assert.That(decodedFire.ClientTick, Is.EqualTo(145));
            Assert.That(decodedFire.OverclockTier, Is.EqualTo(OverclockTier.Tier2));
            Assert.That(decodedFire.AmmoMod, Is.EqualTo(AmmoModType.ArmorShred));
            Assert.That(decodedFire.IsAiming, Is.True);
            Assert.That(decodedFire.HasHollowPoint, Is.True);
            Assert.That(decodedFire.SubTickAlpha, Is.EqualTo(0.5f).Within(0.0001f));
            Assert.That(CoopTransportFrameCodec.TryDecodeFireCommandBody(new byte[4], out _), Is.False);

            var confirm = new HitConfirmPacket(
                shotId: 77,
                targetEntityId: 501,
                confirmed: true,
                isHeadshot: true,
                signalPointsDelta: 100,
                hitTier: HitFeedbackTier.KillOrDismember,
                hitZone: HitZoneKind.Head,
                dismemberMask: DismemberFlags.Head,
                killed: true,
                dismembered: true,
                headPopped: true,
                isArmorDeflect: false,
                wasRewindClamped: false,
                hitPoint: new Vec3(2.2f, 1.62f, 10f),
                hitNormal: new Vec3(0f, 0f, -1f),
                rewoundServerTick: 141);

            var confirmBuf = new byte[CoopTransportFrameCodec.HitConfirmBodyBytes];
            CoopTransportFrameCodec.EncodeHitConfirmBody(in confirm, confirmBuf, out int confirmWritten);
            Assert.That(confirmWritten, Is.EqualTo(CoopTransportFrameCodec.HitConfirmBodyBytes));
            Assert.That(CoopTransportFrameCodec.TryDecodeHitConfirmBody(confirmBuf, out HitConfirmPacket decodedConfirm), Is.True);
            Assert.That(decodedConfirm.ShotId, Is.EqualTo(77));
            Assert.That(decodedConfirm.TargetEntityId, Is.EqualTo(501));
            Assert.That(decodedConfirm.Confirmed, Is.True);
            Assert.That(decodedConfirm.HitTier, Is.EqualTo(HitFeedbackTier.KillOrDismember));
            Assert.That(decodedConfirm.SignalPointsDelta, Is.EqualTo(100));
            Assert.That(decodedConfirm.HeadPopped, Is.True);

            var sever = new LimbSeverPacket(
                entityId: 501,
                newDismemberMask: DismemberFlags.LLeg,
                convertedToCrawler: true,
                hitZone: HitZoneKind.LeftLeg,
                hitPoint: new Vec3(2f, 0.34f, 10f),
                hitDirection: new Vec3(0f, 0f, 1f));

            var severBuf = new byte[CoopTransportFrameCodec.LimbSeverBodyBytes];
            CoopTransportFrameCodec.EncodeLimbSeverBody(in sever, severBuf, out int severWritten);
            Assert.That(severWritten, Is.EqualTo(CoopTransportFrameCodec.LimbSeverBodyBytes));
            Assert.That(CoopTransportFrameCodec.TryDecodeLimbSeverBody(severBuf, out LimbSeverPacket decodedSever), Is.True);
            Assert.That(decodedSever.EntityId, Is.EqualTo(501));
            Assert.That(decodedSever.NewDismemberMask, Is.EqualTo(DismemberFlags.LLeg));
            Assert.That(decodedSever.ConvertedToCrawler, Is.True);
            Assert.That(decodedSever.HitZone, Is.EqualTo(HitZoneKind.LeftLeg));
        }
    }
}
