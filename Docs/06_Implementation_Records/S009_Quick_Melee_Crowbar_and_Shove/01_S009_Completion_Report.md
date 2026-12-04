# S009 Completion Report — Quick-Melee (`V` / `CrowbarLowPoly`), `CoopQuickMeleeResolver`, Emergency Shove Stagger & Stamina

**Date:** `2026-12-03`  
**Phase / Gate:** `Phase P01 -> Gate G1`  
**Status:** `OWNER_PLAYTEST_PENDING` (`Bucket A PASS 52/52` · `Bucket B Headless: PASS (ViewModelBuild + ArenaBuild + EditMode 52/52 + PlayMode 18/18, 0 errors/warnings)` · `Bucket B Interactive: OWNER_PENDING`)

---

## 1. Deliverables Implemented

### Domain (`LastSignal.CoopZombies.Domain` — `noEngineReferences: true`)
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopMeleeDomain.cs`
  - `QuickMeleePhase` (`Ready`, `Windup`, `Active`, `Recovery`) and `MeleeStrikeResult` (`Hit`, `ZombieId`, `IsKill`, `StaggerSeconds`, `DamageApplied`, `ShoveTargetCount`, `SignalPointsAwarded`).
  - `CoopStaminaDomain` (`MaxStamina = 100f`, `SprintDrainPerSecond = 18f`, `JumpCost = 10f`, `QuickMeleeCost = 25f`, `RegenDelaySeconds = 1.25f`, `BaseRegenPerSecond = 22f`, `OverdriveRegenMultiplier = 1.40f`, `ResumeThreshold = 25f`).
  - `CoopQuickMeleeState` (`CooldownSeconds = 0.75f`, `VisualSwingSeconds = 0.42f`, `WindupSeconds = 0.08f`, `ActiveSeconds = 0.10f`, `StrikePending`, `TryBeginSwing`, `Tick(dt, out triggerStrike)`, `CancelVisual`, `Reset`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/BalanceCatalog.cs`
  - Added canonical melee constants (`QuickMeleeWeaponId = "wpn_crowbar_melee"`, `QuickMeleeDamage = 150`, `QuickMeleeCooldownSeconds = 0.75f`, `QuickMeleeRangeMeters = 1.80f`, `QuickMeleeConeMinDot = 0.50f`, `QuickMeleeStaminaCost = 25f`, `QuickMeleeShoveStaggerSeconds = 0.65f`, `MeleeKillSpReward = 130`) and included `M:...` melee spec line in `ComputeChecksum()` (`CultureInfo.InvariantCulture`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Domain/CoopEconomyEscrow.cs`
  - Wired `AwardCombatAction` to `BalanceCatalog` constants (`MeleeHitSpReward = 10`, `BodyKillSpReward = 60`, `HeadshotKillSpReward = 100`, `MeleeKillSpReward = 130`).

### Art, Input, Audio, Runtime & Bridge
- **Extracted (`Assets/ThirdParty/` untouched):** `Assets/LastSignal/Art/Weapons/CrowbarLowPoly/Crowbar.obj` + `Crowbar_Albedo.png` and URP Lit material `Assets/LastSignal/Art/LowPolyArena/Materials/LP_CrowbarLowPoly.mat`; updated `CoopS008ViewModelAuthoringMenu.cs` to build `VM_Crowbar_Proxy.prefab` from the real `Crowbar.obj` mesh with bounds normalization (`0.62 m`, `+Z`) and Layer `29` setup.
- **Updated:** `Assets/LastSignal/Settings/Input/InputSystem_Actions.inputactions` (added `QuickMelee` button action in `Player` map bound to `<Keyboard>/v` and `<Gamepad>/rightStickPress`).
- **Updated:** `Assets/LastSignal/Scripts/Runtime/Player/PlayerInputReader.cs` (added `QuickMelee` action binding, `QuickMeleeRequested` event, and `neutralRequired` release guard).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/ICoopWeaponDriver.cs` (added `ICoopQuickMeleeDriver.LastImpactPoint` and `ICoopCombatFeedbackSink`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombieAgent.cs` (added `IsStaggered`, `StaggerRemainingSeconds`, `ApplyShoveStagger` with wall-check displacement and `SignalHusk` boss resistance, and updated `ApplyMeleeDamage`).
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopCrowbarSwingPresenter.cs` (pre-instantiated `0 B/frame` Layer `29` `CrowbarLowPoly` diagonal slash animator).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopPlayerController.cs` (synchronized `Windup -> Active` `0.08 s` strike execution via `StepQuickMelee`, locked Fire/ADS/Reload/Swap while `IsQuickMeleeSwinging`, added camera punch pitch/roll/FOV kick, canceled pending strike cleanly on downed/focus loss, unified fallback & bridge shove limits with `MaxShoveSecondaryTargets = 4` + `SignalHusk` boss immunity, and wired `ICoopCombatFeedbackSink` + authoritative input handoff).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Runtime/CoopZombiesHud.cs` (added Stamina bar + zero-alloc pre-cached `[V] MELEE` / `SWING` / `LOW STAM` / cooldown lookup labels).
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopQuickMeleeResolver.cs` (zero-alloc `OverlapSphereNonAlloc` `1.8m` forward cone sweep, world LOS wall-block check, primary damage + shove stagger + up to 4 secondary cone zombie shoves, plus `LastImpactPoint`).
- **Created:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopCombatAudioBridge.cs` (wires `ICoopCombatFeedbackSink` into `LastSignal.Audio.ProductionAudio` using `Assets/LastSignal/Audio/Config/S015AudioCatalog.asset`: `MeleeSwing`, `MeleeImpact`, `ZombieDeath`, low-stamina `DryFire`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/WeaponRuntimeAdapter.cs` (implements `ICoopQuickMeleeDriver` via `CoopQuickMeleeResolver`, exposes `LastImpactPoint`).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Bridge/CoopInputBridge.cs` (authoritative `PlayerInputReader` -> `CoopPlayerController.RequestQuickMelee()` routing with cursor-lock gameplay sync and zero double-trigger fallback suppression).
- **Updated:** `Assets/LastSignal/Scripts/CoopZombies/Editor/CoopZombiesArenaAuthoringMenu.cs` (wires `CoopCrowbarSwingPresenter`, `CoopInputBridge` + `InputSystem_Actions.inputactions` -> `PlayerInputReader`, and `CoopCombatAudioBridge` + `S015AudioCatalog.asset` -> `ProductionAudio` onto `CoopPlayer`).

### Tests
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombies/QuickMeleeAndStaminaDomainTests.cs` (`6` Pure C# tests)
- **Created:** `Assets/LastSignal/Scripts/Tests/CoopZombiesPlayMode/CoopMeleePlayModeTests.cs` (`7` Unity PlayMode tests)

---

## 2. Bucket A — Offline CI Raw Output (`PASS_BUCKET_A`)

Command: `python3 Tools/cz-ci-run-all.py`

```json
{
  "timestampUtc": "2026-12-03T08:32:37.849358+00:00",
  "steps": {
    "czS001StaticAudit": {
      "command": "python3 Tools/cz-s001-verify.py static-audit",
      "exitCode": 0,
      "result": {
        "gate": "static-audit",
        "timestampUtc": "2026-12-03T08:32:36.708668+00:00",
        "domainFilesChecked": 11,
        "issueCount": 0,
        "issues": [],
        "status": "PASS_STATIC_AUDIT"
      },
      "passed": true
    },
    "czS002StaticAudit": {
      "command": "python3 Tools/cz-s002-verify.py static-audit",
      "exitCode": 0,
      "result": {
        "gate": "s002-static-audit",
        "timestampUtc": "2026-12-03T08:32:36.737496+00:00",
        "runtimeFilesChecked": 16,
        "editorFilesChecked": 3,
        "issueCount": 0,
        "issues": [],
        "status": "PASS_S002_STATIC_AUDIT"
      },
      "passed": true
    },
    "czDomainVerifyDotNet9": {
      "command": "dotnet test Tools/CzDomainVerify/CzDomainVerify.csproj --configuration Release --nologo",
      "exitCode": 0,
      "counts": {
        "failed": 0,
        "passed": 52,
        "skipped": 0,
        "total": 52
      },
      "passed": true
    }
  },
  "unityLockfilePresent": false,
  "unityEditModeBatch": "SKIPPED_NOT_REQUESTED",
  "overallStatus": "PASS_BUCKET_A"
}
```

---

## 3. Bucket B (Headless — Unity `6000.5.0f1`) — `PASS`

All Unity `-batchmode` authoring and test runs executed cleanly with **`0` compiler errors and `0` compiler warnings** across `S009_ViewModelBuild.log`, `S009_ArenaBuild.log`, `S009_EditMode.log`, and `S009_PlayMode.log`:

1. **ViewModel Authoring (`BuildAndRegisterAllViewModels`):**
   - Log: `Docs/06_Implementation_Records/S009_Quick_Melee_Crowbar_and_Shove/S009_ViewModelBuild.log`
   - Outcome: Exit code `0` — imported `Crowbar.obj` + `Crowbar_Albedo.png`, generated `LP_CrowbarLowPoly.mat`, built & registered `VM_Crowbar_Proxy.prefab` into `Assets/LastSignal/Config/CoopPolygonThemeCatalog.asset`.
2. **Arena Authoring (`BuildPlayableArena`):**
   - Log: `Docs/06_Implementation_Records/S009_Quick_Melee_Crowbar_and_Shove/S009_ArenaBuild.log`
   - Outcome: Exit code `0` — `[CoopZombies] Built playable Low-Poly POLYGON arena: Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity — Press PLAY in Unity to play Wave 1+!`
3. **Unity EditMode Tests (`LastSignal.CoopZombies.Tests`):**
   - XML: `Docs/06_Implementation_Records/S009_Quick_Melee_Crowbar_and_Shove/S009_EditMode.xml` (`2026-12-03 08:31:39Z`)
   - Outcome: `result="Passed" total="52" passed="52" failed="0" inconclusive="0" skipped="0"`
4. **Unity PlayMode Tests (`LastSignal.CoopZombies.PlayModeTests`):**
   - XML: `Docs/06_Implementation_Records/S009_Quick_Melee_Crowbar_and_Shove/S009_PlayMode.xml` (`2026-12-03 08:32:18Z`)
   - Outcome: `result="Passed" total="18" passed="18" failed="0" inconclusive="0" skipped="0"` (includes all 7 `CoopMeleePlayModeTests`: `Windup -> Active` cone kill & `+130 SP` & wall/behind/range exclusion, emergency shove stagger + `SignalHusk` resistance, `0.75 s` cooldown & `25` stamina gating, Stage 2 reload interrupt & fire/ADS/swap lock, `60` consecutive cone sweeps at `0 B` GC, feedback sink + camera punch + downed/windup cancel safety, and real `Crowbar.obj` Layer `29` prefab without colliders).

---

## 4. Bucket B (Interactive Owner Playtest — `OWNER_PENDING`)

2-minute visual smoke checklist for `Assets/LastSignal/Scenes/Arena/CZ_Arena_AshCreek.unity`:
1. Run **Last Signal > Coop Zombies > 1. Build Playable Low-Poly Arena (Ash Creek)** (or run the headless sequence above after closing Unity) and press **Play**.
2. Press **V** to swing `VM_Crowbar_Proxy` — verify Layer `29` diagonal swing animation, firearm hide/restore, `0.75 s` cooldown indicator, and `-25` Stamina drain + regen delay (`1.25 s`).
3. Start reloading (`R`) and press **V** mid-reload (after `25%` MagOut) — verify reload interrupts immediately and pressing `R` again resumes from Stage 2 (`25%`) rather than `0%`.
4. Strike a Shambler inside `1.8 m` forward cone — verify instant kill (`150` dmg) awards **`+130 SP`**; strike surviving/clustered zombies to verify emergency shove stagger.
