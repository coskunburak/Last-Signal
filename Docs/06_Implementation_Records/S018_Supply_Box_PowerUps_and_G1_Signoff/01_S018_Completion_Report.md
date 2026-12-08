# Verification Handoff & Completion Report — `S018` (Mystery Supply Box Relocation, 5 Power-Up Pity Pool & Gate G1 1P Solo Sign-Off)

- **Değişen ve Oluşturulan Dosyalar:**
  - **Domain (`LastSignal.CoopZombies.Domain`):** `BalanceCatalog.cs`, `CoopPowerUpDropPool.cs`, `CoopWeaponLoadoutDomain.cs`, `CoopEconomyEscrow.cs`, `CoopMeleeDomain.cs`
  - **Runtime & Bridge (`LastSignal.CoopZombies.Runtime` / `Bridge`):** `CoopPowerUpManager.cs`, `CoopPowerUpPickup.cs`, `CoopSupplyBoxAnchor.cs`, `CoopSupplyBoxInteractable.cs`, `CoopSupplyBox.cs`, `CoopArenaTrapInteractable.cs`, `CoopInteractionSensor.cs`, `CoopInteractables.cs`, `CoopPolygonThemeCatalog.cs`, `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`, `ICoopWeaponDriver.cs`, `WeaponRuntimeAdapter.cs`, `CoopZombieAgent.cs`, `CoopZombieMatchController.cs`, `CoopPlayerController.cs`, `CoopZombiesHud.cs`
  - **Editor & Assets:** `CoopS018SupplyBoxAndPowerUpsAuthoringMenu.cs`, `CoopS011AudioAuthoringMenu.cs`, `CoopZombiesArenaAuthoringMenu.cs`, `PF_PowerUp_MaxAmmo.prefab`, `PF_PowerUp_DoubleSignal.prefab`, `PF_PowerUp_InstaDismember.prefab`, `PF_PowerUp_Carpenter.prefab`, `PF_PowerUp_PowerSurge.prefab`, `LP_PowerUp_MaxAmmo.mat`, `LP_PowerUp_DoubleSignal.mat`, `LP_PowerUp_InstaDismember.mat`, `LP_PowerUp_Carpenter.mat`, `LP_PowerUp_PowerSurge.mat`, `LS_SFX_SupplyBox_Roll.wav`, `LS_SFX_SupplyBox_Claim.wav`, `LS_SFX_SupplyBox_Relocate.wav`, `LS_SFX_PowerUp_MaxAmmo.wav`, `LS_SFX_PowerUp_DoubleSignal.wav`, `LS_SFX_PowerUp_InstaDismember.wav`, `LS_SFX_PowerUp_Carpenter.wav`, `LS_SFX_PowerUp_PowerSurge.wav`, `LS_SFX_ElectricTrap_Hum.wav`, `CoopAudioCatalog.asset`, `CoopPolygonThemeCatalog.asset`, `CZ_Arena_AshCreek.unity`
  - **Tests & Docs:** `CoopPowerUpPityPoolTests.cs` (`6` tests), `S018_Supply_Box_PowerUps_and_G1_Signoff_VerificationTests.cs` (`4` tests), `CoopSupplyBoxAndPowerUpsPlayModeTests.cs` (`5` tests), `CoopAudioPriorityPlayModeTests.cs`, `CoopHitmarkerPlayModeTests.cs`, `CoopZombieBridgePlayModeTests.cs`, `CoopSixArchetypesPlayModeTests.cs`, `14_Balance_Catalog_BL_CZ.md`, `03_Requirements_Traceability.md`, `S018_Supply_Box_PowerUps_and_G1_Signoff.md`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`, `Gate_G1/01_Gate_G1_Signoff_Receipt.md`
- **Çalıştırılacak Komut / Test:**
  - Bucket A (`.NET 9` + Static Audits):
    - `python3 Tools/cz-s001-verify.py static-audit`
    - `python3 Tools/cz-s002-verify.py static-audit`
    - `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/`
  - Unity Asset & Arena Build:
    - `CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog`
    - `CoopZombiesArenaAuthoringMenu.BuildPlayableArena`
    - `CoopS018SupplyBoxAndPowerUpsAuthoringMenu.BuildAndValidateS018Assets`
  - Bucket B (EditMode): `-runTests -testPlatform EditMode -testFilter "LastSignal.CoopZombies.Tests"` (`147/147 PASS`, `0` compiler warnings)
  - Bucket B (PlayMode S018): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopSupplyBoxAndPowerUpsPlayModeTests"` (`5/5 PASS`)
  - Bucket B (PlayMode Full Regression): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests"` (`93/93 PASS`, `0` failures)
  - Bucket C (Owner Interactive Playtest): 1P Solo live playtest on `CZ_Arena_AshCreek.unity` (`OWNER_PENDING`)
  - Bucket D (Windows Standalone Profiler): Deferred to `S054`/`S064` per `ADR-012` (`DEFERRED_G4`)
- **Kanıt Klasörü:** `Docs/06_Implementation_Records/S018_Supply_Box_PowerUps_and_G1_Signoff/Evidence/` (ve Gate G1 paketi `Docs/06_Implementation_Records/Gate_G1/01_Gate_G1_Signoff_Receipt.md`)
- **Beklenen Çıkış:** `ExitCode = 0` for Static Audits, `.NET 9` (`147/147`), Unity Asset/Arena builds (`0` missing scripts, `0` pink shaders), EditMode (`147/147`), PlayMode (`93/93`); `0` `LastSignal.*` warnings; `0 B` steady-state GC.

**Date:** `2026-12-06`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**BalanceCatalog Checksum (SHA-256):** `b661375e482a9fd489bea47a2d94633df4ecb01e664cf3b736f5c69077cf2dcb`  
**Status:** `OWNER_PLAYTEST_PENDING` *(Bucket A + Bucket B 100% PASS; Owner 1P Solo live verification & Gate G1 sign-off pending per `REQ-GOV-001`)*

---

## 1. Work Package Summary (`WP-01` – `WP-06`)

1. **`WP-01` — Pure C# Shuffle-Bag `CoopPowerUpDropPool`, Active Buff State, OOB Eligibility & Supply Box State Machine:**
   - Implemented `CoopPowerUpDropPool` (`MaxAmmo`, `DoubleSignal`, `InstaDismember`, `Carpenter`, `PowerSurge`) with Fisher-Yates 5-item shuffle bag, anti-repeat seam guard (`max consecutive identical <= 1`), `3.5% + 0.8%/kill` pity escalation, and `4` (`W1–14`) / `6` (`W15+`) per-wave caps.
   - Implemented zero-GC `CoopActivePowerUpState` (`30s` DoubleSignal, `20s` InstaDismember, `20s` PowerSurge, refresh without stacking, final `5.0s` HUD blink flag) and `PowerUpSpawnEligibilityEvaluator`.
   - Extended `CoopSupplyBoxService` with backward-compatible `TryRollBox` plus 4-state `Idle / Rolling (3.5s) / Claimable (8.0s) / Relocating (4.0s)` machine (`5–8` uses relocation with idempotent `950 SP` refund, `12%` Wonder Weapon weight, owned-2-slot exclusion, disconnect unlock).
   - Extended `CoopEconomyEscrow` (`RefundSignalPoints`, `AwardPowerUpReward`, `RepairAllBarricadesToMax`, `ActivateArenaTrap`, `DoubleSignal`-aware `RepairBarricade` capped at `150 SP/wave`) and `CoopStaminaDomain` (`2.0x` regen under `PowerSurge`), plus `U:` checksum block in `BalanceCatalog.cs`.

2. **`WP-02` — All 5 Power-Up Orbs & Powered Arena Trap (`CoopPowerUpManager`, `CoopPowerUpPickup`, `CoopArenaTrapInteractable`):**
   - `CoopPowerUpManager` implements `ActivatePowerUp(PowerUpType type, double serverEndTime)`, pre-warmed 8-slot orb pool, zero-alloc `NavMeshPath` checking, and wires all 5 squad effects (`MaxAmmo` mag+reserve+equipment refill & reload reset, `DoubleSignal` 2x SP, `InstaDismember` 1-hit non-boss dismember + `2.5x` `SignalHusk`, `Carpenter` all barricades `6/6` + `+200 SP`, `PowerSurge` `0 SP`/`0s` traps + `+100%` stamina regen).
   - `CoopPowerUpPickup` (`InteractPriority.PowerUpOrb`, `1.35 m` collect radius, `30.0 s` lifetime, final `6.0 s` rapid blink, single-claim `_isConsumed` guard) and bottom-center HUD countdown badges in `CoopZombiesHud` (`0 B/frame` cached strings, final `5.0 s` blink).
   - `CoopArenaTrapInteractable` implements the Ash Creek Electric Fence (`1000 SP`, `18s` active, `45s` cooldown, `0 SP` / `0s` under `PowerSurge` including active-expiry suppression, `0` friendly fire).

3. **`WP-03` — Mystery Supply Box 3.5s Cycle, 8s Claim & 5–8 Roll Relocation (`CoopSupplyBoxInteractable`, `CoopSupplyBoxAnchor`, `CoopSupplyBox`):**
   - Authored 4 `CoopSupplyBoxAnchor` locations across `courtyard` (2), `north_yard` (1), and `east_armory` (1) in `CZ_Arena_AshCreek.unity`, with lid/weapon-cycle animation, sky-beacon pillar, `950 SP` relocation refund, and `OnDisable`/disconnect lock release.

4. **`WP-04` — Zero Out-of-Bounds Power-Up Spawns Outside Windows:**
   - `TryRollAndSpawnFromKill` rejects `!killedZombie.HasEnteredArena` before touching the pity pool or wave cap; `ValidateInteriorSpawnPosition` enforces `2.50 m` interior NavMesh sampling, `IsPositionOnInteriorSideOfBarricades`, and complete `NavMesh.CalculatePath` reachability from living player or `_interiorReferencePoint`.

5. **`WP-05` — Procedural Assets, Scene Authoring, Pre-Existing PlayMode Fixes & Full 1P Solo W1–15 PlayMode Suite:**
   - Generated 9 procedural `44.1 kHz` `.wav` SFX clips and 5 URP/Lit Power-Up orb prefabs (`Layer 2`, `0` colliders, `1.8 m` light pillar) via `CoopS018SupplyBoxAndPowerUpsAuthoringMenu.cs`, wired `CoopPowerUpManager`, 4 Supply Box anchors, and `ElectricFenceTrap` into `CZ_Arena_AshCreek.unity`.
   - Extracted `CoopInteractionSensor.cs` from `CoopInteractables.cs` so `CoopPlayer` serializes cleanly with `0` missing scripts in `CZ_Arena_AshCreek.unity`.
   - Fixed all 5 pre-existing PlayMode harness failures (`CoopAudioPriorityPlayModeTests`, `CoopHitmarkerPlayModeTests`, `CoopZombieBridgePlayModeTests`) + `AudioListener` log spam in `CoopSixArchetypesPlayModeTests` without weakening any assertions.
   - Executed `WP01..WP05` (`CoopSupplyBoxAndPowerUpsPlayModeTests`), including full live 1P Solo Wave 1–15 playthrough on `CZ_Arena_AshCreek.unity` with real barricade tearing/vaulting, `NavMeshAgent` pathing, `WeaponRuntimeAdapter.TryFire` Crawler + Head-Pop + reload, Quick-Melee, Supply Box `Update()` relocation, Electric Fence kill + `PowerSurge` cooldown suppression, all 6 archetypes, W5/W10/W15 Blackout rewards, W10/W15 `SignalHusk`, and W15 Exfil initiation.

6. **`WP-06` — Independent Audit Burn-Down, Docs Sync & Gate G1 Package:**
   - Resolved 1 S0 test-integrity finding, 4 S1 findings (`CS0414` warning, runtime `Material` cleanup, `FindAnyObjectByType` throttling, null guards), and S2 items flagged by `s018-production-auditor`, verified clean on re-audit.
   - Synced `14_Balance_Catalog_BL_CZ.md`, `03_Requirements_Traceability.md`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`, `S018_*.md`, and archived `Gate_G1/01_Gate_G1_Signoff_Receipt.md`.

---

## 2. Independent Production Audit Findings Resolved (`s018-production-auditor`)

| ID | Finding Summary | Resolution Applied & Verified |
|---|---|---|
| **`S0-1`** | `WP05` bypassed real `WeaponRuntimeAdapter.TryFire`, exterior spawns/barricade breach, `NavMeshAgent` pathing, and `Update()` stepping | Upgraded `WP05` into live Phase A–D playthrough on `CZ_Arena_AshCreek.unity`; `S018_PlayMode_S018Only.xml` `5/5 PASS`. |
| **`S1-1`** | `CS0414` compiler warning for unused `CoopPlayerController._weaponSwapCooldownSeconds` | Removed unused field; `S018_EditMode.log` & `S018_PlayMode_Full.log` confirm `0` warnings in `LastSignal.*`. |
| **`S1-2`** | Runtime `Material` allocations in `CoopPlayerController` viewmodel & `CoopZombieAgent` fallback primitives leaked on swap/destroy | Tracked owned runtime materials and destroyed cleanly in `OnDestroy()`. |
| **`S1-3`** | Per-frame `FindAnyObjectByType` fallback scans in `Update()` when refs null in `CoopArenaTrapInteractable`, `CoopSupplyBoxInteractable`, `CoopZombiesHud` | Prefer `CoopZombieMatchController.Instance` and throttle fallback discovery behind `0.5 s` timer. |
| **`S1-4`** | Missing null guards on `GetLocalLedger()`, `Escrow`, and `NotifyZombieKilled(agent)` | Added null-conditional guards and early-outs in `CoopPlayerController`, `CoopZombiesHud`, `CoopZombieMatchController`. |
| **`S2-1..6`** | `PowerSurge` active-trap expiry cooldown, interior NavMesh fallback when downed, Supply Box `OnDisable`/arrival cue/refund check, `OnMaxAmmoGranted` `_fireCooldown`, `CultureInfo.InvariantCulture` HUD wire rate, `CoopSixArchetypesPlayModeTests` `AudioListener`, `CoopInteractionSensor.cs` extraction | All fixed; `S2-1` regression covered in `WP01` & `WP05`; `0` missing scripts in `CZ_Arena_AshCreek.unity`; `93/93` PlayMode PASS cleanly. |

---

## 3. Bucket A — Offline CI & Cross-Assembly Audit Raw Output (`PASS`)

1. `python3 Tools/cz-s001-verify.py static-audit` (exit `0`):
   - `domainFilesChecked: 21`, `issueCount: 0`, `status: "PASS_STATIC_AUDIT"`
2. `python3 Tools/cz-s002-verify.py static-audit` (exit `0`):
   - `runtimeFilesChecked: 56`, `editorFilesChecked: 12`, `issueCount: 0`, `status: "PASS_S002_STATIC_AUDIT"`
3. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` (exit `0`):
   - `Passed! - Failed: 0, Passed: 147, Skipped: 0, Total: 147, Duration: 144 ms`
4. Orphan `.meta` audit under `Assets/LastSignal`: `0` orphan `.meta` files.

---

## 4. Bucket B — Headless Unity `6000.5.0f1` Verification Results (`PASS`)

All logs/XMLs stored under `Docs/06_Implementation_Records/S018_Supply_Box_PowerUps_and_G1_Signoff/Evidence/`:

1. **Priority Audio Catalog Build (`Evidence/S018_AudioBuild.log` — exit `0`):** Bound all S018 clips into `CoopAudioCatalog.asset`.
2. **Ash Creek Arena Rebuild (`Evidence/S018_ArenaBuild.log` — exit `0`):** Rebuilt `CZ_Arena_AshCreek.unity` with `CoopPowerUpManager`, 4 `CoopSupplyBoxAnchor`s, and `ElectricFenceTrap` (`0` errors, `0` warnings).
3. **S018 Assets & Scene Validation (`Evidence/S018_AssetsBuild.log` — exit `0`):** Validated 9 `.wav` clips, 5 URP/Lit Power-Up prefabs, `CoopPolygonThemeCatalog`, `CoopAudioCatalog`, and `CZ_Arena_AshCreek.unity` (`0` missing scripts, `0` `Standard` shaders).
4. **Unity EditMode Suite (`Evidence/S018_EditMode.xml` — exit `0`):** `total="147" passed="147" failed="0" inconclusive="0" skipped="0" duration="0.1766148s"`, `0` warnings in `LastSignal.*`.
5. **S018 Isolated PlayMode Suite (`Evidence/S018_PlayMode_S018Only.xml` — exit `0`):** `total="5" passed="5" failed="0" inconclusive="0" skipped="0" duration="14.4799013s"` (`WP01`–`WP05` all `Passed`, `0 B` steady-state GC, `0` Console exceptions).
6. **Full PlayMode Regression Suite (`Evidence/S018_PlayMode_Full.xml` — exit `0`):** `total="93" passed="93" failed="0" inconclusive="0" skipped="0" duration="53.3045302s"` (`0` failures across all `S005`–`S018` PlayMode suites).

---

## 5. Bucket C (Owner Interactive Playtest — `OWNER_PENDING`) & Bucket D (`DEFERRED_G4`)

1. Open `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity` in Unity `6000.5.0f1` and enter Play Mode (1P Solo).
2. Roll `MysterySupplyBox` (`[E]`, `950 SP`): verify `3.5s` lid/weapon cycle, `8s` claim window, and after `5–8` uses verify `950 SP` refund, flare relocation across `4s`, and movement to another unlocked anchor.
3. Kill zombies outside barricaded windows vs. inside the courtyard: confirm `0` out-of-bounds orbs spawn outside windows and interior orbs show rotating URP/Lit mesh + `1.8 m` light pillar + final `6s` blink.
4. Collect all 5 Power-Ups (`MaxAmmo`, `DoubleSignal`, `InstaDismember`, `Carpenter`, `PowerSurge`): verify HUD bottom-center countdown timers + final `5s` blink, `2.5x` vs `SignalHusk`, `6/6` barricade repair + `+200 SP`, and `0 SP`/`0s` `ElectricFenceTrap` + `2x` stamina regen under `PowerSurge`.
5. Play through Wave 15 Exfil unlock and review `Docs/06_Implementation_Records/Gate_G1/01_Gate_G1_Signoff_Receipt.md` to issue Owner Gate `G1` approval.
