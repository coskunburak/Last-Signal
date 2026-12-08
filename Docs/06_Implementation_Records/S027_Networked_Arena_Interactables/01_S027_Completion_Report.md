# S027 — Completion Report & Verification Evidence Ledger

- **Sprint:** `S027` — Networked Doors, Wall Buys, Supply Box, Barricades, Power, Perks & Overclock (`D053–D054`, Gate `G2`)
- **Final Status:** **`COMPLETED`** (`0` open `S0` S027 blockers, `S028` unlocked)
- **Completion Date:** `2026-12-08`
- **Traceability:** `REQ-INT-001`, `REQ-PRK-001`, `D-003`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Work Package Sign-Off (`WP-01` – `WP-06`)

| WP | Scope | Status | Verification Proof |
|---|---|---|---|
| **WP-01** | Replicate ZoneDoors (`UnlockedZonesMask`) & Dynamic `NavMeshObstacle` Carving | `DONE` | `CoopEconomyEscrow.cs` (`CoopStationZoneMaskCodec`, `CaptureUnlockedZonesMask`, `ApplyAuthoritativeUnlockedZonesMask`), `CoopZoneDoor.cs` (`ApplyAuthoritativeState`, `ResetLockState`, `IsNavMeshCarvingActive`), `S027_WP01_UnlockedZonesMask_RoundTripsCanonicalAndDynamicZones_Deterministically`, `S027_ZoneDoor_DynamicNavMeshObstacleCarving_TogglesOnAuthoritativeState`, `S027_WP01_ZoneDoorUnlockedZonesMask_And_DynamicNavMeshObstacleCarving_Live4PNgo` |
| **WP-02** | Replicate Window Barricade Plank Counts (`0..6`) & Synchronized Repair Audio | `DONE` | `CoopEconomyEscrow.cs` (`CoopBarricadeSocketIndexMap`, `CoopBarricadeStateSnapshot`, `CaptureBarricadeStateSnapshot`, `ApplyAuthoritativeBarricadeStateSnapshot`), `CoopBarricadeWindow.cs` (`ApplyAuthoritativePlankCount`, `CurrentVisualPlankCount`, `SynchronizedRepairAudioCount`), `CoopStationNetworkState.cs` (`BarricadeState`), `S027_WP02_WindowBarricadePlanks0To6_ZombieTearAndRepair_SyncAndAudio_Live4PNgo` |
| **WP-03** | Replicate Supply Box State Machine (`Idle`/`Rolling`/`Claimable`/`Relocating`) + Disconnect Lock Release | `DONE` | `CoopWeaponLoadoutDomain.cs` (`SupplyBoxTransitionEvent`, `CoopSupplyBoxReplicatedState`, `TryReleaseRollerLockOnDisconnect`, `CaptureReplicatedState`, `ApplyAuthoritativeState`, `TickClientVisualCountdown`), `CoopSupplyBoxInteractable.cs` (`ApplyAuthoritativeVisualSync`, `HostTickTransitionOccurred`), `CoopStationNetworkState.cs` (`SupplyBoxState`, server `OnClientDisconnectCallback` + `_trackedClientSlots`), `S027_WP03_SupplyBoxStateMachine_All4States_RollerLock_And_DisconnectUnlock_Live4PNgo` |
| **WP-04** | Replicate Facility Power Grid, 6 Field Perks, Wall Buys & Overclock Bench Upgrades | `DONE` | `CoopWeaponLoadoutDomain.cs` (`CoopPlayerLoadoutUpgradeSnapshot`, `CaptureUpgradeSnapshot`, `ApplyAuthoritativeUpgradeSnapshot`), `CoopStationNetworkState.cs` (`PowerOnline`, `PlayerUpgradesState`), `CoopPowerGenerator.cs` / `CoopPerkMachine.cs` / `CoopOverclockBench.cs` (`IsPowerVisualOnline`), `CoopWallBuy.cs` (`ResolveCostForPlayer`), `S027_WP04_PowerGrid_SixFieldPerks_WallBuy_AndOverclockBench_Sync_Live4PNgo` |
| **WP-05** | Replicate Arena Trap Active/Cooldown Timers & Friendly-Fire-Safe Damage | `DONE` | `CoopWeaponLoadoutDomain.cs` (`CoopArenaTrapPhase`, `CoopArenaTrapReplicatedEntry`, `CoopArenaTrapDamageRules` with `0` player damage), `CoopArenaTrapInteractable.cs` (`BeginActive(int)`, `ApplyAuthoritativeState`, `EvaluatePlayerFriendlyFireDamage`, remote client tick guard), `CoopStationNetworkState.cs` (`ArenaTrapsState`), `S027_WP05_ArenaTrapActiveCooldownTimers_And_FriendlyFireSafeDamage_Live4PNgo` |
| **WP-06** | Verify Late-Joiner on Wave 2 Sees Exact Open Doors, Power, Planks, Box, Perks & Trap | `DONE` | `CoopStationNetworkState.cs` (`HydrateLocalStationsFromCurrentState(isInitialSync: true)` silent hydration), `CoopS019NetcodeBootstrapAuthoringMenu.cs` (`CoopStationNetworkState` stamped on `PF_Net_CoopPlayer.prefab`), `S027_WP06_Wave2LateJoiner_ApprovalAndFullStationSnapshot_MatchesHostExactState`, `S027_WP06_Wave2LateJoiner_HydratesExactDoors_Power_Planks_Box_Perks_AndTrap_Live4PNgo`, `S027_SoloLoopbackParity_All8StationsOperateWithZeroSockets` |

---

## 2. Multi-Bucket Verification Evidence Ledger (`REQ-GOV-001`)

| Bucket | Command / Suite | Result | Evidence Artifact |
|---|---|---|---|
| **Bucket A** | `python3 Tools/cz-s001-verify.py static-audit` | **`PASS_STATIC_AUDIT`** (`25` domain files, `0` issues) | CLI output |
| **Bucket A** | `python3 Tools/cz-s002-verify.py static-audit` | **`PASS_S002_STATIC_AUDIT`** (`75` runtime + `14` editor files, `0` issues) | CLI output |
| **Bucket A** | `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo` | **`251/251 PASS`** (`0` failed, `0` skipped) | CLI output |
| **Bucket B** | Unity `6000.5.0f1` `CoopS019NetcodeBootstrapAuthoringMenu.BuildAndValidateS019Assets` | **`PASS`** (`0` compile errors, `0` warnings, `16` NetworkPrefabs validated) | [S027_PrefabStamp.log](Evidence/S027_PrefabStamp.log) |
| **Bucket B** | Unity EditMode (`LastSignal.CoopZombies.Tests;LastSignal.CoopZombies.EditorTests`) | **`300/300 PASS`** (`0` failed, `0` warnings in `LastSignal.*`) | [S027_EditMode.xml](Evidence/S027_EditMode.xml) |
| **Bucket B** | Unity PlayMode S027 (`LastSignal.CoopZombies.PlayModeTests.CoopNetworkedStationsMppmTests`) | **`7/7 PASS`** (`0` failed) | [S027_PlayMode_S027Only.xml](Evidence/S027_PlayMode_S027Only.xml) |
| **Bucket B** | Unity PlayMode Regression (`CoopDoubleSpendMppmTests;CoopStationsAndPerksPlayModeTests;CoopSupplyBoxAndPowerUpsPlayModeTests`) | **`18/18 PASS`** (`0` failed) | [S027_PlayMode_Regression.xml](Evidence/S027_PlayMode_Regression.xml) |
| **Bucket C** | Unity 4P Live NGO `130 ms` RTT / `12 ms` Jitter / `2%` Loss (`CoopNetworkedStationsMppmTests`) | **`PASS`** (`3.2083 KB/s <= 80.0 KB/s`, `4` players, `2` late-join hydrations, `12` station updates, `0` late-join repair audio, `zeroNegativeBalances: true`) | [S027_BucketC_4P_Telemetry.json](Evidence/S027_BucketC_4P_Telemetry.json) |
| **Bucket D** | Windows DX11/DX12 Standalone Profiler | Deferred to `S054` / `S064` (`ADR-012`) | — |
