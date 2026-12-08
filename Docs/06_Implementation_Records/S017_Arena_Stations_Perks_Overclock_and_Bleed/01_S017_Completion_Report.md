# Verification Handoff & Completion Report — `S017` (Arena Stations, Power Grid, 6 Field Perks, Overclock T1-T3, Ammo Mods & Armor/Bleed)

- **Değişen ve Oluşturulan Dosyalar:**
  - **Domain (`LastSignal.CoopZombies.Domain`):** `BalanceCatalog.cs`, `CoopInteractionDomain.cs`, `CoopAmmoModDomain.cs`, `CoopPlayerVitalsDomain.cs`, `CoopEconomyEscrow.cs`, `CoopWeaponLoadoutDomain.cs`, `CoopArchetypeDomain.cs`
  - **Runtime & Bridge (`LastSignal.CoopZombies.Runtime` / `Bridge`):** `CoopInteractable.cs`, `CoopInteractables.cs`, `CoopBarricadeWindow.cs`, `CoopPowerGenerator.cs`, `CoopPerkMachine.cs`, `CoopOverclockBench.cs`, `CoopZoneDoor.cs`, `CoopWallBuy.cs`, `CoopSupplyBox.cs`, `CoopExfilRadio.cs`, `CoopOverclockUiOverlay.cs`, `CoopAmmoModProcessor.cs`, `CoopPlayerHealthController.cs`, `CoopLethalThrowables.cs`, `CoopArmorPlatePickup.cs`, `CoopArchetypeBehaviors.cs`, `CoopZombieAgent.cs`, `CoopPlayerController.cs`, `CoopZombieMatchController.cs`, `CoopZombiesHud.cs`, `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`, `CoopPolygonThemeCatalog.cs`, `CoopVfxPoolManager.cs`, `CoopBallisticsResolver.cs`, `WeaponRuntimeAdapter.cs`
  - **Editor & Assets:** `CoopS017StationsAuthoringMenu.cs`, `CoopS011AudioAuthoringMenu.cs`, `CoopZombiesArenaAuthoringMenu.cs`, `PF_Lethal_FragGrenade.prefab`, `PF_Lethal_Molotov.prefab`, `PF_Pickup_ArmorPlate.prefab`, `LP_FragGrenade.mat`, `LP_Molotov.mat`, `LP_ArmorPlate.mat`, `LS_SFX_PerkJingle.wav`, `LS_SFX_OverclockSurge.wav`, `LS_SFX_AmmoModFire.wav`, `LS_SFX_AmmoModCryo.wav`, `LS_SFX_AmmoModArc.wav`, `LS_SFX_ArmorBreak.wav`, `LS_SFX_BandageComplete.wav`, `LS_SFX_MolotovShatter.wav`, `CoopAudioCatalog.asset`, `CoopPolygonThemeCatalog.asset`, `CZ_Arena_AshCreek.unity`
  - **Tests & Docs:** `S017_Arena_Stations_Perks_Overclock_and_Bleed_VerificationTests.cs` (`9` tests), `CoopStationsAndPerksPlayModeTests.cs` (`8` tests), `14_Balance_Catalog_BL_CZ.md`, `03_Requirements_Traceability.md`, `S017_Arena_Stations_Perks_Overclock_and_Bleed.md`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`
- **Çalıştırılacak Komut / Test:**
  - Bucket A (`.NET 9` + Static Audits): `python3 Tools/cz-s001-verify.py static-audit`, `python3 Tools/cz-s002-verify.py static-audit`, `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/`
  - Asset & Arena Build: `CoopS017StationsAuthoringMenu.BuildAndValidateS017StationsAssets`, `CoopZombiesArenaAuthoringMenu.BuildPlayableArena`
  - EditMode: `-runTests -testPlatform EditMode -testFilter "LastSignal.CoopZombies.Tests"` (`137/137 PASS`)
  - PlayMode (S017): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopStationsAndPerksPlayModeTests"` (`8/8 PASS`)
  - PlayMode (Full Regression): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests"` (`83/88 PASS`; same 5 pre-existing S010/S011/S013 harness failures)
  - Owner Playtest Gözlemi (`Bucket C`): 1P Solo playtest in `CZ_Arena_AshCreek.unity` (`OWNER_PENDING`); Windows DX11/DX12 profiler (`Bucket D`) deferred to `S054`/`S064` per `ADR-012`.
- **Kanıt Klasörü:** `Docs/06_Implementation_Records/S017_Arena_Stations_Perks_Overclock_and_Bleed/Evidence/`
- **Beklenen Çıkış:** `ExitCode = 0` for Static Audits, `.NET 9` (`137/137`), Unity Asset/Arena builds, EditMode (`137/137`), S017 PlayMode (`8/8`); `0` S017 compiler errors/warnings; `0 B` steady-state GC.

**Date:** `2026-12-06`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_PLAYTEST_PENDING`

---

## 1. Work Package Summary (`WP-01` – `WP-06`)

1. **`WP-01` — Interaction Arbitrator, Barricades, Doors, Wall Buys, Supply Box & Exfil:**
   - Pure C# `InteractionPriorityArbitrator` (`Revive (E) > PowerUp > Barricade (F) > Station (E)`) with `2.65 m` station range (`2.50 m` revive), `dot >= 0.75` view-cone filter, and solid-world LOS check mirrored 1:1 in zero-alloc `CoopInteractionSensor` (`OverlapSphereNonAlloc` + `RaycastNonAlloc`).
   - Strict key separation across `CoopInteractionSensor` and fallback probe (`[E]` primary station / revive, `[F]` hold `0.95 s` / `0.57 s QuickHands` barricade repair with `0.50 s` active-vault grace & `150 SP/wave` cap, `[H]` alternate station / Bandage, `[T]` Noise Decoy craft), plus Zone Doors, Wall Buys (`1500 / 2500 / 4000 SP` Overclock ammo), Supply Box, and Exfil Radio.
2. **`WP-02` — Facility Power Grid & Visual State Synchronization:**
   - Idempotent `1500 SP` Power Grid unlock on `CoopPowerGenerator` blending Arena cyan floodlights & atmosphere over `1.25 s`, Wave 15+ intermittent blackout flicker hook, `PowerGridChanged` activation across all 6 Perk Machines & Overclock Bench (`MaterialPropertyBlock` emission + `Light`), and `[REQUIRES FACILITY POWER]` denied cues.
3. **`WP-03` — All 6 Field Perks (`4-Slot` Cap, `1.6 s` Drink Lockout, LIFO Decay):**
   - `VanguardRig` (`100 -> 175 HP` + clamp on decay), `QuickHands` (`0.60x` reload, `0.228 s` swap, `0.57 s` barricade repair), `FieldMedic` (`2.0 s` revive, `3.0 s` regen delay at `20 HP/s`), `Overdrive` (`+12%` move speed, `0.80x` fire interval, `+40%` stamina regen), `HollowPoint` (`+0.25x` crit mult, `0.75x` `ArmoredRiot` torso bypass), and `DeadEye` (`0.65x` hipfire spread, `0.70x` ADS speed, weakpoint highlight emission).
4. **`WP-04` — Overclock Workbench UI, T1-T3 Scaling, Lethal Crafting & Solo Self-Revive:**
   - `CoopOverclockUiOverlay` (`[1]`–`[0]` hotkeys, `[E]`/`[ESC]`/`>3m ClosestPoint` auto-close, `0 B/frame` cached GUI labels), T1–T3 weapon upgrades (`1.75x/2.50x/3.50x` dmg, `1.25x/1.50x/1.75x` mag & reserve scaling, `+1` T2/T3 penetration, emissive viewmodel MPB accents), `50 Salvage` full `100 AP` plates, `Frag Grenade` (`260` scaled blast, leg-biased OpenFracture), `Molotov Cocktail` (`45 DPS` pool + exit burn), `Noise Decoy`, and Solo-only Self-Revive (`1` start, max `3/match`, `[SOLO ONLY]` Co-op tag).
5. **`WP-05` — 4 Signal Ammo Mods (`IAmmoModProcessor`), Armor Mitigation, Bleed & Bandage:**
   - Deterministic `AmmoModProcTracker` with independent per-mod ICDs: `Incendiary` (`20% / 10 s ICD`), `CryoSlow` (`25% / 6 s ICD / 4.0 s -50% speed + 15% shatter`), `ArcChain` (`15% / 12 s ICD / 3-target stun + 85 dmg + beam VFX`), `ArmorShred` (`30% / 4 s ICD / permanent ArmoredRiot shatter + 1.40x SignalHusk bonus`).
   - `PlayerVitalsState` & `CoopPlayerHealthController`: `50%` Armor absorption, Bleed suppression while `AP > 0`, `-2 HP/s` Bleed halting natural regen, `[H]` `1.5 s` Bandage (`0.50x` move speed, sprint cancels, non-lethal hits preserve progress), `1.5 s` post-revive invulnerability, `6.0 m` zombie stagger dispersion on Downed, and active-revive bleedout clock pause.
6. **`WP-06` — Procedural Assets, Prefabs, Authoring Menu & Automated Verification:**
   - Created `PF_Lethal_FragGrenade.prefab`, `PF_Lethal_Molotov.prefab`, `PF_Pickup_ArmorPlate.prefab` (all `URP/Lit`, Layer `2`, `0` colliders), 8 procedural `44.1 kHz` `.wav` SFX clips bound in `CoopAudioCatalog.asset`, updated `CZ_Arena_AshCreek.unity`, and authored `CoopS017StationsAuthoringMenu.cs`.

---

## 2. Independent Production Audit Findings Resolved (`s017-production-auditor`)

An independent read-only adversarial audit flagged **1 `S0` Blocker**, **6 `S1` Must-Fix defects**, and **`S2` cleanups**, all of which were fixed and covered by new regression tests (`WP07` EditMode + `WP08` PlayMode):

| ID | Finding Summary | Resolution Applied |
|---|---|---|
| **`S0-1`** | Pressing `[E]` at Overclock Bench opened and closed overlay on the same frame | Captured `wasOverlayOpen` prior to `TickProbe(...)`; `TickProbe` only executes when `!wasOverlayOpen` and close-on-`[E]` only triggers when `wasOverlayOpen` was `true`. |
| **`S1-1`** | Weapon keys `[1]`/`[2]`/`[Q]`/Scroll/`[R]` active while Overclock UI open + `[Esc]` unlock race | Gated weapon switch/reload/melee/throw/flashlight actions on `CursorLocked && !overlayOpen`, and added `LastClosedFrame == Time.frameCount` guard in `HandleCursorLockToggle()`. |
| **`S1-2`** | Overclock UI distance check used center-to-center `3.0 m` vs sensor `ClosestPoint` | Switched `CoopOverclockUiOverlay` distance check to player eye vs cached `_activeBenchCollider.ClosestPoint(eyePos)`. |
| **`S1-3`** | `CryoSlow` bypassed `IAmmoModProcessor` ICD on primary firearm hits | Routed firearm `CryoSlow` chill exclusively through `CoopAmmoModProcessor.OnZombieHit` in `CoopBallisticsResolver` & fallback shooting path. |
| **`S1-4`** | `CryoSlow` `_slowTimer` double-ticked in both `Update()` and 10 Hz sliced tick | Removed duplicate `_slowTimer` decrement in `ExecuteTimeSlicedHostTickInternal`; verified `4.0 s` chill persists past `2.3 s` in `WP08`. |
| **`S1-5`** | Downed bleedout clock continued ticking during active revive / Self-Revive | Added `TickDownedState(..., isBeingRevived)` overload in `CoopEconomyEscrow` & wired `CoopPlayerController.IsReviveInProgress` in `CoopZombieMatchController`. |
| **`S1-6`** | Fallback probe & `HandleDownedSelfRevive()` blurred `[E]` and `[F]` keys | Enforced `2.65 m` station range + `[F]`-only for Barricades vs `[E]`-only for Stations and `[HOLD E]`-only for Self-Revive. |
| **`S2`** | Lethal-shot Ammo Mod suppression, Molotov DPS/visual/material cleanup, Frag multi-hit SFX spam, Co-op `[SOLO ONLY]` label, `Loadout` null guard, `Shader.Find("Standard")` fallback | Enabled `OnZombieHit` on lethal primary hits, added exact DPS accumulator + exit burn + bottle hide + `OnDestroy` material cleanup on `CoopMolotovThrowable`, aggregated Frag hitmarkers once per blast, added `[SOLO ONLY]` row in Co-op, null-guarded `Loadout` in snapshot loop, and removed `Shader.Find("Standard")` fallback from `CoopPolygonThemeCatalog`. |

---

## 3. Bucket A — Offline CI & Cross-Assembly Audit Raw Output (`PASS`)

1. `python3 Tools/cz-s001-verify.py static-audit` (exit `0`):
   - `domainFilesChecked: 20`, `issueCount: 0`, `status: "PASS_STATIC_AUDIT"`
2. `python3 Tools/cz-s002-verify.py static-audit` (exit `0`):
   - `runtimeFilesChecked: 50`, `editorFilesChecked: 11`, `issueCount: 0`, `status: "PASS_S002_STATIC_AUDIT"`
3. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` (`BypassSandbox: true`, exit `0`):
   - `Passed! - Failed: 0, Passed: 137, Skipped: 0, Total: 137, Duration: 107 ms`
4. Guardrails (`0` S017 violations):
   - Zero `UnityEngine.Input.` across `Assets/LastSignal/Scripts/CoopZombies/`
   - Zero `System.Linq` across `Domain/` & `Runtime/`
   - Zero `Shader.Find("Standard")` in S017 materials, prefabs, or `CoopPolygonThemeCatalog`

---

## 4. Bucket B — Headless Unity `6000.5.0f1` Verification Results (`PASS`)

All logs/XMLs stored under `Docs/06_Implementation_Records/S017_Arena_Stations_Perks_Overclock_and_Bleed/Evidence/`:

1. **S011 Audio Catalog Build (`Evidence/S017_AudioBuild.log` — exit `0`):** All S017 SFX clips imported & bound cleanly into `CoopAudioCatalog.asset`.
2. **S017 Assets Build & Validation (`Evidence/S017_AssetsBuild.log` — exit `0`):** `BuildAndValidateS017StationsAssets` succeeded with `0` compiler errors and `0` S017 compiler warnings.
3. **Ash Creek Arena Rebuild (`Evidence/S017_ArenaBuild.log` — exit `0`):** `BuildPlayableArena` rebuilt `CZ_Arena_AshCreek.unity` with `0` errors.
4. **Unity EditMode Suite (`Evidence/S017_EditMode.xml` — exit `0`):** `total="137" passed="137" failed="0" inconclusive="0" skipped="0" duration="0.1408483s"`
5. **S017 Isolated PlayMode Suite (`Evidence/S017_PlayMode_S017Only.xml` — exit `0`):** `total="8" passed="8" failed="0" duration="10.8174485s"` (`WP01..WP08` all `Passed`, `0 B` steady-state GC, `0` Console exceptions).
6. **Full PlayMode Regression Suite (`Evidence/S017_PlayMode_Full.xml` — exit `2`):** `total="88" passed="83" failed="5" duration="37.1523608s"`:
   - `CoopStationsAndPerksPlayModeTests` (`S017`): **`8/8` Passed**
   - `CoopZombieFairHordePlayModeTests` (`S016`): **`8/8` Passed**
   - `CoopSixArchetypesPlayModeTests` (`S015`): **`6/6` Passed**
   - `CoopDismembermentCrawlerPlayModeTests` (`S014`): **`7/7` Passed**
   - `CoopAudioPriorityPlayModeTests` (`6/9`), `CoopHitmarkerPlayModeTests` (`8/9`), `CoopZombieBridgePlayModeTests` (`5/6`): exact same `5` pre-existing non-S017 test-harness failures carried over from S016 baseline (`75/80`); **`0` regressions**.

---

## 5. Bucket C (Interactive Owner Playtest — `OWNER_PENDING`) & Bucket D (`PENDING`)

1. **`WP-01` (`[E]` vs `[F]` & Barricade Windows):** Approach a Barricade near a Wall Buy/Perk Machine; verify `[F] Hold Repair Barricade` (`+15 SP/plank`, capped `150 SP/wave`, `0.50 s` vault lockout grace) operates independently from `[E]` stations.
2. **`WP-02` (Power Grid `1500 SP`):** Activate Generator `[E]`; verify `1.25 s` floodlight blend and Perk/Overclock activation cues.
3. **`WP-03` (All 6 Field Perks & `4-Slot` Cap):** Buy `VanguardRig`, `QuickHands`, `FieldMedic`, `Overdrive`; verify `175 HP`, `0.60x` reload/swap/repair, `4/4` cap (`HollowPoint`/`DeadEye` test on alternate runs).
4. **`WP-04` (Overclock Bench `[E]` UI, Ammo Mods & Lethal Craft):** Press `[E]` at powered Bench -> verify overlay stays open (`[1]`–`[0]` don't swap weapons, `[E]`/`[ESC]`/`>3m` closes cleanly); craft Frag (`[3]`/`[C]`) & Molotov and upgrade Tier I–III + Ammo Mod.
5. **`WP-05` (Armor Plates, Bleed, `[H]` Bandage & Solo Self-Revive):** Take melee damage with `100 AP` (50% mitigated, no Bleed); let AP break -> get Bleeding (`-2 HP/s`, regen halted) -> hold `[H]` (`1.5 s`, `0.5x` speed) to cure; go Downed -> hold `[E]` to test Solo Self-Revive (`6.0 m` zombie stagger + `1.5 s` invuln) and confirm bleedout timer stays paused while holding `[E]`.
6. **`WP-06` (Console & Profiler):** Confirm `0` Console errors/exceptions in Editor Play Mode; Windows Standalone DX11/DX12 profiling deferred to `G4`/`G5` per `ADR-012`.
