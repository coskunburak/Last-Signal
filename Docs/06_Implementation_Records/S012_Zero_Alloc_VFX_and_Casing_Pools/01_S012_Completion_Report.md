# S012 Completion Report — Zero-Alloc CosmeticCasingPool, Muzzle Flash, Tracers & Blood VFX

**Date:** `2026-12-04`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_VERIFICATION` (`Bucket A Static Audits PASS · CzDomainVerify Build PASS (dotnet vstest blocked by sandbox)` · `Bucket B Headless: OWNER_PENDING [Unity Lockfile]` · `Bucket B Interactive: OWNER_PENDING`)

---

## 1. Deliverables Implemented

### Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`)
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  - Added canonical VFX pool capacity constants (`VfxCasingPoolCap = 48`, `VfxMuzzleTracerPoolCap = 24`, `VfxSparkBurstPoolCap = 32`, `VfxBloodBurstPoolCap = 32`, `VfxBloodDecalPoolCap = 64`, `VfxSeveredLimbPoolCap = 24`) and included all 6 caps in `ComputeChecksum()` (`CultureInfo.InvariantCulture`).
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopRingBufferPool.cs`
  - Generic fixed-capacity FIFO ring buffer (`CoopRingBufferPool<T>`) with monotonic sequence tracking, `AcquireNext`, `TickExpirations`, `DeactivateSlot`, `DeactivateOldest`, `ClearAll`, `EvictionCount`, and zero steady-state allocations.

### Runtime, Bridge & Editor Authoring (incl. Stage 1 Production Hardening)
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopGoreSettings.cs`
  - Presentation-only `ReducedGoreEnabled` preference (`LastSignal.ReducedZombieGore`) with `ReducedGoreChanged` notification, `RefreshFromPlayerPrefs()`, and `ResetForTests()`.
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopVfxSessionResettable.cs`
  - Boundary-safe interface allowing `CoopZombieMatchController` to reset bridged `LastSignal.Runtime` VFX sessions (`ZombieBloodVfxPool`, `ZombieLocalizedWounds`) without introducing a `LastSignal.Runtime` dependency.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPolygonThemeCatalog.cs`
  - Added 7 optional zero-code VFX asset fields (`BloodImpactVfxPrefab`, `BloodDecalMaterial`, `TracerMaterial`, `SparkMaterial`, `MuzzleFlashMaterial`, `CasingBrassMaterial`, `ReducedGoreDustMaterial`).
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopVfxPoolManager.cs`
  - Implements `ICoopShotFeedbackSink`; pre-warms all 6 fixed-capacity `CoopRingBufferPool` pools (`48` casings, `24` muzzle/tracers, `32` spark bursts, `32` blood bursts, `64` blood decals, `24` severed limb slots via `RegisterSeveredLimbSlot` / `EvictOldestSeveredLimb`) on Layer `2` (`Ignore Raycast`) using `ShadowCastingMode.Off`, `MaterialPropertyBlock`, `Physics.RaycastNonAlloc` (filtering `CoopZombieHitbox` and `CharacterController` colliders), `SafeLookRotation` (zero warnings on vertical normals), `StepSimulation(float dt)` (with same-frame `Update()` dedup), `ParticleSystem.Emit`, Overclock/Arc tracer tinting, armor-ricochet sparks, Reduced Gore neutral dust substitution, and `ResetAllPools()`.
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopVfxBridge.cs`
  - Implements `ICoopVfxSessionResettable`; synchronizes `CoopGoreSettings.ReducedGoreEnabled` <-> `ZombieGorePreference.GraphicGoreEnabled` and resets both Coop and legacy VFX sessions via `ResetAllVfxSessions()`.
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS012VfxAuthoringMenu.cs`
  - Menu `Last Signal/Coop Zombies/5. Build S012 Zero-Alloc VFX Assets & Wire Catalog` authoring URP `17.5.0` materials (`LP_VfxCasingBrass.mat`, `LP_VfxTracer.mat`, `LP_VfxMuzzleFlash.mat`, `LP_VfxSpark.mat`, `LP_VfxReducedGoreDust.mat`, `LP_BloodDecal_Splatter.mat`) under `Assets/LastSignal/Art/LowPolyArena/Materials/` and wiring read-only `Assets/ThirdParty/VFX/` assets into `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`
  - Ensures S012 VFX materials are wired on `CoopPolygonThemeCatalog.asset` (calling `CoopS012VfxAuthoringMenu.BuildAndRegisterVfxAssets()` if missing) and attaches/binds `CoopVfxPoolManager` and `CoopVfxBridge` on `CoopPlayer` before `CoopPlayerController` so `ICoopShotFeedbackSink` discovery registers the VFX pool cleanly.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs`
  - Resets `CoopVfxPoolManager.ResetAllPools()`, `ICoopVfxSessionResettable.ResetAllVfxSessions()`, and `CoopHitmarkerPresenter.ResetAllFeedback()` on `RestartArena()` and `OnDestroy()` while keeping `CoopZombieMatchController.cs` free of `LastSignal.Runtime` imports.

### Tests
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombies/S012_Zero_Alloc_VFX_and_Casing_Pools_VerificationTests.cs` (`6` Pure C# tests)
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopVfxZeroAllocPlayModeTests.cs` (`11` Unity PlayMode tests)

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
> **Note on `dotnet test` / `dotnet vstest` inside Sandbox:** `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` compiled cleanly (`78` `[Test]` methods across `16` fixtures including all `6` S012 tests), while `dotnet vstest` aborted in the sandboxed shell (`testhost` cannot access NuGet cache `Microsoft.VisualStudio.CodeCoverage.Shim.dll` / localhost TCP). Run `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` outside the sandbox (`BypassSandbox: true`) for full `.NET 9` test-runner execution output.

4. `Assets/ThirdParty/VFX` immutability check: `git status --short Assets/ThirdParty/VFX` returned zero entries.

---

## 3. Bucket B (Headless — Unity `6000.5.0f1`) — `OWNER_PENDING [Unity Lockfile]`

`Temp/UnityLockfile` is present (Unity Editor running), so Unity `-batchmode` VFX material authoring, arena rebuild, and EditMode/PlayMode test runs could **not** execute headlessly.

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
5. Open **Window > General > Test Runner**, run **EditMode** (`LastSignal.CoopZombies.Tests`) and **PlayMode** (`LastSignal.CoopZombies.PlayModeTests`, including `CoopVfxZeroAllocPlayModeTests` `11/11`).

---

## 4. Bucket B (Interactive Owner Playtest — `OWNER_PENDING`)

1. Run the 4-step menu sequence (`4 -> 5 -> 6 -> 1`) and press **Play** in `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`.
2. Fire continuously into arena walls and zombies — verify muzzle flashes, brass tracers, ejecting casings settling on floors (never on zombie hitboxes), wall sparks, and blood bursts + floor decals (`<= 64` FIFO eviction cap).
3. Upgrade a weapon at Overclock Workbench (`OverclockTier.Tier1+`) and verify magenta/overdrive tracers; hit an ArmoredRiot torso and verify armor-ricochet sparks.
4. Toggle `CoopGoreSettings.SetReducedGore(true)` (or legacy Reduced Gore toggle) — verify crimson blood swaps cleanly to neutral dust bursts with zero decals while combat readability remains intact.
5. Trigger match restart (`Enter` on Wipe/Exfil) or exit PlayMode and confirm all VFX pools (`CasingsPool`, `MuzzleTracersPool`, `SparkBurstsPool`, `BloodBurstsPool`, `BloodDecalsPool`, and `SeveredLimbs` `24`-slot tracker) reset cleanly with zero leaked scene objects or pink materials.
