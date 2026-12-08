# S027 — Implementation Handoff & Verification Receipt

- **Sprint:** `S027` — Networked Doors, Wall Buys, Supply Box, Barricades, Power, Perks & Overclock (`D053–D054`, Gate `G2`)
- **Status:** `COMPLETED` *(Bucket A `251/251` + PrefabStamp `0` err + EditMode `300/300` + S027 PlayMode/Bucket C 4P NGO `7/7` @ `3.21 KB/s` + S017/S018/S026 Regression `18/18` PASS; see [01_S027_Completion_Report.md](01_S027_Completion_Report.md))*
- **Traceability:** `REQ-INT-001`, `REQ-PRK-001`, `D-003`, `ADR-001`, `ADR-002`, `ADR-008`, `ADR-011`, `ADR-012`, `D-001`, `D-002`

---

## 1. Delivered Work Packages (`WP-01` – `WP-06`)

| WP | Scope | Implemented Deliverables |
|---|---|---|
| **WP-01** | Replicate ZoneDoors (`UnlockedZonesMask`) & Dynamic `NavMeshObstacle` Carving | `CoopEconomyEscrow.cs` (`CoopStationZoneMaskCodec`, `RegisterOrResolveZoneBit`, `CaptureUnlockedZonesMask`, `ApplyAuthoritativeUnlockedZonesMask`), `CoopZoneDoor.cs` (`ApplyAuthoritativeState`, `ResetLockState`, `NavMeshObstacle`, `IsNavMeshCarvingActive`), `CoopStationNetworkState.cs` (`NetworkVariable<uint> UnlockedZonesMask`). |
| **WP-02** | Replicate Window Barricade Plank Counts (`0..6`) & Synchronized Repair Audio | `CoopEconomyEscrow.cs` (`CoopBarricadeSocketIndexMap`, `CoopBarricadeStateSnapshot`, `CaptureBarricadeStateSnapshot`, `ApplyAuthoritativeBarricadeStateSnapshot`, `SetAuthoritativeBarricadePlanks`), `CoopBarricadeWindow.cs` (`ApplyAuthoritativePlankCount`, `CurrentVisualPlankCount`, `SynchronizedRepairAudioCount`), `CoopStationNetworkState.cs` (`NetworkVariable<CoopBarricadeNetState> BarricadeState`). |
| **WP-03** | Replicate Supply Box State Machine (`Idle`/`Rolling`/`Claimable`/`Relocating`) & Disconnect Lock Release | `CoopWeaponLoadoutDomain.cs` (`SupplyBoxTransitionEvent`, `CoopSupplyBoxReplicatedState`, `TryReleaseRollerLockOnDisconnect`, `CaptureReplicatedState`, `ApplyAuthoritativeState`, `TickClientVisualCountdown`), `CoopSupplyBoxInteractable.cs` (`ApplyAuthoritativeVisualSync`, `HostTickTransitionOccurred`), `CoopStationNetworkState.cs` (`NetworkVariable<CoopSupplyBoxNetState> SupplyBoxState`, server `OnClientDisconnectCallback` + `_trackedClientSlots`). |
| **WP-04** | Replicate Facility Power Grid, 6 Field Perks, Wall Buys & Overclock Bench Upgrades | `CoopWeaponLoadoutDomain.cs` (`CoopPlayerLoadoutUpgradeSnapshot`, `CaptureUpgradeSnapshot`, `ApplyAuthoritativeUpgradeSnapshot`), `CoopStationNetworkState.cs` (`NetworkVariable<bool> PowerOnline`, `NetworkVariable<CoopPlayerStationUpgradesNetState> PlayerUpgradesState`), `CoopPowerGenerator.cs`, `CoopPerkMachine.cs`, `CoopOverclockBench.cs`, `CoopWallBuy.cs`, `CoopZombieMatchController.cs`. |
| **WP-05** | Replicate Arena Trap Active/Cooldown Timers & Friendly-Fire-Safe Damage | `CoopWeaponLoadoutDomain.cs` (`CoopArenaTrapPhase`, `CoopArenaTrapReplicatedEntry`, `CoopArenaTrapDamageRules`), `CoopArenaTrapInteractable.cs` (`BeginActive(int)`, `ApplyAuthoritativeState`, `IsWorldPositionInsideHazard`, `EvaluatePlayerFriendlyFireDamage`, remote client tick guard), `CoopStationNetworkState.cs` (`NetworkVariable<CoopArenaTrapsNetState> ArenaTrapsState`). |
| **WP-06** | Verify Wave 2 Late-Joiner Sees Exact Doors, Power, Planks, Box, Perks & Trap | `CoopStationNetworkState.cs` (`HydrateLocalStationsFromCurrentState(isInitialSync: true)` silent hydration), `CoopEconomyNetworkAdapter.cs`, `CoopInteractionSensor.cs`, `CoopS019NetcodeBootstrapAuthoringMenu.cs`, `S027_Networked_Arena_Interactables_VerificationTests.cs` (`9` tests), `CoopStationNetworkStateEditModeTests.cs` (`6` tests), `CoopNetworkedStationsMppmTests.cs` (`7` tests). |

---

## 2. Authoritative C# Contract

- `LastSignal.CoopZombies.Runtime.CoopStationNetworkState : NetworkBehaviour` (`CoopStationNetworkState.cs`):
  - `NetworkVariable<bool> PowerOnline`
  - `NetworkVariable<uint> UnlockedZonesMask`
  - `NetworkVariable<CoopBarricadeNetState> BarricadeState`
  - `NetworkVariable<CoopSupplyBoxNetState> SupplyBoxState`
  - `NetworkVariable<CoopArenaTrapsNetState> ArenaTrapsState`
  - `NetworkVariable<CoopPlayerStationUpgradesNetState> PlayerUpgradesState`
- Prefab authoring: `CoopS019NetcodeBootstrapAuthoringMenu.cs` stamps `CoopStationNetworkState` onto `PF_Net_CoopPlayer.prefab`.
