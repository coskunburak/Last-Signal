using System;
using System.Collections.Generic;
using System.Reflection;
using LastSignal.CoopZombies.Domain;
using LastSignal.CoopZombies.Editor;
using LastSignal.CoopZombies.Runtime;
using NUnit.Framework;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
#if LS_HAS_NGO
using Unity.Netcode;
#endif

namespace LastSignal.CoopZombies.EditorTests
{
    [TestFixture]
    public sealed class CoopEconomyNetworkAdapterEditModeTests
    {
        [Test]
        public void S026_CoopEconomyNetworkAdapter_MatchesAuthoritativeNgoRpcAndNetVarContract()
        {
#if LS_HAS_NGO
            Type adapterType = typeof(CoopEconomyNetworkAdapter);
            Assert.IsTrue(typeof(NetworkBehaviour).IsAssignableFrom(adapterType),
                "CoopEconomyNetworkAdapter must inherit NetworkBehaviour.");

            MethodInfo submitRpc = adapterType.GetMethod(
                nameof(CoopEconomyNetworkAdapter.SubmitTransactionRpc),
                BindingFlags.Public | BindingFlags.Instance);
            Assert.IsNotNull(submitRpc, "SubmitTransactionRpc must exist on CoopEconomyNetworkAdapter.");

            ParameterInfo[] parameters = submitRpc.GetParameters();
            Assert.AreEqual(4, parameters.Length,
                "SubmitTransactionRpc must accept (CommandId cmdId, byte actionType, int targetId, RpcParams rpcParams).");
            Assert.AreEqual(typeof(CommandId), parameters[0].ParameterType);
            Assert.AreEqual(typeof(byte), parameters[1].ParameterType);
            Assert.AreEqual(typeof(int), parameters[2].ParameterType);
            Assert.AreEqual(typeof(RpcParams), parameters[3].ParameterType);

            var rpcAttr = submitRpc.GetCustomAttribute<RpcAttribute>();
            Assert.IsNotNull(rpcAttr, "SubmitTransactionRpc must carry NGO 2.x [Rpc] attribute.");
            Assert.AreEqual(RpcDelivery.Reliable, rpcAttr.Delivery,
                "Economy transaction RPCs must use RpcDelivery.Reliable.");
            Assert.AreEqual(RpcInvokePermission.Everyone, rpcAttr.InvokePermission,
                "Clients must be allowed to invoke SubmitTransactionRpc on the server.");

            FieldInfo netVarField = adapterType.GetField(
                "_replicatedLedgerState",
                BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.IsNotNull(netVarField, "CoopEconomyNetworkAdapter must declare _replicatedLedgerState NetworkVariable.");
            Assert.AreEqual(typeof(NetworkVariable<CoopEconomyLedgerNetState>), netVarField.FieldType);
#else
            Assert.Fail("LS_HAS_NGO must be defined for S026 EditMode contract verification.");
#endif
        }

        [Test]
        public void S026_CommandIdAndLedgerNetState_SerializeRoundTripViaNgoFastBuffers()
        {
#if LS_HAS_NGO
            var originalCmd = new CommandId(3, 123456789L);
            byte originalAction = (byte)CoopEconomyActionType.UnlockZoneDoor;
            int originalTarget = CoopEconomyTargetId.FromKey("north_yard");

            byte[] buffer;
            var writer = new FastBufferWriter(64, Allocator.Temp);
            try
            {
                writer.WriteValueSafe(in originalCmd);
                writer.WriteValueSafe(originalAction);
                writer.WriteValueSafe(originalTarget);
                buffer = writer.ToArray();
            }
            finally
            {
                writer.Dispose();
            }

            var reader = new FastBufferReader(buffer, Allocator.Temp);
            try
            {
                reader.ReadValueSafe(out CommandId decodedCmd);
                reader.ReadValueSafe(out byte decodedAction);
                reader.ReadValueSafe(out int decodedTarget);

                Assert.AreEqual(originalCmd, decodedCmd);
                Assert.AreEqual(originalAction, decodedAction);
                Assert.AreEqual(originalTarget, decodedTarget);
            }
            finally
            {
                reader.Dispose();
            }

            // Replicate all 4 slots via CoopEconomyLedgerNetState
            BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
            var hostEscrow = new CoopEconomyEscrow(catalog);
            for (int slot = 1; slot <= 4; slot++)
            {
                var pid = new MatchPlayerId(slot);
                hostEscrow.RegisterPlayer(pid, startingSp: 3000 * slot, isSoloMatch: false);
                hostEscrow.GrantSalvage(new CommandId(0, slot), pid, 75 * slot);
            }
            Assert.IsTrue(hostEscrow.ActivatePowerGrid(new CommandId(1, 1L), new MatchPlayerId(1)).Succeeded);
            Assert.IsTrue(hostEscrow.PurchasePerk(new CommandId(2, 1L), new MatchPlayerId(2), PerkType.VanguardRig).Succeeded);

            CoopEconomyLedgerNetState netState = CoopEconomyLedgerNetState.FromEscrow(hostEscrow);
            byte[] ledgerBytes;
            using (var ledgerWriter = new FastBufferWriter(256, Allocator.Temp))
            {
                ledgerWriter.WriteNetworkSerializable(in netState);
                ledgerBytes = ledgerWriter.ToArray();
            }

            CoopEconomyLedgerNetState decodedNetState;
            using (var ledgerReader = new FastBufferReader(ledgerBytes, Allocator.Temp))
            {
                ledgerReader.ReadNetworkSerializable(out decodedNetState);
            }

            var clientEscrow = new CoopEconomyEscrow(catalog);
            decodedNetState.ApplyToEscrow(clientEscrow);

            Assert.IsTrue(clientEscrow.PowerGridOnline);
            Assert.IsTrue(clientEscrow.GetPlayer(new MatchPlayerId(2)).HasPerk(PerkType.VanguardRig));
            Assert.AreEqual(hostEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints, clientEscrow.GetPlayer(new MatchPlayerId(2)).SignalPoints);
            Assert.AreEqual(300, clientEscrow.GetPlayer(new MatchPlayerId(4)).Salvage);
#else
            Assert.Fail("LS_HAS_NGO must be defined.");
#endif
        }

        [Test]
        public void S026_EconomyAdapter_RejectsDuplicatesAndSpoofedSlots_AndEnforcesZeroNegativeBalances()
        {
            var go = new GameObject("S026_EditModeAdapter");
            try
            {
                var adapter = go.AddComponent<CoopEconomyNetworkAdapter>();
                BalanceCatalog catalog = BalanceCatalog.CreateDefaultV2();
                var escrow = new CoopEconomyEscrow(catalog);
                var p1 = new MatchPlayerId(1);
                var p2 = new MatchPlayerId(2);
                escrow.RegisterPlayer(p1, startingSp: 1000, isSoloMatch: false);
                escrow.RegisterPlayer(p2, startingSp: 1000, isSoloMatch: false);

                var loopback = new LocalLoopbackTransportAdapter(0f, 0f, 0f, 2);
                loopback.StartHost();
                loopback.SimulatePeerConnected(42UL, 2);

                adapter.ConfigureDirectHostAuthority(escrow, isHost: true, transport: loopback);

                var receipts = new List<CoopEconomyTransactionReceipt>();
                adapter.TransactionReceiptReceived += r => receipts.Add(r);

                // Legitimate P1 spend + duplicate replay
                var cmdP1 = new CommandId(1, 10L);
                Assert.IsTrue(adapter.SubmitTransactionWithCommandId(cmdP1, CoopEconomyActionType.SpendSignalPoints, 600));
                Assert.IsTrue(adapter.SubmitTransactionWithCommandId(cmdP1, CoopEconomyActionType.SpendSignalPoints, 600));

                Assert.AreEqual(400, escrow.GetPlayer(p1).SignalPoints);
                Assert.AreEqual(1L, adapter.DuplicateCommandsRejected);
                Assert.AreEqual(TransactionStatus.DuplicateCommand, receipts[receipts.Count - 1].Status);

                // Attempted slot spoof: P1 (host clientId 0) submitting a CommandId claiming PlayerSlot 2
                var spoofedCmd = new CommandId(2, 1L);
                Assert.IsTrue(adapter.SubmitTransactionWithCommandId(spoofedCmd, CoopEconomyActionType.SpendSignalPoints, 500));
                Assert.AreEqual(1000, escrow.GetPlayer(p2).SignalPoints,
                    "Spoofed slot command must never deduct another player's SP.");
                Assert.AreEqual(1L, adapter.SpoofedTransactionsRejected);
                Assert.AreEqual(TransactionStatus.UnauthorizedSlot, receipts[receipts.Count - 1].Status);

                // Attempted overdraft beyond 400 SP remaining
                Assert.IsTrue(adapter.SubmitTransactionWithCommandId(new CommandId(1, 11L), CoopEconomyActionType.SpendSignalPoints, 9999));
                Assert.AreEqual(400, escrow.GetPlayer(p1).SignalPoints);
                Assert.AreEqual(TransactionStatus.InsufficientFunds, receipts[receipts.Count - 1].Status);
                Assert.IsTrue(escrow.ValidateZeroNegativeBalances());
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(go);
            }
        }

        [Test]
        public void S026_AuthoringMenu_ConfiguresPlayerPrefabComponentContract()
        {
            MethodInfo buildMethod = typeof(CoopS019NetcodeBootstrapAuthoringMenu).GetMethod(
                nameof(CoopS019NetcodeBootstrapAuthoringMenu.BuildNetworkBootstrapAndPrefabs),
                BindingFlags.Public | BindingFlags.Static);
            Assert.IsNotNull(buildMethod, "S019 authoring builder must exist to stamp PF_Net_CoopPlayer.");

            GameObject playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CoopS019NetcodeBootstrapAuthoringMenu.NetPlayerPrefabPath);
            Assert.IsNotNull(playerPrefab, "PF_Net_CoopPlayer.prefab must exist.");
            Assert.IsNotNull(playerPrefab.GetComponent<CoopNgoRpcDispatcher>(),
                "PF_Net_CoopPlayer.prefab must carry CoopNgoRpcDispatcher.");
        }
    }
}
