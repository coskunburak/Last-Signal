# S013 Completion Report — Hybrid Zombie AI Bridge (CoopZombieAgent <-> ZombieController & NavMesh)

**Date:** `2026-12-04`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_VERIFICATION` (`Bucket A Static Audits PASS · CzDomainVerify Build PASS (dotnet vstest blocked by sandbox)` · `Bucket B Headless: OWNER_PENDING [Unity Lockfile]` · `Bucket B Interactive: OWNER_PENDING`)

---

## 1. Deliverables Implemented

### Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`)
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  - Added canonical S013 AI/Barricade/Time-Slice constants (`BarricadeTearSecondsPerPlank = 1.80f`, `BarricadeVaultDurationSeconds = 0.65f`, `StrandedDistanceMeters = 45.0f`, `StrandedStuckSeconds = 12.0f`, `AiTimeSliceBucketCount = 4`, `AiTimeSliceTickHz = 10.0f`) and included all 6 values in `ComputeChecksum()` (`CultureInfo.InvariantCulture`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/WaveDirectorDomain.cs`
  - Added deterministic time-slice bucket helpers `GetAiTimeSliceBucket(int entityId)` and `AdvanceAiTimeSliceBucket(int currentBucket)` alongside `CalculateActiveCap` (`<= MaxActiveCap = 40`) and `RequeueStrandedZombie`.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/NetcodeProtocol.cs`
  - Extended `ZombieAnimState` with `TearBarricade = 7` and `SpecialTelegraph = 8` (fitting cleanly within the 4-bit `0..15` packing of `CoopSnapshotCodec.EncodeSnapshotWithHealth` / `TryDecodeSnapshotWithHealth`).

### Runtime, Bridge & Editor Authoring (`WP-01` – `WP-06`)
- **Updated (`WP-01`, `WP-03`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopZombieDriver.cs`
  - Added `CoopZombieLocomotionPhase` (`Idle`, `ApproachWindow`, `TearBarricade`, `VaultWindow`, `ChaseTarget`, `AttackSwing`, `Staggered`, `Dead`) and `ICoopZombieDriverBinder` (`IsHostAuthority`, `NavMeshAgentEnabled`, `CurrentAnimState`, `ConfigureAuthority`, `BindAgentContext`, `OnTimeSlicedHostTick`, `NotifyDamageCommitted`, `ApplyShoveStagger`, `SetLocomotionState`, `ResetForDespawn`).
- **Created (`WP-01`, `WP-02`, `WP-03`, `WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Bridge/ZombieRuntimeAdapter.cs`
  - Bridges `CoopZombieAgent` to `LastSignal.Runtime` (`ZombieHealth`, `ZombieDismemberment`, `ZombieNavigation`, `ZombieController`, `ZombieAnimationPresenter`, `Animator`, `NavMeshAgent`) with cached `Awake()` lookups and zero per-frame allocations.
  - Disables legacy autonomous `ZombieController`, `ZombieAnimationPresenter`, and `ZombieNavigation` while preserving `ZombieHealth.SetDamageEnabled(true)`.
  - Drives `AC_CoopZombie.controller` via pre-hashed `Animator.StringToHash` Layer 0 states (`Idle`, `Locomotion`, `Run`, `Crawl`, `Attack`, `AttackAlternate`, `Death`, `FlyingBackDeath`) and Layer 1 additive/override `HitReact` overlay.
  - Emits Tier 1 `ThreatCritical` audio (`RunnerBreathClips`, `HowlerScreamClips`, `SignalHuskRoarClips`) and spatial `ZombieHurtClips` / `ZombieAttackClips` / `ZombieDeathClips` / `ZombieFootstepClips` / `ZombieCrawlClips` through `CoopPriorityAudioDirector`.
  - Synchronizes `ZombieHealth.DamageCommitted` <-> `CoopZombieAgent.ReceiveExternalHealthDamage` with `_forwardingDamageToHealth` re-entrancy protection so both `CoopZombieAgent.ApplyDamage` and direct `ZombieHitRegion` hits award exact SP + Salvage with zero double-awarding.
- **Created (`WP-03`, `WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWaveSpawnDirector.cs`
  - Host-only 4-bucket `10 Hz` time-sliced AI scheduler (`BucketSliceIntervalSeconds = 0.025f`, `LastSignal.AI.TimeSlicedBucket` `ProfilerMarker`, `StepTimeSlicedAi`, `ManualStepForTest`, `ConfigureAuthority`, `GetBucketTickCount`) with zero steady-state allocations across up to `40` active zombies.
- **Updated (`WP-02`–`WP-06`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs`
  - Delegates to `ICoopZombieDriver` / `ICoopZombieDriverBinder`, enforces host-only `NavMeshAgent` authority (`SetHostAuthority`), executes `ExecuteTimeSlicedHostTick` on its assigned `TimeSliceBucket`, tears exterior barricade planks at `1.80s/plank` (`ZombieAnimState.TearBarricade`), vaults smoothly across `0.65s` to `CoopBarricadeWindow.InteriorPosition`, detects stranded zombies (`>45m` / `12s`), and guarantees `Hitbox_BossNodule` (`HitZoneKind.BossNodule`) on `SignalHusk`.
- **Updated (`WP-03`, `WP-04`, `WP-05`):** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs`
  - Resolves/attaches `CoopWaveSpawnDirector`, registers spawned `CoopZombieAgent` instances, advances `StepTimeSlicedAi`, routes barricade tear audio (`NotifyBarricadeTorn`), and cleans up agents on requeue/wipe/restart.
- **Created (`WP-02`):** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS013ZombieAuthoringMenu.cs`
  - Menu `Last Signal/Coop Zombies/6. Build S013 Hybrid Zombie Prefabs & Animator` building `Assets/LastSignal/Animations/CoopZombies/AC_CoopZombie.controller` (Base Layer + Hit Overlay with `LS_Zombie_HitUpperBody.mask`), 6 URP/Lit archetype materials (`LP_Zombie_Shambler` .. `LP_Zombie_SignalHusk`), and 6 prefabs (`PF_Zombie_Shambler` .. `PF_Zombie_SignalHusk` with separated `Hitbox_Torso`, `Hitbox_Head`, `Hitbox_LeftLeg`, `Hitbox_RightLeg`, and `SignalHusk` `Hitbox_BossNodule`), and registering them in `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`
  - Ensures S011 Audio Catalog, S012 VFX Assets, and S013 Zombie Prefabs exist on `CoopPolygonThemeCatalog.asset`, and attaches `CoopWaveSpawnDirector` on `CoopZombieMatchController` with host authority.

### Tests
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombies/S013_Hybrid_Zombie_AI_Bridge_VerificationTests.cs` (`7` Pure C# tests, `.NET 9` / `LangVersion 9.0`, zero `UnityEngine`)
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopZombieBridgePlayModeTests.cs` (`6` Unity PlayMode tests covering `WP-01`..`WP-06`)

---

## 2. Bucket A — Offline CI Raw Output

1. `python3 Tools/cz-s001-verify.py static-audit` (exit `0`):
```json
{
  "gate": "static-audit",
  "timestampUtc": "2026-12-04T11:27:22.099810+00:00",
  "domainFilesChecked": 14,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_STATIC_AUDIT"
}
```

2. `python3 Tools/cz-s002-verify.py static-audit` (exit `0`):
```json
{
  "gate": "s002-static-audit",
  "timestampUtc": "2026-12-04T11:27:22.215778+00:00",
  "runtimeFilesChecked": 26,
  "editorFilesChecked": 6,
  "issueCount": 0,
  "issues": [],
  "status": "PASS_S002_STATIC_AUDIT"
}
```

3. `dotnet build Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` (exit `0`):
```text
  CzDomainVerify -> /Users/burakcoskun/Last Signal/Tools/CzDomainVerify/bin/Release/net9.0/CzDomainVerify.dll
Build succeeded.
    1 Warning(s)  (NU1900 offline NuGet vulnerability index warning)
    0 Error(s)
```
> **Note on `dotnet test` / `dotnet vstest` inside Sandbox:** `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` compiled cleanly (`78` `[Test]` methods across `16` fixtures including all `7` S013 tests), while `dotnet vstest` aborted inside the sandboxed shell (`testhost` cannot access NuGet cache `Microsoft.VisualStudio.CodeCoverage.Shim.dll` / localhost TCP). Run `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` outside the sandbox (`BypassSandbox: true`) for full `.NET 9` test-runner execution output.

4. `Assets/ThirdParty/` immutability check:
   - `git status --short Assets/ThirdParty/Audio Assets/ThirdParty/VFX` returned zero entries.
   - `git status --short Assets/ThirdParty/Animation` showed 3 pre-existing modified files in `KevinIglesias/Zombie Animations/` (`ZombieFloor.mat`, `ZombieMaterial.mat`, `Zombie Animations - Example Scene.unity`); zero S013 custom scripts exist under `Assets/ThirdParty/`.

---

## 3. Bucket B (Headless — Unity `6000.5.0f1`) — `OWNER_PENDING [Unity Lockfile]`

`Temp/UnityLockfile` is present (Unity Editor running), so Unity `-batchmode` authoring (`CoopS011AudioAuthoringMenu`, `CoopS012VfxAuthoringMenu`, `CoopS013ZombieAuthoringMenu`, `CoopZombiesArenaAuthoringMenu`) and EditMode/PlayMode Test Runner execution could **not** run without risking project database corruption.

### Exact 1-Shot Terminal Verification Commands (run after closing Unity Editor so `Temp/UnityLockfile` clears)
```bash
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog \
  -logFile Docs/06_Implementation_Records/S011_ProductionAudio_and_Priority_Voice_Bus/S011_AudioCatalogBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopS012VfxAuthoringMenu.BuildAndRegisterVfxAssets \
  -logFile Docs/06_Implementation_Records/S012_Zero_Alloc_VFX_and_Casing_Pools/S012_VfxAssetsBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopS013ZombieAuthoringMenu.BuildZombiePrefabsAndRegisterCatalog \
  -logFile Docs/06_Implementation_Records/S013_Hybrid_Zombie_AI_Bridge/S013_ZombiePrefabsBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -quit -nographics -projectPath . \
  -executeMethod LastSignal.CoopZombies.Editor.CoopZombiesArenaAuthoringMenu.BuildPlayableArena \
  -logFile Docs/06_Implementation_Records/S013_Hybrid_Zombie_AI_Bridge/S013_ArenaBuild.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . \
  -runTests -testPlatform EditMode -testFilter LastSignal.CoopZombies.Tests \
  -testResults Docs/06_Implementation_Records/S013_Hybrid_Zombie_AI_Bridge/S010_S013_EditMode.xml \
  -logFile Docs/06_Implementation_Records/S013_Hybrid_Zombie_AI_Bridge/S010_S013_EditMode.log && \
/Applications/Unity/Hub/Editor/6000.5.0f1/Unity.app/Contents/MacOS/Unity -batchmode -nographics -projectPath . \
  -runTests -testPlatform PlayMode -testFilter LastSignal.CoopZombies.PlayModeTests \
  -testResults Docs/06_Implementation_Records/S013_Hybrid_Zombie_AI_Bridge/S010_S013_PlayMode.xml \
  -logFile Docs/06_Implementation_Records/S013_Hybrid_Zombie_AI_Bridge/S010_S013_PlayMode.log
```

### Exact Open-Editor 4-Step Menu Sequence + Test Runner
1. **Last Signal > Coop Zombies > 4. Build S011 Priority Audio Catalog**
2. **Last Signal > Coop Zombies > 5. Build S012 Zero-Alloc VFX Assets & Wire Catalog**
3. **Last Signal > Coop Zombies > 6. Build S013 Hybrid Zombie Prefabs & Animator**
4. **Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)**
5. Open **Window > General > Test Runner**, run **EditMode** (`LastSignal.CoopZombies.Tests`) and **PlayMode** (`LastSignal.CoopZombies.PlayModeTests`, including `CoopZombieBridgePlayModeTests` `6/6` covering `WP-01..WP-06`), and verify `0` compiler errors/warnings in `Assets/LastSignal/`.

---

## 4. Bucket B (Interactive Owner Playtest — `OWNER_PENDING`)

1. Run the 4-step menu sequence (`4 -> 5 -> 6 -> 1`) and press **Play** in `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`.
2. Observe zombies spawning outside the 8 perimeter windows (`win_01..win_08`), approaching exterior points, tearing planks (`1.80s/plank` with `AttackAlternate` animation + wood tear audio), and vaulting smoothly (`0.65s`) into the interior NavMesh.
3. Verify all 6 archetype prefabs (`Shambler`, `Runner`, `Howler`, `ArmoredRiot`, `Stalker`, `SignalHusk`) animate cleanly across `Idle`, `Locomotion`, `Run`, `Attack`, `HitReact` overlay, and `Death` / `FlyingBackDeath` with `0` Console exceptions.
4. Shoot zombie torsos, heads, legs, and `SignalHusk` dorsal `Hitbox_BossNodule` — verify exact SP (`+10` hit, `+60/+100/+130` kill) and Salvage awards with zero double-awarding.
5. Kite 24+ zombies across `CZ_Arena_AshCreek` cover crates (`Cover_CenterTruckCrateA/B`, `Cover_NorthGeneratorHousing`) and verify smooth NavMesh avoidance and `CoopWaveSpawnDirector` 4-bucket `10 Hz` pacing.
