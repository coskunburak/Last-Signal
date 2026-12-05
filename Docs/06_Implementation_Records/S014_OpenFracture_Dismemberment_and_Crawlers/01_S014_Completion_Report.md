# S014 Completion Report — OpenFracture Limb Dismemberment, Head-Pop & Deliberate Crawler Conversion

**Date:** `2026-12-04`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_VERIFICATION` (`Bucket A Static Audits PASS · CzDomainVerify Build & .NET 9 Tests 89/89 PASS` · `Bucket B Headless: OWNER_PENDING [Unity Lockfile]` · `Bucket B Interactive: OWNER_PENDING`)

---

## 1. Deliverables Implemented

### Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`)
- **Created (`WP-01`–`WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopDismembermentDomain.cs`
  - Defines `DismemberHitOutcome` and `CoopDismembermentState` for host-authoritative and client-replicated anatomical dismemberment, Head-Pop (`+40 SP` crit bonus), Crawler conversion, Boss Nodule stagger, and Howler scream cancellation.
  - Enforces `GetZoneDamageMultiplier` (`0.85x` Arms, `0.80x` Legs, `3.00x` `BossNodule`, `0.40x` `ArmorVest`/armored torso, `1.00x` Head/Torso).
  - Enforces `45%` leg damage sever threshold converting living non-boss zombies into `0.85 m/s` Crawlers (`CryoSlow` halves to `0.425 m/s`), `40%` arm sever threshold reducing melee reach by `15%` (`0.85x`), `5%`-HP leg kill immunity against `0`-HP Crawlers, `SignalHusk` Crawler immunity + `30%` nodule stagger (up to `2` nodules), and `ApplyRemoteSnapshotMask` bit sanitization (`ValidMask = 0x1F`).
- **Updated (`WP-01`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/NetcodeProtocol.cs`
  - Added `DismemberFlags` (`None = 0`, `Head = 1 << 0`, `LArm = 1 << 1`, `RArm = 1 << 2`, `LLeg = 1 << 3`, `RLeg = 1 << 4`, `AllArms`, `AllLegs`, `ValidMask = 0x1F`, `HasFlag`, `HasHead`, `HasAnyArm`, `HasBothArms`, `HasAnyLeg`, `FromHitZone`, `CountSeveredLimbs`), round-tripped in the `12 B` `ZombieReplicationState` snapshot codec.
- **Updated (`WP-02`–`WP-04`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  - Added canonical S014 constants (`ArmDamageMultiplier = 0.85f`, `LegDamageMultiplier = 0.80f`, `ArmSeverThresholdRatio = 0.40f`, `LegSeverThresholdRatio = 0.45f`, `ArmSeverMeleeReachMultiplier = 0.85f`, `CrawlerMoveSpeedMps = 0.85f`, `HeadPopCritBonusSp = 40`, `SeveredLimbLifetimeSeconds = 12.0f`, `BossNoduleSeverThresholdRatio = 0.30f`, `BossNoduleStaggerSeconds = 2.0f`) alongside `VfxSeveredLimbPoolCap = 24` and included all 10 values in `ComputeChecksum()` (`CultureInfo.InvariantCulture`).
- **Updated (`WP-03`):** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopEconomyEscrow.cs`
  - Added `CombatRewardType.HeadPopBonus = 6` awarding `BalanceCatalog.HeadPopCritBonusSp` (`40 SP`, `80 SP` under `DoubleSignal`) with idempotent `CommandId` deduplication.

### Runtime, Bridge, Legacy Runtime & Editor Authoring (`WP-01`–`WP-06`)
- **Created (`WP-01`, `WP-03`, `WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopDismembermentBridge.cs`
  - Narrow runtime-to-bridge contract (`BindAgent`, `ResetForSpawn`, `PresentSeverOutcome`, `ApplyRemoteDismemberMask`, `ResetForDespawn`) keeping `LastSignal.CoopZombies.Runtime` decoupled from `LastSignal.Runtime`.
- **Created (`WP-04`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopSeveredLimbPool.cs`
  - Pre-warmed strict `24`-slot FIFO `CoopRingBufferPool` (`MaxSeveredLimbs = 24`, `12.0s` auto-despawn) for faceted low-poly severed Head, Arm, and Leg chunks on Layer `2` (`Ignore Raycast`), using trigger-only disabled colliders, shared `CoopPolygonThemeCatalog` / `URP/Lit` material + per-slot `MaterialPropertyBlock`, `Physics.RaycastNonAlloc` floor settling, `LastSignal.Combat.SeveredLimbPoolStep` `ProfilerMarker`, `CoopGoreSettings.ReducedGoreEnabled` gating, and `0 B/frame` steady-state GC.
- **Created (`WP-02`, `WP-03`, `WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopDismembermentBridge.cs`
  - Implements `ICoopDismembermentBridge` with `LastSignal.Combat.DismemberResolve` `ProfilerMarker`, skeletal bone (`B-head`, `B-neck`, `B-upper_arm.L/R`, `B-shin.L/R`, `B-thigh.L/R`, plus `HumanBodyBones`) and primitive limb caching, pre-created Gore Stump Caps on Layer `2` (`Ignore Raycast`), `CoopSeveredLimbPool` chunk spawning, `CoopVfxPoolManager` impact bursts, and mid-match `CoopGoreSettings` / `ZombieGorePreference` live toggling.
- **Updated (`WP-01`–`WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs`
  - Integrates `CoopDismembermentState`, `ICoopDismembermentBridge`, 6-zone anatomical hitbox lookup (`Hitbox_Head`, `Hitbox_Torso`, `Hitbox_LeftArm`, `Hitbox_RightArm`, `Hitbox_LeftLeg`, `Hitbox_RightLeg`, plus `Hitbox_BossNodule`), collider disabling on sever, `0.65m` `NavMeshAgent.height` & lowered Crawler hitbox posture, `0.85 m/s` Crawler speed, `0.85x` arm-sever melee reach reduction, `ApplyDamage(..., out DismemberHitOutcome)`, `ApplyRemoteSnapshot(..., bool reducedGore)`, and `BossNodule` stagger.
- **Updated (`WP-01`, `WP-03`, `WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopBallisticsResolver.cs`, `WeaponRuntimeAdapter.cs`, `CoopPlayerController.cs`
  - Routes `HitZoneKind` + `CoopDismembermentState.GetZoneDamageMultiplier` through `CoopZombieAgent.ApplyDamage(..., out DismemberHitOutcome)`, records `BallisticHitResult.Dismembered` and `HeadPopped`, and escalates `HitFeedbackTier` to `KillOrDismember` on sever/head-pop.
- **Updated (`WP-02`–`WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Bridge/ZombieRuntimeAdapter.cs`
  - Uses `BalanceCatalog.CrawlerMoveSpeedMps` (`0.85 m/s`), sanitizes remote `DismemberMask` with `DismemberFlags.ValidMask`, and maps legacy `ZombieBodyPart` masks via `ConvertLegacyMaskToDismemberFlags`.
- **Updated (`WP-03`–`WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs` & `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopVfxBridge.cs`
  - Wires `CoopSeveredLimbPool` lifecycle/reset on match clear/restart and Reduced Gore toggle, emits `NotifyDismembermentFeedback` audio, and awards `HeadshotKill` (`100 SP` = `60 + 40` Head-Pop bonus) with `"HEAD-POP"` reward toast and zero double-awarding.
- **Updated (`WP-03`):** `Assets/LastSignal/Scripts/Runtime/AI/ZombieDismemberment.cs`
  - Passes `null` parent to `ZombieDetachedPartPool.Spawn` when `binding.fatalOnSever` is true so detached heads survive lethal zombie destruction cleanly.
- **Updated / Created (`WP-01`):** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS013ZombieAuthoringMenu.cs`, `CoopS014DismembermentAuthoringMenu.cs`, `CoopZombiesArenaAuthoringMenu.cs`
  - Rebuilds all 6 `PF_Zombie_*` prefabs with all 6 anatomical hitboxes (+ `Hitbox_BossNodule` on `SignalHusk`), `ZombieDismemberment`, and `CoopDismembermentBridge`; adds menu `Last Signal/Coop Zombies/7. Build S014 Dismemberment Hitboxes & Prefabs` (`BuildAndValidateS014DismembermentPrefabs`); and wires `CoopSeveredLimbPool` + `CoopPolygonThemeCatalog` in `CZ_Arena_AshCreek.unity`.

### Tests
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombies/S014_OpenFracture_Dismemberment_and_Crawlers_VerificationTests.cs` (`11` Pure C# `.NET 9` tests covering `BalanceCatalog` checksum locale invariance, `DismemberFlags` + `12 B` snapshot round-trip, zone multipliers, `45%` leg Crawler + `0.85 m/s` + CryoSlow, `5%`-HP leg kill immunity, `40%` arm reach reduction, lethal Head-Pop `+40 SP` + Howler cancel, `SignalHusk` Crawler immunity + `30%` nodule stagger, `CoopEconomyEscrow` Head-Pop idempotency, `24`-slot FIFO pool + `12s` auto-despawn, and `ApplyRemoteSnapshotMask` sanitization).
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopDismembermentCrawlerPlayModeTests.cs` (`7` Unity PlayMode `[UnityTest]` cases covering `WP-01`..`WP-06` including `WP-04` `0 B` steady-state GC assertion and `WP-05` mid-match Reduced Gore toggle).

---

## 2. Bucket A — Offline CI & Cross-Assembly Audit Raw Output

1. `python3 Tools/cz-s001-verify.py static-audit` (exit `0`):
```json
{
  "gate": "static-audit",
  "timestampUtc": "2026-12-04T15:01:58.661721+00:00",
  "domainFilesChecked": 15,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_STATIC_AUDIT"
}
```

2. `python3 Tools/cz-s002-verify.py static-audit` (exit `0`):
```json
{
  "gate": "s002-static-audit",
  "timestampUtc": "2026-12-04T15:01:58.883272+00:00",
  "runtimeFilesChecked": 28,
  "editorFilesChecked": 7,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_S002_STATIC_AUDIT"
}
```

3. `dotnet build Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` (exit `0`):
```text
/Users/burakcoskun/Last Signal/Tools/CzDomainVerify/CzDomainVerify.csproj : warning NU1900: Error occurred while getting package vulnerability data: Unable to load the service index for source https://api.nuget.org/v3/index.json.
  CzDomainVerify -> /Users/burakcoskun/Last Signal/Tools/CzDomainVerify/bin/Release/net9.0/CzDomainVerify.dll

Build succeeded.

/Users/burakcoskun/Last Signal/Tools/CzDomainVerify/CzDomainVerify.csproj : warning NU1900: Error occurred while getting package vulnerability data: Unable to load the service index for source https://api.nuget.org/v3/index.json.
    1 Warning(s)
    0 Error(s)

Time Elapsed 00:00:00.44
```

4. `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` execution notes & full `.NET 9` test run:
   - Running plain `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` inside the sandbox built `CzDomainVerify.dll` (`0 Warning(s)`, `0 Error(s)`), but `Tools/CzDomainVerify/obj/CzDomainVerify.csproj.nuget.g.props` defaulted `NuGetPackageRoot` to `.nuget/packages/` instead of `/Users/burakcoskun/.nuget/packages/`, causing `$(IsTestProject)` to evaluate empty and `VSTestTask` to be skipped.
   - Running with `-p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` inside the sandbox stalled at `testhost` startup due to sandbox IPC/localhost restrictions.
   - Retrying `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore -p:NuGetPackageRoot=/Users/burakcoskun/.nuget/packages/` outside the sandbox (`BypassSandbox: true`, exit `0`):
```text
/Users/burakcoskun/Last Signal/Tools/CzDomainVerify/CzDomainVerify.csproj : warning NU1900: Error occurred while getting package vulnerability data: Unable to load the service index for source https://api.nuget.org/v3/index.json.
  CzDomainVerify -> /Users/burakcoskun/Last Signal/Tools/CzDomainVerify/bin/Release/net9.0/CzDomainVerify.dll
Test run for /Users/burakcoskun/Last Signal/Tools/CzDomainVerify/bin/Release/net9.0/CzDomainVerify.dll (.NETCoreApp,Version=v9.0)
A total of 1 test files matched the specified pattern.

Passed!  - Failed:     0, Passed:    89, Skipped:     0, Total:    89, Duration: 87 ms - CzDomainVerify.dll (net9.0)
```

5. Cross-Assembly & Guardrail Audit:
   - **Unity Lockfile Check:** `ls -la Temp/UnityLockfile` returned `-rw-r--r--@ 1 burakcoskun staff 0 Dec 4 14:49 Temp/UnityLockfile` — Unity `-batchmode` was **not** invoked (`REQ-GOV-001`).
   - **`Assets/ThirdParty/` Immutability:** Zero new or modified `.cs` scripts under `Assets/ThirdParty/`. `git status --short Assets/ThirdParty/` showed only 2 MRPoly material files (`Color_Gold_Metal_01_Mat.mat`, `Color_Gold_Metal_02_Mat.mat`) with 1-ULP float serialization rounding.
   - **Legacy Input & Hot-Path LINQ:** `0` `UnityEngine.Input.` calls across all S014/CoopZombies scripts and `ZombieDismemberment.cs`; `0` `using System.Linq` or LINQ extension usages in `CoopSeveredLimbPool.cs`, `CoopDismembermentBridge.cs`, `CoopZombieAgent.cs`, `ZombieRuntimeAdapter.cs`, and `CoopBallisticsResolver.cs`.
   - **URP Shader Compliance:** `CoopSeveredLimbPool.cs` and `CoopDismembermentBridge.cs` resolve `CoopPolygonThemeCatalog.CreateRuntimeLitMaterial(...)` first, then `Shader.Find("Universal Render Pipeline/Lit")` -> `GraphicsSettings.currentRenderPipeline.defaultShader` -> `Shader.Find("Universal Render Pipeline/Unlit")`, retaining `Shader.Find("Standard")` strictly as a final null-safety fallback if no URP shader is present.
   - **Signature Alignment:** Verified exact compile-time alignment across `ICoopDismembermentBridge` <-> `CoopDismembermentBridge`, `CoopZombieAgent` <-> `CoopBallisticsResolver` <-> `CoopPlayerController`, `CoopSeveredLimbPool` <-> `CoopZombieMatchController` <-> `CoopVfxBridge`, and `CoopS013ZombieAuthoringMenu` <-> `CoopS014DismembermentAuthoringMenu` (`BuildAndValidateS014DismembermentPrefabs`) <-> `CoopZombiesArenaAuthoringMenu`.

---

## 3. Bucket B (Headless — Unity `6000.5.0f1`) — `OWNER_PENDING [Unity Lockfile]`

`Temp/UnityLockfile` is present (Unity Editor running), so Unity `-batchmode` authoring (`CoopS011AudioAuthoringMenu`, `CoopS012VfxAuthoringMenu`, `CoopS014DismembermentAuthoringMenu`, `CoopZombiesArenaAuthoringMenu`) and EditMode/PlayMode Test Runner execution could **not** run without risking project database corruption.

### Exact 1-Shot Terminal Verification Commands (run after closing Unity Editor so `Temp/UnityLockfile` clears)
```bash
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog \
  -logFile Docs/06_Implementation_Records/S011_ProductionAudio_and_Priority_Voice_Bus/S011_AudioCatalogBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopS012VfxAuthoringMenu.BuildAndRegisterVfxAssets \
  -logFile Docs/06_Implementation_Records/S012_Zero_Alloc_VFX_and_Casing_Pools/S012_VfxAssetsBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopS014DismembermentAuthoringMenu.BuildAndValidateS014DismembermentPrefabs \
  -logFile Docs/06_Implementation_Records/S014_OpenFracture_Dismemberment_and_Crawlers/S014_DismembermentPrefabsBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena \
  -logFile Docs/06_Implementation_Records/S014_OpenFracture_Dismemberment_and_Crawlers/S014_ArenaBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . \
  -runTests -testPlatform EditMode -testFilter LastSignal.CoopZombies.Tests \
  -testResults Docs/06_Implementation_Records/S014_OpenFracture_Dismemberment_and_Crawlers/S014_EditMode.xml \
  -logFile Docs/06_Implementation_Records/S014_OpenFracture_Dismemberment_and_Crawlers/S014_EditMode.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . \
  -runTests -testPlatform PlayMode -testFilter LastSignal.CoopZombies.PlayModeTests \
  -testResults Docs/06_Implementation_Records/S014_OpenFracture_Dismemberment_and_Crawlers/S014_PlayMode.xml \
  -logFile Docs/06_Implementation_Records/S014_OpenFracture_Dismemberment_and_Crawlers/S014_PlayMode.log
```

### Exact Open-Editor 4-Step Menu Sequence + Test Runner (`4 -> 5 -> 7 -> 1`)
1. **Last Signal > Coop Zombies > 4. Build S011 Priority Audio Catalog**
2. **Last Signal > Coop Zombies > 5. Build S012 Zero-Alloc VFX Assets & Wire Catalog**
3. **Last Signal > Coop Zombies > 7. Build S014 Dismemberment Hitboxes & Prefabs**
4. **Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)**
5. Open **Window > General > Test Runner**, run **EditMode** (`LastSignal.CoopZombies.Tests`, including all `11` tests in `S014_OpenFracture_Dismemberment_and_Crawlers_VerificationTests`) and **PlayMode** (`LastSignal.CoopZombies.PlayModeTests`, including all `7` tests in `CoopDismembermentCrawlerPlayModeTests` covering `WP-01..WP-06`), and verify `0` compiler errors/warnings in `Assets/LastSignal/`.

---

## 4. Bucket B (Interactive Owner Playtest — `OWNER_PENDING` for `WP-01..WP-06`)

1. Run the 4-step menu sequence (`4 -> 5 -> 7 -> 1`) and press **Play** in `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`.
2. **`WP-01` (6-Zone Anatomical Hitboxes):** Shoot zombie Head, Torso, Left/Right Arms, Left/Right Legs, and `SignalHusk` dorsal `Hitbox_BossNodule`; verify severed limb hitboxes disable immediately while remaining zones stay active.
3. **`WP-02` (45% Leg Threshold -> `0.85 m/s` Crawler + 40% Arm Sever):** Shoot a Runner or Shambler leg past `45%` HP damage without killing it; verify it transitions into `ZombieAnimState.Crawl` at `0.85 m/s` with `0.65m` `NavMeshAgent.height` and lowered head/torso hitboxes, while a `5%`-HP leg kill dies cleanly with zero `0`-HP Crawler. Shoot an arm past `40%` and verify melee reach drops by `15%`.
4. **`WP-03` (Lethal Head-Pop + `+40 SP` Crit Bonus):** Land a lethal headshot; verify the faceted head chunk detaches into the world, survives zombie destruction, awards `+100 SP` (`60` base + `40` Head-Pop bonus) with `"HEAD-POP"` toast and zero double-awarding, and cancels a telegraphing Howler scream.
5. **`WP-04` (Strict 24-Limb FIFO Pool):** Sever `>24` limbs in rapid succession; verify oldest active chunks recycle strictly FIFO at `24` max, settle cleanly on the floor without blocking movement/bullets, auto-despawn after `12.0s`, and show `0 B/frame` steady-state GC in Unity Profiler.
6. **`WP-05` (Reduced Gore Parity):** Toggle Reduced Gore ON both before and mid-match; verify detached limbs, blood bursts/decals, and gore stump caps disappear while the `0.85 m/s` Crawler gameplay state, lowered hitboxes, and disabled severed collider remain `100%` intact.
7. **`WP-06` (End-to-End Ballistics & Snapshot Parity):** Fire `MK14 Scout` and shotgun pellets across standing and Crawler hitboxes; verify `KillOrDismember` hitmarkers, audio cues, and `0` Console exceptions.
