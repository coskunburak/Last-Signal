using System;
using System.Collections.Generic;
using LastSignal.CoopZombies.Domain;
using NUnit.Framework;

namespace LastSignal.CoopZombies.Tests
{
    [TestFixture]
    public sealed class CoopRemotePlayerInterpolationTests
    {
        [Test]
        public void SnapshotCodec_11BytePlayerEntry_RoundtripsFlagsWeaponOverclockStanceAndAckTick()
        {
            Assert.That(CoopSnapshotCodec.PlayerStrideBytes, Is.EqualTo(11));
            Assert.That(CoopSnapshotCodec.MaxSnapshotWithHealthBytes, Is.EqualTo(531));
            Assert.That(CoopWeaponIndexMap.WeaponCount, Is.EqualTo(7));

            // Verify all 7 weapons map bijectively through CoopWeaponIndexMap (0..6).
            for (byte w = 0; w < CoopWeaponIndexMap.WeaponCount; w++)
            {
                WeaponId wid = CoopWeaponIndexMap.FromByte(w);
                Assert.That(CoopWeaponIndexMap.ToByte(wid), Is.EqualTo(w));
            }

            // Snapshot 1: 4 players (weapons 0..3, all 4 stances, all 4 OverclockTiers, varied flags, IsDead) + 40 zombies = 531B.
            var players1 = new List<PlayerSnapshotState>(4)
            {
                new PlayerSnapshotState(
                    slot: 1,
                    posX: -42.5f,
                    posY: 1.25f,
                    posZ: 18.75f,
                    yawDeg: 45f,
                    pitchDeg: 15f,
                    stance: (byte)PlayerSnapshotStance.Standing,
                    activeWeaponSlot: 0,
                    isDowned: false,
                    ackInputTickLow: 42,
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier0,
                    flags: PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads),
                new PlayerSnapshotState(
                    slot: 2,
                    posX: 12.25f,
                    posY: 0.0f,
                    posZ: -64.5f,
                    yawDeg: 135f,
                    pitchDeg: -25f,
                    stance: (byte)PlayerSnapshotStance.Sprinting,
                    activeWeaponSlot: 1,
                    isDowned: false,
                    ackInputTickLow: 255,
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier1,
                    flags: PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Reloading),
                new PlayerSnapshotState(
                    slot: 3,
                    posX: 88.0f,
                    posY: -3.5f,
                    posZ: 31.0f,
                    yawDeg: 225f,
                    pitchDeg: 60f,
                    stance: (byte)PlayerSnapshotStance.Crouching,
                    activeWeaponSlot: 2,
                    isDowned: true,
                    ackInputTickLow: 99,
                    hasAckInputTick: false,
                    overclockTier: OverclockTier.Tier2,
                    flags: PlayerSnapshotFlags.Downed | PlayerSnapshotFlags.Bleeding | PlayerSnapshotFlags.Flashlight),
                new PlayerSnapshotState(
                    slot: 4,
                    posX: -110.25f,
                    posY: 14.5f,
                    posZ: -95.25f,
                    yawDeg: 315f,
                    pitchDeg: -75f,
                    stance: (byte)PlayerSnapshotStance.Airborne,
                    activeWeaponSlot: 3,
                    isDowned: true,
                    ackInputTickLow: 7,
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier3,
                    flags: PlayerSnapshotFlags.Downed)
            };

            var zombies40 = new List<ZombieReplicationState>(40);
            for (int z = 1; z <= 40; z++)
            {
                zombies40.Add(new ZombieReplicationState(
                    entityId: 100 + z,
                    archetype: (ZombieArchetype)(z % 6),
                    posX: (z - 20) * 2.5f,
                    posY: 0.25f,
                    posZ: (z % 10) * 4.0f - 18.0f,
                    yawDeg: (z * 17f) % 360f,
                    animState: ZombieAnimState.Run,
                    dismemberMask: (byte)(z & DismemberFlags.ValidMask),
                    healthRatioByte: (byte)(100 + (z * 3) % 156)));
            }

            byte[] buffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            CoopSnapshotCodec.EncodeSnapshotWithHealth(2048, players1, zombies40, buffer, out int bytesWritten);
            Assert.That(bytesWritten, Is.EqualTo(CoopSnapshotCodec.MaxSnapshotWithHealthBytes));
            Assert.That(bytesWritten, Is.EqualTo(531));

            var decodedPlayers1 = new List<PlayerSnapshotState>(4);
            var decodedZombies = new List<ZombieReplicationState>(40);
            bool ok1 = CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                buffer,
                bytesWritten,
                out int decodedTick1,
                decodedPlayers1,
                decodedZombies);

            Assert.That(ok1, Is.True);
            Assert.That(decodedTick1, Is.EqualTo(2048));
            Assert.That(decodedPlayers1.Count, Is.EqualTo(4));
            Assert.That(decodedZombies.Count, Is.EqualTo(40));

            for (int i = 0; i < 4; i++)
            {
                PlayerSnapshotEntry expected = players1[i].ToEntry();
                PlayerSnapshotEntry actual = decodedPlayers1[i].ToEntry();

                Assert.That(actual.Slot, Is.EqualTo(expected.Slot));
                Assert.That(actual.PosX, Is.EqualTo(expected.PosX).Within(0.006f));
                Assert.That(actual.PosY, Is.EqualTo(expected.PosY).Within(0.003f));
                Assert.That(actual.PosZ, Is.EqualTo(expected.PosZ).Within(0.006f));
                Assert.That(actual.YawDeg, Is.EqualTo(expected.YawDeg).Within(1.5f));
                Assert.That(actual.PitchDeg, Is.EqualTo(expected.PitchDeg).Within(0.5f));
                Assert.That(actual.Stance, Is.EqualTo(expected.Stance));
                Assert.That(actual.WeaponIndex, Is.EqualTo(expected.WeaponIndex));
                Assert.That(actual.ActiveWeaponId, Is.EqualTo(expected.ActiveWeaponId));
                Assert.That(actual.OverclockTier, Is.EqualTo(expected.OverclockTier));
                Assert.That(actual.HasAckInputTick, Is.EqualTo(expected.HasAckInputTick));
                Assert.That(
                    actual.AckInputTickLow,
                    Is.EqualTo(expected.HasAckInputTick ? expected.AckInputTickLow : (byte)0));
                Assert.That(actual.IsDowned, Is.EqualTo(expected.IsDowned));
                Assert.That(actual.IsDead, Is.EqualTo(expected.IsDead));
                Assert.That(actual.IsBleeding, Is.EqualTo(expected.IsBleeding));
                Assert.That(actual.IsFlashlightOn, Is.EqualTo(expected.IsFlashlightOn));
                Assert.That(actual.IsAiming, Is.EqualTo(expected.IsAiming));
                Assert.That(actual.IsReloading, Is.EqualTo(expected.IsReloading));
            }

            // Explicit checks on Player 1..4 specific semantics.
            PlayerSnapshotEntry p1 = decodedPlayers1[0].ToEntry();
            Assert.That(p1.Stance, Is.EqualTo(PlayerSnapshotStance.Standing));
            Assert.That(p1.IsFlashlightOn, Is.True);
            Assert.That(p1.IsAiming, Is.True);
            Assert.That(p1.IsDead, Is.False);
            Assert.That(p1.AckInputTickLow, Is.EqualTo(42));

            PlayerSnapshotEntry p2 = decodedPlayers1[1].ToEntry();
            Assert.That(p2.Stance, Is.EqualTo(PlayerSnapshotStance.Sprinting));
            Assert.That(p2.IsSprinting, Is.True);
            Assert.That(p2.IsReloading, Is.True);
            Assert.That(p2.AckInputTickLow, Is.EqualTo(255));

            PlayerSnapshotEntry p3 = decodedPlayers1[2].ToEntry();
            Assert.That(p3.Stance, Is.EqualTo(PlayerSnapshotStance.Crouching));
            Assert.That(p3.IsDowned, Is.True);
            Assert.That(p3.IsBleeding, Is.True);
            Assert.That(p3.IsFlashlightOn, Is.True);
            Assert.That(p3.IsDead, Is.False);
            Assert.That(p3.HasAckInputTick, Is.False);
            Assert.That(p3.AckInputTickLow, Is.EqualTo(0));

            PlayerSnapshotEntry p4 = decodedPlayers1[3].ToEntry();
            Assert.That(p4.Stance, Is.EqualTo(PlayerSnapshotStance.Airborne));
            Assert.That(p4.IsDowned, Is.True);
            Assert.That(p4.IsDead, Is.True, "Downed + Airborne must decode as IsDead == true.");
            Assert.That(p4.IsAiming, Is.False);
            Assert.That(p4.IsReloading, Is.False);

            // Snapshot 2: remaining weapons (4..6) + alive Airborne stance.
            var players2 = new List<PlayerSnapshotState>(3)
            {
                new PlayerSnapshotState(
                    slot: 1,
                    posX: 5f,
                    posY: 2.5f,
                    posZ: -5f,
                    yawDeg: 90f,
                    pitchDeg: 0f,
                    stance: (byte)PlayerSnapshotStance.Airborne,
                    activeWeaponSlot: 4,
                    isDowned: false,
                    ackInputTickLow: 11,
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier1,
                    flags: PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Reloading),
                new PlayerSnapshotState(
                    slot: 2,
                    posX: -8f,
                    posY: 0f,
                    posZ: 9f,
                    yawDeg: 180f,
                    pitchDeg: -45f,
                    stance: (byte)PlayerSnapshotStance.Standing,
                    activeWeaponSlot: 5,
                    isDowned: false,
                    ackInputTickLow: 12,
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier2,
                    flags: PlayerSnapshotFlags.Bleeding),
                new PlayerSnapshotState(
                    slot: 3,
                    posX: 0f,
                    posY: 0f,
                    posZ: 0f,
                    yawDeg: 270f,
                    pitchDeg: 45f,
                    stance: (byte)PlayerSnapshotStance.Crouching,
                    activeWeaponSlot: 6,
                    isDowned: false,
                    ackInputTickLow: 13,
                    hasAckInputTick: true,
                    overclockTier: OverclockTier.Tier3,
                    flags: PlayerSnapshotFlags.Flashlight | PlayerSnapshotFlags.Ads | PlayerSnapshotFlags.Bleeding)
            };

            var emptyZombies = new List<ZombieReplicationState>(0);
            CoopSnapshotCodec.EncodeSnapshotWithHealth(2049, players2, emptyZombies, buffer, out int bytesWritten2);
            Assert.That(bytesWritten2, Is.EqualTo(CoopSnapshotCodec.HeaderBytes + 3 * CoopSnapshotCodec.PlayerStrideBytes));

            var decodedPlayers2 = new List<PlayerSnapshotState>(3);
            Assert.That(
                CoopSnapshotCodec.TryDecodeSnapshotWithHealth(buffer, bytesWritten2, out int decodedTick2, decodedPlayers2, decodedZombies),
                Is.True);
            Assert.That(decodedTick2, Is.EqualTo(2049));
            Assert.That(decodedPlayers2.Count, Is.EqualTo(3));

            for (int i = 0; i < 3; i++)
            {
                PlayerSnapshotEntry expected = players2[i].ToEntry();
                PlayerSnapshotEntry actual = decodedPlayers2[i].ToEntry();
                Assert.That(actual.WeaponIndex, Is.EqualTo((byte)(4 + i)));
                Assert.That(actual.ActiveWeaponId, Is.EqualTo(CoopWeaponIndexMap.FromByte((byte)(4 + i))));
                Assert.That(actual.OverclockTier, Is.EqualTo(expected.OverclockTier));
                Assert.That(actual.Stance, Is.EqualTo(expected.Stance));
                Assert.That(actual.IsDead, Is.False);
                Assert.That(actual.IsGrounded, Is.EqualTo(expected.IsGrounded));
                Assert.That(actual.IsCrouching, Is.EqualTo(expected.IsCrouching));
                Assert.That(actual.IsBleeding, Is.EqualTo(expected.IsBleeding));
                Assert.That(actual.IsFlashlightOn, Is.EqualTo(expected.IsFlashlightOn));
                Assert.That(actual.IsAiming, Is.EqualTo(expected.IsAiming));
                Assert.That(actual.IsReloading, Is.EqualTo(expected.IsReloading));
            }
        }

        [Test]
        public void InterpolationBuffer_100msDelay_SmoothlyInterpolatesPositionYawAndPitch()
        {
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;
            var buffer = new CoopRemotePlayerInterpolationBuffer();
            Assert.That(buffer.InterpolationDelaySeconds, Is.EqualTo(0.100).Within(1e-9));

            // Push 30Hz snapshots at ticks 10, 11, 12, 13 with 350 -> 10 deg yaw wraparound across ticks 11..12.
            var e10 = new PlayerSnapshotEntry(2, new Vec3(0.0f, 0.0f, 0.0f), 330f, -20f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            var e11 = new PlayerSnapshotEntry(2, new Vec3(1.0f, 0.2f, 2.0f), 350f, -10f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);
            var e12 = new PlayerSnapshotEntry(2, new Vec3(1.3f, 0.4f, 1.85f), 10f, 20f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);
            var e13 = new PlayerSnapshotEntry(2, new Vec3(1.6f, 0.6f, 1.70f), 30f, 30f, PlayerSnapshotStance.Sprinting, 1, OverclockTier.Tier0, PlayerSnapshotFlags.Flashlight);

            Assert.That(buffer.PushSnapshot(10u, in e10), Is.True);
            Assert.That(buffer.PushSnapshot(11u, in e11), Is.True);
            Assert.That(buffer.PushSnapshot(12u, in e12), Is.True);
            Assert.That(buffer.PushSnapshot(13u, in e13), Is.True);

            double tick11Time = 11u * dt;
            double halfStep = 0.5 * dt;
            double renderTime = tick11Time + 0.100 + halfStep;

            Assert.That(buffer.Sample(renderTime, out InterpolatedRemotePlayerState mid), Is.True);
            Assert.That(mid.IsExtrapolating, Is.False);
            Assert.That(mid.DidTeleportSnap, Is.False);
            Assert.That(mid.Alpha01, Is.EqualTo(0.5f).Within(0.001f));

            // Midpoint position between (1.0, 0.2, 2.0) and (1.3, 0.4, 1.85).
            Assert.That(mid.Position.X, Is.EqualTo(1.15f).Within(0.001f));
            Assert.That(mid.Position.Y, Is.EqualTo(0.30f).Within(0.001f));
            Assert.That(mid.Position.Z, Is.EqualTo(1.925f).Within(0.001f));

            // Horizontal velocity: deltaX = +0.3 over 1/30s => 9.0 m/s; deltaZ = -0.15 over 1/30s => -4.5 m/s.
            Assert.That(mid.HorizontalVelocity.X, Is.EqualTo(9.0f).Within(0.01f));
            Assert.That(mid.HorizontalVelocity.Y, Is.EqualTo(0.0f));
            Assert.That(mid.HorizontalVelocity.Z, Is.EqualTo(-4.5f).Within(0.01f));

            // Pitch: (-10 + 20) / 2 = +5 deg.
            Assert.That(mid.PitchDeg, Is.EqualTo(5.0f).Within(0.01f));

            // Shortest-arc yaw wraparound: 350 -> 10 passes through 0 deg at midpoint (NOT 180 deg).
            Assert.That(mid.YawDeg, Is.EqualTo(0.0f).Within(0.01f));
            Assert.That(CoopRemotePlayerInterpolationBuffer.LerpAngleDeg(350f, 10f, 0.25f), Is.EqualTo(355f).Within(0.01f));
            Assert.That(CoopRemotePlayerInterpolationBuffer.LerpAngleDeg(350f, 10f, 0.75f), Is.EqualTo(5f).Within(0.01f));

            // Reverse shortest-arc wraparound: 10 -> 350 also passes through 0 deg.
            var reverseBuffer = new CoopRemotePlayerInterpolationBuffer();
            var r10 = new PlayerSnapshotEntry(3, new Vec3(0f, 0f, 0f), 10f, 0f, PlayerSnapshotStance.Standing, 0, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            var r11 = new PlayerSnapshotEntry(3, new Vec3(0.3f, 0f, 0f), 350f, 0f, PlayerSnapshotStance.Standing, 0, OverclockTier.Tier0, PlayerSnapshotFlags.None);
            Assert.That(reverseBuffer.PushSnapshot(10u, in r10), Is.True);
            Assert.That(reverseBuffer.PushSnapshot(11u, in r11), Is.True);

            double revRenderTime = 10u * dt + 0.100 + halfStep;
            Assert.That(reverseBuffer.Sample(revRenderTime, out InterpolatedRemotePlayerState revMid), Is.True);
            Assert.That(revMid.YawDeg, Is.EqualTo(0.0f).Within(0.01f));
            Assert.That(CoopRemotePlayerInterpolationBuffer.LerpAngleDeg(10f, 350f, 0.25f), Is.EqualTo(5f).Within(0.01f));
            Assert.That(CoopRemotePlayerInterpolationBuffer.LerpAngleDeg(10f, 350f, 0.75f), Is.EqualTo(355f).Within(0.01f));
        }

        [Test]
        public void InterpolationBuffer_RejectsOutOfOrder_HandlesTeleportSnap_AndClampsExtrapolation()
        {
            double dt = CoopSnapshotCodec.FixedTickStepSecondsDouble;
            var buffer = new CoopRemotePlayerInterpolationBuffer();

            var entryA = new PlayerSnapshotEntry(1, new Vec3(0f, 0f, 0f), 0f, 0f, PlayerSnapshotStance.Standing, 0, OverclockTier.Tier0, PlayerSnapshotFlags.None);

            // Reject tick == 0.
            Assert.That(buffer.PushSnapshot(0u, in entryA), Is.False);
            Assert.That(buffer.TotalRejectedOutOfOrder, Is.EqualTo(1L));

            // Push tick 10, then reject duplicate (10) and out-of-order (9).
            Assert.That(buffer.PushSnapshot(10u, in entryA), Is.True);
            Assert.That(buffer.PushSnapshot(10u, in entryA), Is.False);
            Assert.That(buffer.PushSnapshot(9u, in entryA), Is.False);
            Assert.That(buffer.TotalRejectedOutOfOrder, Is.EqualTo(3L));
            Assert.That(buffer.LatestTick, Is.EqualTo(10u));
            Assert.That(buffer.Count, Is.EqualTo(1));

            // Teleport snap when distance > TeleportSnapDistanceMeters (8.0f).
            var teleportTarget = new PlayerSnapshotEntry(1, new Vec3(9.5f, 0f, 0f), 90f, 12f, PlayerSnapshotStance.Standing, 2, OverclockTier.Tier1, PlayerSnapshotFlags.Ads);
            Assert.That(buffer.PushSnapshot(11u, in teleportTarget), Is.True);

            double midRenderTime = 10u * dt + CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds + 0.5 * dt;
            Assert.That(buffer.Sample(midRenderTime, out InterpolatedRemotePlayerState snapped), Is.True);
            Assert.That(snapped.DidTeleportSnap, Is.True);
            Assert.That(snapped.IsExtrapolating, Is.False);
            Assert.That(snapped.Position.X, Is.EqualTo(9.5f).Within(0.0001f));
            Assert.That(snapped.HorizontalVelocity.LengthSq, Is.EqualTo(0f));
            Assert.That(snapped.YawDeg, Is.EqualTo(90f).Within(0.01f));
            Assert.That(buffer.TotalTeleportSnaps, Is.EqualTo(1L));

            // Bounded extrapolation beyond newest up to MaxExtrapolationSeconds (0.150s).
            buffer.Clear();
            var e20 = new PlayerSnapshotEntry(1, new Vec3(0f, 0f, 0f), 45f, 5f, PlayerSnapshotStance.Sprinting, 3, OverclockTier.Tier2, PlayerSnapshotFlags.None);
            var e21 = new PlayerSnapshotEntry(1, new Vec3(0.3f, 0f, 0f), 45f, 5f, PlayerSnapshotStance.Sprinting, 3, OverclockTier.Tier2, PlayerSnapshotFlags.None);
            Assert.That(buffer.PushSnapshot(20u, in e20), Is.True);
            Assert.That(buffer.PushSnapshot(21u, in e21), Is.True);

            double newestTime = 21u * dt;
            double delay = CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds;

            // Within MaxExtrapolationSeconds (0.050s <= 0.150s): extrapolates at 9.0 m/s and keeps horizontal velocity.
            Assert.That(buffer.Sample(newestTime + delay + 0.050, out InterpolatedRemotePlayerState extrapWithin), Is.True);
            Assert.That(extrapWithin.IsExtrapolating, Is.True);
            Assert.That(extrapWithin.DidTeleportSnap, Is.False);
            Assert.That(extrapWithin.Position.X, Is.EqualTo(0.3f + 9.0f * 0.050f).Within(0.005f));
            Assert.That(extrapWithin.HorizontalVelocity.X, Is.EqualTo(9.0f).Within(0.01f));

            // Past MaxExtrapolationSeconds (0.250s > 0.150s): clamps position at 0.150s and zeroes velocity.
            Assert.That(buffer.Sample(newestTime + delay + 0.250, out InterpolatedRemotePlayerState extrapClamped), Is.True);
            Assert.That(extrapClamped.IsExtrapolating, Is.True);
            Assert.That(extrapClamped.Position.X, Is.EqualTo(0.3f + 9.0f * 0.150f).Within(0.005f));
            Assert.That(extrapClamped.HorizontalVelocity.LengthSq, Is.EqualTo(0f));

            // Further past MaxExtrapolationSeconds (0.600s): position remains identically clamped.
            Assert.That(buffer.Sample(newestTime + delay + 0.600, out InterpolatedRemotePlayerState extrapStillClamped), Is.True);
            Assert.That(extrapStillClamped.Position.X, Is.EqualTo(extrapClamped.Position.X).Within(0.0001f));
            Assert.That(extrapStillClamped.HorizontalVelocity.LengthSq, Is.EqualTo(0f));
        }

        [Test]
        public void MovementInputCodec_42BytePresentationMeta_RoundtripsAndFeedsHostAuthority()
        {
            byte meta = CoopMovementInputFrame.PackPresentationMeta(
                weaponIndex: 5,
                overclockTier: OverclockTier.Tier3,
                isFlashlightOn: true,
                isReloading: true,
                isCrouching: true);

            var frames = new CoopMovementInputFrame[3];
            for (int i = 0; i < 3; i++)
            {
                frames[i] = new CoopMovementInputFrame(
                    tick: (uint)(i + 1),
                    moveX: 0f,
                    moveZ: 0.5f,
                    yawDeg: 120f,
                    pitchDeg: -33.5f,
                    flags: CoopMovementInputFlags.Aiming,
                    deltaTime: CoopPredictionConstants.DefaultFixedDeltaTime,
                    presentationMeta: meta);
            }

            byte[] packet = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            Assert.That(
                CoopMovementInputPacketCodec.TryEncodePacket(2, frames, packet, out int bytesWritten),
                Is.True);
            Assert.That(bytesWritten, Is.LessThanOrEqualTo(CoopMovementInputPacketCodec.MaxPacketBytes));
            Assert.That(bytesWritten, Is.EqualTo(42));

            var authority = new CoopHostMovementAuthority();
            authority.RegisterSlot(2, new Vec3(0f, 0f, 0f));
            authority.SetAuthoritativeBleeding(2, true);

            Assert.That(
                authority.ProcessRedundantInputPacket(
                    authenticatedSlot: 2,
                    new ReadOnlySpan<byte>(packet, 0, bytesWritten),
                    out int framesApplied),
                Is.True);
            Assert.That(framesApplied, Is.EqualTo(3));

            Assert.That(authority.TryGetRemoteHostState(2, out CoopRemotePlayerHostState hostState), Is.True);
            Assert.That(hostState.Slot, Is.EqualTo(2));
            Assert.That(hostState.WeaponIndex, Is.EqualTo(5));
            Assert.That(hostState.OverclockTier, Is.EqualTo(OverclockTier.Tier3));
            Assert.That(hostState.Stance, Is.EqualTo(PlayerSnapshotStance.Crouching));
            Assert.That((hostState.Flags & PlayerSnapshotFlags.Flashlight) != 0, Is.True);
            Assert.That((hostState.Flags & PlayerSnapshotFlags.Reloading) != 0, Is.True);
            Assert.That((hostState.Flags & PlayerSnapshotFlags.Crouching) != 0, Is.True);
            Assert.That((hostState.Flags & PlayerSnapshotFlags.Ads) != 0, Is.True);
            Assert.That((hostState.Flags & PlayerSnapshotFlags.Bleeding) != 0, Is.True);
            Assert.That(hostState.PitchDeg, Is.EqualTo(-33.5f).Within(0.01f));

            // Feed Host state into PlayerSnapshotEntry to verify presentation getters end-to-end.
            var snapshotEntry = new PlayerSnapshotEntry(
                hostState.Slot,
                hostState.Position,
                hostState.YawDeg,
                hostState.PitchDeg,
                hostState.Stance,
                hostState.WeaponIndex,
                hostState.OverclockTier,
                hostState.Flags);
            Assert.That(snapshotEntry.WeaponIndex, Is.EqualTo(5));
            Assert.That(snapshotEntry.OverclockTier, Is.EqualTo(OverclockTier.Tier3));
            Assert.That(snapshotEntry.IsFlashlightOn, Is.True);
            Assert.That(snapshotEntry.IsReloading, Is.True);
            Assert.That(snapshotEntry.IsCrouching, Is.True);
            Assert.That(snapshotEntry.IsAiming, Is.True);
            Assert.That(snapshotEntry.IsBleeding, Is.True);
            Assert.That(snapshotEntry.PitchDeg, Is.EqualTo(-33.5f).Within(0.01f));
        }

        [Test]
        public void RemotePlayerInterpolation_NaNAndInfinityInputs_SanitizedCleanly()
        {
            var poisonedEntry = new PlayerSnapshotEntry(
                slot: 1,
                position: new Vec3(float.NaN, float.PositiveInfinity, float.NegativeInfinity),
                yawDeg: float.NaN,
                pitchDeg: float.PositiveInfinity,
                stance: PlayerSnapshotStance.Standing,
                weaponIndex: 25,
                overclockTier: (OverclockTier)99,
                flags: PlayerSnapshotFlags.Flashlight);

            Assert.That(poisonedEntry.Position.IsFinite, Is.True);
            Assert.That(poisonedEntry.Position.X, Is.EqualTo(0f));
            Assert.That(poisonedEntry.Position.Y, Is.EqualTo(0f));
            Assert.That(poisonedEntry.Position.Z, Is.EqualTo(0f));
            Assert.That(poisonedEntry.YawDeg, Is.EqualTo(0f));
            Assert.That(poisonedEntry.PitchDeg, Is.EqualTo(90f));
            Assert.That(poisonedEntry.OverclockTier, Is.EqualTo(OverclockTier.Tier3));

            var poisonedEntry2 = new PlayerSnapshotEntry(
                slot: 1,
                position: new Vec3(1f, 0f, 1f),
                yawDeg: float.PositiveInfinity,
                pitchDeg: float.NaN,
                stance: PlayerSnapshotStance.Standing,
                weaponIndex: 0,
                overclockTier: (OverclockTier)(-5),
                flags: PlayerSnapshotFlags.None);

            Assert.That(poisonedEntry2.YawDeg, Is.EqualTo(0f));
            Assert.That(poisonedEntry2.PitchDeg, Is.EqualTo(0f));
            Assert.That(poisonedEntry2.OverclockTier, Is.EqualTo(OverclockTier.Tier0));

            var buffer = new CoopRemotePlayerInterpolationBuffer(capacity: 8, interpolationDelaySeconds: double.NaN);
            Assert.That(
                buffer.InterpolationDelaySeconds,
                Is.EqualTo(CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds).Within(1e-9));

            buffer.InterpolationDelaySeconds = double.PositiveInfinity;
            Assert.That(
                buffer.InterpolationDelaySeconds,
                Is.EqualTo(CoopRemotePlayerInterpolationConstants.DefaultInterpolationDelaySeconds).Within(1e-9));

            // Invalid timestamps must be rejected without poisoning buffer.
            Assert.That(buffer.PushSnapshot(1u, double.NaN, in poisonedEntry), Is.False);
            Assert.That(buffer.PushSnapshot(1u, double.PositiveInfinity, in poisonedEntry), Is.False);
            Assert.That(buffer.PushSnapshot(1u, -0.1, in poisonedEntry), Is.False);
            Assert.That(buffer.HasSnapshots, Is.False);

            // Push sanitized entries at valid ticks 1 & 2.
            Assert.That(buffer.PushSnapshot(1u, in poisonedEntry), Is.True);
            Assert.That(buffer.PushSnapshot(2u, in poisonedEntry2), Is.True);

            // NaN / Infinity render or target times must safely return false.
            Assert.That(buffer.Sample(double.NaN, out _), Is.False);
            Assert.That(buffer.Sample(double.PositiveInfinity, out _), Is.False);
            Assert.That(buffer.SampleAtTargetTime(double.NaN, 1.0, out _), Is.False);
            Assert.That(buffer.SampleAtTargetTime(1.0, double.NegativeInfinity, out _), Is.False);

            float safeAngle = CoopRemotePlayerInterpolationBuffer.LerpAngleDeg(float.NaN, float.PositiveInfinity, float.NaN);
            Assert.That(float.IsNaN(safeAngle) || float.IsInfinity(safeAngle), Is.False);

            double validRenderTime = 1.5 * CoopSnapshotCodec.FixedTickStepSecondsDouble + buffer.InterpolationDelaySeconds;
            Assert.That(buffer.Sample(validRenderTime, out InterpolatedRemotePlayerState sampled), Is.True);
            Assert.That(sampled.Position.IsFinite, Is.True);
            Assert.That(sampled.HorizontalVelocity.IsFinite, Is.True);
            Assert.That(float.IsNaN(sampled.YawDeg) || float.IsInfinity(sampled.YawDeg), Is.False);
            Assert.That(float.IsNaN(sampled.PitchDeg) || float.IsInfinity(sampled.PitchDeg), Is.False);
        }

        [Test]
        public void RemotePlayerInterpolation_SteadyStateZeroHeapAllocation()
        {
            var authority = new CoopHostMovementAuthority();
            authority.RegisterSlot(2, new Vec3(0f, 0f, 0f));

            var buffer = new CoopRemotePlayerInterpolationBuffer();
            var inputFrames = new CoopMovementInputFrame[1];
            byte[] inputPacket = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            byte[] snapBuffer = new byte[CoopSnapshotCodec.MaxSnapshotWithHealthBytes];
            var encodePlayers = new List<PlayerSnapshotState>(1);
            var encodeZombies = new List<ZombieReplicationState>(0);
            var decodePlayers = new List<PlayerSnapshotState>(1);
            var decodeZombies = new List<ZombieReplicationState>(0);

            byte meta = CoopMovementInputFrame.PackPresentationMeta(
                weaponIndex: 4,
                overclockTier: OverclockTier.Tier2,
                isFlashlightOn: true,
                isReloading: false,
                isCrouching: false);

            // Warmup (JIT + internal list capacities).
            for (uint tick = 1u; tick <= 10u; tick++)
            {
                inputFrames[0] = new CoopMovementInputFrame(
                    tick,
                    moveX: 0.25f,
                    moveZ: 1.0f,
                    yawDeg: (tick * 4f) % 360f,
                    pitchDeg: -5f,
                    flags: CoopMovementInputFlags.Sprint,
                    deltaTime: CoopPredictionConstants.DefaultFixedDeltaTime,
                    presentationMeta: meta);

                CoopMovementInputPacketCodec.TryEncodePacket(2, inputFrames, inputPacket, out int pktLen);
                authority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(inputPacket, 0, pktLen), out _);
                authority.TryGetRemoteHostState(2, out CoopRemotePlayerHostState hostState);

                encodePlayers.Clear();
                encodePlayers.Add(new PlayerSnapshotState(
                    hostState.Slot,
                    hostState.Position.X,
                    hostState.Position.Y,
                    hostState.Position.Z,
                    hostState.YawDeg,
                    hostState.PitchDeg,
                    (byte)hostState.Stance,
                    hostState.WeaponIndex,
                    isDowned: false,
                    ackInputTickLow: (byte)(hostState.LastProcessedInputTick & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: hostState.OverclockTier,
                    flags: hostState.Flags));

                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, encodePlayers, encodeZombies, snapBuffer, out int snapLen);
                CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                    new ReadOnlySpan<byte>(snapBuffer, 0, snapLen),
                    out uint decodedTick,
                    decodePlayers,
                    decodeZombies);

                PlayerSnapshotEntry entry = decodePlayers[0].ToEntry();
                buffer.PushSnapshot(decodedTick, in entry);
                buffer.Sample(tick * CoopSnapshotCodec.FixedTickStepSecondsDouble, out _);
            }

            bool allOk = true;
            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();

            for (uint tick = 11u; tick <= 310u; tick++)
            {
                inputFrames[0] = new CoopMovementInputFrame(
                    tick,
                    moveX: 0.25f,
                    moveZ: 1.0f,
                    yawDeg: (tick * 4f) % 360f,
                    pitchDeg: -5f,
                    flags: CoopMovementInputFlags.Sprint,
                    deltaTime: CoopPredictionConstants.DefaultFixedDeltaTime,
                    presentationMeta: meta);

                if (!CoopMovementInputPacketCodec.TryEncodePacket(2, inputFrames, inputPacket, out int pktLen))
                    allOk = false;
                if (!authority.ProcessRedundantInputPacket(2, new ReadOnlySpan<byte>(inputPacket, 0, pktLen), out _))
                    allOk = false;
                if (!authority.TryGetRemoteHostState(2, out CoopRemotePlayerHostState hostState))
                    allOk = false;

                encodePlayers.Clear();
                encodePlayers.Add(new PlayerSnapshotState(
                    hostState.Slot,
                    hostState.Position.X,
                    hostState.Position.Y,
                    hostState.Position.Z,
                    hostState.YawDeg,
                    hostState.PitchDeg,
                    (byte)hostState.Stance,
                    hostState.WeaponIndex,
                    isDowned: false,
                    ackInputTickLow: (byte)(hostState.LastProcessedInputTick & 0xFFu),
                    hasAckInputTick: true,
                    overclockTier: hostState.OverclockTier,
                    flags: hostState.Flags));

                CoopSnapshotCodec.EncodeSnapshotWithHealth(tick, encodePlayers, encodeZombies, snapBuffer, out int snapLen);
                if (!CoopSnapshotCodec.TryDecodeSnapshotWithHealth(
                    new ReadOnlySpan<byte>(snapBuffer, 0, snapLen),
                    out uint decodedTick,
                    decodePlayers,
                    decodeZombies))
                {
                    allOk = false;
                }

                PlayerSnapshotEntry entry = decodePlayers[0].ToEntry();
                if (!buffer.PushSnapshot(decodedTick, in entry))
                    allOk = false;
                if (!buffer.Sample(tick * CoopSnapshotCodec.FixedTickStepSecondsDouble, out _))
                    allOk = false;
            }

            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(allOk, Is.True);
            Assert.That(buffer.TotalPushed, Is.EqualTo(310L));
            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                $"Expected 0 allocated bytes, got {afterBytes - beforeBytes}.");
        }

        [Test]
        public void NetworkConditionQueue_Unreliable130ms2PctLoss_DelaysAndDropsDeterministically_ReliablePreservesFifoZeroDrop()
        {
            CoopNetworkSimulationProfile profile = CoopNetworkSimulationProfile.BucketCStandard;
            var unreliable = new CoopNetworkConditionQueue(
                isReliableChannel: false,
                capacity: 64,
                maxFrameBytes: 64,
                initialProfile: profile);
            var reliable = new CoopNetworkConditionQueue(
                isReliableChannel: true,
                capacity: 64,
                maxFrameBytes: 64,
                initialProfile: profile);

            byte[] tx = new byte[8];
            byte[] rx = new byte[64];

            // Submit 200 unreliable and 50 reliable sequenced frames.
            for (int i = 1; i <= 200; i++)
            {
                tx[0] = (byte)(i & 0xFF);
                tx[1] = (byte)((i >> 8) & 0xFF);
                unreliable.TryEnqueue(2UL, new ReadOnlySpan<byte>(tx, 0, 8));
                unreliable.AdvanceTime(0.010);
                while (unreliable.TryDequeueReady(rx, out _, out _)) { }
            }

            unreliable.AdvanceTime(0.500);
            while (unreliable.TryDequeueReady(rx, out _, out _)) { }

            Assert.That(unreliable.TotalPacketsSubmitted, Is.EqualTo(200L));
            Assert.That(unreliable.TotalPacketsDropped, Is.GreaterThanOrEqualTo(1L),
                "2% packet loss over 200 frames must drop at least 1 packet deterministically.");
            Assert.That(unreliable.TotalPacketsDelivered + unreliable.TotalPacketsDropped, Is.EqualTo(200L));

            // Reliable channel must drop 0 packets, respect >= RTT/2 delay, and preserve strict FIFO sequence.
            for (int i = 1; i <= 50; i++)
            {
                tx[0] = (byte)i;
                Assert.That(reliable.TryEnqueue(2UL, new ReadOnlySpan<byte>(tx, 0, 4)), Is.True);
                reliable.AdvanceTime(0.002);
            }

            // At t = 0.040s (< 65ms min one-way delay), first packet cannot arrive prematurely.
            reliable.Reset();
            tx[0] = 77;
            Assert.That(reliable.TryEnqueue(2UL, new ReadOnlySpan<byte>(tx, 0, 4)), Is.True);
            reliable.AdvanceTime(0.040);
            Assert.That(reliable.TryDequeueReady(rx, out _, out _), Is.False,
                "Packet must not arrive before RTT/2 (65 ms).");
            reliable.AdvanceTime(0.050);
            Assert.That(reliable.TryDequeueReady(rx, out int rlen, out ulong rSender), Is.True);
            Assert.That(rlen, Is.EqualTo(4));
            Assert.That(rSender, Is.EqualTo(2UL));
            Assert.That(rx[0], Is.EqualTo(77));

            // Full 50-packet FIFO check
            reliable.Reset();
            for (int i = 1; i <= 50; i++)
            {
                tx[0] = (byte)i;
                Assert.That(reliable.TryEnqueue(3UL, new ReadOnlySpan<byte>(tx, 0, 4)), Is.True);
            }
            reliable.AdvanceTime(0.500);
            int expectedSeq = 1;
            while (reliable.TryDequeueReady(rx, out _, out _))
            {
                Assert.That(rx[0], Is.EqualTo((byte)expectedSeq));
                expectedSeq++;
            }
            Assert.That(expectedSeq, Is.EqualTo(51));
            Assert.That(reliable.TotalPacketsDropped, Is.EqualTo(0L));
        }

        [Test]
        public void NetworkConditionQueue_SteadyStateZeroHeapAllocation()
        {
            CoopNetworkSimulationProfile profile = CoopNetworkSimulationProfile.BucketCHighLatency;
            var queue = new CoopNetworkConditionQueue(
                isReliableChannel: false,
                capacity: 64,
                maxFrameBytes: 128,
                initialProfile: profile);

            byte[] tx = new byte[32];
            byte[] rx = new byte[128];

            for (int i = 0; i < 20; i++)
            {
                tx[0] = (byte)i;
                queue.TryEnqueue(1UL, new ReadOnlySpan<byte>(tx, 0, 32));
                queue.AdvanceTime(0.033);
                while (queue.TryDequeueReady(rx, out _, out _)) { }
            }

            long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 300; i++)
            {
                tx[0] = (byte)(i & 0xFF);
                queue.TryEnqueue(1UL, new ReadOnlySpan<byte>(tx, 0, 32));
                queue.AdvanceTime(0.033);
                while (queue.TryDequeueReady(rx, out _, out _)) { }
            }
            long afterBytes = GC.GetAllocatedBytesForCurrentThread();

            Assert.That(afterBytes - beforeBytes, Is.EqualTo(0L),
                $"Expected 0 allocated bytes in CoopNetworkConditionQueue, got {afterBytes - beforeBytes}.");
        }
    }
}
