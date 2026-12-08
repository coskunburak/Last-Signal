using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using UnityEngine;

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopLagCompValidatorEditModeTests
    {
        private readonly List<GameObject> _createdObjects = new List<GameObject>();

        [TearDown]
        public void TearDown()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    UnityEngine.Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        private CoopZombieAgent SpawnTestZombie(int entityId, ZombieArchetype archetype, Vector3 pos, float maxHp)
        {
            var go = new GameObject($"S023_EditZombie_{entityId}");
            go.transform.position = pos;
            _createdObjects.Add(go);

            var agent = go.AddComponent<CoopZombieAgent>();
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            agent.Initialize(
                entityId,
                archetype,
                maxHp,
                catalog.Zombies[archetype],
                match: null,
                barricade: null,
                targetPlayer: null,
                catalog: null);
            return agent;
        }

        [Test]
        public void S023_CoopHostLagCompValidator_MatchesAuthoritativeContract()
        {
            Type validatorType = typeof(CoopHostLagCompValidator);
            Assert.IsTrue(validatorType.IsPublic);
            Assert.IsTrue(validatorType.IsSealed);

            MethodInfo validateMethod = validatorType.GetMethod(
                nameof(CoopHostLagCompValidator.ValidateShot),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[]
                {
                    typeof(FireCommandPacket).MakeByRefType(),
                    typeof(float),
                    typeof(BallisticHitResult).MakeByRefType()
                },
                modifiers: null);

            Assert.IsNotNull(
                validateMethod,
                "CoopHostLagCompValidator must declare public bool ValidateShot(in FireCommandPacket cmd, float clientRttMs, out BallisticHitResult hit).");
            Assert.AreEqual(typeof(bool), validateMethod.ReturnType);
        }

        [Test]
        public void ValidateShot_150msRttMovingRunnerHeadshot_And350msClampCap()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var buffer = new LagCompensationBuffer(16);
            uint currentTick = 110u;
            var agents = new List<CoopZombieAgent>();

            CoopZombieAgent runner = SpawnTestZombie(101, ZombieArchetype.Runner, Vector3.zero, 200f);
            agents.Add(runner);

            var validator = new CoopHostLagCompValidator(
                buffer,
                catalog,
                matchController: null,
                agentLookup: id => id == 101 ? runner : null,
                serverTickProvider: () => currentTick);

            // Move runner +0.40 m per tick along +X across ticks 100..110.
            // At tick 110, runner is at X = 4.00m.
            // At 150ms RTT (4.5 ticks back = tick 105.5), runner head is at X = 2.20m, Y = 1.62m.
            // At 200ms clamp cap (6 ticks back = tick 104), runner head is at X = 1.60m.
            // At 350ms raw (10.5 ticks back = tick 99.5 -> X = 0.00m), must be clamped to 200ms (X = 1.60m).
            for (uint t = 100u; t <= 110u; t++)
            {
                currentTick = t;
                runner.transform.position = new Vector3((t - 100u) * 0.40f, 0f, 10f);
                int recorded = validator.RecordHostTick(t, agents);
                Assert.AreEqual(1, recorded);
            }

            // 1) 350ms shot aimed at 350ms-old X = 0.00m must clamp to 200ms (X = 1.60m) and miss.
            var cmd350Miss = new FireCommandPacket(
                shotId: 1,
                playerSlot: 2,
                clientTick: 0,
                origin: new Vec3(0f, 1.62f, 0f),
                direction: new Vec3(0f, 0f, 1f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine")),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                flags: 0,
                maxRangeMeters: 95f);

            Assert.IsFalse(validator.ValidateShot(in cmd350Miss, 350f, out BallisticHitResult miss350));
            Assert.IsFalse(miss350.Hit);
            Assert.IsTrue(validator.LastWasClamped);
            Assert.AreEqual(0.200f, validator.LastRewindSeconds, 0.0001f);

            // 2) 150ms RTT shot aimed at interpolated X = 2.20m must confirm headshot!
            var cmd150Head = new FireCommandPacket(
                shotId: 2,
                playerSlot: 2,
                clientTick: 0,
                origin: new Vec3(2.20f, 1.62f, 0f),
                direction: new Vec3(0f, 0f, 1f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine")),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                flags: 0,
                maxRangeMeters: 95f);

            Assert.IsTrue(validator.ValidateShot(in cmd150Head, 150f, out BallisticHitResult hit150, out HitConfirmPacket confirm, out _, out _));
            Assert.IsTrue(hit150.Hit);
            Assert.IsTrue(hit150.IsHeadshot);
            Assert.AreEqual(HitZoneKind.Head, hit150.HitZone);
            Assert.IsTrue(confirm.Confirmed);
            Assert.AreEqual(2, confirm.ShotId);
            Assert.AreEqual(HitFeedbackTier.CriticalHead, confirm.HitTier);
            Assert.Greater(confirm.SignalPointsDelta, 0);
            Assert.IsFalse(validator.LastWasClamped);
        }

        [Test]
        public void ValidateShot_LegSeverConvertsToCrawler_AndLoopbackBridgeDeliversHitConfirmAndDedup()
        {
            var catalog = BalanceCatalog.CreateDefaultV2();
            var buffer = new LagCompensationBuffer(16);
            uint currentTick = 50u;
            var agents = new List<CoopZombieAgent>();

            // LegSeverThresholdRatio = 0.45 -> 0.45 * 120 = 54 <= 66 (MK14 leg damage) < 120 HP -> sever + live crawler!
            CoopZombieAgent shambler = SpawnTestZombie(202, ZombieArchetype.Shambler, new Vector3(0f, 0f, 8f), 120f);
            agents.Add(shambler);

            var validator = new CoopHostLagCompValidator(
                buffer,
                catalog,
                matchController: null,
                agentLookup: id => id == 202 && shambler != null ? shambler : null,
                serverTickProvider: () => currentTick);

            validator.RecordHostTick(currentTick, agents);

            var transport = new LocalLoopbackTransportAdapter(rttMs: 120f, jitterMs: 0f, packetLossRate: 0f, simulatedConnectedPlayers: 2);
            transport.StartHost();
            transport.SetPeerRttOverrideMs(120f);

            var bridgeGo = new GameObject("S023_EditBridge");
            _createdObjects.Add(bridgeGo);
            var bridge = bridgeGo.AddComponent<CoopWeaponNetworkBridge>();
            bridge.Bind(transport, validator);

            HitConfirmPacket receivedConfirm = default;
            LimbSeverPacket receivedSever = default;
            bridge.HitConfirmReceived += pkt => receivedConfirm = pkt;
            bridge.LimbSeverReceived += pkt => receivedSever = pkt;

            // Fire MK14 Scout (88 body dmg * 0.75 leg mult = 66 dmg >= 45% of 120 HP = 54) at LeftLeg (-0.17, 0.29, 8).
            bool submitted = bridge.SubmitFireCommand(
                shotId: 10u,
                playerSlot: 2,
                clientTick: 0,
                eyeOrigin: new Vector3(-0.17f, 0.29f, 0f),
                eyeDirection: Vector3.forward,
                weaponId: new WeaponId("wpn_mk14_scout"),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                isAiming: true,
                hasDeadEye: false,
                hasHollowPoint: false,
                maxRangeMeters: 125f);
            Assert.IsTrue(submitted);

            var rxScratch = new byte[CoopTransportFrameCodec.MaxReliableCommandBytes];
            // Drain Fire -> Host processes & emits HitConfirm + LimbSever
            while (transport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                Assert.IsTrue(CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body));
                bridge.HandleInboundReliableCommand(senderId, in hdr, body);
            }

            Assert.IsTrue(shambler.IsCrawler, "Leg sever must convert zombie to crawler on Host.");
            Assert.AreNotEqual(DismemberFlags.None, shambler.DismemberMask);
            Assert.IsTrue(receivedConfirm.Confirmed);
            Assert.AreEqual(10, receivedConfirm.ShotId);
            Assert.AreEqual(HitFeedbackTier.KillOrDismember, receivedConfirm.HitTier);
            Assert.Greater(receivedConfirm.SignalPointsDelta, 0);
            Assert.AreEqual(202, receivedSever.EntityId);
            Assert.IsTrue(receivedSever.ConvertedToCrawler);

            // Replay exact same (PlayerSlot=2, Sequence=10) FireCommand -> Host must reject duplicate!
            var dupPacket = new FireCommandPacket(
                shotId: 10,
                playerSlot: 2,
                clientTick: 0,
                origin: new Vec3(-0.17f, 0.34f, 0f),
                direction: new Vec3(0f, 0f, 1f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_mk14_scout")),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                flags: 0,
                maxRangeMeters: 125f);
            bridge.SubmitFireCommand(in dupPacket, commandSequence: 10L);
            while (transport.TryDequeueReliableCommand(rxScratch, out int bytesRead, out ulong senderId))
            {
                var span = new ReadOnlySpan<byte>(rxScratch, 0, bytesRead);
                if (CoopTransportFrameCodec.TryDecodeCommandEnvelope(span, out CoopTransportCommandHeader hdr, out ReadOnlySpan<byte> body))
                    bridge.HandleInboundReliableCommand(senderId, in hdr, body);
            }
            Assert.AreEqual(1L, bridge.DuplicateFireCommandsRejected);

            // Subsequent tick records crawler hitbox height (Head y ~ 0.42m, extended forward +Z at z=8.35).
            currentTick = 51u;
            validator.RecordHostTick(currentTick, agents);
            var crawlerHeadCmd = new FireCommandPacket(
                shotId: 11,
                playerSlot: 2,
                clientTick: 51,
                origin: new Vec3(0f, 0.42f, 16f),
                direction: new Vec3(0f, 0f, -1f),
                weaponIndex: CoopWeaponIndexMap.ToByte(new WeaponId("wpn_ar556_carbine")),
                overclockTier: OverclockTier.Tier0,
                ammoMod: AmmoModType.None,
                flags: 0,
                maxRangeMeters: 95f);

            Assert.IsTrue(validator.ValidateShot(in crawlerHeadCmd, 0f, out BallisticHitResult crawlerHit));
            Assert.IsTrue(crawlerHit.IsHeadshot);
        }
    }
}
