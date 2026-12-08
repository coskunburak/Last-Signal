# S029 — Implementation Handoff & Verification Receipt

- **Sprint:** `S029` — Disconnect Resilience, Mid-Match Late-Join (`Waves 1–3`) & Client Host-Drop Progression Flush (`D057–D058`, Gate `G2`)
- **Status:** `COMPLETED` *(Bucket A `269/269` + PrefabStamp `0` err + EditMode S029 `8/8` + PlayMode/Bucket C 4P NGO `5/5` @ `0.83 KB/s` client / `7.23 KB/s` host + S027/S028 Regression `14/14` PASS; see [01_S029_Completion_Report.md](01_S029_Completion_Report.md))*
- **Traceability:** `REQ-NET-002`, `REQ-NET-003`, `REQ-SAV-001`, `D-003`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Delivered Work Packages (`WP-01` – `WP-06`)

| WP | Scope | Implemented Deliverables |
|---|---|---|
| **WP-01** | Dynamic `WaveDirectorDomain` Queue Scaling on Client Disconnect (`4P -> 2P -> 1P`, Zero Softlock) | `WaveDirectorDomain.cs` (`TryOnPlayerDisconnected(int remainingPlayers, out int removedFromQueue)`, `OnPlayerConnected`, `DisconnectScaleCount`, `LastDisconnectTrimmedCount`, preservation of `_requeueQueue`), `CoopSessionResilienceController.cs` (`HandleClientDropped`, `WaveDirectorDisconnectScalesCount`, `LastWaveQueueTrimmedCount`), `CoopZombieMatchController.cs`. |
| **WP-02** | Clean Supply Box Unlock & Bidirectional Revive Cancellation on Disconnect | `CoopWeaponLoadoutDomain.cs` (`CoopSupplyBoxService.TryReleaseRollerLockOnDisconnect`, `OnRollerDisconnected`, `SupplyBoxTransitionEvent.RollerDisconnectedUnlock`), `CoopStationNetworkState.cs` (`NotifyDisconnectRollerUnlockedFromResilience`, fallback `HandleServerClientDisconnected`), `CoopReviveNetworkController.cs` (`HandleSlotDisconnected` cancelling active revives for disconnected reviver or downed target), `CoopSessionResilienceController.cs` (`SupplyBoxUnlocksOnDisconnectCount`, `ActiveRevivesCancelledOnDisconnectCount`). |
| **WP-03** | Waves `1..3` Late-Join Approval (`500 SP` + Starter `M9` + Full NetVar Sync) & Wave `>= 4` Rejection | `CoopConnectionApprovalProtocol.cs` (`MaxLateJoinWave = 3`, `CoopConnectionRejectionReason.LateJoinWindowClosed`), `WaveDirectorDomain.cs` (`IsLateJoinWindowOpen`), `CoopNetworkBootstrap.cs` (`SetCurrentWaveProvider`, `HandleConnectionApproval`, `ClientApprovedAndAssignedSlot`, `ClientRejected`), `CoopSessionResilienceController.cs` (`NetworkVariable<CoopSessionMatchNetState> SessionMatchState`, `CoopSessionMatchSyncSnapshot`, `HandleServerClientConnected` hydrating late-joiner with `500 SP`, starter `wpn_m9_9mm`, and full `CoopStationNetworkState` / `CoopReviveNetworkController` / `CoopEconomyNetworkAdapter` state). |
| **WP-04** | Periodic `15s` & Wave-Clear Shadow Progression Checkpoints | `CoopSessionResilienceDomain.cs` (`CoopSessionResilienceConstants`, `CoopShadowWeaponMasteryCount`, `CoopPlayerShadowProgressSnapshot`, `CoopShadowProgressLedger` with monotonic `ClientAppliedSequence` guard), `CoopSessionResilienceController.cs` (`NetworkVariable<CoopSquadShadowProgressNetState> ShadowProgressState`, `ConfigureShadowCheckpointInterval`, `RecordAuthoritativeKill`, `RecordAuthoritativeRevive`, `RecordAuthoritativeWaveCleared`, `StepHostSimulation`). |
| **WP-05** | Client Host-Drop Detection, Atomic `MetaProfileStore` Flush & Recovery Modal | `MetaProfileStore.cs` (`SaveAtomic`, `LoadOrRecover`, `FlushHostDropProgress` with SHA-256 envelope & `.bak` quarantine recovery), `CoopSessionResilienceDomain.cs` (`CoopHostDropFlushReceipt`, `CoopHostDropModalData`, `FlushPendingToStore` watermark idempotency), `CoopNetworkBootstrap.cs` (`WasUnexpectedHostDrop`, `HostDroppedLocally`), `CoopSessionResilienceController.cs` (`ConfigureLocalProfilePersistence`, `HandleHostDroppedLocally`, `IsActiveHostDropModalVisible`, `ActiveHostDropModal`, `DismissActiveHostDropModal`, `ResetGlobalHostDropModal`), `CoopZombiesHud.cs` (Host Drop modal display & return-to-lobby dismissal), `CoopZombieMatchController.cs` (`OnHostDroppedCleanTransition`). |
| **WP-06** | Domain, Prefab Authoring & 4P Live NGO / Bucket C Verification Suites | `S029_Disconnect_Resilience_and_LateJoin_VerificationTests.cs` (`8` pure C# domain tests), `CoopDisconnectMppmTests.cs` (`5` PlayMode & Bucket C 4P NGO tests + `Evidence/S029_BucketC_4P_Telemetry.json` receipt writer), `CoopS019NetcodeBootstrapAuthoringMenu.cs` & `PF_Net_CoopPlayer.prefab` (`CoopSessionResilienceController` stamped). |

---

## 2. Authoritative C# Contract & Prefab Wiring

- `LastSignal.CoopZombies.Domain.CoopShadowProgressLedger` (`CoopSessionResilienceDomain.cs`):
  - `RecordKill`, `RecordRevive`, `RecordWaveCleared`, `TickCheckpointTimer`, `CaptureSlotSnapshot`, `ApplyAuthoritativeCheckpoint`, `FlushPendingToStore`
- `LastSignal.CoopZombies.Runtime.CoopSessionResilienceController : NetworkBehaviour` (`CoopSessionResilienceController.cs`):
  - `public readonly NetworkVariable<CoopSessionMatchNetState> SessionMatchState`
  - `public readonly NetworkVariable<CoopSquadShadowProgressNetState> ShadowProgressState`
  - Static Host-Drop Modal API: `IsActiveHostDropModalVisible`, `ActiveHostDropModal`, `LastGlobalHostDropFlushReceipt`, `DismissActiveHostDropModal()`, `ResetGlobalHostDropModal()`
  - Authoritative & Client Lifecycle API: `FindForNetworkManager(NetworkManager, bool)`, `BindMatchController(...)`, `BindStandalone(...)`, `ConfigureLocalProfilePersistence(...)`, `ConfigureShadowCheckpointInterval(...)`, `StepHostSimulation(float)`, `HandleClientDropped(ulong)`, `HandleHostDroppedLocally()`
- Prefab & Authoring:
  - `Assets/LastSignal/Prefabs/CoopZombies/Network/PF_Net_CoopPlayer.prefab` stamped with `CoopSessionResilienceController` (`guid: e4b8c2d19a634f5a8c7e1b2d4f6a9031`).
  - `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS019NetcodeBootstrapAuthoringMenu.cs` attaches and validates `CoopSessionResilienceController` on `PF_Net_CoopPlayer.prefab`.
  - `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDisconnectMppmTests.cs.meta` (`guid: f53a8d2c7e1940b6a2c4e8f1d3b59042`).

---

## 3. Owner Verification Receipt (Buckets A, B, C)

### Bucket A — Offline Static Audits & Pure C# Domain (`.NET 9`)
- [x] `python3 Tools/cz-s001-verify.py static-audit` → `PASS_STATIC_AUDIT` (`27` domain files, `0` issues)
- [x] `python3 Tools/cz-s002-verify.py static-audit` → `PASS_S002_STATIC_AUDIT` (`78` runtime + `14` editor files, `0` issues)
- [x] `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` → `269/269 PASS` (`0` failed, `0` skipped, `0.7s`)

### Bucket B — Unity `6000.5.0f1` Prefab Validation & EditMode (Close Unity Editor First)
```bash
mkdir -p Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -projectPath "/Users/burakcoskun/Last Signal" -executeMethod LastSignal.CoopZombies.Editor.CoopS019NetcodeBootstrapAuthoringMenu.BuildAndValidateS019Assets -logFile Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_PrefabStamp.log

/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests" -testFilter "LastSignal.CoopZombies.Tests.S029_Disconnect_Resilience_and_LateJoin_VerificationTests" -testResults Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_EditMode.xml -logFile Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_EditMode.log
```
- [x] Prefab validation `BuildAndValidateS019Assets` exits `0` with `0` errors (`0` `LastSignal.*` warnings, `Evidence/S029_PrefabStamp.log`)
- [x] Unity EditMode `S029_Disconnect_Resilience_and_LateJoin_VerificationTests` → `8/8 PASS` (`0.068s`, `Evidence/S029_EditMode.xml`)

### Bucket B/C — Unity `6000.5.0f1` PlayMode & 4P Live NGO (`130 ms` RTT / `12 ms` Jitter / `2%` Loss)
```bash
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -projectPath "/Users/burakcoskun/Last Signal" -runTests -testPlatform PlayMode -assemblyNames "LastSignal.CoopZombies.PlayModeTests" -testFilter "CoopDisconnectMppmTests|CoopReviveMppmTests|CoopNetworkedStationsMppmTests" -testResults Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_PlayMode.xml -logFile Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_PlayMode.log
```
- [x] Unity PlayMode `CoopDisconnectMppmTests` + `S027`/`S028` Regression → `19/19 PASS` (`5/5` S029 + `7/7` S027 + `7/7` S028, `6.07s`, `Evidence/S029_PlayMode.xml`)
- [x] Bucket C 4P Live NGO Telemetry (`0.8300 KB/s` peak client & `7.2330 KB/s` host `<= 80.0 KB/s`, `3` client drops, `3` WaveDirector scales, `2` late-join hydrations, `11` shadow checkpoints, `1` host drop flush, `zeroNegativeBalances: true`) recorded in `Docs/06_Implementation_Records/S029_Disconnect_Resilience_and_LateJoin/Evidence/S029_BucketC_4P_Telemetry.json`
