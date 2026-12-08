# Verification Handoff & Completion Report — `S019` (Unity NGO 2.x Package Install, `LS_HAS_NGO` Activation & `NetworkManager` Bootstrap)

- **Değişen ve Oluşturulan Dosyalar:**
  - **Packages & Asmdefs:** `Packages/manifest.json` (`com.unity.netcode.gameobjects: "2.12.0"`, `com.unity.multiplayer.playmode: "2.0.2"`), `Packages/packages-lock.json`, `LastSignal.CoopZombies.Runtime.asmdef`, `LastSignal.CoopZombies.Editor.asmdef`, `LastSignal.CoopZombies.PlayModeTests.asmdef`, `LastSignal.CoopZombies.EditorTests.asmdef` *(Pure C# `LastSignal.CoopZombies.Domain.asmdef` & `LastSignal.CoopZombies.Tests.asmdef` untouched with `noEngineReferences: true`)*
  - **Domain (`LastSignal.CoopZombies.Domain`):** `CoopConnectionApprovalProtocol.cs` *(`ICoopNetworkTransport.cs` & `BalanceCatalog.cs` unchanged Pure C#)*
  - **Runtime (`LastSignal.CoopZombies.Runtime`):** `CoopNetworkBootstrap.cs`, `CoopNetworkEntityMarker.cs`, `CoopProfilerMarkers.cs`, `CoopPolygonThemeCatalog.cs`, `ConditionalTransportAdapters.cs`
  - **Editor & Assets:** `CoopS019NetcodeBootstrapAuthoringMenu.cs`, `CoopZombiesArenaAuthoringMenu.cs`, `CoopNetworkPrefabsList.asset`, `CoopPolygonThemeCatalog.asset`, `PF_CoopNetworkBootstrap.prefab`, `PF_Projectile_ArcBolt.prefab`, `LP_ArcBolt.mat`, `CZ_Arena_AshCreek.unity`, and 16 `PF_Net_*.prefab` assets (`PF_Net_CoopPlayer`, 6 `PF_Net_Zombie_*`, 4 `PF_Net_Projectile_*`, 5 `PF_Net_PowerUp_*`)
  - **Tests & Docs:** `S019_NGO_Package_Install_and_Bootstrap_VerificationTests.cs` (`8` tests), `CoopNetcodeBootstrapEditModeTests.cs` (`6` tests), `CoopNetcodeBootstrapPlayModeTests.cs` (`6` tests), `S019_NGO_Package_Install_and_Bootstrap.md`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`, `03_Requirements_Traceability.md`
- **Çalıştırılacak Komut / Test:**
  - Bucket A (`.NET 9` + Static Audits):
    - `python3 Tools/cz-s001-verify.py static-audit` (`PASS_STATIC_AUDIT`, `22` domain files, `0` issues)
    - `python3 Tools/cz-s002-verify.py static-audit` (`PASS_S002_STATIC_AUDIT`, `59` runtime / `13` editor files, `0` issues)
    - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` (`155/155 PASS`, `0` failed)
  - Unity Asset & Arena Build:
    - `CoopS019NetcodeBootstrapAuthoringMenu.BuildAndValidateS019Assets` (`exit 0`, `16` NetworkPrefabs persisted with non-zero XXHash32 `GlobalObjectIdHash`)
    - `CoopZombiesArenaAuthoringMenu.BuildPlayableArena` (`exit 0`, root `CoopNetworkBootstrap` wired into `CZ_Arena_AshCreek.unity`)
    - `CoopS019NetcodeBootstrapAuthoringMenu.ValidateS019Full` (`exit 0`, `0` missing scripts)
  - Bucket B (EditMode): `-runTests -testPlatform EditMode -assemblyNames "LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests"` (`161/161 PASS`, `0` `LastSignal.*` warnings)
  - Bucket B (PlayMode S019): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopNetcodeBootstrapPlayModeTests"` (`6/6 PASS`, `0` exceptions, `0` `LastSignal.*` warnings)
  - Bucket B (PlayMode Full Regression): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests"` (`99/99 PASS`, `0` failures, `0` `LastSignal.*` warnings)
  - Bucket C (Owner MPPM GUI Playtest): Unity 6 Editor MPPM 2-4 Virtual Players interactive verification on `CZ_Arena_AshCreek.unity` (`OWNER_PLAYTEST_PENDING`)
  - Bucket D (Windows Standalone Profiler): Deferred to `S054`/`S064` per `ADR-012` (`DEFERRED_G4`)
- **Kanıt Klasörü:** `Docs/06_Implementation_Records/S019_NGO_Package_Install_and_Bootstrap/Evidence/`
- **Beklenen Çıkış:** `ExitCode = 0` for Static Audits, `.NET 9` (`155/155`), Unity Asset/Arena builds (`0` missing scripts, `0` unpersisted `GlobalObjectIdHash: 0`), EditMode (`161/161`), PlayMode (`99/99`); `0` `LastSignal.*` warnings.

**Date:** `2026-12-06`  
**Phase / Gate:** `Phase P02 -> Gate G2`  
**BalanceCatalog Checksum (SHA-256):** `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb`  
**Status:** `OWNER_PLAYTEST_PENDING` *(Bucket A + Bucket B 100% PASS including live in-process NGO 2.12.0 + UTP UDP loopback 4P handshakes; Owner MPPM multi-process GUI playtest pending per `REQ-GOV-001`)*

---

## 1. Work Package Summary (`WP-01` – `WP-06`)

1. **`WP-01` — Unity NGO `2.12.0` & MPPM `2.0.2` Installation (`Packages/manifest.json`, `Packages/packages-lock.json`):**
   - Installed `com.unity.netcode.gameobjects: "2.12.0"` and `com.unity.multiplayer.playmode: "2.0.2"` via Unity `6000.5.0f1` UPM resolution while preserving `com.unity.render-pipelines.universal: "17.5.0"`, zero HDRP, and zero paid Synty POLYGON assets (`ADR-012`).
   - Kept `ICoopNetworkTransport.cs` and `BalanceCatalog.cs` completely unchanged in Pure C# Domain.

2. **`WP-02` — `LS_HAS_NGO` Assembly Activation & Hardened `NgoTransportAdapter`:**
   - Verified `versionDefines` (`com.unity.netcode.gameobjects >= 2.0.0` → `LS_HAS_NGO`) automatically activates across `LastSignal.CoopZombies.Runtime`, `Editor`, `EditorTests`, and `PlayModeTests` without introducing any `Unity.Netcode.*` or `UnityEngine.*` dependency into `LastSignal.CoopZombies.Domain` or `LastSignal.CoopZombies.Tests` (`noEngineReferences: true`).
   - Hardened `NgoTransportAdapter` in `ConditionalTransportAdapters.cs` with optional `NetworkManager` injection, safe session adoption when `NetworkManager` is already listening (preventing double `StartHost`/`StartClient` calls), and `LocalLoopbackTransportAdapter` `simulatedConnectedPlayers` support so 1P Solo reports `ConnectedPlayerCount == 1`.

3. **`WP-03` — `CoopConnectionApprovalProtocol` (Domain) & `CoopNetworkBootstrap` (Runtime):**
   - Implemented deterministic, locale-invariant binary codec (`CoopConnectionApprovalCodec`, `"LS"` header, protocol v2, build tag `"LS-COOP-V2"`, 64-char `BalanceCatalog` SHA-256) and zero-GC fixed 4-slot evaluator (`CoopConnectionApprovalEvaluator`) enforcing protocol match, checksum match, `Wave <= 3` late-join rule (`D-003`), duplicate client rejection, and `1–4` player slot cap.
   - Implemented `CoopNetworkBootstrap` matching the exact S019 contract (`StartSoloLoopback()`, `StartCoopHost(ushort)`, `StartCoopClient(string, ushort)`), `CoopProfilerMarkers.NetworkBootstrapHandshake`, clean NGO callback lifecycle, `NetworkConfig.ProtocolVersion` sync, and safe component destruction order (`CoopNetworkBootstrap -> NetworkManager -> UnityTransport`).

4. **`WP-04` — `CoopNetworkPrefabsList.asset`, `16` Network Prefabs & `CZ_Arena_AshCreek.unity` Wiring:**
   - Built `16` dedicated `PF_Net_*.prefab` assets (`1` Player, `6` Zombies with zero `NetworkTransform`, `4` Projectiles including `PF_Projectile_ArcBolt` visual binding, `5` Power-Ups) with `NetworkObject` (persisted non-zero NGO XXHash32 `GlobalObjectIdHash` on disk) + `CoopNetworkEntityMarker` resolving visuals exclusively through `CoopPolygonThemeCatalog.asset`.
   - Authored `CoopNetworkPrefabsList.asset` and `PF_CoopNetworkBootstrap.prefab` (`TickRate = 30`, `ConnectionApproval = true`, `ForceSamePrefabs = true`, `EnableSceneManagement = true`, `_autoStartOnAwake = false`) and wired `CoopNetworkBootstrap` at root level in `CZ_Arena_AshCreek.unity`.

5. **`WP-05` — Bucket A Static Audits & `.NET 9` / EditMode Verification:**
   - Added `S019_NGO_Package_Install_and_Bootstrap_VerificationTests.cs` (`8` Pure C# Domain tests) and `CoopNetcodeBootstrapEditModeTests.cs` (`6` Editor verification tests checking `LS_HAS_NGO`, API contract, prefab configuration, persisted disk YAML `GlobalObjectIdHash != 0`, `CoopPolygonThemeCatalog` indirection across all 16 entities, and `CZ_Arena_AshCreek.unity` zero missing scripts).

6. **`WP-06` — Live NGO `2.12.0` + `UnityTransport` Loopback Handshake & Full PlayMode Regression:**
   - Added `CoopNetcodeBootstrapPlayModeTests.cs` (`6` live PlayMode tests: zero-socket `StartSoloLoopback`, 2-instance UDP Host/Client handshake + Player `NetworkObject` spawn + clean slot release on disconnect, `BalanceChecksumMismatch` + 4P squad fill + 5th-player `MatchFull` rejection, `NgoTransportAdapter` adoption + shutdown, invalid endpoint / double-start guards, and live `ProtocolMismatch` / `BuildTag` / `Wave > 3` rejections).

---

## 2. Independent Production Audit Findings Resolved (`s019-production-auditor`)

| ID | Finding Summary | Resolution Applied & Verified |
|---|---|---|
| **`S1-01`** | All 16 `PF_Net_*.prefab` files persisted `GlobalObjectIdHash: 0` on disk YAML (masked by Editor `OnValidate()` in memory) | Fixed `EnsurePrefabGlobalObjectIdHash` in `CoopS019NetcodeBootstrapAuthoringMenu.cs` using multiline regex check against disk YAML + `PrefabUtility.SavePrefabAsset`; added disk-YAML assertion in both `ValidateS019Assets` and `CoopNetcodeBootstrapEditModeTests`; verified all 16 prefabs persist non-zero XXHash32 hashes on disk. |
| **`S1-02`** | `CoopNetworkBootstrap` emitted 3 `Debug.LogWarning` calls during expected invalid-port/addr guard tests (`WP05`) | Removed `Debug.LogWarning` on expected invalid-endpoint / `!LS_HAS_NGO` guard returns while preserving `LastDisconnectReason`; verified `0` `LastSignal.*` / `[CoopNetworkBootstrap]` warnings across `S019_EditMode.log`, `S019_PlayMode_S019Only.log`, and `S019_PlayMode_Full.log`. |
| **`S1-03`** | Missing Bucket A receipts, S019 Completion Report, and governance doc status updates | Archived Bucket A receipts (`S019_StaticAudit_cz-s001.json`, `S019_StaticAudit_cz-s002.json`, `S019_CzDomainVerify_Net9.log`), authored this Completion Report, and synced `S019`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`, and `03_Requirements_Traceability.md`. |
| **`S2-01`** | `CoopNetworkEntityMarker.ResolveVisualPrefab()` returned `null` for `"arc_bolt"` | Added `CoopPolygonThemeCatalog.ArcBoltPrefab`, generated `PF_Projectile_ArcBolt.prefab` + `LP_ArcBolt.mat`, wired `"arc_bolt"` resolution, and verified all 16 `ResolveVisualPrefab()` calls return non-null in EditMode. |
| **`S2-02`** | `ConfigureNetworkConfig()` did not explicitly sync `cfg.ProtocolVersion = _protocolVersion` | Added `cfg.ProtocolVersion = _protocolVersion;` inside `CoopNetworkBootstrap.ConfigureNetworkConfig()`. |
| **`S2-03`** | `ShutdownSession()` retained `_clientProtocolVersionOverride` / `_clientChecksumOverride` across reused sessions | Added `ClearClientHandshakeOverrides()` and invoked it inside `ShutdownSession()`. |
| **`S2-04`** | Live NGO PlayMode tests omitted `ProtocolVersionMismatch`, `BuildTag` mismatch, and `LateJoinWindowClosed` (`wave > 3`) | Added `WP06_ConnectionApproval_RejectsProtocolBuildTagAndLateJoinWave4OverLiveNgo` covering all three live UDP rejection paths. |
| **`S2-05`** | Unconditional `"Unity.Netcode.Runtime"` reference in Runtime/Editor/Test `.asmdef` files | Documented as accepted architecture constraint: Unity `.asmdef` lacks per-reference `defineConstraints`; `com.unity.netcode.gameobjects` `2.12.0` is permanently installed per `S019 WP-01`, while `LastSignal.CoopZombies.Domain` and `LastSignal.CoopZombies.Tests` retain `noEngineReferences: true` (`0` NGO refs). |
| **`S2-06`** | `LocalLoopbackTransportAdapter.StartHost()` reported `ConnectedPlayerCount = 2` during Solo loopback | Added `simulatedConnectedPlayers` constructor parameter (default `2` for S002 spike, `1` passed by `StartSoloLoopback()`) and verified `ActiveTransport.ConnectedPlayerCount == 1` in `WP01`. |

---

## 3. Bucket A — Offline CI & Cross-Assembly Audit Raw Output (`PASS`)

1. `python3 Tools/cz-s001-verify.py static-audit` (`Evidence/S019_StaticAudit_cz-s001.json`, exit `0`):
   - `domainFilesChecked: 22`, `issueCount: 0`, `status: "PASS_STATIC_AUDIT"`
2. `python3 Tools/cz-s002-verify.py static-audit` (`Evidence/S019_StaticAudit_cz-s002.json`, exit `0`):
   - `runtimeFilesChecked: 59`, `editorFilesChecked: 13`, `issueCount: 0`, `status: "PASS_S002_STATIC_AUDIT"`
3. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` (`Evidence/S019_CzDomainVerify_Net9.log`, exit `0`):
   - `Passed! - Failed: 0, Passed: 155, Skipped: 0, Total: 155, Duration: 386 ms`
4. Orphan `.meta` audit under `Assets/LastSignal`: `0` orphan `.meta` files.

---

## 4. Bucket B — Headless Unity `6000.5.0f1` Verification Results (`PASS`)

All logs/XMLs stored under `Docs/06_Implementation_Records/S019_NGO_Package_Install_and_Bootstrap/Evidence/`:

1. **S019 NGO Assets & Prefab Build (`Evidence/S019_AssetsBuild.log` — exit `0`):** Built & validated 16 `PF_Net_*.prefab` assets (all persisting non-zero `GlobalObjectIdHash` on disk), `CoopNetworkPrefabsList.asset`, `PF_Projectile_ArcBolt.prefab`, `PF_CoopNetworkBootstrap.prefab`, and `CoopPolygonThemeCatalog.asset`.
2. **Ash Creek Arena Rebuild (`Evidence/S019_ArenaBuild.log` — exit `0`):** Rebuilt `CZ_Arena_AshCreek.unity` with root `CoopNetworkBootstrap` (`_autoStartOnAwake = false`).
3. **Post-Arena S019 Full Validation (`Evidence/S019_AssetsValidatePostArena.log` — exit `0`):** Validated `LS_HAS_NGO`, all 16 network prefabs, bootstrap prefab, and `CZ_Arena_AshCreek.unity` (`0` missing scripts).
4. **Unity EditMode Suite (`Evidence/S019_EditMode.xml` — exit `0`):** `total="161" passed="161" failed="0" inconclusive="0" skipped="0" duration="0.7140063s"`, `0` warnings in `LastSignal.*`.
5. **S019 Isolated PlayMode Suite (`Evidence/S019_PlayMode_S019Only.xml` — exit `0`):** `total="6" passed="6" failed="0" inconclusive="0" skipped="0" duration="0.2743418s"` (`WP01`–`WP06` all `Passed`, `0` Console exceptions, `0` warnings).
6. **Full PlayMode Regression Suite (`Evidence/S019_PlayMode_Full.xml` — exit `0`):** `total="99" passed="99" failed="0" inconclusive="0" skipped="0" duration="54.8297525s"` (`0` failures across all `S005`–`S019` PlayMode suites, `0` warnings).

---

## 5. Bucket C (Owner MPPM Interactive Verification — `OWNER_PLAYTEST_PENDING`) & Bucket D (`DEFERRED_G4`)

1. Open `/Users/burakcoskun/Last Signal` in Unity `6000.5.0f1` Editor and confirm `Window > Multiplayer > Multiplayer Play Mode` opens cleanly (`com.unity.multiplayer.playmode` `2.0.2`).
2. Activate 1 Virtual Player in MPPM (`Player 2`) alongside Main Editor (`Host`), open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`, and enter Play Mode.
3. Verify `CoopNetworkBootstrap` on Host starts via `StartCoopHost(7777)` and Virtual Player connects via `StartCoopClient("127.0.0.1", 7777)` with `ConnectionApproval` assigning Slot `1` (Host) and Slot `2` (Client) and spawning `PF_Net_CoopPlayer` for both instances.
4. Disconnect Virtual Player and verify Host releases Slot `2` cleanly with zero Console errors, then sign off `S019` to unlock `S020` (`NgoTransportAdapter` `CustomMessagingManager` integration).
