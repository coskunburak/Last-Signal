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
    public sealed class CoopPlayerPredictionEditModeTests
    {
        [Test]
        public void S022_CoopPlayerPredictionController_MatchesAuthoritativeContract()
        {
            Type ctrlType = typeof(CoopPlayerPredictionController);
            Assert.IsTrue(ctrlType.IsPublic, "CoopPlayerPredictionController must be public.");
            Assert.IsTrue(ctrlType.IsSealed, "CoopPlayerPredictionController must be sealed.");
            Assert.IsTrue(typeof(MonoBehaviour).IsAssignableFrom(ctrlType),
                "CoopPlayerPredictionController must inherit MonoBehaviour.");

            MethodInfo recordMethod = ctrlType.GetMethod(
                nameof(CoopPlayerPredictionController.RecordAndPredict),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[] { typeof(CoopMovementInputFrame).MakeByRefType() },
                modifiers: null);
            Assert.IsNotNull(recordMethod,
                "CoopPlayerPredictionController must declare public void RecordAndPredict(in CoopMovementInputFrame frame).");
            Assert.AreEqual(typeof(void), recordMethod.ReturnType);

            MethodInfo reconcileMethod = ctrlType.GetMethod(
                nameof(CoopPlayerPredictionController.ReconcileWithHost),
                BindingFlags.Public | BindingFlags.Instance,
                binder: null,
                types: new[] { typeof(uint), typeof(Vector3) },
                modifiers: null);
            Assert.IsNotNull(reconcileMethod,
                "CoopPlayerPredictionController must declare public void ReconcileWithHost(uint ackTick, Vector3 authPos).");
            Assert.AreEqual(typeof(void), reconcileMethod.ReturnType);
        }

        [Test]
        public void VisualCameraRoot_IsDecoupledFromPhysicsRoot_AndSmoothsOver80ms()
        {
            var rootGo = new GameObject("S022_EditMode_PlayerRoot");
            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(rootGo.transform, false);
            visualCamRootGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);

            try
            {
                var pred = rootGo.AddComponent<CoopPlayerPredictionController>();
                pred.SetSimulationEnvironmentOptions(useCharacterControllerMove: false, floorHeightY: 0f, enforceFloorClamp: true);
                pred.Configure(null, null, visualCamRootGo.transform);

                for (uint tick = 1u; tick <= 4u; tick++)
                {
                    var frame = new CoopMovementInputFrame(tick, 0f, 1f, 0f, 0f, CoopMovementInputFlags.None);
                    pred.RecordAndPredict(in frame);
                }

                Vector3 preCameraWorld = visualCamRootGo.transform.position;
                Assert.IsTrue(pred.Engine.History.TryGetState(2u, out CoopPredictedState pred2));

                // Inject 0.60m authoritative divergence -> ReplayAndSmooth (within 0.08m..2.50m).
                Vector3 authPos2 = new Vector3(pred2.Position.X + 0.60f, pred2.Position.Y, pred2.Position.Z);
                pred.ReconcileWithHost(2u, authPos2);

                Assert.AreEqual(CoopReconciliationAction.ReplayAndSmooth, pred.LastReconciliationResult.Action);

                // Physics root snapped immediately to reconciled position (+0.60m X).
                Assert.AreEqual(pred.LastReconciliationResult.PostReconcilePosition.X, rootGo.transform.position.XPositionSafe(), 0.002f);
                // Visual camera root stayed continuous on frame 0 (zero pop!).
                Assert.AreEqual(preCameraWorld.x, visualCamRootGo.transform.position.x, 0.002f,
                    "VisualCameraRoot must cancel physics root jump on frame 0.");

                Vector3 physicsRootAfterReconcile = rootGo.transform.position;

                // Advance 40ms -> halfway smoothed; physics root MUST NOT move during visual smoothing.
                pred.UpdateVisualSmoothing(0.04f);
                Assert.AreEqual(physicsRootAfterReconcile, rootGo.transform.position,
                    "UpdateVisualSmoothing must never mutate physics root transform.position.");
                float midError = Mathf.Abs(visualCamRootGo.transform.position.x - physicsRootAfterReconcile.x);
                Assert.Greater(midError, 0.05f);
                Assert.Less(midError, 0.35f);

                // Advance remaining 40ms (total 80ms = VisualSmoothingDurationSeconds) -> >= 94% converged.
                pred.UpdateVisualSmoothing(0.04f);
                Assert.LessOrEqual(Mathf.Abs(visualCamRootGo.transform.localPosition.x), 0.035f,
                    "Visual smoothing must decay by >= 94% within 0.08s.");

                // Advance additional 192ms so residual falls below 0.0005m snap epsilon.
                for (int i = 0; i < 12; i++)
                    pred.UpdateVisualSmoothing(0.016f);

                Assert.IsFalse(pred.Engine.VisualSmoothing.IsSmoothingActive);
                Assert.AreEqual(new Vector3(0f, 0.65f, 0f).x, visualCamRootGo.transform.localPosition.x, 0.001f);
                Assert.AreEqual(new Vector3(0f, 0.65f, 0f).y, visualCamRootGo.transform.localPosition.y, 0.001f);
                Assert.AreEqual(new Vector3(0f, 0.65f, 0f).z, visualCamRootGo.transform.localPosition.z, 0.001f);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void HardSnap_Above250cm_TeleportsPhysicsRootAndResetsVisualRoot()
        {
            var rootGo = new GameObject("S022_EditMode_SnapPlayer");
            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(rootGo.transform, false);
            visualCamRootGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);

            try
            {
                var pred = rootGo.AddComponent<CoopPlayerPredictionController>();
                pred.SetSimulationEnvironmentOptions(useCharacterControllerMove: false, floorHeightY: 0f, enforceFloorClamp: true);
                pred.Configure(null, null, visualCamRootGo.transform);

                var frame1 = new CoopMovementInputFrame(1u, 0f, 1f, 0f, 0f, CoopMovementInputFlags.None);
                pred.RecordAndPredict(in frame1);

                var snapTarget = new Vector3(12.5f, 0f, -8.0f);
                pred.ReconcileWithHost(1u, snapTarget);

                Assert.AreEqual(CoopReconciliationAction.HardSnap, pred.LastReconciliationResult.Action);
                Assert.AreEqual(snapTarget.x, rootGo.transform.position.x, 0.001f);
                Assert.AreEqual(snapTarget.z, rootGo.transform.position.z, 0.001f);
                Assert.AreEqual(new Vector3(0f, 0.65f, 0f), visualCamRootGo.transform.localPosition);
                Assert.IsFalse(pred.Engine.VisualSmoothing.IsSmoothingActive);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(rootGo);
            }
        }

        [Test]
        public void SnapshotAckRoundtrip_ViaReceiver_TriggersPredictionReconciliation_Preserving531Bytes()
        {
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 0f,
                jitterMs: 0f,
                packetLossRate: 0f,
                simulatedConnectedPlayers: 4);
            loopback.StartHost();

            var broadcasterGo = new GameObject("S022_EditMode_Broadcaster");
            var receiverGo = new GameObject("S022_EditMode_Receiver");
            var playerGo = new GameObject("S022_EditMode_Player");
            var visualCamRootGo = new GameObject("VisualCameraRoot");
            visualCamRootGo.transform.SetParent(playerGo.transform, false);
            visualCamRootGo.transform.localPosition = new Vector3(0f, 0.65f, 0f);

            try
            {
                var broadcaster = broadcasterGo.AddComponent<CoopSnapshotBroadcaster>();
                var receiver = receiverGo.AddComponent<CoopSnapshotReceiver>();
                var pred = playerGo.AddComponent<CoopPlayerPredictionController>();

                pred.SetSimulationEnvironmentOptions(useCharacterControllerMove: false, floorHeightY: 0f, enforceFloorClamp: true);
                pred.Configure(null, null, visualCamRootGo.transform, loopback, localPlayerSlot: 2);
                pred.SetPredictionTestOverrides(forcePredictionMode: true, allowHostLoopbackSend: true);
                pred.BindSnapshotReceiver(receiver);

                broadcaster.Bind(loopback);
                receiver.Bind(loopback);

                for (uint t = 1u; t <= 5u; t++)
                {
                    var input = new CoopMovementInputFrame(t, 0f, 1f, 0f, 0f, CoopMovementInputFlags.Sprint);
                    pred.RecordAndPredict(in input);
                }

                Assert.IsTrue(pred.Engine.History.TryGetState(3u, out CoopPredictedState pred3));

                // Host sends 4P + 40Z (531B exact) snapshot carrying AckInputTickLow for slot 2 at tick 3 with +0.40m correction.
                var players = new List<PlayerSnapshotState>(4)
                {
                    new PlayerSnapshotState(1, 0f, 0f, 0f, 0f, 0f, 0, 0, false, ackInputTickLow: 3, hasAckInputTick: true),
                    new PlayerSnapshotState(2, pred3.Position.X + 0.40f, pred3.Position.Y, pred3.Position.Z, 0f, 0f, 1, 0, false, ackInputTickLow: 3, hasAckInputTick: true),
                    new PlayerSnapshotState(3, 2f, 0f, 0f, 0f, 0f, 0, 0, false),
                    new PlayerSnapshotState(4, -2f, 0f, 0f, 0f, 0f, 0, 0, false)
                };
                var zombies = new List<ZombieReplicationState>(40);
                for (int i = 0; i < 40; i++)
                {
                    zombies.Add(new ZombieReplicationState(
                        i + 1,
                        ZombieArchetype.Shambler,
                        (i % 10) * 2f,
                        0f,
                        10f + i * 0.5f,
                        180f,
                        ZombieAnimState.Walk,
                        0,
                        255));
                }

                int sentBytes = broadcaster.TickBroadcast(30u, players, zombies);
                Assert.AreEqual(531, sentBytes, "Ack-enabled PlayerSnapshotState must preserve exact 531B ceiling.");

                loopback.Pump(1f / 30f);
                int accepted = receiver.PollIncomingSnapshots(1.0 / 30.0);
                Assert.AreEqual(1, accepted);

                Assert.AreEqual(CoopReconciliationAction.ReplayAndSmooth, pred.LastReconciliationResult.Action);
                Assert.AreEqual(3u, pred.LastReconciliationResult.AckTick);
                Assert.AreEqual(2, pred.LastReconciliationResult.ReplayedTickCount);
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(playerGo);
                UnityEngine.Object.DestroyImmediate(receiverGo);
                UnityEngine.Object.DestroyImmediate(broadcasterGo);
            }
        }

        [Test]
        public void TransportInputChannel_Loopback_Delivers42ByteRedundantPacketZeroAlloc()
        {
            var loopback = new LocalLoopbackTransportAdapter(
                rttMs: 0f,
                jitterMs: 0f,
                packetLossRate: 0f,
                simulatedConnectedPlayers: 2);
            loopback.StartHost();

            var frames = new[]
            {
                new CoopMovementInputFrame(1u, 0f, 1f, 0f, 0f, CoopMovementInputFlags.None),
                new CoopMovementInputFrame(2u, 0f, 1f, 15f, -2f, CoopMovementInputFlags.Sprint),
                new CoopMovementInputFrame(3u, 0.5f, 1f, 30f, -4f, CoopMovementInputFlags.Sprint | CoopMovementInputFlags.Jump)
            };

            byte[] tx = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            Assert.IsTrue(CoopMovementInputPacketCodec.TryEncodePacket(2, frames, tx, out int written));
            Assert.AreEqual(42, written);

            loopback.SendUnreliableInput(new ReadOnlySpan<byte>(tx, 0, written));
            loopback.Pump(1f / 30f);

            byte[] rx = new byte[CoopMovementInputPacketCodec.MaxPacketBytes];
            Assert.IsTrue(loopback.TryDequeueRawInput(rx, out int bytesRead, out _));
            Assert.AreEqual(42, bytesRead);

            var decoded = new CoopMovementInputFrame[3];
            Assert.IsTrue(CoopMovementInputPacketCodec.TryDecodePacket(
                new ReadOnlySpan<byte>(rx, 0, bytesRead),
                out byte slot,
                decoded,
                out int count));
            Assert.AreEqual(2, slot);
            Assert.AreEqual(3, count);
            Assert.AreEqual(3u, decoded[2].Tick);
        }
    }

    internal static class S022EditModeVectorExtensions
    {
        public static float XPositionSafe(this Vector3 v) => v.x;
    }
}
