# Verification Handoff & Completion Report — `S020` (`NgoTransportAdapter` & `LocalLoopbackTransportAdapter` Dual-Mode Parity)

- **Değişen ve Oluşturulan Dosyalar:**
  - **Domain (`LastSignal.CoopZombies.Domain`, `noEngineReferences: true`):** `ICoopNetworkTransport.cs`, `CoopTransportProtocol.cs` *(new)*, `NetcodeProtocol.cs`, `WaveDirectorDomain.cs`, `CoopEconomyEscrow.cs` *(`BalanceCatalog.cs` untouched)*
  - **Runtime & Asmdef (`LastSignal.CoopZombies.Runtime`):** `LastSignal.CoopZombies.Runtime.asmdef` *(`Unity.Collections` ref added)*, `NgoTransportAdapter.cs` *(new, `#if LS_HAS_NGO`)*, `CoopNgoRpcDispatcher.cs` *(new, unified `[Rpc]` + `CoopUnifiedCommandDispatcher`)*, `ConditionalTransportAdapters.cs`, `CoopProfilerMarkers.cs`, `CoopNetworkBootstrap.cs`, `CoopZombieMatchController.cs`
  - **Editor & Prefab:** `CoopS019NetcodeBootstrapAuthoringMenu.cs`, `PF_Net_CoopPlayer.prefab` *(updated with `CoopNgoRpcDispatcher` via `BuildAndValidateS019Assets`)*
  - **Tests:** `S020_NgoTransportAdapter_and_Solo_Parity_VerificationTests.cs` *(9 tests)*, `CoopTransportParityTests.cs` *(6 tests)*, `CoopTransportAdapterEditModeTests.cs` *(4 tests)*, `CoopTransportParityPlayModeTests.cs` *(5 tests)*
  - **Governance Docs:** `S020_NgoTransportAdapter_and_Solo_Parity.md`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`
- **Çalıştırılan Komutlar / Doğrulamalar:**
  - **Bucket A (`.NET 9` + Static Audits):**
    - `python3 Tools/cz-s001-verify.py static-audit` → **`PASS_STATIC_AUDIT`** (`23` domain files, `0` issues)
    - `python3 Tools/cz-s002-verify.py static-audit` → **`PASS_S002_STATIC_AUDIT`** (`61` runtime / `13` editor files, `0` issues)
    - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false` → **`170 / 170 PASS`** (`0` failed, `0` skipped, `0.6s`)
  - **Bucket B (Unity `6000.5.0f1` Assets + EditMode + PlayMode):**
    - `CoopS019NetcodeBootstrapAuthoringMenu.BuildAndValidateS019Assets` (`Evidence/S020_PrefabRefresh.log`, exit `0`, `16` NetworkPrefabs + `CoopNgoRpcDispatcher` persisted)
    - EditMode (`Evidence/S020_EditMode.xml`): **`180 / 180 PASS`** (`0` failed, `0` warnings in `LastSignal.*`, `0.52s`)
    - PlayMode S020 Isolated (`Evidence/S020_PlayMode_S020Only.xml`): **`5 / 5 PASS`** (`0` failed, `0` warnings in `LastSignal.*`, `0.74s`)
    - PlayMode Full Regression (`Evidence/S020_PlayMode_Full.xml`): **`104 / 104 PASS`** (`0` failed, `0` skipped, `55.21s`) *(Note: `CS0618` `FindObjectsSortMode` deprecation warning in `CoopTransportParityPlayModeTests.cs:54` cleaned up post-run)*
  - **Bucket C (Owner MPPM 4P GUI Playtest):** Unity 6 Editor MPPM `1 Host + 3 Virtual Players` interactive verification on `CZ_Arena_AshCreek.unity` (`OWNER_PLAYTEST_PENDING`)
  - **Bucket D (Windows Standalone Profiler):** Deferred to `S054`/`S064` per `ADR-012` (`DEFERRED_G4`)
- **Kanıt Klasörü:** `Docs/06_Implementation_Records/S020_NgoTransportAdapter_and_Solo_Parity/Evidence/`
- **Beklenen / Gerçekleşen Çıkış:** `ExitCode = 0`, `0` compile errors, `170/170` `.NET 9`, `180/180` EditMode, `104/104` Full PlayMode (`<= 80 KB/s`, `~15.56 KB/s` @ 531B / 30 Hz).

**Date:** `2026-12-07`  
**Phase / Gate:** `Phase P02 -> Gate G2`  
**BalanceCatalog Checksum (SHA-256):** `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb` *(unchanged)*  
**Status:** `OWNER_PLAYTEST_PENDING` *(Bucket A + Bucket B 100% PASS including live NGO 2.12.0 UDP 1P/2P/4P parity & `HeartbeatTimeout` -> `CoopZombieMatchController` scaling; Owner MPPM 4P GUI playtest pending per `REQ-GOV-001`)*

---

## 1. Work Package Summary (`WP-01` – `WP-06`)

1. **`WP-01` — `NgoTransportAdapter` Wrapping NGO `2.12.0` `CustomMessagingManager` & Unified `[Rpc]` Dispatcher:**
   - Extended `ICoopNetworkTransport` in Pure C# Domain with `LocalClientId`, `LocalPlayerSlot`, `SendUnreliableSnapshot(ReadOnlySpan<byte>)`, `SendReliableCommand(ReadOnlySpan<byte>)`, `TryDequeueRawSnapshot`, `TryDequeueReliableCommand`, `SendHeartbeat(int)`, `TryGetAssignedSlot`, and lifecycle events (`PeerConnected`, `PeerDisconnected`, `PeerRejected`, `HeartbeatReceived`).
   - Added `CoopTransportProtocol.cs` (`CoopTransportFrameCodec` 17B heartbeat / 16B command header, `CoopBinaryFrameRingBuffer`, `CoopPeerHeartbeatTracker`, `CoopCommandDeduplicationFilter`, `CoopTransportParitySession`) with strict C# 9.0 and zero steady-state GC.
   - Implemented `NgoTransportAdapter.cs` (`#if LS_HAS_NGO`, zero `unsafe` via `FastBufferWriter.WriteBytesSafe` / `FastBufferReader.ReadBytesSafe`, pre-allocated buffers & ring queues) over named channels `"LS.Coop.Snapshot.v2"` (`UnreliableSequenced`), `"LS.Coop.Command.v2"` (`ReliableSequenced`), and `"LS.Coop.Heartbeat.v2"` (`Unreliable`), plus `CoopNgoRpcDispatcher` (`[Rpc]` attributes) & `CoopUnifiedCommandDispatcher`.

2. **`WP-02` — Zero-Socket `LocalLoopbackTransportAdapter` Path for 1P Solo & Dual-Mode Parity:**
   - Upgraded `LocalLoopbackTransportAdapter` in `ConditionalTransportAdapters.cs` with full `ICoopNetworkTransport` S020 parity (zero sockets, pre-allocated command/snapshot ring queues, heartbeat tracker, deterministic peer connect/disconnect simulation) and upgraded `SimulatedNetworkChannel` in `NetcodeProtocol.cs` to a pre-allocated ring pool (`0 B/frame` steady-state GC).

3. **`WP-03` — `ConnectionApprovalCallback` with Build Version, Checksum & 4-Slot Cap:**
   - Wired `NgoTransportAdapter` to support both standalone `ConnectionApprovalCallback` ownership (`bindApprovalCallbackWhenUnset: true`) and seamless `CoopNetworkBootstrap` `CoopConnectionApprovalEvaluator` adoption (`bindApprovalCallbackWhenUnset: false`), enforcing protocol version, build tag, `BalanceCatalog` SHA-256 checksum, wave `<= 3` late-join, and max 4 squad slots.

4. **`WP-04` — Clean Disconnect & Heartbeat Timeout Event Forwarding to `CoopZombieMatchController`:**
   - Wired `CoopNetworkBootstrap` (`ConfigureHeartbeatSettings`, `PeerDisconnectDetailed`, stale `Idle` `DontDestroyOnLoad` singleton replacement, `Update()` pump when `CoopZombieMatchController.Instance == null`) and `CoopZombieMatchController` (`BindTransport`, `UnbindTransport`, `HandleTransportPeerConnected`, `HandleTransportPeerDisconnected`, `SubmitReliableCommand`, `DrainInboundReliableCommands` with `senderClientId` -> `TryGetAssignedSlot` spoofing guard).
   - Verified Host disconnects timed-out clients via `NetworkManager.DisconnectClient(..., "HeartbeatTimeout")`, suppresses duplicate NGO disconnect events, unregisters remote `Escrow` ledgers, scales `WaveDirector.OnPlayerDisconnected`, and emits localized UI banners/toasts.

5. **`WP-05` — Mocked `ICoopNetworkTransport` & Pure C# Domain Fast CI Coverage:**
   - Added `S020_NgoTransportAdapter_and_Solo_Parity_VerificationTests.cs` (`9` Pure C# Domain tests) and `CoopTransportParityTests.cs` (`6` deterministic `MockCoopNetworkTransport` dual-mode parity, bandwidth, deduplication, approval, and timeout tests).

6. **`WP-06` — Unity EditMode & Live NGO `2.12.0` UDP Host + 3 Clients PlayMode Verification:**
   - Added `CoopTransportAdapterEditModeTests.cs` (`4` EditMode contract tests) and `CoopTransportParityPlayModeTests.cs` (`5` live UDP loopback PlayMode tests covering 531B snapshots, reliable commands, Solo vs NGO parity, standalone approval cap, `HeartbeatTimeout` forwarding to `CoopZombieMatchController`, and 4P Host + 3 Clients heartbeats/snapshots/commands).

---

## 2. Bucket A — Offline CI & Cross-Assembly Audit Raw Results (`PASS`)

1. `python3 Tools/cz-s001-verify.py static-audit` (`Evidence/S020_StaticAudit_cz-s001.json`, exit `0`): `domainFilesChecked: 23`, `issueCount: 0`, `status: "PASS_STATIC_AUDIT"`.
2. `python3 Tools/cz-s002-verify.py static-audit` (`Evidence/S020_StaticAudit_cz-s002.json`, exit `0`): `runtimeFilesChecked: 61`, `editorFilesChecked: 13`, `issueCount: 0`, `status: "PASS_S002_STATIC_AUDIT"`.
3. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/ -p:NuGetAudit=false` (exit `0`): `total: 170, failed: 0, succeeded: 170, skipped: 0, duration: 0.6s`.

---

## 3. Bucket B — Headless Unity `6000.5.0f1` Verification Results (`PASS`)

1. **Prefab Refresh (`Evidence/S020_PrefabRefresh.log`, exit `0`):** Rebuilt & validated `16` `PF_Net_*.prefab` assets with `CoopNgoRpcDispatcher` attached to `PF_Net_CoopPlayer.prefab`.
2. **EditMode (`Evidence/S020_EditMode.xml`, exit `0`):** `total="180" passed="180" failed="0" inconclusive="0" skipped="0" duration="0.5190212s"`.
3. **S020 Isolated PlayMode (`Evidence/S020_PlayMode_S020Only.xml`, exit `0`):** `total="5" passed="5" failed="0" inconclusive="0" skipped="0" duration="0.7377728s"`.
4. **Full PlayMode Regression (`Evidence/S020_PlayMode_Full.xml`, exit `0`):** `total="104" passed="104" failed="0" inconclusive="0" skipped="0" duration="55.2065189s"`.

---

## 4. Bucket C — Owner MPPM 4-Player Interactive Verification (`OWNER_PLAYTEST_PENDING`)

1. Open `/Users/burakcoskun/Last Signal` in Unity `6000.5.0f1` Editor (`Window > Multiplayer > Multiplayer Play Mode`) with `Main Editor (Host)` + `3 Virtual Players`.
2. Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`, enter Play Mode, and confirm all 4 instances connect (`Slots 1–4`), receive `531 B` snapshots (`<= 80 KB/s`), exchange heartbeats, and cleanly scale `WaveDirector` down without softlock when 1 Virtual Player disconnects.
