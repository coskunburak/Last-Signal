# Implementation Handoff Report — `S021` (`CoopSnapshotCodec` 531B Binary Framing & 30 Hz Simulation Tick Loop)

**Date:** `2026-12-07`  
**Phase / Gate:** `Phase P02 -> Gate G2`  
**Status:** `READY_FOR_VERIFICATION` *(Implementation, static audits, and compile-only Domain build complete; Bucket A/B/C test execution delegated to owner per instructions — awaiting owner test logs before marking `S021` `COMPLETED`)*

---

## 1. Completed Work Packages (`WP-01` – `WP-06` + `S019/S020` Live Rebind Completion)

1. **`WP-01` — Fixed 30 Hz Simulation Tick Clock (`CoopSimulationTickClock` & `CoopZombieMatchController`):**
   - Added `CoopSimulationTickClock` in `NetcodeProtocol.cs` (`30 Hz` / `1.0 / 30` s `double`-precision accumulator, `DefaultMaxDeltaSeconds = 0.25`, `DefaultMaxTicksPerFrame = 4` spiral-of-death clamping, `NaN`/`Infinity`/negative delta guard, `InterpolationAlpha01`, monotonic `uint CurrentTick`).
   - Replaced manual `_tickAccumulator` / `_serverTick` fields in `CoopZombieMatchController.cs` with `CoopSimulationTickClock`, added `StepFixedNetworkSimulation(float dt)` and `CoopProfilerMarkers.HostTick` instrumentation, and wired automatic live rebinding to `CoopNetworkBootstrap.Instance.SessionStateChanged` (completing the `S019 -> S020 -> S021` Solo-to-Host/Client transition seam cleanly).

2. **`WP-02` — Pre-Allocated 531B Byte Buffer & Zero-Alloc `CoopSnapshotBroadcaster`:**
   - Extended `CoopSnapshotCodec` in `NetcodeProtocol.cs` with `HeaderBytes = 7`, `PlayerStrideBytes = 11`, `ZombieStrideBytes = 12`, `ProtocolVersionV1 = 1`, `ProtocolVersionV2 = 2`, `FixedTickRateHz = 30`, `Span<byte>` / `ReadOnlySpan<byte>` zero-alloc `EncodeSnapshotWithHealth` & `TryDecodeSnapshotWithHealth`, and `TryPeekHeader`.
   - Fixed `TryDecodeSnapshotWithHealth` so malformed headers/versions/counts/lengths return `false` **before** clearing `playersOut` / `zombiesOut`.
   - Created `CoopSnapshotBroadcaster.cs` (`public sealed class CoopSnapshotBroadcaster : MonoBehaviour`, `private readonly byte[] _txBuffer = new byte[531]`, `public void TickBroadcast(uint serverTick)`), gathering up to 4 players (including `CoopPlayerController.LookPitchDeg` and 2-bit stance) and up to 40 active zombies with zero steady-state allocations.
   - Updated `CoopZombiesArenaAuthoringMenu.cs` so newly authored arenas include `CoopSnapshotBroadcaster` and `CoopSnapshotReceiver` on `CoopZombieMatchController`.

3. **`WP-03` — `CustomMessagingManager` (`NetworkDelivery.UnreliableSequenced`) Integration:**
   - Added snapshot send/receive/spoofed-origin counters (`TotalSnapshotPacketsSent`, `TotalSnapshotBytesSent`, `TotalSnapshotPacketsReceived`, `TotalSnapshotBytesReceived`, `RejectedSpoofedSnapshotPackets`) to `NgoTransportAdapter.cs` over channel `"LS.Coop.Snapshot.v2"` (`NetworkDelivery.UnreliableSequenced`), rejecting client-spoofed snapshot packets (`senderClientId != NetworkManager.ServerClientId`).

4. **`WP-04` — Client-Side Out-of-Order Tick Rejection (`tick <= lastTick`):**
   - Added `CoopSnapshotSequenceFilter` & `CoopSnapshotDecodeStatus` (`Accepted`, `RejectedDuplicate`, `RejectedStale`, `Malformed`) in `NetcodeProtocol.cs`, peeking the 7B header and rejecting `tick <= LastAcceptedTick` or malformed headers **before** decoding or mutating entity lists.
   - Created `CoopSnapshotReceiver.cs` (`531`-byte `_rxBuffer`, `PollIncomingSnapshots`, `TryIngestRawSnapshot`, `SnapshotAccepted` / `OutOfOrderSnapshotRejected` events, `CoopProfilerMarkers.SnapshotDecode`).
   - Wired `CoopSnapshotSequenceFilter` into `CoopTransportParitySession` (`CoopTransportProtocol.cs`) exposing `RejectedOutOfOrderSnapshots`.

5. **`WP-05` — `QuantizedPosition16` (~4.9 mm) Arena Precision & Edge-Case Safety:**
   - Added `QuantizePosition16`, `DequantizePosition16`, `QuantizeHorizontal`, `DequantizeHorizontal`, `QuantizeVertical`, `DequantizeVertical`, `HorizontalQuantizationStepMeters`, `VerticalQuantizationStepMeters`, and `ComputeSnapshotByteLength` to `CoopSnapshotCodec`.
   - Hardened `QuantizeCoord`, `QuantizeAngleByte`, and `QuantizePitchByte` against `NaN` and `±Infinity` alongside `±160 m` / `±64 m` clamping.

6. **`WP-06` — Live 4P+40Z Bandwidth Profiling (`~15.56 KB/s <= 80 KB/s`):**
   - Added `CoopBandwidthWindowMeter` (`128`-slot pre-allocated ring, cumulative KB/s, rolling 1s window KB/s, peak rolling KB/s, `Meets80KbpsBudget`, `CultureInfo.InvariantCulture` summary) in `NetcodeProtocol.cs` and wired it into both `CoopSnapshotBroadcaster` and `CoopSnapshotReceiver`.

---

## 2. Modified & Created Files

- **Pure C# Domain (`LastSignal.CoopZombies.Domain`, `noEngineReferences: true`):**
  - `Assets/LastSignal/Scripts/CoopZombies/Domain/NetcodeProtocol.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopTransportProtocol.cs`
- **Co-op Runtime & Editor (`LastSignal.CoopZombies.Runtime` / `Editor`):**
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSnapshotBroadcaster.cs` *(new)*
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSnapshotReceiver.cs` *(new)*
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/NgoTransportAdapter.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopProfilerMarkers.cs`
  - `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`
- **Automated Tests (Not Yet Executed — Pending Owner Run):**
  - `Assets/LastSignal/Scripts/Tests/CoopZombies/NetcodeSpikeCodecTests.cs`
  - `Assets/LastSignal/Scripts/Tests/CoopZombies/CoopBandwidthProfilerTests.cs` *(new)*
  - `Assets/LastSignal/Scripts/Tests/CoopZombies/S021_CoopSnapshotCodec_30Hz_Integration_VerificationTests.cs` *(new)*
  - `Assets/LastSignal/Scripts/Tests/CoopZombiesEditor/CoopSnapshotIntegrationEditModeTests.cs` *(new)*
  - `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopSnapshot30HzPlayModeTests.cs` *(new)*

---

## 3. Executed Checks (Fast Offline Only)

- `python3 Tools/cz-s001-verify.py static-audit` → **`PASS_STATIC_AUDIT`** (`domainFilesChecked: 23`, `issueCount: 0`)
- `python3 Tools/cz-s002-verify.py static-audit` → **`PASS_S002_STATIC_AUDIT`** (`runtimeFilesChecked: 63`, `editorFilesChecked: 13`, `issueCount: 0`)
- `dotnet build Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false` → **`0 Error(s)`**, `0` C# compiler warnings (`NU1900` offline NuGet audit notice only).

---

## 4. Pending Owner Verification Commands (Bucket A / B / C)

Run these commands locally and paste the results back so any failures can be fixed and `S021` can be finalized:

1. **Bucket A (.NET 9 Domain Test Suite):**
   ```bash
   dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false
   ```
2. **Bucket B (Unity `6000.5.0f1` EditMode + S021 PlayMode + Full PlayMode — Unity Editor must be closed first):**
   ```bash
   mkdir -p Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence
   /Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testResults "Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence/S021_EditMode.xml" -logFile "Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence/S021_EditMode.log"
   /Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopSnapshot30HzPlayModeTests" -testResults "Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence/S021_PlayMode_S021Only.xml" -logFile "Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence/S021_PlayMode_S021Only.log"
   /Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testResults "Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence/S021_PlayMode_Full.xml" -logFile "Docs/06_Implementation_Records/S021_CoopSnapshotCodec_30Hz_Integration/Evidence/S021_PlayMode_Full.log"
   ```
3. **Bucket C (Unity 6 MPPM 4P GUI Playtest):**
   - Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity` with `1 Host + 3 Virtual Players` in MPPM (`120 ms` RTT, `2%` loss) and verify `531 B` snapshots at `30 Hz` (`~15.56 KB/s <= 80 KB/s`) and zero Console errors.
