# S011 Completion Report — ProductionAudio Bridge, WeaponAudioPresenter & Priority Voice Bus

**Date:** `2026-12-04`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_VERIFICATION` (`Bucket A Static Audits PASS · CzDomainVerify Build PASS (dotnet vstest blocked by sandbox)` · `Bucket B Headless: OWNER_PENDING [Unity Lockfile]` · `Bucket B Interactive: OWNER_PENDING`)

---

## 1. Deliverables Implemented

### Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`)
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Domain/AudioBusPriorityConfig.cs`
  - `AudioPriorityTier` (`ThreatCritical = 1`, `CombatFeedback = 2`, `WeaponsPlayer = 3`, `StationsVo = 4`, `AmbienceFoley = 5`), `CoopSurfaceAudioTag` (`Default`, `Asphalt`, `Concrete`, `Wood`, `Metal`, `Dirt`, `Grass`, `Gravel`), and `AudioBusTierSpec`.
  - `AudioBusPriorityConfig.CreateDefaultV4()` defining the 68-voice partition budget (`12 + 16 + 20 + 8 + 12 = 68`), bus name constants (`BusThreatCritical` .. `BusAmbienceFoley`), and ducking rules (`-6.0 dB` ambience / `-2.0 dB` weapons on `ThreatCritical`; `-2.0 dB` ambience on `CombatFeedback`).
  - `PriorityVoiceBusAllocator` enforcing strict tier partition isolation (lower tiers cannot steal `ThreatCritical`), oldest-voice stealing within tier, duck-hold envelopes (`DuckHoldSeconds = 0.90f`) across threat/combat boundaries, `ReleaseSlot`, `Reset`, and zero steady-state allocations.

### Runtime, Bridge & Editor Authoring (incl. Stage 1 Production Hardening)
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioCatalogAsset.cs`
  - `ScriptableObject` catalog storing `LastSignal.mixer` group bindings (`ThreatCriticalGroup`, `CombatFeedbackGroup`, `WeaponsPlayerGroup`, `StationsVoGroup`, `AmbienceFoleyGroup`), per-weapon `WeaponAudioProfile[]` arrays (punch, tail, 5-stage reload foley, equip, dry fire), 4-tier hitmarker arrays, melee clips, Tier 1 threat clips (`HowlerScreamClips`, `SignalHuskRoarClips`, `RunnerBreathClips`, `TeammateDownedClips`), zombie spatial clips (`ZombieHurtClips`, `ZombieAttackClips`, `ZombieDeathClips`, `ZombieBarricadeTearClips`, `ZombieFootstepClips`, `ZombieCrawlClips`), station cues (`BarricadeRepairClips`, `DoorUnlockClips`, `PowerGridOnlineClips`, `StationPurchaseClips`), surface footstep arrays, and music/ambience loops.
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPriorityAudioDirector.cs`
  - Pre-warmed 68-voice `AudioSource` + `AudioLowPassFilter` pool (`TotalVoiceCount = 68`), deterministic pitch micro-variation (`DefaultPitchVariation = 0.04f`), ducking gain application, `StepSimulation(float dt)`, `PlayThreatCue`, `PlayZombieAudio`, `PlayStationCue`, `ResetAllVoices()`, and time-sliced `10 Hz` / `4`-voice `RaycastNonAlloc` occlusion (`ClearCutoffHz = 22000f`, `OccludedCutoffHz = 3200f`, `DefaultOcclusionMask`).
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopWeaponAudioPresenter.cs`
  - Implements `ICoopShotFeedbackSink` and `ICoopCombatFeedbackSink`; plays layered punch + tail gunfire with Overclock pitch harmonic, 5-stage mechanical reload foley, 4-tier hitmarker differentiation (`LastHitTierPlayed`), dry-fire, equip, and quick-melee audio via `CoopPriorityAudioDirector`.
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopAudioSurfaceTag.cs` & `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopFootstepAudioPresenter.cs`
  - Stride-driven (`WalkStrideMeters = 1.55f`, `SprintStrideMeters = 1.90f`) zero-alloc `Physics.RaycastNonAlloc` surface resolver (`CoopAudioSurfaceTag.Resolve`) dispatching Tier 5 `AmbienceFoley` footstep clips.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopCombatAudioBridge.cs`
  - Added `ConfigurePriorityAudio(CoopPriorityAudioDirector, CoopWeaponAudioPresenter)` and `_hasSiblingShotDiscovery` guard so `CoopWeaponAudioPresenter` receives shot/reload/hit events directly without double-triggering while preserving `S015AudioCatalog.asset` `ProductionAudio` fallback.
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieMatchController.cs`
  - Routes station cues (barricade repair, door unlock, power grid online, wall/box/perk/overclock purchases), barricade tear cues, and teammate-downed Tier 1 threat cues through `CoopPriorityAudioDirector`, and calls `ResetAllVoices()` on match teardown/restart.
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopS011AudioAuthoringMenu.cs`
  - Menu `Last Signal/Coop Zombies/4. Build S011 Priority Audio Catalog` authoring `Assets/LastSignal/Audio/Config/CoopAudioCatalog.asset` from `LastSignal.mixer`, `Assets/LastSignal/Audio/CombatFeedback/`, and read-only `Assets/ThirdParty/Audio/` (`FreeWeaponSFX_v1.1`, `ZombieHorrorPackageFree`, `Essentials_Series_NOX_SOUND`, `Horror_Music_Pack_Starter_Kit`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs`
  - Ensures `CoopAudioCatalog.asset` exists (building via `CoopS011AudioAuthoringMenu.BuildPriorityAudioCatalog()` if missing), tags arena colliders (`Ground_Base` -> `Asphalt`, `Slab_*` -> `Concrete`, `Plank_1..6` -> `Wood`, crates/`PowerGenerator`/`WallBuy_*` -> `Metal`), and attaches/binds `CoopPriorityAudioDirector`, `CoopWeaponAudioPresenter`, and `CoopFootstepAudioPresenter` on `CoopPlayer` before `CoopPlayerController`.

### Tests
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombies/S011_ProductionAudio_and_Priority_Voice_Bus_VerificationTests.cs` (`7` Pure C# tests)
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopAudioPriorityPlayModeTests.cs` (`9` Unity PlayMode tests)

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
> **Note on `dotnet test` / `dotnet vstest` inside Sandbox:** `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` compiled cleanly (`78` `[Test]` methods across `16` fixtures including all `7` S011 tests), while `dotnet vstest` aborted in the sandboxed shell (`testhost` cannot access NuGet cache `Microsoft.VisualStudio.CodeCoverage.Shim.dll` / localhost TCP). Run `dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo --no-restore` outside the sandbox (`BypassSandbox: true`) for full `.NET 9` test-runner execution output.

4. `Assets/ThirdParty/Audio` immutability check: `git status --short Assets/ThirdParty/Audio` returned zero entries.

---

## 3. Bucket B (Headless — Unity `6000.5.0f1`) — `OWNER_PENDING [Unity Lockfile]`

`Temp/UnityLockfile` is present (Unity Editor running), so Unity `-batchmode` catalog generation (`CoopAudioCatalog.asset`), arena rebuild, and EditMode/PlayMode test runs could **not** execute headlessly.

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
5. Open **Window > General > Test Runner**, run **EditMode** (`LastSignal.CoopZombies.Tests`) and **PlayMode** (`LastSignal.CoopZombies.PlayModeTests`, including `CoopAudioPriorityPlayModeTests` `9/9`).

---

## 4. Bucket B (Interactive Owner Playtest — `OWNER_PENDING`)

1. Run the 4-step menu sequence (`4 -> 5 -> 6 -> 1`) and press **Play** in `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`.
2. Walk/sprint across `Ground_Base` (Asphalt), `Slab_Courtyard` (Concrete), `Cover_CenterTruckCrateA` (Metal), and barricade planks (Wood) — verify distinct surface footstep audio via `CoopFootstepAudioPresenter`.
3. Fire rapid bursts and reload (`R`) across multiple weapons (M9, WallBuy M870/AR556) — verify layered gunshot punch + tail, micro pitch variation, and 5-stage mechanical reload foley with zero Console warnings.
4. Score Body, Armor/Wall, Headshot, and Kill hits — verify distinct 4-tier hitmarker audio and confirm `CoopPriorityAudioDirector` spawns exactly `68` `PriorityVoice` children in PlayMode with zero drops on Tier 1 cues.
