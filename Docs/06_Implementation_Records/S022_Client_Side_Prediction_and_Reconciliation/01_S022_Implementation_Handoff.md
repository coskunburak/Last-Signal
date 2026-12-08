# Implementation Handoff — `S022` (`Client-Side Prediction (CSP), Input Buffering & Smooth Reconciliation`)

- **Sprint / Phase / Gate:** `S022` · `P02` · `G2`
- **Date:** `2026-12-07`
- **Traceability:** `REQ-INP-001`, `REQ-NET-001` · `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`
- **Status:** `VERIFICATION_PENDING` *(All 6 Work Packages and multi-bucket tests implemented; awaiting owner execution of Bucket A/B/C suites per workflow)*
- **BalanceCatalog Checksum (SHA-256):** `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb` *(untouched)*

---

## 1. Delivered Files Inventory

### Pure C# Domain (`LastSignal.CoopZombies.Domain`, `noEngineReferences: true`, C# 9.0)
- `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopPredictionDomain.cs` *(new)*
  - `CoopPredictionConstants`, `CoopMovementInputFlags`, `CoopMovementInputFrame`, `CoopPredictedState`, `CoopMovementTuning`
  - `CoopPredictionRingBuffer` (`64`-slot pre-allocated O(1) `tick & 63` ring buffer + `TryResolveAckTickFromLowByte` + `CollectRecentInputs` + `CollectUnacknowledgedInputs` + `PruneBefore`)
  - `CoopMovementInputPacketCodec` (zero-alloc `Span<byte>` redundant 3-frame binary packet codec, max `42 B` = `~1.23 KB/s @ 30 Hz`, `QuantizeFrame`)
  - `CoopPlayerKinematicSimulator` & `CoopSpeedClampResult` (bit-exact kinematic + stamina step, `ValidateAndClampMove` anti-speedhack & `±160m` arena clamp)
  - `CoopHostMovementAuthority` (4-slot Host authority, authentic slot check / anti-spoof, server `dt` & modifier enforcement, stale/duplicate tick rejection)
  - `CoopVisualSmoothingOffset` (`0.08s` exponential visual offset decay solver clamped to `<= 2.50m`)
  - `CoopClientPredictionEngine`, `CoopReconciliationAction`, `CoopReconciliationResult` (`< 0.08m` Ignore, `0.08m–2.50m` Replay+Smooth, `> 2.50m` Hard Snap)
- `Assets/LastSignal/Scripts/CoopZombies/Domain/NetcodeProtocol.cs` *(updated)*
  - Extended `PlayerSnapshotState` with optional trailing `AckInputTickLow` + `HasAckInputTick` mapped onto existing bit 6 (`0x40`) + byte 10 inside `PlayerStrideBytes == 11`, preserving `CoopSnapshotCodec.MaxSnapshotWithHealthBytes == 531`.
- `Assets/LastSignal/Scripts/CoopZombies/Domain/ICoopNetworkTransport.cs` *(updated)*
  - Added `SendUnreliableInput(ReadOnlySpan<byte> payload)` and `TryDequeueRawInput(Span<byte> destination, out int bytesRead, out ulong senderClientId)`.

### Runtime & Editor (`LastSignal.CoopZombies.Runtime` / `LastSignal.CoopZombies.Editor`)
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerPredictionController.cs` *(new)*
  - Implements `RecordAndPredict(in CoopMovementInputFrame)` & `ReconcileWithHost(uint ackTick, Vector3 authPos)` (plus collision-aware `CharacterController` replay, `SendRedundantInputsIfReady`, `SnapshotAccepted` binding, and decoupled `VisualCameraRoot` `0.08s` `LateUpdate` smoothing).
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` *(updated)*
  - Added `_visualCameraRoot`, `_predictionController`, New Input System jump latch (`_latchedJumpInput`), `CaptureMovementInputFrame`, `BuildMovementTuning`, and remote client prediction handoff in `HandleLookAndMovement` with zero `UnityEngine.Input.` usage.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSnapshotBroadcaster.cs` *(updated)*
  - Added `_playerAckInputTickProvider` so Host 30 Hz 531B snapshots carry each player slot's `AckInputTickLow` + `HasAckInputTick`.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs` *(updated)*
  - Added `CoopHostMovementAuthority`, `DrainInboundMovementInputs()` on Host 30 Hz ticks (updating NGO remote `NetworkClient.PlayerObject` transform), remote-client 30 Hz `RecordAndPredict` + `SendRedundantInputsIfReady()`, and `_snapshotBroadcaster` ack provider binding.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/NgoTransportAdapter.cs` *(updated, `#if LS_HAS_NGO`)*
  - Added `"LS.Coop.Input.v2"` (`NetworkDelivery.Unreliable`) channel, `64`-slot pre-allocated `_inputRxQueue`, telemetry counters, and non-host spoof guard.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/ConditionalTransportAdapters.cs` *(updated)*
  - Added dedicated `SimulatedNetworkChannel _inputChannel` on `LocalLoopbackTransportAdapter` + `FishNetTransportAdapter` stubs.
- `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopProfilerMarkers.cs` *(updated)*
  - Added `PredictionStep`, `PredictionReconcile`, `HostInputProcess`.
- `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs` *(updated)*
  - Added `VisualCameraRoot` under `CoopPlayer` (parenting `Main Camera`) and attached/serialized `CoopPlayerPredictionController`.

### Automated Tests (`Bucket A` + `Bucket B` + `Bucket C`)
- `Assets/LastSignal/Scripts/Tests/CoopZombies/CoopPlayerPredictionTests.cs` *(6 Pure C# tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombies/S022_Client_Side_Prediction_and_Reconciliation_VerificationTests.cs` *(4 Pure C# compliance tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombies/CoopTransportParityTests.cs` & `S021_CoopSnapshotCodec_30Hz_Integration_VerificationTests.cs` *(updated mocks for `ICoopNetworkTransport`)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesEditor/CoopPlayerPredictionEditModeTests.cs` *(5 Unity EditMode tests)*
- `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopPlayerPredictionPlayModeTests.cs` *(3 Unity PlayMode tests including live NGO 2.12.0 UDP + 150ms RTT / 2% packet loss CharacterController kiting + Solo parity)*

---

## 2. Owner Verification Commands

### Bucket A — Offline Static Audits & .NET 9 Domain Suite
```bash
python3 Tools/cz-s001-verify.py static-audit
python3 Tools/cz-s002-verify.py static-audit
dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false
```

### Bucket B — Unity `6000.5.0f1` EditMode & PlayMode (Run with Unity Editor Closed)
```bash
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena -logFile Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_ArenaRegen.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testResults Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_EditMode.xml -logFile Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_EditMode.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopPlayerPredictionPlayModeTests" -testResults Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_PlayMode_S022Only.xml -logFile Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_PlayMode_S022Only.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testResults Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_PlayMode_Full.xml -logFile Docs/06_Implementation_Records/S022_Client_Side_Prediction_and_Reconciliation/Evidence/S022_PlayMode_Full.log
```

### Bucket C — Unity 6 MPPM 4-Player Interactive Verification
1. Open Unity `6000.5.0f1` Editor (`Window > Multiplayer > Multiplayer Play Mode`) with `Main Editor (Host)` + `3 Virtual Players` and Network Simulator (`150 ms` RTT, `2%` packet loss).
2. Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`, enter Play Mode, kite on a client while sprinting/jumping, and verify crisp local control, smooth visual camera reconciliation (`0` sudden pops), and combined bandwidth `<= 80 KB/s` with `0` Console errors.
