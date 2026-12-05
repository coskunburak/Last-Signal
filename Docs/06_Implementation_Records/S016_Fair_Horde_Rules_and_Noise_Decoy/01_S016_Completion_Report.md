# Verification Handoff & Completion Report — `S016` (Fair Horde Arbitration & Noise Decoy)

- **Değişen Dosyalar:**
  - **Domain (`LastSignal.CoopZombies.Domain`):** `CoopFairHordeDomain.cs`, `WaveDirectorDomain.cs`, `CoopEconomyEscrow.cs`, `BalanceCatalog.cs`, `CoopDismembermentDomain.cs`
  - **Runtime & Bridge (`LastSignal.CoopZombies.Runtime` / `Bridge` / `LastSignal.Runtime`):** `ZombieAttackTokenArbitrator.cs`, `CoopSpawnNodeSelector.cs`, `CoopWaveSpawnDirector.cs`, `CoopZombieAgent.cs`, `CoopZombieMatchController.cs`, `CoopSignalHuskBossController.cs`, `CoopArchetypeBehaviors.cs`, `ICoopDismembermentBridge.cs`, `CoopDismembermentBridge.cs`, `ZombieRuntimeAdapter.cs`, `CoopInteractable.cs`, `CoopOverclockBench.cs`, `CoopAudioCatalogAsset.cs`, `CoopPriorityAudioDirector.cs`, `CoopVfxPoolManager.cs`, `GameplayNoiseSystem.cs`, `CoopGameplayNoiseBridge.cs`, `ICoopGameplayNoiseBridge.cs`, `CoopNoiseDecoyThrowable.cs`, `CoopPlayerController.cs`, `CoopZombiesHud.cs`
  - **Editor & Assets:** `CoopS011AudioAuthoringMenu.cs`, `CoopS016FairHordeAuthoringMenu.cs`, `CoopZombiesArenaAuthoringMenu.cs`, `LS_SFX_NoiseDecoy_Beep.wav`, `PF_Tactical_NoiseDecoy.prefab`, `LP_NoiseDecoy.mat`, `LP_NoiseDecoyBeacon.mat`, `CoopAudioCatalog.asset`, `CoopPolygonThemeCatalog.asset`, `CZ_Arena_AshCreek.unity`
  - **Tests & Docs:** `S016_Fair_Horde_Rules_and_Noise_Decoy_VerificationTests.cs` (`25` tests), `CoopZombieFairHordePlayModeTests.cs` (`8` tests), `14_Balance_Catalog_BL_CZ.md`, `03_Requirements_Traceability.md`, `S016_Fair_Horde_Rules_and_Noise_Decoy.md`, `00_MASTER_PLAN.md`, `01_SPRINT_INDEX.md`
- **Çalıştırılacak Komut / Test:**
  - Bucket A (`.NET 9` + Static Audits): `python3 Tools/cz-s001-verify.py static-audit`, `python3 Tools/cz-s002-verify.py static-audit`, `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/`
  - EditMode: `-runTests -testPlatform EditMode -assemblyNames LastSignal.CoopZombies.Tests` (`128/128 PASS`)
  - PlayMode (S016): `-runTests -testPlatform PlayMode -testFilter "LastSignal.CoopZombies.PlayModeTests.CoopZombieFairHordePlayModeTests"` (`8/8 PASS`)
  - PlayMode (Full Regression): `-runTests -testPlatform PlayMode -assemblyNames LastSignal.CoopZombies.PlayModeTests` (`75/80 PASS`; 5 pre-existing S010/S011/S013 harness failures)
  - Owner Windows Build Gözlemi: 1P Solo playtest in `CZ_Arena_AshCreek.unity` (Bucket C/D Windows profiler deferred per `ADR-012`)
- **Kanıt Klasörü:** `Docs/06_Implementation_Records/S016_Fair_Horde_Rules_and_Noise_Decoy/Evidence/`
- **Beklenen Çıkış:** `ExitCode = 0` for S016 EditMode (`128/128`), S016 PlayMode (`8/8`), Static Audits, `.NET 9` (`128/128`), Audio/Assets/Arena Unity builds; `0` Console errors/exceptions, `0 B` steady-state GC.

**Date:** `2026-12-05`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_PLAYTEST_PENDING`

---

## 1. Production Hardening & S0/S1/S2 Fixes Completed (`WP-01` – `WP-06`)

### Pure C# Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`, C# 9.0)
- **`CoopFairHordeDomain.cs`**:
  - `ZombieAttackTokenState`: `TimeEpsilon = 1e-4f` eliminating IEEE-754 boundary denials (`0.10f -> 0.35f`), clock rollback/reset auto-recovery (`currentTime < lastTime`), `NaN`/`Infinity` `DeniedCount` tracking, and 1-based `MatchPlayerId` overloads.
  - `StrandedZombieEvaluator`: guarded `PositiveInfinity` distance (all-downed safety), negative displacement, and `PositiveInfinity` stuck time.
  - `SpawnNodeFilterDomain`: zero-vector guard on `PlayerViewFrustum` (`default(PlayerViewFrustum)` no longer blocks 360°), `ZoneId` empty/null returning `-1`/`0`, collision-free bits `0..7` (`courtyard`, `north_yard`, `east_armory`, `west_garage`, `radio_tower`, `basement`, `roof`, `tunnel`) + FNV-1a `8..30`, and zero-alloc `0..4` player candidate filtering (`IsBlockedByAnyPlayer`, `SelectFirstValidCandidateIndex`).
  - `LastThreeSprintEvaluator`: added `ComputeFinalMoveSpeed(...)` ensuring `CryoSlow` halves Last-Three Sprint (`3.6 -> 1.8 m/s`) instead of being overridden, while keeping Crawlers (`0.85 m/s`) and `SignalHusk` (`3.5 m/s`) strictly exempt.
  - `NoiseDecoyDomainState`: drift-free remainder carryover on beep intervals across 30/60 Hz ticks, clamped `ElapsedSeconds`/`RemainingSeconds`, and `NaN`/`Infinity` input guards.
  - Added `PlayerTargetCandidate` & `DownedPlayerThreatEvaluator` (`0.05x` threat weight on downed players).
- **`WaveDirectorDomain.cs`**:
  - Separated stranded requeues into priority `_requeueQueue` drained before `_spawnQueue` and protected from `OnPlayerDisconnected` queue trimming (preventing `SignalHusk` boss loss).
  - Preserved `OriginalMaxHealth` and `PreservedBossNodulesBroken` alongside `CurrentHealth`, `DismemberMask`, and `PreservedIsCrawler` (forcing `SignalHusk` non-crawler).
  - Stabilized `IsLastThreeSprintActive` across stranded requeues (`_spawnQueue.Count == 0`) and cleared `_requeueQueue`/`_spawnQueue`/`_activeZombies` on `StartMatch()`, `BeginNextWave()`, and `TriggerSquadWipe()` (preventing `SquadWipe -> Intermission` resurrection).
- **`CoopEconomyEscrow.cs` & `CoopDismembermentDomain.cs` & `BalanceCatalog.cs`**:
  - Added idempotent `TryConsumeNoiseDecoy(CommandId, MatchPlayerId)`, `commandId.Sequence <= 0` validation, `GrantNoiseDecoyCharges` dead/missing player guards, `RefillLivingSquadTacticalCharges()`, `Reset(int)`, negative cost guards, and `CoopDismembermentState.ForceCrawlerState(bool)`.
  - Standardized `BalanceCatalog.ComputeChecksum()` header formatting to `CultureInfo.InvariantCulture`.

### Co-op Runtime, Bridge, Audio, VFX, Input & HUD
- **Attack Token & AI (`ZombieAttackTokenArbitrator.cs`, `CoopSignalHuskBossController.cs`, `CoopArchetypeBehaviors.cs`, `CoopZombieAgent.cs`, `CoopDismembermentBridge.cs`, `ZombieRuntimeAdapter.cs`):**
  - Gated `SignalHusk` Charge (`55` dmg) and Ground Shockwave (`35` dmg) through `TryAcquireZombieAttackToken(TargetPlayerSlot, Time.time)` + `ResetMeleeAttackCooldown()` to prevent same-frame bursts.
  - Gated `CoopZombieAgent` melee swing animation on token grant, preserved `OriginalMaxHealth` + `BossNodulesBroken` + silent `RestorePreservedDismemberMask(...)` (no fake limb spawns at windows), added `IsRunnerVaultingCover` and `CancelHowlerTelegraph()` safety on decoy diversion, deterministic standoff ring around decoys, barricade-queue & downed-player stranded exemptions, `NavMeshPathStatus.PathPartial >= 3.0s` anti-exploit debris throw (`15` dmg), cached `Shader.PropertyToID("_BaseColor")` & audio directors, and `OnDisable()` + immediate `NotifyDespawning()` hitbox/active disable.
- **Spawn Selector & Stranded Monitor (`CoopSpawnNodeSelector.cs`, `CoopWaveSpawnDirector.cs`, `CoopZombieMatchController.cs`):**
  - Fixed `feetY = eyeTr.position.y - 1.55f` so LOS rays originate at exact camera eye height (`~1.60m`, passing cleanly below `2.40m` `WinLintel`s).
  - Excluded Layer 8 (`EnemyHitRegion`) in `CoopSpawnNodeSelector.LosMask`, increased `_losHits` to `16`, and used `GetComponentInParent` for player/zombie child colliders.
  - Fixed De Morgan bug in `CoopWaveSpawnDirector.TryGetNearestActiveDecoy` (`!decoy.HasLanded || !decoy.HasNavMeshLurePoint || !decoy.DomainState.IsActive`), clamped `dt` in `TickStrandedMonitor`, skipped stranded ticking outside combat phases, and recycled all pooled decoys in `ClearAll()`.
- **Noise Decoy Crafting, Real Audio, Pooled VFX, Zero-Alloc Noise, Input & HUD:**
  - Added `[T]` tertiary crafting (`75 Salvage`, max `2`) on `CoopInteractable` + `CoopOverclockBench` + `CoopPlayerController` + `CoopZombiesHud` (3rd prompt line).
  - Added `CoopAudioCatalogAsset` fields (`NoiseDecoyPinPullClips`, `NoiseDecoyImpactClips`, `NoiseDecoyBeepClips`, `NoiseDecoyDetonationClips`), generated `LS_SFX_NoiseDecoy_Beep.wav` (`44.1 kHz` dual-harmonic radar chirp), wired `sfx_wpn_gl_explosion.wav`, `sfx_wpn_hgn_reload_01_slideLock.wav`, and `impactMetal_light_000..003.ogg` in both `CoopS011AudioAuthoringMenu` and `CoopS016FairHordeAuthoringMenu`, and added `PlayNoiseDecoy*` with `1.38x` final-`1.5s` pitch escalation + `PlayUiDeniedCue()`.
  - Added pre-warmed `ExplosionPoolCapacity = 4` shockwave/flash/spark VFX pool (`CoopVfxPoolManager.SpawnExplosionBurst`), pooled `CoopNoiseDecoyThrowable` instances (`_decoyPool[4]`), wall-bounce physics, solid-wall blast occlusion (`OverlapSphereNonAlloc` + raycast LOS), `ArmoredRiot` 60% torso mitigation, 4-tier hitmarker callback, cyan Point `Light` on `PF_Tactical_NoiseDecoy.prefab`, and `GameplayNoiseSystem` zero-alloc bucket/entry pooling.
  - Fixed `[G]` Intermission-skip vs decoy-throw same-frame race (`LastIntermissionSkipFrame`), Gamepad `LB` mouse-null block, and `OnGUI()` `EventType.Repaint` early-out + active decoy countdown HUD.

---

## 2. Bucket A — Offline CI & Cross-Assembly Audit Raw Output (`PASS`)

1. `python3 Tools/cz-s001-verify.py static-audit` (exit `0`):
```json
{
  "gate": "static-audit",
  "timestampUtc": "2026-12-05T16:44:01.619220+00:00",
  "domainFilesChecked": 17,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_STATIC_AUDIT"
}
```

2. `python3 Tools/cz-s002-verify.py static-audit` (exit `0`):
```json
{
  "gate": "s002-static-audit",
  "timestampUtc": "2026-12-05T16:44:01.723492+00:00",
  "runtimeFilesChecked": 44,
  "editorFilesChecked": 10,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_S002_STATIC_AUDIT"
}
```

3. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` (`BypassSandbox: true`, exit `0`):
```text
Passed!  - Failed:     0, Passed:   128, Skipped:     0, Total:   128, Duration: 102 ms - CzDomainVerify.dll (net9.0)
```

4. Guardrails (`0` violations):
   - `UnityEngine.Input.` in `Assets/LastSignal/Scripts/CoopZombies/`: `ZERO_LEGACY_INPUT`
   - `System.Linq` in `Domain/` & `Runtime/`: `ZERO_LINQ`
   - `Standard` shaders in `LP_*.mat` / `PF_Tactical_*.prefab` / `PF_Zombie_*.prefab`: `ZERO_STANDARD_SHADER`

---

## 3. Bucket B — Headless Unity `6000.5.0f1` Verification Results (`PASS`)

All logs/XMLs stored under `Docs/06_Implementation_Records/S016_Fair_Horde_Rules_and_Noise_Decoy/Evidence/`:

1. **S011 Audio Catalog Build (`Evidence/S016_AudioBuild.log` — exit `0`):** `0` compiler errors/warnings; `LS_SFX_NoiseDecoy_Beep.wav` imported and `CoopAudioCatalog.asset` built cleanly.
2. **S016 Assets Build & Validation (`Evidence/S016_AssetsBuild.log` — exit `0`):** `[CoopZombies][S016] Validated Fair Horde assets, PF_Tactical_NoiseDecoy prefab + cyan Light, LS_SFX_NoiseDecoy_Beep.wav + CoopAudioCatalog bindings, URP/Lit materials, and CZ_Arena_AshCreek scene cleanly.`
3. **Ash Creek Arena Rebuild (`Evidence/S016_ArenaBuild.log` — exit `0`):** `CZ_Arena_AshCreek.unity` rebuilt with `0` errors.
4. **Unity EditMode Suite (`Evidence/S016_EditMode.xml` — exit `0`):** `total="128" passed="128" failed="0" inconclusive="0" skipped="0" duration="0.1537134s"`
5. **S016 Isolated PlayMode Suite (`Evidence/S016_PlayMode_S016Only.xml` — exit `0`):** `total="8" passed="8" failed="0" duration="5.5523419s"` (`WP01`, `WP01B`, `WP02`, `WP03`, `WP04`, `WP05`, `WP05B`, `WP06` all `Passed`, `0 B` steady-state GC, `0` Console exceptions).
6. **Full PlayMode Regression Suite (`Evidence/S016_PlayMode_Full.xml`):** `total="80" passed="75" failed="5" duration="26.8360989s"`:
   - `CoopZombieFairHordePlayModeTests` (`S016`): **`8/8` Passed**
   - `CoopSixArchetypesPlayModeTests` (`S015`): **`6/6` Passed**
   - `CoopDismembermentCrawlerPlayModeTests` (`S014`): **`7/7` Passed**
   - `CoopZombieAnimationAndBarricadePlayModeTests`: **`2/2` Passed**
   - `CoopVfxZeroAllocPlayModeTests` (`S012`): **`11/11` Passed**
   - `CoopViewModelAdsPlayModeTests` (`S008`): **`10/10` Passed**
   - `CoopMeleePlayModeTests` (`S009`): **`7/7` Passed**
   - `CoopBallisticsPlayModeTests` (`S007`): **`2/2` Passed**
   - `CoopReloadAndSwarmGracePlayModeTests` (`S006`): **`2/2` Passed**
   - `CoopWeaponBridgePlayModeTests` (`S005`): **`1/1` Passed**
   - `CoopAudioPriorityPlayModeTests`: `6/9`, `CoopHitmarkerPlayModeTests`: `8/9`, `CoopZombieBridgePlayModeTests`: `5/6` (exact same `5` pre-existing non-S016 test-harness failures present since S015 baseline).

---

## 4. Bucket C (Interactive Owner Playtest — `OWNER_PENDING`) & Bucket D (`PENDING`)

1. **`WP-01` (`0.25s` Attack Token + Boss):** Let Shamblers + SignalHusk surround you; verify no same-frame instant kill (`<= 8` hits in `2.0s`).
2. **`WP-02` (`2.0s` Stranded Monitor & HP/Crawler Preservation):** Sever a leg to create a Crawler, move `> 45m` away; verify it respawns at the nearest window with exact remaining HP, full `MaxHealth` bar, and `0.85 m/s` crawl speed without extra limb chunk spawns.
3. **`WP-03` (`8m` / `18m` Frustum Spawn Guard):** Spin camera `360°` across waves looking through open windows (`< 2.40m` lintels); verify zombies never pop in within `8.0m` or openly inside your `18.0m` view cone.
4. **`WP-04` (Last-Three Sprint & `CryoSlow`):** Leave 2 standing Shamblers + 1 Crawler at wave tail; verify HUD `LAST 3 SPRINT`, Shamblers sprint at `3.6 m/s`, `CryoSlow` slows them to `1.8 m/s`, and Crawler stays `0.85 m/s`.
5. **`WP-05` (Overclock Bench `[T]` Craft + Noise Decoy Audio/VFX/Occlusion):** Turn on Power, approach Overclock Bench, craft Decoys with `[T]` (`75 Salvage`), throw with `[4]`/`[G]`/`LB`; verify pin-pull -> bounce/land -> accelerating radar beep (`1.38x` in final `1.5s`) + cyan pulsing Point Light -> real explosion SFX + shockwave/flash/sparks VFX (`120` dmg in `5.5m`, blocked by solid walls, `SignalHusk` immune to lure).
6. **`WP-06` (Stability & Profiling):** Confirm `0` Console errors/exceptions in Editor Play Mode; Windows Standalone DX11/DX12 profiling deferred to `G4`/`G5` per `ADR-012`.
